# Cohere Transcribe 2.0 (Q8_0 GGUF)

- Package: `cohere-2`, file `cohere-transcribe-2.0-Q8_0.gguf`, 2,352,361,856 bytes
- Source: https://huggingface.co/handy-computer/cohere-transcribe-2.0-gguf, revision `c5ee570b152bafdede71a08da15a10526d889209`
- License of the weights: Apache-2.0; runtime transcribe.cpp 0.6.0 (MIT), started as a separate process
- Languages (14): en de fr it es pt el nl pl zh ja ko vi ar. The detected language is not reported.
- Word times in steps of 10 ms; audio is cut into windows of 10 s by default, so a word can be split when there is no pause.

Measured with synthetic German speech on one PC (Intel Graphics): about 4x real time on the CPU (6 threads), about 16-23x with Vulkan,
about 2.4-2.5 GB memory. Not measured: long meetings, real microphones, accuracy.
