using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Unit;

[TestClass]
public sealed class DownloadTests
{
    [TestMethod]
    public void EveryCatalogEntryHasOnePinnedGraphAndACompleteFileList()
    {
        foreach (var id in LocalLlmModels.Available.Keys.Concat(EmbeddingModels.Available.Keys))
        {
            var package = ModelCatalog.Get(id);
            Assert.AreEqual(40, package.Revision.Length);
            Assert.AreEqual(1, package.Files.Count(f => f.Name.EndsWith(".onnx", StringComparison.Ordinal)));
            Assert.IsTrue(package.Names.Contains("tokenizer.json"));
            if (id.StartsWith("multilingual-e5-large", StringComparison.Ordinal))
                Assert.IsTrue(package.Names.Contains("model.onnx_data"));
            foreach (var file in package.Files)
            {
                Assert.AreEqual(file.Name, Path.GetFileName(file.Name));
                Assert.AreEqual(32, Convert.FromHexString(file.Sha256).Length);
                Assert.IsTrue(file.Bytes > 0);
                Assert.IsTrue(package.Address(file).AbsoluteUri.Contains($"/resolve/{package.Revision}/", StringComparison.Ordinal));
            }
        }
    }

    [TestMethod]
    public void OnlyAnExactRangeMayAppendToAPartialFile()
    {
        using var response = new HttpResponseMessage(HttpStatusCode.OK);
        Assert.AreEqual(0L, ModelDownloadService.ResumeOffset(response, 40, 100));
        response.StatusCode = HttpStatusCode.PartialContent;
        response.Content.Headers.ContentRange = new ContentRangeHeaderValue(40, 99, 100);
        Assert.AreEqual(40L, ModelDownloadService.ResumeOffset(response, 40, 100));
        Assert.ThrowsExactly<InvalidDataException>(() => ModelDownloadService.ResumeOffset(response, 27, 100));
        Assert.ThrowsExactly<InvalidDataException>(() => ModelDownloadService.ResumeOffset(response, 40, 120));
    }

    [TestMethod]
    public async Task PartialFilesAndWrongDigestsDoNotCountAsReady()
    {
        using var services = new ServiceCollection().AddHttpClient().BuildServiceProvider();
        var downloads = new ModelDownloadService(services.GetRequiredService<IHttpClientFactory>());
        const string id = "multilingual-e5-small";
        Assert.IsTrue(ProfilePaths.IsDemo);
        var dir = Directory.CreateDirectory(EmbeddingModels.GetModelPath(id));
        var unrelated = Path.Combine(dir.FullName, "my-notes.txt");
        await File.WriteAllTextAsync(unrelated, "keep");
        var graph = Path.Combine(dir.FullName, "model.onnx");
        await File.WriteAllTextAsync(graph, "bad");
        await File.WriteAllTextAsync(Path.Combine(dir.FullName, "tokenizer.json.partial"), "short");
        Assert.IsFalse(await downloads.IsModelDownloadedAsync(id));
        Assert.AreEqual(ModelDownloadStatus.PartiallyDownloaded, await downloads.GetDownloadStatusAsync(id));
        Assert.IsFalse(await ModelDownloadService.MatchesAsync(new(graph), new("model.onnx", 3, new string('0', 64)), default));
        Assert.ThrowsExactly<ArgumentException>(() => { _ = downloads.DeleteModelAsync("../"); });
        await downloads.DeleteModelAsync(id);
        Assert.IsTrue(File.Exists(unrelated));
        Assert.AreEqual(0L, await downloads.GetDownloadedSizeAsync(id));
    }
}
