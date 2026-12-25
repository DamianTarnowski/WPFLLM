namespace WPFLLM.Models;

internal sealed record ModelFile(string Name, long Bytes, string Sha256);

/// <summary>Pin the graph, external weights and tokenizer to one upstream revision.</summary>
internal sealed record ModelPackage(string Repository, string Revision, string Folder, ModelFile[] Files)
{
    internal long Bytes => Files.Sum(f => f.Bytes);
    internal string[] Names => Files.Select(f => f.Name).ToArray();
    internal Uri Address(ModelFile file) => new($"https://huggingface.co/{Repository}/resolve/{Revision}/{Folder}/{file.Name}");
}

internal static class ModelCatalog
{
    private const string Phi = "phi3-mini-4k-instruct-cpu-int4-rtn-block-32-acc-level-4.onnx";
    private static readonly ModelFile SharedTokenizer =
        new("tokenizer.json", 17082660, "62c24cdc13d4c9952d63718d6c9fa4c287974249e16b7ade6d5a85e7bbb75626");

    internal static readonly Dictionary<string, ModelPackage> Packages = new(StringComparer.Ordinal)
    {
        ["multilingual-e5-small"] = new("intfloat/multilingual-e5-small", "614241f622f53c4eeff9890bdc4f31cfecc418b3", "onnx",
        [
            new("model.onnx", 470268510, "ca456c06b3a9505ddfd9131408916dd79290368331e7d76bb621f1cba6bc8665"),
            new("tokenizer.json", 17082730, "0b44a9d7b51c3c62626640cda0e2c2f70fdacdc25bbbd68038369d14ebdf4c39"),
        ]),
        ["multilingual-e5-base"] = new("intfloat/multilingual-e5-base", "d128750597153bb5987e10b1c3493a34e5a4502a", "onnx",
        [
            new("model.onnx", 1110059084, "84a4d426f7e87a6bf5bf195f0bae2c4a7d15f675b23ca96f42fab8326d7a77aa"),
            SharedTokenizer,
        ]),
        ["multilingual-e5-large"] = new("intfloat/multilingual-e5-large", "3d7cfbdacd47fdda877c5cd8a79fbcc4f2a574f3", "onnx",
        [
            new("model.onnx", 545850, "bb5a52503a3ef35247f5b5ae6c473aaae60505dd3ffaef56d7b69e2f84683c05"),
            new("model.onnx_data", 2235363328, "0cf1883fee81c63819a44e2ba0efa51d4043d9759685a4ebebbde97e0623d15c"),
            SharedTokenizer,
        ]),
        ["multilingual-e5-large-instruct"] = new("intfloat/multilingual-e5-large-instruct", "274baa43b0e13e37fafa6428dbc7938e62e5c439", "onnx",
        [
            new("model.onnx", 686499, "e3aeea5355352d826bd952a9a96fab206c6c72d1a429c8773c9da5ac16e44af5"),
            new("model.onnx_data", 2235367440, "4c13ca44e40a7ee86b461398cdee003d656e39f3fa87e1b3152fbada3e61b506"),
            new("tokenizer.json", 17082756, "f59925fcb90c92b894cb93e51bb9b4a6105c5c249fe54ce1c704420ac39b81af"),
        ]),
        ["phi-3-mini-4k-instruct"] = new("microsoft/Phi-3-mini-4k-instruct-onnx", "5f5f794c1c23c9d5ee142af85df02a6cc52d6945",
            "cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4",
        [
            new(Phi, 231335, "385cd1b908a0d2f8634e86d30236f6dbb7ae660eb3943fd1ef5bdc3847326480"),
            new(Phi + ".data", 2722861056, "5db30ce699aee1123cf9045742488db5928006fa618a42cb3c0840322a85ad0f"),
            new("tokenizer.json", 1937869, "072ab882d6c7192a42f78790945d16c064691321a73251a4b18f6a380f0fbe39"),
            new("tokenizer_config.json", 3441, "32f66c2bab499baaa8341819ad9a13342f957501ce1e989bcb90853a01336cc0"),
            new("special_tokens_map.json", 599, "810adc6e6c6ef2f56c285ef930d243358a3a9f05e36a01c5a10bafc6fac4609b"),
            new("genai_config.json", 1576, "d5ec04466a3d080de412409bf762219628f375314cfff303976733364baec5a2"),
        ]),
    };

    internal static ModelPackage Get(string id) =>
        Packages.TryGetValue(id, out var package) ? package : throw new ArgumentException("Unknown local model.", nameof(id));
}
