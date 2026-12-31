# TinyASR (INT4)

- Package: `tinyasr`; language detection, speech detection and one file per group of languages (`tinyasr-<languages>.tzf.gz`, 30-40 MB each)
- Source: https://huggingface.co/TelegramMessenger/TinyASR, revision `0b8ad96c026b90e3d47e20fa2b3d7b0c87a68239`; sizes and SHA-256 in `tinyasr.manifest.json`
- License of the weights: Apache-2.0; speech detection Silero VAD (MIT); runtime tinyasr (Apache-2.0), built from commit `c2e03f26442ab2e4b9e14c3919a85eede2f86d84`
- 37 packages, 74 languages. Only the packages of the languages chosen in the program are downloaded; a package is loaded into memory when its
  language is heard for the first time.
- One language per audio section: with several chosen languages the language is detected again for every section (up to 10 s).

Published word error rates (FLEURS, model card): English 7.8 %, German 7.7 %, French 8.8 %, Spanish 5.7 %, Italian 4.9 %.
Measured with synthetic speech on one PC (CPU, 4 threads): about 40-110x real time. Tried with real weights: German and English.
Not measured: long meetings, real microphones, accuracy, all other languages.
