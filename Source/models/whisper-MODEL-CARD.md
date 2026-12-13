Whisper Medium Q4_1

OpenAI multilingual Whisper Medium, GGML Q4_1 quantization used by cjpais/Handy.
Exact Handy SHA-256: 79283fc1f9fe12ca3248543fbd54b73292164d8df5a16e095e2bceeaaabddf57.
Downloaded from the TalkBar/voice-models mirror; verified byte-identical to Handy.
Original catalog: https://github.com/cjpais/Handy/blob/main/src-tauri/src/managers/model.rs
Runtime: pinned ggml-org/whisper.cpp b5907 CPU fallback and a locally built Vulkan variant; checksummed provenance in Program/Whisper and Program/WhisperVulkan.
Model/runtime licenses: MIT; included in Program/Whisper.

This app always selects task=translate and language=auto: output is English.
Automatic measured CPU/Vulkan selection; window-based (default maximum 6 seconds), completes at pauses after at least 3 seconds.
Medium may be slower than real time. Both sources share one model but have separate audio windows; no cross-request text history.
Pending audio is spooled on local temporary disk with bounded RAM. Stop waits for pending recognition to finish; Cancel & exit may discard pending results. Temporary files are removed automatically, including on hard exit. Keep enough free disk space (about 230 MB per hour and active source at 16 kHz float32).

Silero VAD v6.2.0 checks actual speech before translation; noise-only windows are discarded. The original recording is preserved. Non-speech metadata such as [BLANK_AUDIO] is not displayed. Ordinary spoken sentences are never blacklisted. VAD envelope offsets preserve original timestamps.

Decoder quality guard: checks the full window for excessive text compression (ratio > 2.4, minimum 100 characters) and impossible output density (>45 characters/second +40, minimum 100). A failed greedy result is retried once with deterministic beam search (beam 5). Persistent loops and shortened copies of the failed refrain are withheld. High no-speech probability (>0.6) combined with weak average log probability (<-1) is also excluded. Ordinary speech keeps the fast path. This can omit ambiguous speech; it cannot guarantee error-free recognition. No words or outro sentences are globally blacklisted.
