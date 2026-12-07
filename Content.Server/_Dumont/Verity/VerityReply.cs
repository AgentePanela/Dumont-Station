using System.Text.Json;

namespace Content.Server._Dumont.Verity;

public enum VerityChannel
{
    Local,
    Radio,
    NanoChat,
}

public readonly record struct VerityDeed(string Action, int? Object);

/// <summary>
/// What the LLM decided this turn
/// </summary>
public sealed record VerityReply(string? Say, VerityChannel Channel, string? Target, List<VerityDeed> Deeds, int Mood, string? Reason)
{
    public const int MaxSayLength = 300;

    public const int MaxDeeds = 3;

    public static bool TryParse(string text, out VerityReply reply, out string? error)
    {
        reply = new VerityReply(null, VerityChannel.Local, null, new List<VerityDeed>(), 0, null);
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

        var deeds = new List<VerityDeed>();
        if (root.TryGetProperty("actions", out var list) && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Object)
                    AddDeed(deeds, item);
            }
        }
        else
        {
            // the old single-action shape, some models still answer it
            AddDeed(deeds, root);
        }

        if (deeds.Count > MaxDeeds)
        {
            Unknown(0, $"{deeds.Count} actions, only the first {MaxDeeds} are used", ref error);
            deeds.RemoveRange(MaxDeeds, deeds.Count - MaxDeeds);
        }

        var moodText = String(root, "mood");
        var mood = 0;
        if (moodText != null && !int.TryParse(moodText, out mood))
            Unknown(0, $"bad mood '{moodText}'", ref error);

        reply = new VerityReply(say, channel, String(root, "target"), deeds, mood, String(root, "reason"));
        return true;
    }

    private static void AddDeed(List<VerityDeed> deeds, JsonElement element)
    {
        var action = String(element, "action")?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(action) || action == "none")
            return;

        int? thing = int.TryParse(String(element, "object"), out var parsed) ? parsed : null;
        deeds.Add(new VerityDeed(action, thing));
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
