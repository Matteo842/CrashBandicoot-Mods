using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

/// <summary>The options in settings.json. Reading never throws: what is wrong becomes a message.</summary>
public sealed class ChaosSettings
{
    public double EverySecondsMin { get; private set; } = 20;
    public double EverySecondsMax { get; private set; } = 30;
    public double EffectSeconds { get; private set; } = 8;
    public double WarningSeconds { get; private set; } = 2;
    public double SafeSeconds { get; private set; } = 8;
    public bool ShowText { get; private set; } = true;
    public int? Seed { get; private set; }
    public HashSet<Effect> Enabled { get; } = [.. EffectInfo.All.Select(e => e.Id)];

    /// <summary>False: the text was not usable and these are the defaults.</summary>
    public bool FileOk { get; private set; } = true;

    /// <summary>What to tell the user, one line each.</summary>
    public List<string> Messages { get; } = [];

    public static ChaosSettings Parse(string text)
    {
        var s = new ChaosSettings();
        try
        {
            using var doc = JsonDocument.Parse(text,
                new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            s.Load(doc.RootElement);
            return s;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            // A new object: options read before the mistake must not stay half applied.
            s = new ChaosSettings { FileOk = false };
            s.Messages.Add($"settings.json is not valid ({ex.Message}) Default settings are used and the file is left as it is: "
                + "correct it, or delete it to get a new one.");
            return s;
        }
    }

    void Load(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("It must start with '{'.");
        foreach (var p in root.EnumerateObject())
        {
            switch (p.Name)
            {
                case "everySecondsMin": EverySecondsMin = Number(p, 5, 600); break;
                case "everySecondsMax": EverySecondsMax = Number(p, 5, 600); break;
                case "effectSeconds": EffectSeconds = Number(p, 2, 120); break;
                case "warningSeconds": WarningSeconds = Number(p, 1, 5); break;
                case "safeSeconds": SafeSeconds = Number(p, 3, 60); break;
                case "showText": ShowText = Bool(p); break;
                case "seed":
                    if (p.Value.ValueKind == JsonValueKind.Null) Seed = null;
                    else if (p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int seed)) Seed = seed;
                    else throw new FormatException("\"seed\" must be a whole number or null.");
                    break;
                case "effects":
                    if (p.Value.ValueKind != JsonValueKind.Object) throw new FormatException("\"effects\" must be a list in { }.");
                    foreach (var e in p.Value.EnumerateObject())
                    {
                        var info = Array.Find(EffectInfo.All, i => i.Key == e.Name);
                        if (info == null) Messages.Add($"settings.json: there is no effect \"{e.Name}\", ignored.");
                        else if (Bool(e)) Enabled.Add(info.Id);
                        else Enabled.Remove(info.Id);
                    }
                    break;
                default: Messages.Add($"settings.json: there is no option \"{p.Name}\", ignored."); break;
            }
        }
        if (EverySecondsMin > EverySecondsMax)
        {
            (EverySecondsMin, EverySecondsMax) = (EverySecondsMax, EverySecondsMin);
            Messages.Add("settings.json: everySecondsMin is larger than everySecondsMax, the two are exchanged.");
        }
        if (Enabled.Count == 0) Messages.Add("settings.json: every effect is off, so nothing will happen.");
    }

    double Number(JsonProperty p, double min, double max)
    {
        if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetDouble(out double v))
            throw new FormatException($"\"{p.Name}\" must be a number.");
        double ok = Math.Clamp(v, min, max);
        if (ok != v)
            Messages.Add(string.Create(CultureInfo.InvariantCulture,
                $"settings.json: {p.Name} must be from {min} to {max}, {ok} is used."));
        return ok;
    }

    static bool Bool(JsonProperty p) => p.Value.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => throw new FormatException($"\"{p.Name}\" must be true or false."),
    };

    /// <summary>The file made on the first run: every option with its default.</summary>
    public static string DefaultText()
    {
        var d = new ChaosSettings();
        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("everySecondsMin", d.EverySecondsMin);
            w.WriteNumber("everySecondsMax", d.EverySecondsMax);
            w.WriteNumber("effectSeconds", d.EffectSeconds);
            w.WriteNumber("warningSeconds", d.WarningSeconds);
            w.WriteNumber("safeSeconds", d.SafeSeconds);
            w.WriteBoolean("showText", d.ShowText);
            w.WriteNull("seed");
            w.WriteStartObject("effects");
            foreach (var e in EffectInfo.All) w.WriteBoolean(e.Key, true);
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray()) + "\n";
    }
}
