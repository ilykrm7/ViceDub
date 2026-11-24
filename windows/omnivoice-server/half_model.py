# SPDX-License-Identifier: AGPL-3.0-only
"""ViceDub: OmniVoice ana modelini diskte yarım hassasiyette (float16) saklar.

Sunucu modeli ekran kartına zaten float16 olarak yükler (server.py, dtype=torch.float16); yükleme sırasında yapılan
dönüşümü önceden yapmak ekran kartındaki ağırlıkları bit bit aynı bırakır, yani ses değişmez. Diskte ~1,2 GB kazandırır.
Ses çözücüsüne (audio_tokenizer) dokunulmaz: o float32 olarak yüklenir ve öyle kalmalı.

Kullanım: python -I half_model.py <model klasörü>
"""
import os
import sys

import torch
from safetensors import safe_open
from safetensors.torch import save_file


def halve(folder: str) -> None:
    path = os.path.realpath(os.path.join(folder, "model.safetensors"))
    with safe_open(path, "pt") as source:
        metadata = source.metadata()
        names = list(source.keys())
        if not any(source.get_slice(name).get_dtype() == "F32" for name in names):
            print("model zaten yarım hassasiyette")
            return
        tensors = {}
        for name in names:
            tensor = source.get_tensor(name)
            tensors[name] = tensor.half() if tensor.dtype == torch.float32 else tensor.clone()
    temp = path + ".yarim"
    save_file(tensors, temp, metadata=metadata)
    del tensors
    os.replace(temp, path)
    print(f"model yarım hassasiyette: {os.path.getsize(path) / 2**30:.2f} GB")


if __name__ == "__main__":
    halve(sys.argv[1])
