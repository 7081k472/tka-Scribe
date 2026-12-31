# Recognition models: versions, capabilities and relative guidance

Research checked: 2026-10-21. This document is embedded in the app for offline use.

## What the two five-step bars mean

These are coarse editorial categories, not measured accuracy percentages or a universal leaderboard. The accuracy guidance is oriented toward German/English and supported European languages. Different languages, noise, accents and meeting topics can change the order. Whisper Medium and Base perform English translation here; the other models, including Whisper Large v3, transcribe the original language. Transcription WER is not a translation-quality score. No common four-model meeting/translation benchmark has been run with these exact quantized files.

Accuracy: Parakeet Ultra 5/5, Parakeet 4/5 (high), Nemotron 3/5 (good streaming trade-off), Whisper Large v3 4/5, Whisper Medium 4/5 (high), Whisper Base 2/5 (basic). The same score does not imply equivalent tasks or identical accuracy. 5/5 means the best of these models on published figures, not perfect accuracy. Qwen3-ASR 1.7B (optional, original language) is rated 4/5 accuracy and 2/5 speed as an estimate from published figures; speed was measured once locally: about 3 times faster than real time on 6 CPU threads (short samples); accuracy is not measured. Cohere Transcribe 2 (optional, original language, 14 languages) is rated 5/5 accuracy from its published figures (word error rate FLEURS German 3.31 %) and 3/5 speed; measured once locally with short synthetic German speech: about 4 times faster than real time on 6 CPU threads, about 16 to 23 times on Intel Graphics; accuracy is not measured.

TinyASR (optional, original language, 74 languages, INT4) is rated 3/5 accuracy from its published figures, which are below those of Parakeet, and 5/5 speed; checked once locally with short synthetic German and English speech: about 8 to 60 times faster than real time on 4 CPU threads, both languages detected and transcribed correctly; accuracy is not measured.

Processing speed: Parakeet and Parakeet Ultra 5/5, TinyASR 5/5, Whisper Base 4/5, Nemotron 3/5, Cohere Transcribe 2 3/5, Qwen3-ASR 2/5, Whisper Medium 1/5, Whisper Large v3 1/5 (checked 2026-12-09: the order follows the local timings below; Large v3 has twice the parameters of Medium and is not faster). This means processing throughput, not the wait before the first visible words. Nemotron offers native streaming and the lowest first-text delay. Parakeet and Whisper wait for configured audio windows or pauses in this app. Settings and the PC can change the ranking.

## Parakeet Ultra (added 2026-11-10)

Parakeet Ultra is Moondream's post-trained version of NVIDIA Parakeet TDT 0.6B v3 with the same architecture, tokenizer, size and 25 languages. Moondream reports an Open ASR Leaderboard average WER of 5.80% versus 6.26% for the original and a 25-language FLEURS average of 9.55% versus 11.62% (https://huggingface.co/moondream/parakeet-ultra). On that published basis it is shown as Accuracy 5/5 and, with unchanged architecture, Speed 5/5. The bars remain coarse relative guidance: no head-to-head test of the exact quantized files has been run here, and the 5/5 does not claim perfect accuracy. The app ships a community NeMo-Speech.cpp Q8_0 conversion (dawsonvosburg/parakeet-ultra-gguf, revision bb2ab0a6c9ba509e28abb1d258bb74e65ec93512), not a file published by Moondream or NVIDIA; Moondream's voice-activity head is not included and the app keeps its own audio windows. Local check on 2026-11-10: both synthetic fixture sentences (German and English) were transcribed identically by Ultra and v3.

## Published evidence

NVIDIA reports Parakeet v3 FLEURS transcription WER of 5.04% for German and 4.85% for English. Nemotron's auto-language streaming results depend on right context: German 9.90% to 8.22%, English 9.72% to 8.84%. These are separately published evaluations with different decoding/streaming setups, not a controlled head-to-head test of the bundled quantized files.

OpenAI's Whisper paper reports FLEURS transcription WER: Base German 17.9%, English 8.9%; Medium German 6.5%, English 4.4% (Appendix D, Table 13). For FLEURS German-to-English translation, Base scores 13.7 BLEU and Medium 31.4 (Table 14). Higher BLEU is better; these translation scores cannot be compared directly with the NVIDIA WER figures. The official Whisper README lists Base at approximately 7x and Medium at 2x the large model's speed on an A100; those are not portable Windows latency guarantees.

Primary sources:
- https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3#performance
- https://huggingface.co/nvidia/nemotron-3.5-asr-streaming-0.6b#performance
- https://arxiv.org/html/2212.04356 (Appendix D, Tables 13 and 14)
- https://github.com/openai/whisper#available-models-and-languages

## Local corroboration of processing speed

The existing 2026-10-21 warm-inference calibration used a short 2.784-second synthetic English phrase on this Intel Graphics / Vulkan PC. Measured processing times were approximately 0.069 s Parakeet, 0.242 s Base, 0.435 s Nemotron streaming and 2.610 s Medium. CPU results also placed Medium substantially behind Base. These timings exclude capture, window wait and initial model loading, predate the latest output guard and are not a human-meeting accuracy or sustained-throughput benchmark. The full original timing record is Source/release/acceleration-validation.json. The bars use broad categories rather than converting these timings into promised speedups.

## Exact variants and capabilities

Only Parakeet Ultra is included in the package. Parakeet v3, Nemotron, Whisper Large v3, Whisper Medium, Whisper Base, Qwen3-ASR, Cohere Transcribe 2, Cohere Transcribe 2 Nano and TinyASR are optional downloads (Settings › Models, or a click on the entry in the model menu).

- Parakeet Ultra 0.6B, Q8_0. 25 European languages; original-language output; no glossary hints in this app. Moondream revision 73175eb7, converted for NeMo-Speech.cpp (see above).

- Parakeet TDT 0.6B v3, Q8_0. 25 European languages; original-language output; no glossary hints in this app. NVIDIA revision 541d1f99c6b0c3cd0b11a95167540bb8edefd82b.
- Nemotron 3.5 ASR Streaming 0.6B, Q8_0. 28 distinct languages / 32 ready-to-use locales; original-language output; glossary hints enabled. NVIDIA's total vocabulary covers 40 locales, but 8 require fine-tuning and are not counted as ready-to-use here. Revision ea30d66debe3740a08b573244286791d423d6b3e.
- Whisper Medium multilingual, 769M, Q4_1; original Medium release, not medium.en or large-v2/v3. 99 source languages; always English translation in this app; no glossary integration. Handy byte-identical GGML weights, whisper-medium-q4_1.bin.
- Whisper Large v3 multilingual, 1.55B, Q5_0 (added 0.14.0.0); official whisper.cpp GGML conversion ggml-large-v3-q5_0.bin, ggerganov/whisper.cpp revision 5359861c739e955e79d9a303bcbc70fb988958b1. 99 languages; original-language output in this app (no translation); no glossary integration. Speed and accuracy ratings are estimates (published figures, model size); not measured here.
- Whisper Base multilingual, 74M, Q5_1; original Base release, not base.en. 99 source languages; always English translation in this app; no glossary integration. Official GGML distribution, ggml-base-q5_1.bin.

The exact file names, complete SHA-256 identifiers and native runtime versions appear in each model's tooltip. These hashes identify the shipped quantized weights without inventing a numbered Whisper release. A model's general prompting capabilities do not mean glossary support has been integrated in this application.

## Model selection and settings

The header menu changes only Recognition.SelectedModel. Each model keeps its own saved context, audio window, pause and CPU-thread settings. Model parameters and their Reset to defaults actions remain in Settings. The selection is saved for the next recording; no model is loaded merely by opening the menu. Finish the current recording, including a paused recording, before switching models. All models, capability information and this explanation remain available offline.
