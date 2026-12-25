using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Unit;

[TestClass]
public sealed class KeywordMatchTests
{
    [TestMethod]
    public void MarkerOffsetsUseTheStoredSpellingAndUtf16Length()
    {
        const string text = "Z\u0307aba 🚲 Góry";
        var hits = EvidenceText.Locate(text, "|Z\u0307aba| 🚲 |Góry|", "|", ["zaba", "gor"]);
        Assert.AreEqual(2, hits.Count);
        Assert.AreEqual(new KeywordMatch(0, 5, 0, true), hits[0]);
        Assert.AreEqual(new KeywordMatch(9, text.Length, 1, false), hits[1]);
        Assert.AreEqual("Z\u0307aba", text[hits[0].Start..hits[0].End]);
        Assert.AreEqual("Góry", text[hits[1].Start..hits[1].End]);
    }

    [TestMethod]
    [DataRow("plain", "|plai|", "|")]
    [DataRow("plain", "|plain| text", "|")]
    [DataRow("plain", "pla|in", "|")]
    [DataRow("plain", "|pla|i||n", "|")]
    [DataRow("plain", "|plaid|", "|")]
    [DataRow("|plain|", "||plain||", "|")]
    [DataRow("plain", "plain", "")]
    public void MarkerMismatchNeverProducesAPartialSetOfRanges(string text, string marked, string marker)
    {
        Assert.AreEqual(0, EvidenceText.Locate(text, marked, marker, ["plain"]).Count);
    }

    [TestMethod]
    public void TraceUsesTheWholeWordInsideTheQuoteOnceAndOmitsMatchesOutsideIt()
    {
        const string text = "Przystań\nGórzysty teren. Góry. Góry.";
        var ranges = EvidenceText.Locate(text, "|Przystań|\n|Górzysty| teren. |Góry|. |Góry|.", "|", ["przystan", "gory", "gor"]);
        var hit = new RetrievedChunk { Content = text, KeywordMatches = ranges };
        int start = text.IndexOf("Góry", StringComparison.Ordinal);
        var quote = new Passage(1, 1, "Góry.md", 0, start, text.Length, text.Length, text[start..]);
        var keywords = EvidenceText.MatchedWords(hit, quote, []);
        Assert.AreEqual("Góry", keywords.Single());
    }

    [TestMethod]
    [DataRow("przystan wejscie", "Przystań: wejście", "Przystań", "wejście")]
    [DataRow("port przys", "Port_Przystań", "Port", "Przystań")]
    [DataRow("lake cotta", "Lake cottage.", "Lake", "cottage")]
    public void FallbackMatchesWithoutAnIndexKeepOriginalSpelling(string query, string line, string first, string second)
    {
        var text = new string('x', 610) + "\r\n" + line + "\n" + new string('y', 420);
        var hit = new RetrievedChunk { ChunkId = 1, DocumentId = 1, Content = text, DocumentName = "guide" };
        var packet = PassageWindow.Pack([hit], query, 320);
        var selected = packet.Items.Single();
        Assert.AreEqual(line, selected.Text);
        Assert.AreEqual(line, text[selected.Start..selected.End]);
        var words = EvidenceText.MatchedWords(hit, selected, EvidenceText.Terms(query));
        CollectionAssert.AreEqual(new[] { first, second }, words);
    }

    [TestMethod]
    public void FallbackTraceDoesNotCallAnyWordStartingWithWAMatch()
    {
        var hit = new RetrievedChunk { Content = "Warunki, wiatr, woda" };
        var words = EvidenceText.MatchedWords(hit, null, EvidenceText.Terms("wejscie w przystan"));
        Assert.AreEqual(0, words.Count);
    }

    [TestMethod]
    public void TwentyFourDifferentTermsCanContributeWithoutDoubleCounting()
    {
        var words = Enumerable.Range(1, 24).Select(i => $"word{i}").ToArray();
        var text = string.Join(' ', words.Prepend(words[0]));
        var marked = string.Join(' ', words.Prepend(words[0]).Select(word => $"|{word}|"));
        var ranges = EvidenceText.Locate(text, marked, "|", words);
        int start = 0;
        Assert.AreEqual((24, 24), EvidenceText.ScoreLine(ranges, ref start, 0, text.Length));
        Assert.AreEqual(25, start);
    }
}
