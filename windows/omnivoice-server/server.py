# SPDX-License-Identifier: AGPL-3.0-only
"""
ViceDub yerel ses sunucusu: OmniVoice (k2-fsa) modelini bir kez yükler, Türkçe cümleleri seslendirir.

Uygulama bunu ses motorunun Python ortamıyla başlatır (resmi `omnivoice` paketi ya da VoiceStudio'nun ortamı); yalnız
127.0.0.1'i dinler.

  GET  /health  → 200 {"ready": true} model yüklenince; yüklenirken 503 {"ready": false}; hata olursa 500 {"error": "..."}
  POST /tts     ← {"text": "...", "voice": "erkek-derin", "instruct": "male, middle-aged, low pitch", "seed": 11, "steps": 32,
                   "speed": 1.0, "ref": "isteğe bağlı örnek cümle"}
                → audio/wav (24 kHz, 16 bit, tek kanal)
  POST /tts_batch ← {"items": [aynı gövde, en çok 3]} → {"wavs": ["<base64>", ...]}
                Kart 8 GB'tan küçükse (6 GB ölçülmedi) ya da generate liste kabul etmezse cümleler tek tek üretilir.

Her ses bir kez "instruct" ve sabit "seed" ile tasarlanır; örnek kayıt --voices klasörüne yazılır ve sonraki bütün cümleler
o kayıttan klonlanır. Böylece bir karakterin sesi satırdan satıra ve uygulama yeniden açılınca da aynı kalır. "ref" verilirse
ses o cümleyle tasarlanır: sesin karakteri (sert, şakacı, gülerek) bu cümlenin söylenişinden gelir.
"""
import base64
import hashlib
import argparse
import io
import json
import os
import re
import sys
import threading
import time
import traceback
import wave
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

SR = 24000
REF_TEXT = "Bu şehirde herkesin bir hikâyesi var, benimki de biraz karışık."

parser = argparse.ArgumentParser()
parser.add_argument("--port", type=int, required=True)
parser.add_argument("--voices", required=True, help="Tasarlanan seslerin örnek kayıtları")
parser.add_argument("--model", default="k2-fsa/OmniVoice")
args = parser.parse_args()

state = {"model": None, "error": None, "seeded": None}
prompts = {}
gpu = threading.Lock()


def generate(seed=None, **kwargs):
    """
    model.generate, sabit tohumla. VoiceStudio'nun OmniVoice'u "seed" alır; resmi paket almaz, onda torch'un genel üreteci
    tohumlanır (çağrılar gpu kilidi altında sırayla olduğundan sonuç yine tekrarlanabilir).
    """
    model = state["model"]
    if seed is None:
        return model.generate(**kwargs)
    if state["seeded"] is None:
        import inspect

        state["seeded"] = "seed" in inspect.signature(model.generate).parameters
    if state["seeded"]:
        return model.generate(seed=seed, **kwargs)
    import torch

    torch.manual_seed(seed)
    return model.generate(**kwargs)


def load():
    try:
        started = time.time()
        import torch
        from omnivoice import OmniVoice

        imported = time.time()
        device = "cuda:0" if torch.cuda.is_available() else "cpu"
        dtype = torch.float16 if device != "cpu" else torch.float32
        model = OmniVoice.from_pretrained(args.model, device_map=device, dtype=dtype)
        loaded = time.time()
        # Isınma: ilk gerçek cümle beklemesin.
        model.generate(text="Merhaba.", language="tr", instruct="male, middle-aged")
        state["model"] = model
        print(f"OmniVoice hazır ({device}): içe aktarma {imported - started:.1f} sn, yükleme {loaded - imported:.1f} sn, "
              f"ısınma {time.time() - loaded:.1f} sn", flush=True)
    except Exception as error:  # noqa: BLE001 - sebep /health ile uygulamaya gider
        state["error"] = f"{type(error).__name__}: {error}"
        traceback.print_exc()


def as_numpy(audio):
    """Ses dizisi: VoiceStudio'nun OmniVoice'u torch tensörü, resmi paket numpy dizisi döndürür."""
    import numpy as np

    if hasattr(audio, "detach"):
        audio = audio.detach().float().cpu().numpy()
    return np.asarray(audio, dtype="float32").squeeze()


def to_wav(audio):
    data = as_numpy(audio).clip(-1, 1)
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as w:
        w.setnchannels(1)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes((data * 32767).astype("int16").tobytes())
    return buffer.getvalue()


def prompt_for(voice, instruct, seed, ref=None):
    """Sesin klon örneği: diskte varsa oradan, yoksa tasarlanıp diske yazılır (gpu kilidi altında çağrılır)."""
    ref = ref or REF_TEXT
    key = (voice, instruct, seed, ref)
    if key in prompts:
        return prompts[key]
    import torch

    model = state["model"]
    safe = re.sub(r"[^A-Za-z0-9_-]", "_", voice)
    suffix = "" if ref == REF_TEXT else "-" + hashlib.sha1(ref.encode("utf-8")).hexdigest()[:8]
    path = os.path.join(args.voices, f"{safe}-{seed}{suffix}.wav")
    if os.path.exists(path):
        with wave.open(path, "rb") as w:
            frames = w.readframes(w.getnframes())
        import numpy as np

        waveform = torch.from_numpy(np.frombuffer(frames, dtype="int16").astype("float32") / 32768).unsqueeze(0)
    else:
        import numpy as np

        designed = as_numpy(generate(text=ref, language="tr", instruct=instruct, seed=seed)[0])
        waveform = torch.from_numpy(np.ascontiguousarray(designed)).unsqueeze(0)
        os.makedirs(args.voices, exist_ok=True)
        temporary = path + ".tmp"
        with open(temporary, "wb") as f:
            f.write(to_wav(waveform))
        os.replace(temporary, path)
    prompts[key] = model.create_voice_clone_prompt(ref_audio=(waveform, SR), ref_text=ref)
    return prompts[key]


def batch_allowed():
    """
    İki üç klonu tek generate() çağrısında üretmek 6 GB kartta ölçülmedi. Toplam bellek 8 GB'ın altındaysa
    ya da boş bellek 1,2 GB'ın altındaysa cümleler tek tek gider.
    """
    try:
        import torch

        if not torch.cuda.is_available():
            return False
        total = torch.cuda.get_device_properties(0).total_memory
        free, _ = torch.cuda.mem_get_info()
        return total >= 8 * 1024 ** 3 and free >= int(1.2 * 1024 ** 3)
    except Exception:  # noqa: BLE001 - bellek okunamazsa tek tek
        return False


def speak(text, prompt, steps, speed):
    """Tek cümle. speed OmniVoice'un kendi parametresi; eski paket kabul etmezse hız 1 sayılır."""
    kwargs = dict(text=text, language="tr", voice_clone_prompt=prompt, seed=7, num_step=steps, speed=float(speed))
    try:
        return generate(**kwargs)[0]
    except TypeError:
        kwargs.pop("speed")
        return generate(**kwargs)[0]


def speak_many(prepared, steps, speed):
    """prepared: [(text, prompt)]. Olursa tek generate(); olmazsa tek tek."""
    if len(prepared) == 1 or not batch_allowed():
        return [speak(text, prompt, steps, speed) for text, prompt in prepared]
    texts = [text for text, _ in prepared]
    prompts = [prompt for _, prompt in prepared]
    kwargs = dict(text=texts, language=["tr"] * len(texts), voice_clone_prompt=prompts, seed=7, num_step=steps, speed=float(speed))
    try:
        audio = generate(**kwargs)
        if len(audio) == len(prepared):
            return list(audio)
    except Exception:  # noqa: BLE001 - liste biçimi bu pakette yoksa tek tek
        traceback.print_exc()
    return [speak(text, prompt, steps, speed) for text, prompt in prepared]


def client_gone(handler):
    """İstemci bağlantıyı kapattı mı (uygulama bu cümleden vazgeçti): öyleyse ekran kartı boşuna çalışmasın."""
    import select
    import socket

    try:
        readable, _, _ = select.select([handler.connection], [], [], 0)
        return bool(readable) and handler.connection.recv(1, socket.MSG_PEEK) == b""
    except OSError:
        return True


def warm(voices):
    """Sesleri sırayla hazırlar; her ses kilidi kısa tutar, gerçek cümleler araya girebilir."""
    started = time.time()
    while state["model"] is None and state["error"] is None:
        time.sleep(0.2)
    if state["model"] is None:
        return
    for item in voices:
        try:
            with gpu:
                prompt_for(str(item["voice"]), str(item.get("instruct") or "male, middle-aged"), int(item.get("seed") or 0),
                           item.get("ref"))
        except Exception:  # noqa: BLE001 - bir sesin hatası ötekileri durdurmasın
            traceback.print_exc()
    print(f"{len(voices)} ses hazır: {time.time() - started:.1f} sn", flush=True)


class Handler(BaseHTTPRequestHandler):
    def log_message(self, format, *args):  # noqa: A002 - her isteği yazmasın
        pass

    def reply(self, status, body, content_type="application/json"):
        if isinstance(body, (dict, list)):
            body = json.dumps(body, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", content_type)
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path != "/health":
            return self.reply(404, {"error": "yok"})
        if state["error"]:
            return self.reply(500, {"ready": False, "error": state["error"]})
        return self.reply(200 if state["model"] else 503, {"ready": state["model"] is not None})

    def do_POST(self):
        if self.path == "/warm":
            # Seslerin klon örnekleri arka planda önceden hazırlanır: karakterin ilk cümlesi tasarımı beklemesin.
            voices = json.loads(self.rfile.read(int(self.headers.get("Content-Length", "0"))).decode("utf-8")).get("voices", [])
            threading.Thread(target=warm, args=(voices,), daemon=True).start()
            return self.reply(202, {"queued": len(voices)})
        if self.path not in ("/tts", "/tts_batch"):
            return self.reply(404, {"error": "yok"})
        if state["model"] is None:
            return self.reply(503, {"error": state["error"] or "model yükleniyor"})
        try:
            request = json.loads(self.rfile.read(int(self.headers.get("Content-Length", "0"))).decode("utf-8"))
            rows = request["items"] if self.path == "/tts_batch" else [request]
            rows = rows[:3]
            jobs = []
            for item in rows:
                text = str(item["text"]).strip()
                if not text:
                    return self.reply(400, {"error": "metin boş"})
                jobs.append((text, str(item["voice"]), str(item.get("instruct") or "male, middle-aged"),
                             int(item.get("seed") or 0), max(4, min(64, int(item.get("steps") or 32))),
                             float(item.get("speed") or 1), item.get("ref") or None))
            with gpu:
                if client_gone(self):
                    print(f"vazgeçildi: {jobs[0][0][:40]}", flush=True)
                    return
                prepared = [(text, prompt_for(voice, instruct, seed, ref)) for text, voice, instruct, seed, _, _, ref in jobs]
                # Adım ve hız satırda aynı tutulur; karışıksa en yüksek adım, en yüksek hız (sıra zaten birikmiş demektir).
                steps = max(job[4] for job in jobs)
                speed = max(job[5] for job in jobs)
                audios = speak_many(prepared, steps, speed)
            if self.path == "/tts":
                return self.reply(200, to_wav(audios[0]), "audio/wav")
            encoded = [base64.b64encode(to_wav(audio)).decode("ascii") for audio in audios]
            return self.reply(200, {"wavs": encoded})
        except Exception as error:  # noqa: BLE001 - satırın hatası uygulamaya döner, sunucu çalışmaya devam eder
            traceback.print_exc()
            return self.reply(500, {"error": f"{type(error).__name__}: {error}"})


def raise_priority():
    """Windows'ta yüksek öncelik: oyun sırasında işlemci dolunca cümleler gecikmesin (sunucu tek iş parçacığında işlemciye bağlı)."""
    if os.name != "nt":
        return
    try:
        import ctypes

        HIGH_PRIORITY_CLASS = 0x80
        kernel32 = ctypes.windll.kernel32
        # 64 bit'te tanıtıcı int'e kesilmesin (yoksa çağrı sessizce başarısız olur, öncelik normal kalır).
        kernel32.GetCurrentProcess.restype = ctypes.c_void_p
        kernel32.SetPriorityClass.argtypes = [ctypes.c_void_p, ctypes.c_uint32]
        if not kernel32.SetPriorityClass(kernel32.GetCurrentProcess(), HIGH_PRIORITY_CLASS):
            print("öncelik yükseltilemedi", flush=True)
    except Exception:  # noqa: BLE001 - öncelik verilemezse normal sürer
        pass
    run_on_fast_cores()


def run_on_fast_cores():
    """
    Windows 11 penceresiz arka plan sürecini "verimli" sayıp kısar (EcoQoS) ve verimli çekirdeklere (E) iter; sunucu tek iş
    parçacığında işlemciye bağlı olduğundan cümle 3-6 kat yavaşlıyordu (canlı ölçüm: 7 sn → 1,3 sn). Kısıtlama kapatılır ve
    süreç güçlü çekirdeklere (P) bağlanır. Karma olmayan işlemcide yalnız kısıtlama kapanır.
    """
    try:
        import ctypes
        import struct
        from ctypes import wintypes

        kernel32 = ctypes.windll.kernel32
        kernel32.GetCurrentProcess.restype = ctypes.c_void_p
        process = kernel32.GetCurrentProcess()

        class PowerThrottling(ctypes.Structure):
            _fields_ = [("Version", wintypes.DWORD), ("ControlMask", wintypes.DWORD), ("StateMask", wintypes.DWORD)]

        ProcessPowerThrottling, EXECUTION_SPEED = 4, 0x1
        state = PowerThrottling(1, EXECUTION_SPEED, 0)  # denetle, ama kısma
        kernel32.SetProcessInformation.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD]
        if not kernel32.SetProcessInformation(process, ProcessPowerThrottling, ctypes.byref(state), ctypes.sizeof(state)):
            print("güç kısıtlaması kapatılamadı", flush=True)

        # Çekirdekler ve verimlilik sınıfları (yüksek sınıf = güçlü çekirdek).
        RelationProcessorCore = 0
        size = wintypes.DWORD(0)
        kernel32.GetLogicalProcessorInformationEx(RelationProcessorCore, None, ctypes.byref(size))
        buffer = ctypes.create_string_buffer(size.value)
        if not kernel32.GetLogicalProcessorInformationEx(RelationProcessorCore, buffer, ctypes.byref(size)):
            return
        raw, offset, cores = buffer.raw, 0, []
        while offset < size.value:
            relationship, item = struct.unpack_from("<II", raw, offset)
            if relationship == RelationProcessorCore:
                efficiency = raw[offset + 9]
                group_count = struct.unpack_from("<H", raw, offset + 30)[0]
                if group_count >= 1:
                    mask, group = struct.unpack_from("<QH", raw, offset + 32)
                    if group == 0:
                        cores.append((efficiency, mask))
            offset += item
        classes = {efficiency for efficiency, _ in cores}
        if len(classes) < 2:
            return
        fast = 0
        for efficiency, mask in cores:
            if efficiency == max(classes):
                fast |= mask
        kernel32.SetProcessAffinityMask.argtypes = [ctypes.c_void_p, ctypes.c_size_t]
        if kernel32.SetProcessAffinityMask(process, fast):
            print(f"güçlü çekirdekler: {fast:#x}", flush=True)
    except Exception:  # noqa: BLE001 - olmazsa Windows'un seçtiği çekirdeklerde sürer
        traceback.print_exc()


if __name__ == "__main__":
    raise_priority()
    threading.Thread(target=load, daemon=True).start()
    server = ThreadingHTTPServer(("127.0.0.1", args.port), Handler)
    print(f"Dinleniyor: 127.0.0.1:{args.port}", flush=True)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        sys.exit(0)
