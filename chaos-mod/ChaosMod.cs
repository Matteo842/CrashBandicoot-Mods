using System.Diagnostics;
using System.IO;
using RecompOne.Runtime.Catalogs;
using RecompOne.Runtime.Events;
using RecompOne.Runtime.Hardware;
using RecompOne.Runtime.Host;
using RecompOne.Runtime.Memory;
using RecompOne.Runtime.Modding;

/// <summary>
/// Chaos Mod: every now and then a random effect changes the controls for a few seconds.
/// Only the buttons are changed; the game's memory is read, never written. This file is the
/// link to the game, the rules are in ChaosEngine.cs.
/// </summary>
public sealed class ChaosMod : IMod
{
    const string Id = "matteo842.chaos-mod";
    const string SettingsFile = "settings.json";
    const string HudKey = Id + ".effect";

    ChaosSettings _settings = new();
    ChaosEngine? _engine;
    StickMirror _mirrorX, _mirrorY;
    long _lastRead;
    string _shown = "";
    long _shownAt;

    public void OnLoad()
    {
        _settings = LoadSettings();
        _engine = new ChaosEngine(_settings, Log);
        Event.AddListener<PadReadEvent>(OnPad);
        Log(FormattableString.Invariant(
            $"ready, {_settings.Enabled.Count} effects, one every {_settings.EverySecondsMin:0.#} to {_settings.EverySecondsMax:0.#} s")
            + (_settings.Seed is { } seed ? $", seed {seed}" : ""));
    }

    public void OnUnload()
    {
        Event.RemoveListener<PadReadEvent>(OnPad);
        ModHud.Hide(HudKey);
    }

    // "[Mods]" lines are the ones the launcher keeps in its session log.
    static void Log(string text) => Console.WriteLine($"[Mods] chaos-mod: {text}");

    static ChaosSettings LoadSettings()
    {
        try
        {
            bool exists = File.Exists(Path.Combine(ModData.Folder(Id), SettingsFile));
            if (!exists)
            {
                if (ModData.Write(Id, SettingsFile, ChaosSettings.DefaultText()))
                    Log($"made mods/.data/{Id}/{SettingsFile} with the default settings");
                return new ChaosSettings();
            }
            // Null: the file is there but cannot be opened. Handled like a broken one, not replaced.
            var settings = ChaosSettings.Parse(ModData.Read(Id, SettingsFile) ?? "");
            foreach (var message in settings.Messages) Log(message);
            return settings;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"no access to the settings folder, default settings are used ({ex.Message})");
            return new ChaosSettings();
        }
    }

    void OnPad(PadReadEvent e)
    {
        if (e.Port != 0 || _engine == null) return;
        long now = Stopwatch.GetTimestamp();
        double seconds = _lastRead == 0 ? 0 : (now - _lastRead) / (double)Stopwatch.Frequency;
        _lastRead = now;

        ushort pressed = (ushort)~e.Buttons;
        e.Buttons = (ushort)~_engine.Step(seconds, ReadScene(e.Memory), pressed);

        // With analog movement on, the game walks where the stick points, not where the buttons say.
        if (_engine.MirrorX)
            Controller.LeftX = _mirrorX.Apply(Controller.LeftX, (pressed & Pad.Left) != 0, (pressed & Pad.Right) != 0);
        else _mirrorX.Reset();
        if (_engine.MirrorY)
            Controller.LeftY = _mirrorY.Apply(Controller.LeftY, (pressed & Pad.Up) != 0, (pressed & Pad.Down) != 0);
        else _mirrorY.Reset();

        if (_settings.ShowText) ShowText(_engine.Text, _engine.TextIsWarning);
    }

    void ShowText(string text, bool warning)
    {
        long now = Environment.TickCount64;
        if (text == _shown && (text.Length == 0 || now - _shownAt < 700)) return;
        _shown = text;
        _shownAt = now;
        // A time limit, renewed while the game runs: no text stays behind over a host menu that stops it.
        if (text.Length == 0) ModHud.Hide(HudKey);
        else ModHud.Show(HudKey, text, HudSpot.Top, warning ? HudColor.Muted : HudColor.Normal, seconds: 1.5);
    }

    // The game's own variables, as the launcher uses them (BoxCounter, StartPauseMenu,
    // CheatManager). GameRegion gives the address for the disc in use, American or European.
    const uint RespawnCount = 0x800618A0u, GameState = 0x800618D0u;
    const uint GameOver = 0x200u, Continue = 0x300u, NewGem = 0x500u, Title = 0x600u;
    const uint NoLevelQueued = 0xFFFFFFFFu;
    const uint ObjState = 0x2Cu, ObjStateFlags = 0x120u, DeathScene = 0x4000u;

    static Scene ReadScene(IMemory m)
    {
        uint level = m.ReadU32(GameRegion.LevelIdAddr);
        uint state = m.ReadU32(GameRegion.GoolGlobal(GameState));
        uint crash = m.ReadU32(GameRegion.CrashPtrAddr);
        bool inLevel = IsLevel(level)
            && m.ReadU32(GameRegion.NextLevelIdAddr) == NoLevelQueued
            && m.ReadU32(GameRegion.PbakStateAddr) == 0                       // no demo
            && m.ReadU32(GameRegion.TitlePauseStateAddr) != 0xFFFFFFFFu       // no save screen
            && state is not (GameOver or Continue or NewGem or Title)
            && (crash & 0xFFE00003u) == 0x80000000u;
        if (!inLevel) return default;

        uint action = m.ReadU32(crash + ObjState);
        bool dead = (m.ReadU32(crash + ObjStateFlags) & DeathScene) != 0;
        // Dying, waiting for the hog to run, warping in or out.
        bool scene = action is (>= 22 and <= 31) or 35 or 40 or 41;
        // The launcher's own pause menu and Exit to Map press buttons themselves: leave them alone.
        bool paused = m.ReadU32(GameRegion.PausedAddr) != 0
            || ExitToMapInjector.MuteGameplay || ExitToMapInjector.Active;
        return new Scene(true, level, paused, !scene, dead, m.ReadU32(GameRegion.GoolGlobal(RespawnCount)));
    }

    static bool IsLevel(uint id) =>
        Catalog.Levels.TryGet(id, out var info) && info.Kind is LevelKind.Gameplay or LevelKind.Bonus;
}
