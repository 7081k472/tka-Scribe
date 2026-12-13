---
license: cc-by-4.0
base_model: moondream/parakeet-ultra
library_name: gguf
pipeline_tag: automatic-speech-recognition
tags:
  - gguf
  - asr
  - speech-recognition
  - parakeet
  - nemo-speech.cpp
language:
  - en
  - de
  - fr
  - es
  - it
  - pt
  - nl
  - pl
  - ru
  - uk
  - cs
  - sk
  - hu
  - ro
  - bg
  - hr
  - sl
  - sv
  - da
  - fi
  - et
  - lv
  - lt
  - el
  - mt
---

# Parakeet Ultra — GGUF (Q8_0) for NeMo-Speech.cpp

[`moondream/parakeet-ultra`](https://huggingface.co/moondream/parakeet-ultra)
converted to the GGUF file [NeMo-Speech.cpp](https://github.com/NVIDIA/NeMo-Speech.cpp)
runs, at the same Q8_0 quantization NVIDIA ships for the stock model
(`nvidia/parakeet-tdt-0.6b-v3/parakeet-tdt-0.6b-v3.q8_0.gguf`). Parakeet
Ultra is Moondream's post-trained
[`nvidia/parakeet-tdt-0.6b-v3`](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3):
same architecture (FastConformer encoder, TDT decoder), same tokenizer, same
600M parameters, better transcripts. It is a drop-in replacement for the stock
Q8_0 file wherever NeMo-Speech.cpp loads one.

Source revision: `moondream/parakeet-ultra` at commit
`73175eb7aeb0d82f1e2a6b53b3aabc10a90bcd0b`.

## What's here

| File | Size | What it is |
| --- | ---: | --- |
| `parakeet-ultra.q8_0.gguf` | 714 MB | `general.architecture = asr`, `asr.head_type = tdt`; 272 Q8_0 matrices (encoder linears and pointwise convolutions, LSTM, joint), 30 F16 (convolutions, embedding), 399 F32 (norms, biases, the position table, the mel filterbank); the SentencePiece model embedded under `asr.tokenizer.spm_model` |

## How it was made

Moondream publishes Ultra only in the Hugging Face `parakeet_tdt` layout
(`model.safetensors`), and NeMo-Speech.cpp's converter reads NeMo checkpoints.
So the safetensors were first put back into NeMo's layout: the tensors were
renamed from transformers' module names to NeMo's (for example
`encoder.layers.N.self_attn.q_proj` to `encoder.layers.N.self_attn.linear_q`,
`decoder.lstm` to `decoder.prediction.dec_rnn.lstm`, `joint.head` to
`joint.joint_net.2`), with no transpose, scaling or cast; the config, the
tokenizer model and the mel filterbank were taken from the stock
`parakeet-tdt-0.6b-v3.nemo`, which the fine-tune shares. Moondream's small
`vad_head.*` (used by their own runtime's segmenter) was dropped. That
checkpoint then went through NeMo-Speech.cpp's own `convert_model.py`
(commit `4f9676226f667d14608487df744f375db87127f8`) at `--outtype q8_0`,
the default `block_q8_0` layout.

The renaming was proven on the stock weights before Ultra's were touched:

- nvidia's own `parakeet-tdt-0.6b-v3` in the Hugging Face layout, renamed the
  same way, is bit-identical to the tensors inside the official `.nemo` on
  all 725 keys;
- converted to GGUF, it matches NVIDIA's published Q8_0 file on 699 of 701
  tensors byte for byte, every weight included (all 272 Q8_0 matrices, all
  F16 and F32 parameters). The two that differ carry no weights: the
  sinusoidal position table the converter computes analytically (largest
  difference 4.9e-4, a rounding difference between converter versions) and one
  sign-of-zero byte in the mel filterbank. The transcript of a 5-minute
  interview clip is word-identical between the two files.

## Use with NeMo-Speech.cpp

```bash
nemo-speech-cli transcribe --model parakeet-ultra.q8_0.gguf audio.wav
```

or through the C API (`nemo_speech/asr.h`), exactly as for the stock file.
Audio is 16 kHz mono. Word timestamps come from the TDT durations as with the
stock model.

## License and attribution

CC-BY-4.0, inherited from the base model.

- Parakeet Ultra by [Moondream](https://huggingface.co/moondream)
  ([`moondream/parakeet-ultra`](https://huggingface.co/moondream/parakeet-ultra), CC-BY-4.0),
  itself derived from NVIDIA's
  [`nvidia/parakeet-tdt-0.6b-v3`](https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3) (CC-BY-4.0).
- Converter: NVIDIA's NeMo-Speech.cpp (Apache-2.0).
- Changes made here: format conversion to GGUF and Q8_0 quantization. No
  training, no fine-tuning, no change to the tokenizer or the preprocessing.

Refer to Moondream's model card for training data, intended use, evaluation
and limitations; nothing here re-evaluates the model beyond checking that the
conversion is faithful.
