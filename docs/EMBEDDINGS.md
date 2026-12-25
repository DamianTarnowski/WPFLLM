# Local models and the vector index

[Using WPFLLM](GUIDE.md) · [Architecture](ARCHITECTURE.md) · [Test instructions](TESTING.md)

Keyword search is ready after import. Build an embedding index when you want to find related ideas that use different words. For local indexing, choose a model under **Embeddings**, download it, enable local embeddings and generate vectors in the library. Conversation history has a separate **Index** command.

## CPU packages

The ZIP includes inference libraries. Weights are a separate download. The [model catalog](../Models/ModelCatalog.cs) pins a repository revision, filenames, byte counts and SHA-256 digests.

| Model ID | Approximate download | Dimensions or context |
| --- | ---: | ---: |
| [multilingual-e5-small](https://huggingface.co/intfloat/multilingual-e5-small) | 487 MB | 384 dimensions |
| [multilingual-e5-base](https://huggingface.co/intfloat/multilingual-e5-base) | 1.13 GB | 768 dimensions |
| [multilingual-e5-large](https://huggingface.co/intfloat/multilingual-e5-large) | 2.25 GB | 1,024 dimensions |
| [multilingual-e5-large-instruct](https://huggingface.co/intfloat/multilingual-e5-large-instruct) | 2.25 GB | 1,024 dimensions |
| [phi-3-mini-4k-instruct](https://huggingface.co/microsoft/Phi-3-mini-4k-instruct-onnx) | 2.73 GB | 4,096 tokens for prompt and reply combined |

Start with E5 Small for a shorter download. Model size on disk and peak memory use differ. Large and Large Instruct each require a separate `model.onnx_data` file. Downloads can resume from partial files. A server that ignores a range request triggers a clean file write. A completed file is verified before being moved into place. A later load also checks the files.

Use the normal profile for long-lived weights. It stores them in `%LOCALAPPDATA%\WPFLLM\models`. Downloading in demo mode places weights in the disposable profile. Review the license on each model page before use.

## Why changing models keeps the library

A vector is meaningful only in the space where it was computed. Two encoders can have 1,024 dimensions and still return incompatible vectors. WPFLLM records the local repository and revision, or the provider type, endpoint and embedding model, together with the vector. Unlabelled vectors from 1.x are skipped.

Changing the embedding route keeps the documents and the text index. Explicit regeneration replaces the corresponding stored vectors. If you switch back later, you may need to regenerate again. The app checks message or chunk content when saving to avoid attaching late results to edited text.

[LocalEmbeddingService](../Services/LocalEmbeddingService.cs) handles the query and passage formats, accepts the segment IDs requested by E5 Small, pools the attended token vectors and normalizes the result. Long inputs are truncated to the encoder window. The application does not send local model failures to an external API.

## A reproducible check

[LocalLlmTest](../LocalLlmTest/Program.cs) asks which gate opens at night, then compares a relevant statement to an unrelated bread recipe. These are CPU measurements from a single synthetic check for version 2.0. They demonstrate that the files load and give the expected order on this pair. They are insufficient to rank models for a workload.

| Encoder | Related passage | Unrelated passage |
| --- | ---: | ---: |
| E5 Small | 0.8939 | 0.7100 |
| E5 Base | 0.8616 | 0.6877 |
| E5 Large | 0.8349 | 0.6720 |
| E5 Large Instruct | 0.8854 | 0.7018 |

The chat check stops a Phi-3 stream after the first token and reuses the loaded model to answer a short question about gate 12. It checks for the number in the output. The wording can vary.

## Remote embeddings

The remote embedding field in **Settings** applies to OpenRouter, direct OpenAI and Azure OpenAI routes. Use the model or deployment name expected by the provider. Clear the field to disable remote vector generation. Local embeddings take precedence. Local chat also suppresses implicit remote indexing. Plain keyword retrieval remains available when no matching vector index exists.
