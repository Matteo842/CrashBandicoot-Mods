using System.Globalization;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SpeedrunTimer;

public sealed record LevelRecord(uint Level, string Name, string Region, long GameMs, long RealMs, string Date);

/// <summary>A JSON file of the player. A broken one is kept aside, never written over.</summary>
public sealed class DataFile(string folder, string name, Func<string, string, bool> write, Action<string> log)
{
    static readonly JsonDocumentOptions Lenient = new()
        { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly JsonSerializerOptions Readable = new()
        { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>False when the old file could neither be read nor put aside: it is left alone.</summary>
    public bool CanWrite { get; private set; } = true;

    /// <summary>The file's object as <paramref name="parse"/> sees it, or null: missing or broken.</summary>
    public T? Load<T>(Func<JsonObject, T> parse) where T : class
    {
        var path = Path.Combine(folder, name);
        CanWrite = true;
        if (!File.Exists(path)) return null;
        string text;
        try { text = File.ReadAllText(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CanWrite = false;
            log($"{name} cannot be read, nothing will be saved this time: {ex.Message}");
            return null;
        }
        try
        {
            return parse(JsonNode.Parse(text, null, Lenient) as JsonObject ?? throw new FormatException("not a JSON object"));
        }
        // JsonNode reports duplicate names and wrong value types with these.
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException
                                       or ArgumentException or OverflowException)
        {
            PutAside(path, ex.Message);
            return null;
        }
    }

    public bool Save(JsonObject json) => CanWrite && write(name, json.ToJsonString(Readable) + "\n");

    void PutAside(string path, string why)
    {
        var stem = Path.GetFileNameWithoutExtension(name);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        try
        {
            string aside;
            int n = 0;
            do aside = $"{stem}.broken-{stamp}{(n++ == 0 ? "" : $"-{n}")}.json";
            while (File.Exists(Path.Combine(folder, aside)));
            File.Move(path, Path.Combine(folder, aside));
            log($"{name} is broken ({why}); kept as {aside}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CanWrite = false;
            log($"{name} is broken ({why}) and cannot be put aside, nothing will be saved this time: {ex.Message}");
        }
    }
}

/// <summary>Best time per level and region, in <c>records.json</c>.</summary>
public sealed class RecordBook
{
    public const string FileName = "records.json";
    const int Version = 1;

    readonly DataFile _file;
    readonly List<LevelRecord> _records;

    public RecordBook(DataFile file)
    {
        _file = file;
        _records = file.Load(Parse) ?? [];
    }

    public int Count => _records.Count;

    public LevelRecord? Best(uint level, string region) =>
        _records.Find(r => r.Level == level && r.Region == region);

    /// <summary>Keep <paramref name="run"/> when it beats the best. An equal time does not.</summary>
    /// <returns>True for a new record; <paramref name="previous"/> is the one it beat, or the one that stands.</returns>
    public bool Offer(LevelRecord run, out LevelRecord? previous)
    {
        previous = Best(run.Level, run.Region);
        if (previous != null && run.GameMs >= previous.GameMs) return false;
        if (previous != null) _records.Remove(previous);
        _records.Add(run);
        _records.Sort((a, b) => a.Region != b.Region
            ? string.CompareOrdinal(a.Region, b.Region) : a.Level.CompareTo(b.Level));
        return true;
    }

    public bool Save() => _file.Save(new JsonObject
    {
        ["version"] = Version,
        ["records"] = new JsonArray([.. _records.Select(r => (JsonNode)new JsonObject
        {
            ["level"] = r.Level,
            ["name"] = r.Name,
            ["region"] = r.Region,
            ["gameMs"] = r.GameMs,
            ["realMs"] = r.RealMs,
            ["date"] = r.Date,
        })]),
    });

    static List<LevelRecord> Parse(JsonObject json)
    {
        int version = Need(json, "version").GetValue<int>();
        if (version != Version) throw new FormatException($"version {version} is not known");
        var list = new List<LevelRecord>();
        foreach (var node in Need(json, "records").AsArray())
        {
            var o = node as JsonObject ?? throw new FormatException("a record is not an object");
            var r = new LevelRecord(
                Need(o, "level").GetValue<uint>(),
                o["name"]?.GetValue<string>() ?? "",
                Need(o, "region").GetValue<string>(),
                Need(o, "gameMs").GetValue<long>(),
                o["realMs"]?.GetValue<long>() ?? 0,
                o["date"]?.GetValue<string>() ?? "");
            if (r.GameMs <= 0) throw new FormatException($"level {r.Level} has no valid time");
            if (list.Exists(x => x.Level == r.Level && x.Region == r.Region))
                throw new FormatException($"level {r.Level} is there twice");
            list.Add(r);
        }
        return list;
    }

    static JsonNode Need(JsonObject o, string name) =>
        o[name] ?? throw new FormatException($"\"{name}\" is missing");
}

/// <summary>The player's choices, in <c>settings.json</c>.</summary>
public sealed record TimerSettings(bool ShowTime = true, bool ShowBest = true, bool ShowResult = true, int Decimals = 2)
{
    public const string FileName = "settings.json";

    /// <summary>Read the file; write one with the defaults when there is none.</summary>
    public static TimerSettings Load(DataFile file)
    {
        if (file.Load(Parse) is { } settings) return settings;
        var defaults = new TimerSettings();
        file.Save(new JsonObject
        {
            ["showTime"] = defaults.ShowTime,
            ["showBest"] = defaults.ShowBest,
            ["showResult"] = defaults.ShowResult,
            ["decimals"] = defaults.Decimals,
        });
        return defaults;
    }

    static TimerSettings Parse(JsonObject o) => new(
        o["showTime"]?.GetValue<bool>() ?? true,
        o["showBest"]?.GetValue<bool>() ?? true,
        o["showResult"]?.GetValue<bool>() ?? true,
        Math.Clamp(o["decimals"]?.GetValue<int>() ?? 2, 1, 2));
}

public static class TimeText
{
    static long Unit(int decimals) => decimals == 1 ? 100 : 10;

    /// <summary>1:23.45. Digits beyond the last one are cut, not rounded, as on a stopwatch.</summary>
    public static string Time(long ms, int decimals)
    {
        long unit = Unit(decimals), sub = ms % 1000 / unit;
        string tail = $"{ms / 1000 % 60:00}.{sub.ToString(decimals == 1 ? "0" : "00", CultureInfo.InvariantCulture)}";
        long minutes = ms / 60000;
        return minutes < 60 ? $"{minutes}:{tail}" : $"{minutes / 60}:{minutes % 60:00}:{tail}";
    }

    /// <summary>-1.20: the difference between the two times as they are shown.</summary>
    public static string Difference(long ms, long best, int decimals)
    {
        long unit = Unit(decimals), d = ms / unit - best / unit;
        long abs = Math.Abs(d) * unit;
        string sign = d < 0 || (d == 0 && ms < best) ? "-" : "+";
        if (abs >= 60000) return sign + Time(abs, decimals);
        long sub = abs % 1000 / unit;
        return $"{sign}{abs / 1000}.{sub.ToString(decimals == 1 ? "0" : "00", CultureInfo.InvariantCulture)}";
    }
}
