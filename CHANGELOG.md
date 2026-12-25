# Changelog

## Unreleased

- A keyword match can now select a complete line when the query uses a prefix or SQLite matches a word with an accent. Quoted text and offsets still refer to the indexed original.
- Multiword searches match a single letter or digit as a word. When several lines fit, the source reader prefers a literal phrase, then coverage of distinct terms and whole words.
- Added a [portable example](docs/PASSAGES.md), a bilingual offline page and a check against both SQLite libraries.

## 2.0.0 · 25 December 2026

[Release](https://github.com/DamianTarnowski/WPFLLM/releases/tag/v2.0.0) · [Upgrade guide](docs/GUIDE.md#upgrade-from-1x) · [Changes since 1.0.2](https://github.com/DamianTarnowski/WPFLLM/compare/9e9f622...v2.0.0)

### Sources and chat

- Search a separate sample library, your own text index or a read-only connection to [LLM Memory 2.0](docs/MEMORY.md).
- Show complete lines within a UTF-8 evidence budget. Recheck quoted ranges before copying or drafting. Clear remote results when the connection changes.
- Use Ziarno for provider routing, streaming, document analysis, optional title generation and embeddings. Review suggested titles or apply them automatically. Both modes support undo.
- Parse the displayed document analysis from a single response. Show the embedding destination in the library before indexing.
- Choose local CPU chat independently. Stop a response and reuse the session. A failed local request cannot silently switch to a provider.

### Storage and installation

- Keep the library when changing models. Identify vectors by model and source. Repair the full-text index and maintain it after imports, edits and deletions.
- Protect newly saved credentials for the current Windows account. See [privacy and storage](PRIVACY.md).
- Pin downloadable model revisions and verify required files, including external E5 weights. Support cancellation and resumed downloads.
- Move the application and tools to .NET 11 and C# 15. Use the packaged Hugging Face tokenizer. Distribute the self-contained Windows ZIP and its checksum as release assets.
- Add a temporary profile, an offline package check, an isolated PostgreSQL integration test and optional Kombajn replay. See [verification](docs/TESTING.md).

## 1.0.2 · 4 January 2026

Added a Store packaging project and clearer RAG and debug controls. JSON became the default conversation export. Fixed WPF startup and XAML loading issues.

## 1.0.1 · 3 January 2026

Added packaging assets and privacy documentation.

## 1.0.0 · 1 January 2026

Initial desktop release with streaming conversations, SQLite, document import, hybrid retrieval, local E5 embeddings, document analysis and conversation export.

[Original 1.x notes](https://github.com/DamianTarnowski/WPFLLM/blob/9e9f622/CHANGELOG.md)
