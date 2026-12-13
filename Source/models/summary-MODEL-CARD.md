# Summary models (text only)

tka-Scribe offers five models for the local Meeting Summary and the dictation prompts. All are Apache-2.0 GGUF files, pinned by repository revision, byte count and SHA-256 in `summary-fast.manifest.json`, `summary-medium.manifest.json`, `summary-balanced.manifest.json`, `summary-high.manifest.json` (Qwen by Unsloth) and `summary-bonsai25.manifest.json` (Ternary Bonsai 2.5 by PrismML). They run on the bundled llama.cpp b12977 CPU runtime (Program/Summary). No model reads images; text on screenshots is read separately by the OCR engine (Program/Ocr).

| Level | Model | File | Size | Notes |
| --- | --- | --- | --- | --- |
| Fast (default) | Qwen3.5 2B Q4_K_M | Qwen3.5-2B-Q4_K_M.gguf | 1.3 GB | Included in the package. Lower quality on long meetings. |
| Medium | Qwen3.5 4B Q4_K_M | Qwen3.5-4B-Q4_K_M.gguf | 2.7 GB | Optional download (added 2026-12-02). Not yet measured on the development PC. |
| Balanced | Qwen3.5 9B Q4_K_M | Qwen3.5-9B-Q4_K_M.gguf | 5.7 GB | Optional download. |
| High quality | Qwen3.6 35B-A3B UD-IQ4_XS | Qwen3.6-35B-A3B-UD-IQ4_XS.gguf | 17.7 GB | Optional download. Mixture of experts: about 3 B parameters are active per token, so it computes like a small model but needs about 16 GB RAM (15.5 GB peak measured). |
| Large ternary | Ternary Bonsai 2.5 27B Q2_0 | Ternary-Bonsai-2.5-27B-Q2_0.gguf | 7.7 GB | Optional download (added 0.12.8). Ternary 27B model by PrismML on a Qwen3.8 27B base; Q2_0 runs on stock llama.cpp from b11556 on (the PQ2_0/PTQ1_0 files of the same repository need the PrismML fork and are not offered). A reasoning model: tka-Scribe switches thinking off as for the other models. Not yet run on the development PC; slow on the CPU. Source: https://huggingface.co/prism-ml/Ternary-Bonsai-2.5-27B-GGUF |

Base models: https://huggingface.co/Qwen/Qwen3.5-2B, https://huggingface.co/Qwen/Qwen3.5-4B, https://huggingface.co/Qwen/Qwen3.5-9B, https://huggingface.co/Qwen/Qwen3.6-35B-A3B. Quantizations: https://huggingface.co/unsloth/Qwen3.5-2B-GGUF, https://huggingface.co/unsloth/Qwen3.5-4B-GGUF, https://huggingface.co/unsloth/Qwen3.5-9B-GGUF, https://huggingface.co/unsloth/Qwen3.6-35B-A3B-GGUF. The upstream model cards and licenses are available at those addresses; the weights are not modified.

Speed and quality values in the model menu are relative estimates from model size and published information, not benchmarks. Measured on the development PC (16 cores, 4 threads, one synthetic German test meeting): first interval 23 s (fast), 84 s (balanced), 85 s (high quality); peak RAM 1.7, 5.8 and 15.5 GB. Quality is estimated.