# Read an LLM Memory project

[Overview](../README.md) · [LLM Memory server setup](https://github.com/DamianTarnowski/llm-memory/blob/main/docs/GETTING-STARTED.md) · [Server API](https://github.com/DamianTarnowski/llm-memory/blob/main/docs/API.md)

Use the desktop client to choose a current note and carry its exact text into a message. The desktop connector only reads. Note creation, corrections and withdrawal remain on the LLM Memory server.

## Connect

1. Start [LLM Memory 2.0](https://github.com/DamianTarnowski/llm-memory/releases/tag/v2.0.0) with a migrated database, a project and a regular project key. For a first run, follow the server guide through **Recall your first note**. The static HTML demo has no API.
2. In WPFLLM open **Sources**, select **LLM Memory** and choose **Connection settings**. The button jumps to the project fields.
3. Enable the connection. Enter the **API base address**, such as `http://localhost:5221` on the same machine, or your HTTPS endpoint. Leave off `/api/recall`. Enter the project key in **Project key**. Keep the chat provider key separate.
4. Save settings, return to **Sources** and search for words you know appear in an active note. Changing tabs or adjusting the limit does not submit a remote query.

![WPFLLM connection form with empty server and project fields.](assets/connection.png)

## From search to draft

A test project contains a winter notice about a fictional observatory. Searching for `observatory` with a 512-byte limit returns an active note. The counter shows three application requests after WPFLLM opens the first result.

![A verified note in the Windows app after three read requests to an isolated LLM Memory server.](assets/memory-connected.png)

| Action | Server call | Data involved |
| --- | --- | --- |
| Search | `POST /api/recall` | Search terms, byte limit, up to six results, `mode: text` |
| Open a result | `POST /api/recall/verify` | Project note ID, start offset and exact quoted text |
| Read context after verification | `GET /api/notes/{id}` | Full note for the preview. The client also checks the ID, active state, length and range. |
| Copy, recheck or use in chat | Repeat verification and note read | A stale excerpt cannot be transferred as a verified result. |

The initial selection is automatic. **Use in chat** brings the count to five in this example. The draft includes the note ID and range. The private server address and credentials stay out of the citation. Sending the draft to a chat model is a separate decision.

The regular project key may carry permissions beyond those used here. When you change the key, the client invalidates old results even when the new project has the same server address. Switching from local files clears the previous query.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Connection settings appear | Enable the connection and save a base URL and a project key. URLs with credentials, query strings or fragments are rejected. Plain HTTP is limited to loopback. |
| Server rejects access | Check the key belongs to the project and has not been revoked. Keep it out of issue reports. |
| Wrong address or unexpected response | Use the API root. Check `/api/ready` on the server. An HTML login page or a redirect cannot supply an evidence packet. |
| No matches | Check project, language, active state and full-text terms. This connector requests text recall without a model. |
| Matching line too long | Increase the payload limit and run the search again. Only complete lines are selected. |
| A quote stops verifying | Search again. The source might have been superseded, or the project connection may have changed. |

[Run the two-project integration test](TESTING.md#llm-memory) · [What is stored](../PRIVACY.md)
