# Using WPFLLM

[Overview](../README.md) · [LLM Memory](MEMORY.md) · [Models](EMBEDDINGS.md) · [Privacy](../PRIVACY.md)

## Start with an isolated library

Get the [Windows x64 ZIP and SHA256SUMS.txt](https://github.com/DamianTarnowski/WPFLLM/releases/latest). This is an unsigned ZIP distribution. In PowerShell, compare the SHA-256 of your download with the entry for that exact file in the release manifest.

```powershell
Get-FileHash .\WPFLLM-v2.0.0-win-x64.zip -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

Extract everything to a new folder. Double-click `Open demo.cmd` or run `.\WPFLLM.exe --demo` there. It creates a temporary profile with its own settings, logs, database and model directory. Close the app normally to remove it. Use `WPFLLM.exe` without arguments for persistent work.

To check startup, SQLite and the handoff to a message draft without showing a window, run this from the extracted directory. A successful check exits with code zero.

```powershell
$check = Start-Process -FilePath .\WPFLLM.exe -ArgumentList '--check-demo' -WindowStyle Hidden -Wait -PassThru
$check.ExitCode
```

## Read a citation

Search **Example library** for `night arrivals 22:00`. Select **Observatory handbook.md**. At the example's initial 896-byte limit, the result covers two lines. Try a smaller limit to see what fits.

![Example library in a 1000 by 650 window with the selected lines centered.](assets/compact.png)

- **Verified** means that the entire quote still equals the indexed text at the recorded offsets. Read the neighboring lines to check the interpretation.
- **Copy citation** rechecks the quote and places it on the Windows clipboard with its source and locator.
- **Use in chat** rechecks it, appends it to the current draft and opens Chat. Add your question and review the destination before sending.
- **Verify again** repeats the check. A new search may be needed after a deletion, reimport or project change.

`[274, 435)` starts at offset 274 and stops before 435. These are UTF-16 code units within the indicated stored chunk or project note. A non-BMP character can use two units. The byte limit measures UTF-8 JSON including metadata. It excludes the separate preview request and the rest of the model prompt.

## Add your own files

1. Start the normal app, press **Ctrl+K** and choose **Add files**.
2. Select a readable text file, Markdown, HTML, XML, CSV, JSON, PDF or DOCX. PDFs need a text layer. DOCX import reads body paragraphs. The app normalizes whitespace and splits the extracted text into overlapping chunks.
3. Search **My files**. Import and full-text lookups work offline and require no vectors. To remove an imported document, open **Knowledge base**.
4. If the file on disk changes, remove its old entry and import the revised file. Keep the original file until the new copy is verified. The library stores a snapshot and never edits the original.

## Ask a question

Choose a chat route under **Settings**. Use **Refresh** to fetch the public OpenRouter catalog, or enter a model ID manually. In direct mode select the matching provider and base URL. A provider change can require re-entering the key. For Azure use your resource address and deployment name. Save the settings.

For local inference, download Phi-3 Mini, enable local chat and save. To build local vectors, select and download an E5 model under **Embeddings** and explicitly generate embeddings for your documents or message history. See [model requirements](EMBEDDINGS.md). A local chat failure will not retry through a remote provider.

In **Knowledge base**, choose **Generate Embeddings** after reviewing the destination shown beside the button. With a remote provider, this operation will send the document passages that need indexing. When no route is configured the button stays disabled. Use **Embeddings** for local model selection or **Settings** for provider configuration.

![Knowledge base in a compact window. The selected E5 model is shown beside Generate Embeddings.](assets/library-ready.png)

In **Chat**, enable **RAG** to include retrieved passages from your own library. Keyword lookup needs no embeddings. Vector lookup needs a matching index. Hybrid combines both rankings. Review the trace to see which passages were selected. LLM Memory is a separate, explicit source in the **Sources** view.

Automatic titles are off by default. When enabled, title generation sends the first question and the start of the first reply to the selected model as an additional request. Choose **Suggest a title** to review a proposed title, or **Apply automatically**. Use **Undo title** to restore the previous title. A manual rename takes precedence. Decisions are recorded with the conversation.

## Upgrade from 1.x

Close all instances and back up the entire `%LOCALAPPDATA%\WPFLLM` directory privately. Extract the new release into a different program folder. Start in demo mode first. Start the normal executable when you are ready to upgrade the database.

- The first open sets up the title log and repairs older full-text indexes. A large library can take longer to open.
- Older conversations and files remain in the database. Existing settings keep their saved model choice. Review that model's availability and the provider endpoint.
- Unlabelled vectors from 1.x are excluded from comparisons. Regenerate them explicitly for your chosen model. Changing models retains the underlying library.
- Older key values can still be read. Saving the corresponding settings or key protects that value with Windows DPAPI for the current user. See [storage details](../PRIVACY.md).

For rollback, close the app and preserve anything added since the backup. Restore the complete pre-upgrade copy for the older version. A 1.x app cannot interpret every 2.x field.
