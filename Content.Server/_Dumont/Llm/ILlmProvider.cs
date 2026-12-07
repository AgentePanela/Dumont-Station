using System.Threading;
using System.Threading.Tasks;

namespace Content.Server._Dumont.Llm;

public sealed record LlmMessage(string Role, string Content)
{
    public static LlmMessage System(string content) => new("system", content);
    public static LlmMessage User(string content) => new("user", content);
}

public sealed record LlmRequest(List<LlmMessage> Messages, bool Json = true, int MaxTokens = 300, float Temperature = 0.8f);

public sealed record LlmResponse(string Text, int TotalTokens);

public interface ILlmProvider
{
    string Name { get; }

    Task<LlmResponse> Complete(LlmRequest request, CancellationToken cancel);
}
