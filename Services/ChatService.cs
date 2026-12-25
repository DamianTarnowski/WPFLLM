using System.Runtime.CompilerServices;
using WPFLLM.Models;

namespace WPFLLM.Services;

public class ChatService : IChatService
{
    private readonly IDatabaseService _database;
    private readonly ILlmService _llmService;
    private readonly IRagService _ragService;
    private readonly ISettingsService _settingsService;

    public event EventHandler<RagContextInfo>? RagContextRetrieved;

    public ChatService(
        IDatabaseService database, 
        ILlmService llmService, 
        IRagService ragService,
        ISettingsService settingsService)
    {
        _database = database;
        _llmService = llmService;
        _ragService = ragService;
        _settingsService = settingsService;
    }

    public Task<List<Conversation>> GetConversationsAsync() => _database.GetConversationsAsync();

    public Task<Conversation> CreateConversationAsync(string title) => _database.CreateConversationAsync(title);

    public Task UpdateConversationAsync(Conversation conversation) => _database.UpdateConversationAsync(conversation);

    public Task DeleteConversationAsync(long id) => _database.DeleteConversationAsync(id);

    public Task<List<ChatMessage>> GetMessagesAsync(long conversationId) => _database.GetMessagesAsync(conversationId);

    public Task<ChatMessage> AddMessageAsync(long conversationId, string role, string content) 
        => _database.AddMessageAsync(conversationId, role, content);

    public Task UpdateMessageAsync(ChatMessage message) => _database.UpdateMessageAsync(message);

    public Task DeleteMessageAsync(long id) => _database.DeleteMessageAsync(id);

    public async IAsyncEnumerable<string> SendMessageAsync(
        long conversationId, 
        string userMessage,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var settings = await _settingsService.GetSettingsAsync();
        await _database.AddMessageAsync(conversationId, "user", userMessage);
        string? ragContext = null;
        int chunksFound = 0;

        if (settings.UseRag)
        {
            var (retrievalResult, trace) = await _ragService.RetrieveWithTraceAsync(
                userMessage, 
                settings.RagTopK, 
                settings.RagMinSimilarity, 
                settings.RagRetrievalMode,
                settings.RrfK,
                settings.HybridBalance, cancellationToken);
            
            ragContext = retrievalResult.CombinedContext;
            chunksFound = retrievalResult.Chunks.Count;
            RagContextRetrieved?.Invoke(this, new RagContextInfo(true, chunksFound, ragContext, retrievalResult, trace));
        }
        else
        {
            RagContextRetrieved?.Invoke(this, new RagContextInfo(false, 0, string.Empty));
        }

        var messages = await _database.GetMessagesAsync(conversationId);
        cancellationToken.ThrowIfCancellationRequested();
        // The selected provider can change while a hybrid lookup waits for its embedding.
        if (!ReferenceEquals(settings, await _settingsService.GetSettingsAsync()))
            throw new InvalidOperationException("Settings changed while preparing this message. Send again.");

        await foreach (var chunk in _llmService.StreamChatAsync(messages, ragContext, cancellationToken))
        {
            yield return chunk;
        }
    }

    public async Task<List<MessageSearchResult>> SemanticSearchAsync(string query, int topK = 10, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = new EmbeddingIndex(await _settingsService.GetSettingsAsync());
        var messagesWithEmbeddings = await _database.GetAllMessagesWithEmbeddingsAsync();
        if (!messagesWithEmbeddings.Any(m => index.Read(m.Embedding) is not null)) return [];
        var queryEmbedding = await index.EmbedAsync(_llmService, query, true, cancellationToken);
        if (queryEmbedding.Length == 0) return [];

        var conversations = await _database.GetConversationsAsync();
        var convDict = conversations.ToDictionary(c => c.Id);

        var scored = new List<MessageSearchResult>();
        foreach (var msg in messagesWithEmbeddings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var embedding = index.Read(msg.Embedding);
            if (embedding?.Length == queryEmbedding.Length)
            {
                var score = CosineSimilarity(queryEmbedding, embedding);
                if (convDict.TryGetValue(msg.ConversationId, out var conv))
                {
                    scored.Add(new MessageSearchResult
                    {
                        Message = msg,
                        Conversation = conv,
                        Score = score
                    });
                }
            }
        }

        return scored
            .OrderByDescending(x => x.Score)
            .Take(topK)
            .ToList();
    }

    public async Task GenerateMessageEmbeddingsAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = new EmbeddingIndex(await _settingsService.GetSettingsAsync());
        var messages = await PendingMessagesAsync(index);
        progress?.Report($"Processing {messages.Count} messages...");

        for (int i = 0; i < messages.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            var msg = messages[i];
            progress?.Report($"Embedding message {i + 1}/{messages.Count}");

            var embedding = await index.EmbedAsync(_llmService, msg.Content, false, cancellationToken);
            if (embedding.Length == 0) throw new InvalidOperationException("No embedding provider is configured.");
            await _database.UpdateMessageEmbeddingAsync(msg.Id, index.Encode(embedding), msg.Content);
        }

        progress?.Report("Done!");
    }

    public async Task<int> GetMessagesWithoutEmbeddingsCountAsync()
    {
        var index = new EmbeddingIndex(await _settingsService.GetSettingsAsync());
        return (await PendingMessagesAsync(index)).Count;
    }

    private async Task<List<ChatMessage>> PendingMessagesAsync(EmbeddingIndex index)
    {
        var pending = await _database.GetMessagesWithoutEmbeddingsAsync();
        pending.AddRange((await _database.GetAllMessagesWithEmbeddingsAsync()).Where(m => index.Read(m.Embedding) is null));
        return pending;
    }

    public async Task<string> GenerateConversationTitleAsync(string userMessage, string assistantResponse, CancellationToken cancellationToken = default)
    {
        var titlePrompt = new List<ChatMessage>
        {
            new() { Role = "system", Content = "Generate a very short title (3-6 words max) for this conversation. Reply with ONLY the title, no quotes, no punctuation at the end." },
            new() { Role = "user", Content = $"User: {userMessage}\n\nAssistant: {assistantResponse[..Math.Min(200, assistantResponse.Length)]}" }
        };

        var titleBuilder = new System.Text.StringBuilder();
        await foreach (var chunk in _llmService.StreamForAsync(ModelTasks.Title, titlePrompt, null, cancellationToken))
        {
            titleBuilder.Append(chunk);
        }

        var title = titleBuilder.ToString().Trim().Trim('"').Trim('\'');
        return title.Length > 50 ? title[..50] : title;
    }

    private static double CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length) return 0;

        double dot = 0, normA = 0, normB = 0;
        for (int i = 0; i < a.Length; i++)
        {
            dot += a[i] * b[i];
            normA += a[i] * a[i];
            normB += b[i] * b[i];
        }

        var denom = Math.Sqrt(normA) * Math.Sqrt(normB);
        return denom == 0 ? 0 : dot / denom;
    }
}
