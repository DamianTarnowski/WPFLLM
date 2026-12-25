using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using UglyToad.PdfPig;
using WPFLLM.Models;

namespace WPFLLM.Services;

public class RagService : IRagService
{
    private readonly IDatabaseService _database;
    private readonly ILlmService _llmService;
    private readonly ISettingsService? _settings;
    
    // Chunking parameters - optimized for E5 embeddings (max 512 tokens ≈ 2000 chars)
    private const int MaxChunkChars = 1500;
    private const int ChunkOverlapChars = 200;

    public RagService(IDatabaseService database, ILlmService llmService, ISettingsService? settings = null)
    {
        _database = database;
        _llmService = llmService;
        _settings = settings;
    }

    public async Task<RagDocument> AddDocumentAsync(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        
        var content = extension switch
        {
            ".txt" or ".md" or ".markdown" or ".csv" or ".json" or ".xml" or ".html" or ".htm" 
                => await File.ReadAllTextAsync(filePath),
            ".pdf" => ExtractTextFromPdf(filePath),
            ".docx" => ExtractTextFromDocx(filePath),
            _ => throw new NotSupportedException($"Unsupported file type: {extension}. Supported: .txt, .md, .csv, .json, .xml, .html, .pdf, .docx")
        };
        
        // Clean up content
        content = CleanText(content);
        
        if (string.IsNullOrWhiteSpace(content))
            throw new InvalidOperationException("File is empty or contains no readable text.");
        
        var chunks = ChunkText(content);
        var document = await _database.ImportDocumentAsync(fileName, content, chunks);
        
        return document;
    }
    
    private static string ExtractTextFromPdf(string filePath)
    {
        var sb = new StringBuilder();
        using var document = PdfDocument.Open(filePath);
        
        foreach (var page in document.GetPages())
        {
            sb.AppendLine(page.Text);
        }
        
        return sb.ToString();
    }
    
    private static string ExtractTextFromDocx(string filePath)
    {
        var sb = new StringBuilder();
        using var doc = WordprocessingDocument.Open(filePath, false);
        
        var body = doc.MainDocumentPart?.Document?.Body;
        if (body == null) return string.Empty;
        
        foreach (var para in body.Elements<Paragraph>())
        {
            var text = para.InnerText;
            if (!string.IsNullOrWhiteSpace(text))
            {
                sb.AppendLine(text);
            }
        }
        
        return sb.ToString();
    }
    
    internal static string CleanText(string text)
    {
        // Remove excessive whitespace
        text = Regex.Replace(text, @"\r\n|\r|\n", "\n");
        text = Regex.Replace(text, @"[ \t]+", " ");
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }

    public Task<List<RagDocument>> GetDocumentsAsync() => _database.GetDocumentsAsync();

    public Task DeleteDocumentAsync(long documentId) => _database.DeleteDocumentAsync(documentId);

    public async Task<string> GetRelevantContextAsync(string query, int topK = 3, double minSimilarity = 0.75) =>
        (await RetrieveAsync(query, topK, minSimilarity, RetrievalMode.Vector)).CombinedContext;

    private Task<AppSettings> ProfileAsync() => _settings?.GetSettingsAsync() ?? _database.GetSettingsAsync();

    public async Task GenerateEmbeddingsAsync(IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var index = new EmbeddingIndex(await ProfileAsync());
        // Capture the route on the caller's context before moving the SQLite scan off the dispatcher.
        var allChunks = await Task.Run(_database.GetAllChunksAsync, cancellationToken).ConfigureAwait(false);
        var chunksToProcess = allChunks.Where(c => index.Read(c.Embedding) is null).ToList();

        progress?.Report($"Processing {chunksToProcess.Count} chunks...");

        for (int i = 0; i < chunksToProcess.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            
            var chunk = chunksToProcess[i];
            progress?.Report($"Embedding chunk {i + 1}/{chunksToProcess.Count}");

            var embedding = await index.EmbedAsync(_llmService, chunk.Content, isQuery: false, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (embedding.Length > 0)
            {
                await _database.UpdateChunkEmbeddingAsync(chunk.Id, index.Encode(embedding), chunk.Content);
            }

            else
                throw new InvalidOperationException("No embedding provider available. Choose local embeddings or use full-text search.");
        }

        progress?.Report("Done!");
    }

    internal static List<string> ChunkText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        List<string> chunks = [];
        for (var start = 0; start < text.Length;)
        {
            var end = Math.Min(start + MaxChunkChars, text.Length);
            if (end < text.Length)
            {
                // Prefer a line, then a completed sentence or word. Bound unbroken OCR text too.
                var lower = start + MaxChunkChars / 2;
                var boundary = text.LastIndexOf('\n', end - 1, end - lower);
                if (boundary < lower)
                    boundary = text.LastIndexOfAny(['.', '!', '?', ' '], end - 1, end - lower);
                if (boundary >= lower) end = boundary + 1;
                if (char.IsHighSurrogate(text[end - 1]) && char.IsLowSurrogate(text[end])) end--;
            }

            var chunk = text[start..end].Trim();
            if (chunk.Length > 0) chunks.Add(chunk);
            if (end == text.Length) break;
            var next = end - ChunkOverlapChars;
            if (char.IsLowSurrogate(text[next])) next++;
            start = Math.Max(start + 1, next);
        }
        return chunks;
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

    public async Task<RetrievalResult> RetrieveAsync(string query, int topK = 5, double minSimilarity = 0.7, 
        RetrievalMode mode = RetrievalMode.Hybrid, double rrfK = 60.0, double hybridBalance = 0.5)
    {
        var (result, _) = await RetrieveWithTraceAsync(query, topK, minSimilarity, mode, rrfK, hybridBalance);
        return result;
    }

    public async Task<(RetrievalResult Result, RagTrace Trace)> RetrieveWithTraceAsync(
        string query, 
        int topK = 5, 
        double minSimilarity = 0.7, 
        RetrievalMode mode = RetrievalMode.Hybrid,
        double rrfK = 60.0,
        double hybridBalance = 0.5,
        CancellationToken cancellationToken = default)
    {
        // Convert balance to weights: 0=keyword only, 0.5=balanced, 1=vector only
        cancellationToken.ThrowIfCancellationRequested();
        topK = Math.Clamp(topK, 1, 25);
        rrfK = double.IsFinite(rrfK) ? Math.Clamp(rrfK, 1, 1000) : 60;
        hybridBalance = double.IsFinite(hybridBalance) ? Math.Clamp(hybridBalance, 0, 1) : 0.5;
        var vectorWeight = mode == RetrievalMode.Vector ? 1 : hybridBalance * 2;
        var keywordWeight = mode == RetrievalMode.Keyword ? 1 : (1 - hybridBalance) * 2;
        
        var trace = new RagTrace 
        { 
            Query = query,
            RetrievalMode = mode,
            FusionFormula = $"RRF(k={rrfK}) Balance:{hybridBalance:P0} (V:{vectorWeight:F1}/K:{keywordWeight:F1})"
        };
        
        var tokenCounter = new EstimationTokenCounter();
        
        var result = new RetrievalResult
        {
            Metrics = new RetrievalMetrics
            {
                Mode = mode,
                TopK = topK,
                MinSimilarity = minSimilarity
            }
        };

        var vectorResults = new List<(RagChunk Chunk, double Score)>();
        var keywordResults = new List<(RagChunk Chunk, double Score)>();
        
        if (string.IsNullOrWhiteSpace(query)) return (result, trace);

        // A keyword-only route must never invoke an embedding provider.
        if (vectorWeight > 0 && mode is RetrievalMode.Vector or RetrievalMode.Hybrid)
        {
            var index = new EmbeddingIndex(await ProfileAsync());
            var vectors = await trace.MeasureAsync("LoadChunks", async () =>
            {
                var all = await _database.GetAllChunksAsync();
                result.Metrics.TotalChunksSearched = all.Count;
                var usable = new List<(RagChunk Chunk, float[] Vector)>();
                foreach (var chunk in all)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (index.Read(chunk.Embedding) is { } vector) usable.Add((chunk, vector));
                }
                return usable;
            });
            // A new library or a model switch cannot match anything in vector space yet.
            // Avoid sending a query to the network when there is nothing to compare it to.
            if (vectors.Count > 0)
            {
                var queryEmbedding = await trace.MeasureAsync("EmbedQuery", () =>
                    index.EmbedAsync(_llmService, query, isQuery: true, cancellationToken));
                trace.Measure("VectorSearch", () =>
                {
                    foreach (var (chunk, embedding) in vectors)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (embedding.Length != queryEmbedding.Length) continue;
                        var score = CosineSimilarity(queryEmbedding, embedding);
                        if (double.IsFinite(score)) vectorResults.Add((chunk, score));
                    }
                });
                result.Metrics.VectorMatches = vectorResults.Count(v => v.Score >= minSimilarity);
            }
        }

        // Keyword search (FTS5) with timing
        if (keywordWeight > 0 && mode is RetrievalMode.Keyword or RetrievalMode.Hybrid)
        {
            keywordResults = await trace.MeasureAsync("KeywordSearch", async () => 
                await _database.SearchChunksFtsAsync(query, topK * 3));
            result.Metrics.KeywordMatches = keywordResults.Count;
            
            if (result.Metrics.TotalChunksSearched == 0)
            {
                result.Metrics.TotalChunksSearched = await _database.CountChunksAsync();
            }
        }

        // Fuse results using RRF with timing
        List<RetrievedChunk> fusedResults = [];
        trace.Measure("Merge+Rerank", () =>
        {
            fusedResults = FuseResultsWithAllCandidates(vectorResults, keywordResults, mode, minSimilarity, rrfK, vectorWeight, keywordWeight);
        });
        
        var ranked = fusedResults.OrderByDescending(x => x.FusedScore).ThenBy(x => x.ChunkId).ToList();
        var shortlist = ranked.Take(topK * 2).ToList();
        Dictionary<long, string> names = [];
        List<RetrievedChunk> active = [];
        var terms = EvidenceText.Terms(query);
        foreach (var hit in shortlist)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!names.TryGetValue(hit.DocumentId, out var name))
            {
                if (await _database.GetDocumentNameAsync(hit.DocumentId) is not { } found) continue;
                names[hit.DocumentId] = name = found;
            }
            var current = await _database.FindChunkAsync(hit.ChunkId);
            if (current?.DocumentId != hit.DocumentId || current.Content != hit.Content || current.ChunkIndex != hit.ChunkIndex)
                continue;
            hit.DocumentName = name;
            active.Add(hit);
        }
        var budget = _settings is null ? 4096 : (await _settings.GetSettingsAsync()).EvidenceBudget;
        var packet = PassageWindow.Pack(active, query, budget, topK);
        var selected = packet.Items.ToDictionary(x => x.ChunkId);
        trace.Measure("BuildTrace", () =>
        {
            foreach (var hit in active)
            {
                var included = selected.TryGetValue(hit.ChunkId, out var quote);
                var preview = quote?.Text ?? hit.Content;
                hit.MatchedTerms = EvidenceText.MatchedWords(hit, quote, terms);
                trace.Candidates.Add(new RagChunkCandidate(
                    hit.ChunkId, hit.DocumentName, null, hit.ChunkIndex, (float)hit.VectorScore,
                    (float)hit.KeywordScore, (float)hit.FusedScore, tokenCounter.CountTokens(preview),
                    included, preview, hit.MatchedTerms) { Rank = trace.Candidates.Count + 1 });
            }
        });
        result.Evidence = packet;
        result.Chunks = active.Where(c => selected.ContainsKey(c.ChunkId)).ToList();
        result.Metrics.FinalResults = result.Chunks.Count;

        // Calculate timing metrics
        var embeddingTime = trace.Timings.FirstOrDefault(t => t.Name == "EmbedQuery")?.ElapsedMs ?? 0;
        result.Metrics.EmbeddingTimeMs = embeddingTime;
        result.Metrics.RetrievalTimeMs = trace.TotalTimeMs - embeddingTime;
        result.Metrics.TotalTimeMs = trace.TotalTimeMs;

        return (result, trace);
    }

    private static List<RetrievedChunk> FuseResultsWithAllCandidates(
        List<(RagChunk Chunk, double Score)> vectorResults,
        List<(RagChunk Chunk, double Score)> keywordResults,
        RetrievalMode mode,
        double minSimilarity,
        double rrfK = 60.0,
        double vectorWeight = 1.0,
        double keywordWeight = 1.0)
    {
        var fusedScores = new Dictionary<long, RetrievedChunk>();

        // Process vector results (include all for trace, filter later)
        if (mode is RetrievalMode.Vector or RetrievalMode.Hybrid)
        {
            var ranked = vectorResults.OrderByDescending(x => x.Score).ToList();
            for (int i = 0; i < ranked.Count; i++)
            {
                var (chunk, score) = ranked[i];
                
                // Only contribute to RRF if above threshold
                var rrfScore = score >= minSimilarity ? vectorWeight / (rrfK + i + 1) : 0;
                
                if (!fusedScores.TryGetValue(chunk.Id, out var existing))
                {
                    existing = new RetrievedChunk
                    {
                        ChunkId = chunk.Id,
                        DocumentId = chunk.DocumentId,
                        Content = chunk.Content,
                        ChunkIndex = chunk.ChunkIndex
                    };
                    fusedScores[chunk.Id] = existing;
                }
                
                existing.VectorScore = score;
                existing.FusedScore += rrfScore;
            }
        }

        // Process keyword results
        if (mode is RetrievalMode.Keyword or RetrievalMode.Hybrid)
        {
            var ranked = keywordResults.OrderByDescending(x => x.Score).ToList();
            for (int i = 0; i < ranked.Count; i++)
            {
                var (chunk, score) = ranked[i];
                var rrfScore = keywordWeight / (rrfK + i + 1);
                
                if (!fusedScores.TryGetValue(chunk.Id, out var existing))
                {
                    existing = new RetrievedChunk
                    {
                        ChunkId = chunk.Id,
                        DocumentId = chunk.DocumentId,
                        Content = chunk.Content,
                        ChunkIndex = chunk.ChunkIndex
                    };
                    fusedScores[chunk.Id] = existing;
                }
                
                if (existing.Content == chunk.Content && existing.DocumentId == chunk.DocumentId && existing.ChunkIndex == chunk.ChunkIndex)
                    existing.KeywordMatches = chunk.KeywordMatches;
                existing.KeywordScore = score;
                existing.FusedScore += rrfScore;
            }
        }

        // Filter: must have positive fused score (at least one valid contribution)
        return fusedScores.Values
            .Where(x => x.FusedScore > 0)
            .ToList();
    }
}
