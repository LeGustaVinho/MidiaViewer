using System.Text;
using System.Text.Json;
using LLama;
using LLama.Common;
using LLama.Native;
using LLama.Sampling;

// This process owns llama.cpp for one job. No HTTP server or persistent history.
// Keep its native libraries separate from whisper.cpp's copy of ggml.
if (args.Length != 2 || args[1] is not ("gpu" or "cpu")) return 2;
Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
bool gpu = args[1] == "gpu";
NativeLibraryConfig.All.WithCuda(false).WithVulkan(gpu).WithAutoFallback(false);
var options = new ModelParams(args[0])
{
    ContextSize = 8192, GpuLayerCount = gpu ? 99 : 0,
    BatchSize = 512, UBatchSize = 256, Threads = Math.Clamp(Environment.ProcessorCount / 2, 1, 12)
};
using var weights = LLamaWeights.LoadFromFile(options);
var executor = new StatelessExecutor(weights, options);
const string grammar = """
    str ::= "\"" ([^"\\\x00-\x1f] | "\\" ["\\/])* "\""
    """;
Console.WriteLine("ready");
while (await Console.In.ReadLineAsync() is { } line)
{
    var request = JsonSerializer.Deserialize<Request>(line) ?? throw new InvalidDataException();
    string rows = string.Join(" \",\" ", Enumerable.Range(request.Start, request.Count)
        .Select(id => $"\"[{id},\" str \",\" str \"]\""));
    using var sampler = new DefaultSamplingPipeline
    {
        Temperature = 0.15f, TopK = 20, Seed = 42, RepeatPenalty = 1f,
        GrammarOptimization = DefaultSamplingPipeline.GrammarOptimizationMode.Extended,
        Grammar = request.Count == 0 ? null : new Grammar($"root ::= \"[\" {rows} \"]\"\n{grammar}", "root")
    };
    var inference = new InferenceParams
    {
        MaxTokens = Math.Clamp(request.Limit, 1, 2500), SamplingPipeline = sampler,
        AntiPrompts = ["<|im_end|>", "<｜end▁of▁sentence｜>", "<think>", "</think>"]
    };
    var result = new StringBuilder();
    int fieldLength = 0;
    await foreach (var chunk in executor.InferAsync(request.Prompt, inference))
    {
        result.Append(chunk);
        if (request.Count == 0) continue;
        foreach (char ch in chunk) fieldLength = ch == '"' ? 0 : fieldLength + 1;
        // A runaway field cannot pass the host's length check. Stop early so
        // the caller can retry the scene in smaller groups.
        if (fieldLength > 480) break;
    }
    Console.WriteLine(JsonSerializer.Serialize(result.ToString()));
}
return 0;

record Request(string Prompt, int Start, int Count, int Limit = 700);
