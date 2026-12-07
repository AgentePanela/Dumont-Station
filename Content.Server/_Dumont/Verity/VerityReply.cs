using System.Text.Json;

namespace Content.Server._Dumont.Verity;

public enum VerityChannel
{
    Local,
    Radio,
    NanoChat,
}

public enum VerityAction
{
    None,
    Follow,
    Stay,
}

/// <summary>
/// What the LLM decided this turn
/// </summary>
public sealed record VerityReply(string? Say, VerityChannel Channel, string? Target, VerityAction Action, string? Reason)
{
    public const int MaxSayLength = 300;

    public static bool TryParse(string text, out VerityReply reply, out string? error)
    {
        reply = new VerityReply(null, VerityChannel.Local, null, VerityAction.None, null);
        error = null;

        // some models wrap the json in a markdown fence even in json mode
        var start = text.IndexOf('{');
        var end = text.LastIndexOf('}');
        if (start < 0 || end <= start)
        {
            error = "no json object in the answer";
            return false;
        }

        JsonElement root;
        try
        {
            using var doc = JsonDocument.Parse(text[start..(end + 1)]);
            root = doc.RootElement.Clone();
        }
        catch (JsonException e)
        {
            error = $"bad json: {e.Message}";
            return false;
        }

        var say = String(root, "say")?.Trim();
        if (string.IsNullOrEmpty(say))
            say = null;
        else if (say.Length > MaxSayLength)
            say = say[..MaxSayLength];

        var channel = String(root, "channel")?.ToLowerInvariant() switch
        {
            null or "" or "local" => VerityChannel.Local,
            "radio" => VerityChannel.Radio,
            "nanozap" or "nanochat" or "pda" => VerityChannel.NanoChat,
            var other => Unknown(VerityChannel.Local, $"unknown channel '{other}'", ref error),
        };

        var action = String(root, "action")?.ToLowerInvariant() switch
        {
            null or "" or "none" => VerityAction.None,
            "follow" => VerityAction.Follow,
            "stay" => VerityAction.Stay,
            var other => Unknown(VerityAction.None, $"unknown action '{other}'", ref error),
        };

        reply = new VerityReply(say, channel, String(root, "target"), action, String(root, "reason"));
        return true;
    }

    private static T Unknown<T>(T fallback, string message, ref string? error)
    {
        error = error == null ? message : $"{error}; {message}";
        return fallback;
    }

    private static string? String(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
            return null;

        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null,
        };
    }
}
