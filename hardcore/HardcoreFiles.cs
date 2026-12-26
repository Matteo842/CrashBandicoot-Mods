using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using RecompOne.Runtime.Modding;

public sealed class HardcoreSettings
{
    public bool OneLife = true, NoMask = true, ShowText = true;
}

public sealed class HardcoreRecords
{
    /// <summary>Levels finished in the best run.</summary>
    public int Best;
    /// <summary>Levels of the run being played, so that closing the game does not lose them.</summary>
    public int? Current;
    /// <summary>The file on disk could not be read or moved: leave it alone.</summary>
    public bool ReadOnly;
}

/// <summary>
/// settings.json and records.json in mods/.data/matteo842.hardcore/. A file that makes no
/// sense is renamed ("settings.json.broken-1") and a new one starts; it is never written over.
/// </summary>
public static class HardcoreFiles
{
    const string SettingsFile = "settings.json", RecordsFile = "records.json";
    static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    public static HardcoreSettings LoadSettings()
    {
        var s = new HardcoreSettings();
        bool free = Load(SettingsFile, o =>
        {
            s.OneLife = Flag(o, "oneLife");
            s.NoMask = Flag(o, "noMask");
            s.ShowText = Flag(o, "showText");
        }, out bool found);
        if (found) return s;
        s = new HardcoreSettings();
        if (free)
            Write(SettingsFile, new JsonObject { ["oneLife"] = true, ["noMask"] = true, ["showText"] = true });
        return s;
    }

    public static HardcoreRecords LoadRecords()
    {
        int best = 0;
        int? current = null;
        bool free = Load(RecordsFile, o =>
        {
            best = Levels(o["bestLevels"]) ?? 0;
            current = Levels(o["currentLevels"]);
        }, out bool found);
        return found ? new HardcoreRecords { Best = best, Current = current } : new HardcoreRecords { ReadOnly = !free };
    }

    public static void Save(HardcoreRecords r)
    {
        if (r.ReadOnly) return;
        var o = new JsonObject { ["bestLevels"] = r.Best };
        if (r.Current is int n) o["currentLevels"] = n;
        Write(RecordsFile, o);
    }

    static void Write(string file, JsonObject o) => ModData.Write(HardcoreMod.Id, file, o.ToJsonString(Indented));

    /// <summary>
    /// Reads one file. False: a file is there that can be neither read nor moved away, so
    /// nothing may be written under that name.
    /// </summary>
    static bool Load(string file, Action<JsonObject> read, out bool found)
    {
        found = false;
        string? text = ModData.Read(HardcoreMod.Id, file);
        string path = Path.Combine(ModData.Folder(HardcoreMod.Id), file);
        if (text == null) return !File.Exists(path);
        try
        {
            var o = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            }) as JsonObject ?? throw new FormatException("not a JSON object");
            read(o);
            found = true;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException or ArgumentException)
        {
            return PutAside(path, ex.Message);
        }
    }

    static bool PutAside(string path, string why)
    {
        try
        {
            string aside;
            int n = 1;
            do aside = $"{path}.broken-{n++}"; while (File.Exists(aside));
            File.Move(path, aside);
            Console.WriteLine($"[hardcore] {Path.GetFileName(path)} is broken ({why}), kept as {Path.GetFileName(aside)}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[hardcore] {Path.GetFileName(path)} is broken and could not be moved: {ex.Message}");
            return false;
        }
    }

    // Missing = the default, on. Anything but true or false is a broken file.
    static bool Flag(JsonObject o, string name) => o[name]?.GetValue<bool>() ?? true;

    static int? Levels(JsonNode? n)
    {
        if (n == null) return null;
        int v = n.GetValue<int>();
        return v is >= 0 and <= 64 ? v : throw new FormatException($"{v} levels");
    }
}
