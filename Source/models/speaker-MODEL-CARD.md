# Speaker recognition model

| Item | Value |
|---|---|
| Model | WeSpeaker ResNet34 (large-margin fine-tuned), trained on VoxCeleb2 Dev (5,994 speakers) |
| File | `wespeaker_en_voxceleb_resnet34_LM.onnx` (26.5 MB, SHA-256 in `speaker.manifest.json`) |
| Source | ONNX export published by the sherpa-onnx project: https://github.com/k2-fsa/sherpa-onnx/releases/tag/speaker-recongition-models |
| Original model | https://huggingface.co/Wespeaker/wespeaker-voxceleb-resnet34-LM |
| Licence | CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/). Attribution: Wespeaker authors (https://github.com/wenet-e2e/wespeaker); ONNX export by the sherpa-onnx project. The weights are not modified. |
| Version | File as uploaded by the sherpa-onnx project on 2026-12-07. Compared with the file shipped until 0.15.4.1 the network and all weights are byte-identical; only one metadata entry (`feature_normalize_type`) was added. Voice prints and saved voice profiles stay valid. |

## Use in tka-Scribe

The model turns a piece of speech (at least one second) into 256 numbers, a voice print. Voice prints of the segments of the computer audio are compared by cosine similarity and grouped into speakers (Speaker 1, 2, ...). Everything runs locally on the CPU; no audio leaves the computer.

## Limits

- The model was trained mainly on English interviews of celebrities. It separates voices of other languages (for example German) in general, but accuracy was not measured on German meetings.
- Overlapping speech, very short remarks, many speakers (more than about six) and similar voices are recognised less reliably. The labels are an aid, not proof of who said what.
