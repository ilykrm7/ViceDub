# Third-party notices added by ViceDub / ViceDub'ın eklediği bileşenler

The components below are used by ViceDub in addition to those listed in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
ViceDub does not bundle the game translation packs listed there. Copyright for portions of the program is in [NOTICE](NOTICE).

## Local Turkish dubbing (downloaded on first use, not bundled)

| Component | License | Source |
|---|---|---|
| OmniVoice model weights (k2-fsa/OmniVoice, based on Qwen3-0.6B) | **CC-BY-NC 4.0** (non-commercial use only) | https://huggingface.co/k2-fsa/OmniVoice |
| OmniVoice inference code (`omnivoice` Python package) | Apache-2.0 | https://github.com/k2-fsa/OmniVoice |
| Python | PSF License | https://www.python.org |
| PyTorch, torchaudio | BSD-3-Clause | https://pytorch.org |
| NVIDIA CUDA runtime libraries (inside the PyTorch wheels) | NVIDIA CUDA EULA | https://docs.nvidia.com/cuda/eula |
| Transformers, Accelerate, huggingface_hub, safetensors | Apache-2.0 | https://github.com/huggingface |
| NumPy | BSD-3-Clause | https://numpy.org |
| librosa | ISC | https://github.com/librosa/librosa |
| python-soundfile | BSD-3-Clause | https://github.com/bastibe/python-soundfile |
| pydub | MIT | https://github.com/jiaaro/pydub |
| num2words | LGPL-2.1 | https://github.com/savoirfairelinux/num2words |

The character voice samples that ship with ViceDub (`omnivoice-voices/*.wav`) were generated with the OmniVoice model
from text descriptions; they are synthetic and do not reproduce any real person's voice. Because they are model output,
they are provided under the same non-commercial terms as the model.

## Windows app

| Component | License | Source |
|---|---|---|
| uv (sets up the dubbing engine's Python environment) | MIT or Apache-2.0 | https://github.com/astral-sh/uv |
| Yellowtail font (used to draw the ViceDub logo image) | Apache-2.0 | https://fonts.google.com/specimen/Yellowtail |
| Audiowide font, © 2012 Brian J. Bonislawsky DBA Astigmatic (page titles; `Assets/Fonts`) | SIL OFL 1.1 | https://fonts.google.com/specimen/Audiowide |

## Trademarks

"Grand Theft Auto" and "GTA" are trademarks of Take-Two Interactive Software, Inc. "PlayStation" and "PS5" are
trademarks of Sony Interactive Entertainment Inc. ViceDub is not affiliated with or endorsed by them.
