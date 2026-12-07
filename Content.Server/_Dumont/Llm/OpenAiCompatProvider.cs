using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Content.Server._Dumont.Llm;

public sealed class OpenAiCompatProvider : ILlmProvider
{
    private readonly HttpClient _client;
    private readonly string _url;
    private readonly string _model;
    private readonly string _key;
    private readonly string _reasoning;

    public string Name { get; }

    public OpenAiCompatProvider(string name, HttpClient client, string url, string model, string key, string reasoning = "")
    {
        Name = name;
        _client = client;
        _url = url.TrimEnd('/') + "/chat/completions";
        _model = model;
        _key = key;
        _reasoning = reasoning;
    }

    public async Task<LlmResponse> Complete(LlmRequest request, CancellationToken cancel)
    {
        var body = new JsonObject
        {
            ["model"] = _model,
            ["temperature"] = request.Temperature,
            ["max_tokens"] = request.MaxTokens,
            ["messages"] = new JsonArray(request.Messages
                .Select(m => (JsonNode) new JsonObject { ["role"] = m.Role, ["content"] = m.Content })
                .ToArray()),
        };

        if (request.Json)
            body["response_format"] = new JsonObject { ["type"] = "json_object" };

        // reasoning models spend max_tokens on thinking too
        if (_reasoning.Length > 0)
            body["reasoning_effort"] = _reasoning;

        using var message = new HttpRequestMessage(HttpMethod.Post, _url);
        message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        if (_key.Length > 0)
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _key);

        using var response = await _client.SendAsync(message, cancel);
        var text = await response.Content.ReadAsStringAsync(cancel);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{Name} answered {(int) response.StatusCode}: {Trim(text)}");

        var json = JsonNode.Parse(text);
        var content = json?["choices"]?[0]?["message"]?["content"]?.GetValue<string>()
                      ?? throw new JsonException($"{Name} answered without a message: {Trim(text)}");
        var tokens = json["usage"]?["total_tokens"]?.GetValue<int>() ?? 0;

        return new LlmResponse(content, tokens);
    }

    private static string Trim(string text) => text.Length > 300 ? text[..300] : text;
}
