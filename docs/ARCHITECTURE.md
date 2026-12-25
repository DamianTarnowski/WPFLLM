# How a citation reaches the composer

[Guide](GUIDE.md) · [Server connection](MEMORY.md) · [Verification](TESTING.md)

A result is useful when someone can inspect its source, understand its size and tell when it is stale. WPFLLM separates retrieval, excerpt selection and verification. Each step also runs outside the Windows UI.

| Component | Responsibility |
| --- | --- |
| [WPFLLM](../WPFLLM.csproj) | Windows x64 shell, WPF bindings, localization and the application lifetime. |
| [WPFLLM.Core](../Core/WPFLLM.Core.csproj) | Shared model and service sources. SQLite storage, retrieval, model lifetimes and provider routing. |
| [SourceLookup](../Services/SourceLookup.cs) | Local search and the read-only LLM Memory client. |
| [PassageWindow](../Services/PassageWindow.cs) | Select and expand whole lines within a serialized byte budget. |
| [SourcesViewModel](../ViewModels/SourcesViewModel.cs) | Selection, preview, recheck, clipboard and draft handoff. |
| [Ziarno routing](../Services/ModelRouting.cs) | Named tasks for chat, analysis, conversation titles and library vectors. |
| [Integration tests](../WPFLLM.Tests/Integration) | Real SQLite, optional disposable Memory server and live provider tests. |

## Storage and retrieval

Import extracts readable text, normalizes whitespace and splits the result into chunks of up to 1,500 UTF-16 code units, with up to 200 units of overlap. The original file stays in place. SQLite stores its name, extracted text and chunks. Document and chunk inserts share a transaction.

FTS5 uses an external content table. An upgrade from the older schema builds the missing index once and installs insert, update and delete triggers. A lookup requires the parent document to exist. The client can therefore reject an orphan in an old database without deleting any data.

[Keyword evidence](PASSAGES.md#why-the-range-matters) uses the matching token spans returned by FTS5. The reader validates the marked text against the indexed chunk before converting the positions to UTF-16. The spans are only attached to the current search. A comparison copy without combining accents helps assign words to query terms. The source text, byte accounting and verification still use the original characters.

**Sources** uses the SQLite keyword index or an explicit text-mode request to LLM Memory. **Chat** can retrieve from the local library with keywords, vectors or reciprocal rank fusion. Each enabled list contributes its weight divided by `k + rank`, counting ranks from one. Vectors below the similarity threshold contribute zero. A query embedding is requested only when the chosen index has comparable vectors and a positive vector weight. [RagService](../Services/RagService.cs) records the candidates, scores, timing and selection.

## Evidence window

This is an application of the [DREAMS-inspired work in LLM Memory](https://github.com/DamianTarnowski/llm-memory/blob/main/docs/EVIDENCE.md). The desktop implementation adapts the server's note window to document and chunk IDs. Its behavior can be checked with [small, executable cases](../WPFLLM.Tests/Unit/PassageWindowTests.cs).

1. Remove duplicate chunk IDs and blank content. Preserve ranking. The shortlist may be longer than the requested result count.
2. Reserve space for the actual UTF-8 JSON envelope, separators, escaped text, source name, identifiers and offsets.
3. Prefer a complete line with the query phrase, then a line matching individual terms. If a candidate will not fit, continue looking. A semantic hit without a literal match is usable when its complete chunk fits.
4. Give other sources space before spending unused bytes on the next nonblank line, the preceding line and finally the full chunk. Re-serialize after each expansion.
5. Return the selected passages and omitted count. When no whole passage can fit, return `budget_too_small`. An empty index or an unmatched search returns `no_matches`.

The range `[start, end)` is relative to stored text. The limit covers the evidence object. The complete model request and the expanded source preview can be larger. A passage can end at a chunk boundary. Adjacent lines and the original document may change how it should be interpreted.

## Rechecking a selection

A [source card](../Models/SourceCard.cs) identifies either a local chunk or a project note. A local check re-reads the document name, IDs, index, length and range. A server check calls the verification endpoint and reads the active note. It rechecks the connection between requests. The in-memory session marker changes when the key or enabled state changes. It is absent from exported citations and stored settings.

The view cancels previous previews and ignores late replies when the selection changes. Switching to a network source clears the local query. Copying and composing both require a fresh successful check. Pasting an existing citation into another document creates an ordinary text copy that will not update automatically.

## Model lifetime and writes

[EmbeddingIndex](../Services/EmbeddingIndex.cs) tags vectors with a model-specific identity. [LlmService](../Services/LlmService.cs) leases a configured router until all in-flight calls finish. Local model services serialize access and move native work off the dispatcher. A local failure does not enable a remote route.

Optional AI titles use **Suggest** or **AutoExecute**. Each decision and title update runs in the same SQLite transaction. The current action ID and existing title must match. A later manual rename wins. A successful undo appends an event and restores the earlier title. The [title log](../Services/DatabaseService.Titles.cs) contains titles and decisions, without the underlying prompts or replies.

The demo selects a temporary profile before services are constructed. The example library has separate English and Polish stores and never writes example documents into the regular profile.
