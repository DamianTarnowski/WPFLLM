using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Unit;

[TestClass]
public sealed class PassageWindowTests
{
    private static RetrievedChunk Hit(long id, string text) => new()
    {
        DocumentId = id,
        ChunkId = id,
        DocumentName = $"Field {id}.md",
        Content = text,
    };

    [TestMethod]
    public void SerializedContextAlwaysFitsWithUnicodeEscapesAndBlankLines()
    {
        RetrievedChunk[] hits =
        [
            Hit(1, "Gate · Żółć 🗺️\n\nException after 23:00.\r\n" + new string('a', 920)),
            Hit(2, new string('b', 950) + "\r\nGate \"B\" opens before sunrise.\nخريطة"),
            Hit(3, "The gate is on the left.\n\nUse the east door."),
        ];
        for (var bytes = 256; bytes <= 3000; bytes += 13)
        {
            var packet = PassageWindow.Pack(hits, "gate", bytes);
            Assert.IsTrue(packet.ToUtf8().Length <= bytes);
            Assert.AreEqual(3, packet.Items.Count + packet.Omitted);
            foreach (var item in packet.Items)
            {
                var chunk = hits.Single(c => c.ChunkId == item.ChunkId);
                Assert.AreEqual(chunk.Content[item.Start..item.End], item.Text);
                Assert.IsTrue(item.Text.Contains("gate", StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    [TestMethod]
    public void SelectsLaterFittingMatchAndPreservesAnAdjacentException()
    {
        var content = "Gate " + new string('x', 500) + "\r\nGate opens at 19:00.\n\nExcept on Sunday.";
        var packet = PassageWindow.Pack([Hit(7, content)], "Gate", 320);
        Assert.AreEqual("Gate opens at 19:00.\n\nExcept on Sunday.", packet.Items.Single().Text);
        Assert.IsTrue(packet.Items.Single().Partial);
    }

    [TestMethod]
    public void KeepsCompleteLinesAndMakesMissingEvidenceExplicit()
    {
        var packet = PassageWindow.Pack([Hit(1, "Gate " + new string('x', 500))], "gate", 256);
        Assert.AreEqual("budget_too_small", packet.Status);
        Assert.AreEqual(0, packet.Items.Count);
        Assert.AreEqual("no_matches", PassageWindow.Pack([], "gate").Status);
    }

    [TestMethod]
    public void VeryLongWordsNeverDropATailOrSplitSurrogatePairs()
    {
        var text = string.Concat(Enumerable.Repeat("💡x", 3700)) + "last";
        var chunks = RagService.ChunkText(text);
        Assert.IsTrue(chunks.Count > 1);
        Assert.IsTrue(chunks.All(s => s.Length <= 1500 && !char.IsLowSurrogate(s[0]) && !char.IsHighSurrogate(s[^1])));
        Assert.IsTrue(chunks.Last().EndsWith("last", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RoutingSelectsTheExpectedProtocolAndNeverAnImplicitAlternateHost()
    {
        var config = new AppSettings();
        foreach (var missing in new[] { null, "", "  " })
            Assert.IsTrue(ModelRouting.Select(config with { EmbeddingModel = missing! }) is ProviderRoute { EmbeddingModel: null });
        Assert.IsTrue(ModelRouting.Select(config with { EmbeddingModel = " text-embedding-3-small " })
            is ProviderRoute { EmbeddingModel: "openai/text-embedding-3-small" });
        Assert.IsTrue(ModelRouting.Select(config) is ProviderRoute { Type: "OpenAICompatible", EmbeddingModel: "openai/text-embedding-3-small" });
        Assert.IsTrue(ModelRouting.Select(config with { ApiEndpoint = "https://example.org/v1" }) is InvalidRoute);
        foreach (var (provider, type) in new[] { ("OpenAI", "OpenAI"), ("Anthropic", "Anthropic"), ("Google", "GeminiApi"), ("Azure OpenAI", "AzureOpenAI") })
        {
            var direct = config with { UseOpenRouter = false, NativeProvider = provider, ApiEndpoint = ApiProviders.GetEndpoint(provider) };
            Assert.IsTrue(ModelRouting.Select(direct) is ProviderRoute route && route.Type == type);
        }
        Assert.IsFalse(ModelRouting.SafeEndpoint("http://example.org/"));
        Assert.IsFalse(ModelRouting.SafeEndpoint("https://example.org/?q=1"));
        Assert.IsTrue(ModelRouting.SafeEndpoint("http://localhost:5221"));
        Assert.IsTrue(ModelRouting.SafeEndpoint("https://example.org/"));
    }
}
