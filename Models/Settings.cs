using System.IO;

namespace WPFLLM.Models;

public sealed record AppSettings
{
    public override string ToString() => $"WPFLLM settings ({Language})";
    public string ApiKey { get; set; } = string.Empty;
    public string ApiEndpoint { get; set; } = "https://openrouter.ai/api/v1";
    public string Model { get; set; } = "openai/gpt-6-luna";
    public bool UseOpenRouter { get; set; } = true;
    public string NativeProvider { get; set; } = "OpenAI";
    public double Temperature { get; set; } = 0.7;
    public int MaxTokens { get; set; } = 4096;
    public string SystemPrompt { get; set; } = "You are a helpful assistant.";
    public bool GenerateTitles { get; set; }
    public AiAutomationMode TitleMode { get; set; } = AiAutomationMode.Suggest;
    public bool UseRag { get; set; } = false;
    public int EvidenceBudget { get; set; } = 4096;
    public string MemoryEndpoint { get; set; } = "";
    // Opaque, in-process identity. Quotes must never retain a credential or follow a project switch.
    internal object MemorySession { get; private set; } = new();
    public string MemoryKey
    {
        get;
        set
        {
            if (field != value) MemorySession = new();
            field = value ?? "";
        }
    } = "";
    public bool UseMemoryServer
    {
        get;
        set
        {
            if (field != value) MemorySession = new();
            field = value;
        }
    }
    public string EmbeddingModel { get; set; } = "text-embedding-3-small";
    public int RagTopK { get; set; } = 3;
    public double RagMinSimilarity { get; set; } = 0.5; // 50% default - more permissive for better recall
    public RetrievalMode RagRetrievalMode { get; set; } = RetrievalMode.Hybrid;
    
    // Hybrid search fusion parameters
    public double RrfK { get; set; } = 60.0; // RRF constant - higher = more equal weighting
    public double HybridBalance { get; set; } = 0.5; // 0 = only keyword, 1 = only vector, 0.5 = balanced
    public bool SidebarCollapsed { get; set; } = false;
    
    // Embedding settings
    public bool UseLocalEmbeddings { get; set; } = false;
    public string LocalEmbeddingModel { get; set; } = "multilingual-e5-large-instruct";
    
    // Local LLM settings
    public bool UseLocalLlm { get; set; } = false;
    public string LocalLlmModel { get; set; } = "phi-3-mini-4k-instruct";
    
    // UI settings
    public string Language { get; set; } = "en-US";
    
    // Security settings
    public bool EncryptData { get; set; } = false;
}

public class EmbeddingModelInfo
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Dimensions { get; set; }
    public long SizeBytes { get; set; }
    public string[] RequiredFiles { get; set; } = [];
    public string HuggingFaceRepo { get; set; } = string.Empty;
    public string[] Languages { get; set; } = [];
    
    // New fields
    public int QualityRating { get; set; } // 1-5 stars
    public string RamRequired { get; set; } = string.Empty;
    public string InferenceSpeed { get; set; } = string.Empty;
    public string RecommendedFor { get; set; } = string.Empty;
    
    // Instruct model support
    public bool IsInstructModel { get; set; } = false;
    public string DefaultTaskInstruction { get; set; } = "Given a web search query, retrieve relevant passages that answer the query";
}

public static class EmbeddingModels
{
    public static readonly Dictionary<string, EmbeddingModelInfo> Available = new()
    {
        ["multilingual-e5-large-instruct"] = new()
        {
            Id = "multilingual-e5-large-instruct",
            DisplayName = "Multilingual E5 Large Instruct",
            Description = "Instruction-aware queries and unprefixed passages.",
            Dimensions = 1024,
            SizeBytes = ModelCatalog.Get("multilingual-e5-large-instruct").Bytes,
            RequiredFiles = ModelCatalog.Get("multilingual-e5-large-instruct").Names,
            HuggingFaceRepo = ModelCatalog.Get("multilingual-e5-large-instruct").Repository,
            Languages = ["pl", "en", "de", "fr", "es", "it", "pt", "nl", "ru", "zh", "ja", "ko", "+90"],
            QualityRating = 5,
            RamRequired = "4-6 GB RAM",
            InferenceSpeed = "CPU · ONNX",
            RecommendedFor = "Custom retrieval instructions",
            IsInstructModel = true,
            DefaultTaskInstruction = "Given a web search query, retrieve relevant passages that answer the query"
        },
        ["multilingual-e5-large"] = new()
        {
            Id = "multilingual-e5-large",
            DisplayName = "Multilingual E5 Large",
            Description = "Multilingual passage search with query and passage prefixes.",
            Dimensions = 1024,
            SizeBytes = ModelCatalog.Get("multilingual-e5-large").Bytes,
            RequiredFiles = ModelCatalog.Get("multilingual-e5-large").Names,
            HuggingFaceRepo = ModelCatalog.Get("multilingual-e5-large").Repository,
            Languages = ["pl", "en", "de", "fr", "es", "it", "pt", "nl", "ru", "zh", "ja", "ko", "+90"],
            QualityRating = 5,
            RamRequired = "4-6 GB RAM",
            InferenceSpeed = "CPU · ONNX",
            RecommendedFor = "Multilingual libraries"
        },
        ["multilingual-e5-base"] = new()
        {
            Id = "multilingual-e5-base",
            DisplayName = "Multilingual E5 Base",
            Description = "A mid-sized multilingual encoder for local retrieval.",
            Dimensions = 768,
            SizeBytes = ModelCatalog.Get("multilingual-e5-base").Bytes,
            RequiredFiles = ModelCatalog.Get("multilingual-e5-base").Names,
            HuggingFaceRepo = ModelCatalog.Get("multilingual-e5-base").Repository,
            Languages = ["pl", "en", "de", "fr", "es", "it", "pt", "nl", "ru", "zh", "ja", "ko", "+90"],
            QualityRating = 4,
            RamRequired = "2-3 GB RAM",
            InferenceSpeed = "CPU · ONNX",
            RecommendedFor = "Everyday desktop use"
        },
        ["multilingual-e5-small"] = new()
        {
            Id = "multilingual-e5-small",
            DisplayName = "Multilingual E5 Small",
            Description = "A compact multilingual encoder with 384-dimensional vectors.",
            Dimensions = 384,
            SizeBytes = ModelCatalog.Get("multilingual-e5-small").Bytes,
            RequiredFiles = ModelCatalog.Get("multilingual-e5-small").Names,
            HuggingFaceRepo = ModelCatalog.Get("multilingual-e5-small").Repository,
            Languages = ["pl", "en", "de", "fr", "es", "it", "pt", "nl", "ru", "zh", "ja", "ko", "+90"],
            QualityRating = 3,
            RamRequired = "1-2 GB RAM",
            InferenceSpeed = "CPU · ONNX",
            RecommendedFor = "Smaller downloads and lower memory use"
        }
    };

    public static string GetModelsPath() => 
        Path.Combine(ProfilePaths.Root, "models");
    
    public static string GetModelPath(string modelId) => 
        Path.Combine(GetModelsPath(), modelId);
}

public class LocalLlmModelInfo
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public long SizeBytes { get; set; }
    public string[] RequiredFiles { get; set; } = [];
    public string HuggingFaceRepo { get; set; } = string.Empty;
    public int ContextLength { get; set; }
    public int QualityRating { get; set; }
    public string RamRequired { get; set; } = string.Empty;
    public string InferenceSpeed { get; set; } = string.Empty;
    public string ChatTemplate { get; set; } = string.Empty;
}

public static class LocalLlmModels
{
    public static readonly Dictionary<string, LocalLlmModelInfo> Available = new()
    {
        ["phi-3-mini-4k-instruct"] = new()
        {
            Id = "phi-3-mini-4k-instruct",
            DisplayName = "Phi-3 Mini 4K Instruct",
            Description = "Local CPU inference with INT4 weights and a 4,096-token context window.",
            SizeBytes = ModelCatalog.Get("phi-3-mini-4k-instruct").Bytes,
            RequiredFiles = ModelCatalog.Get("phi-3-mini-4k-instruct").Names,
            HuggingFaceRepo = ModelCatalog.Get("phi-3-mini-4k-instruct").Repository,
            ContextLength = 4096,
            QualityRating = 4,
            RamRequired = "4-6 GB RAM",
            InferenceSpeed = "CPU · INT4",
            ChatTemplate = "phi3"
        }
    };

    public static string GetModelsPath() => 
        Path.Combine(ProfilePaths.Root, "models");
    
    public static string GetModelPath(string modelId) => 
        Path.Combine(GetModelsPath(), modelId);
}

public class SavedModel
{
    public long Id { get; set; }
    public string ModelId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string Provider { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int ContextLength { get; set; }
    public string? PricingInfo { get; set; }
    public bool IsFavorite { get; set; }
    public DateTime? LastUsed { get; set; }
    public int UseCount { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class SavedApiKey
{
    public long Id { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public record ApiProviderInfo(string Name, string Endpoint, string Description, string KeyUrl);

public static class ApiProviders
{
    public static readonly Dictionary<string, ApiProviderInfo> NativeProviders = new()
    {
        ["OpenAI"] = new("OpenAI", "https://api.openai.com/v1", "GPT models via the OpenAI Responses API", "https://platform.openai.com/api-keys"),
        ["Azure OpenAI"] = new("Azure OpenAI", "https://your-resource.openai.azure.com", "Enter your Azure endpoint and deployment name.", "https://ai.azure.com"),
        ["Anthropic"] = new("Anthropic", "https://api.anthropic.com/v1", "Claude Messages API", "https://console.anthropic.com/"),
        ["Google"] = new("Google AI", "https://generativelanguage.googleapis.com/v1beta", "Gemini API", "https://aistudio.google.com/apikey"),
        ["Mistral"] = new("Mistral", "https://api.mistral.ai/v1", "Mistral Large, Medium, Small", "https://console.mistral.ai/api-keys"),
        ["Groq"] = new("Groq", "https://api.groq.com/openai/v1", "Llama 3, Mixtral (bardzo szybkie)", "https://console.groq.com/keys"),
        ["Together"] = new("Together AI", "https://api.together.xyz/v1", "Llama, Qwen, DeepSeek", "https://api.together.ai/settings/api-keys"),
        ["Fireworks"] = new("Fireworks AI", "https://api.fireworks.ai/inference/v1", "Llama, Mixtral, DeepSeek", "https://fireworks.ai/account/api-keys"),
        ["DeepSeek"] = new("DeepSeek", "https://api.deepseek.com/v1", "DeepSeek V3, R1 Reasoner", "https://platform.deepseek.com/api_keys"),
        ["xAI"] = new("xAI (Grok)", "https://api.x.ai/v1", "Grok 2, Grok 3", "https://console.x.ai/"),
        ["SambaNova"] = new("SambaNova", "https://api.sambanova.ai/v1", "Llama (bardzo szybkie)", "https://cloud.sambanova.ai/apis"),
        ["Perplexity"] = new("Perplexity", "https://api.perplexity.ai", "Sonar (z dostępem do internetu)", "https://www.perplexity.ai/settings/api"),
        ["Cohere"] = new("Cohere", "https://api.cohere.ai/v1", "Command R+", "https://dashboard.cohere.com/api-keys"),
    };

    public const string OpenRouterEndpoint = "https://openrouter.ai/api/v1";
    
    public static string GetEndpoint(string providerName)
    {
        return NativeProviders.TryGetValue(providerName, out var info) ? info.Endpoint : OpenRouterEndpoint;
    }

    public static List<string> GetProviderNames() => [.. NativeProviders.Keys];
}
