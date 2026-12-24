using System.Diagnostics;
using System.Reflection;
using RecompOne.Runtime.Catalogs;
using RecompOne.Runtime.Host;
using RecompOne.Runtime.Host.Cheats;
using RecompOne.Runtime.Memory;
using RecompOne.Runtime.Modding;

namespace SpeedrunTimer;

/// <summary>Reads the game's memory into a <see cref="Sample"/>. Never writes it.</summary>
sealed class GameReader
{
    // GOOL globals; GameRegion maps them on the European disc.
    static readonly uint GameStateAddr = GameRegion.GoolGlobal(0x800618D0u);
    const uint StateGameOver = 0x200;

    // Crash's object.
    const uint ObjGlobal = 0x20, ObjExternal = 0x24, ObjState = 0x2C, ObjStatusB = 0xCC, ObjStateFlags = 0x120;
    const uint EntryItem0 = 0x10;
    const uint TypeCrash = 0;
    const uint OnHog = 0x4;        // statusb: follows the path, only on the hog
    const uint FlagScene = 0x8000; // state flag of the warp in and the opening scene
    const uint FlagExit = 0x20;

    // Crash's states 0 to 34 are the same on every disc; the hog states after them are not.
    const uint StateSpawn = 0, StateForceFall = 12, StateSpinAirEnd = 20, StateDuck = 30, StateWarpOut = 32,
        StateIntro = 34;
    const uint NoState = uint.MaxValue;

    // The level a Dev Menu warp loaded. Private in the launcher: without it, WarpPending still tells.
    static readonly FieldInfo? WarpLevel =
        typeof(CheatManager).GetField("_warpLoadLid", BindingFlags.Static | BindingFlags.NonPublic);

    uint _level;
    uint _hogSpawn = NoState;

    public Sample Read(IMemory m)
    {
        uint level = m.ReadU32(Catalog.LevelIdAddr);
        if (level != _level)
        {
            _level = level;
            _hogSpawn = NoState;
        }
        var type = TypeOf(level);
        uint next = m.ReadU32(GameRegion.NextLevelIdAddr);
        return new Sample
        {
            Level = level,
            Type = type,
            Crash = type == LevelType.Level ? ReadCrash(m) : CrashPhase.Unknown,
            Ticks = m.ReadU32(GameRegion.TicksElapsedAddr),
            Real = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency,
            Paused = m.ReadU32(GameRegion.PausedAddr) != 0,
            SaveScreen = m.ReadU32(GameRegion.TitlePauseStateAddr) == uint.MaxValue,
            Demo = m.ReadU32(GameRegion.PbakStateAddr) != 0,
            GameOver = m.ReadU32(GameStateAddr) == StateGameOver,
            LoadQueued = next != uint.MaxValue,
            WarpPending = CheatManager.WarpPending,
            ReloadQueued = type == LevelType.Level && next == level,
            Warped = type == LevelType.Level && WarpLevel?.GetValue(null) is uint warped && warped == level,
            Unfair = Unfair(),
        };
    }

    static LevelType TypeOf(uint level) =>
        level == 0 || !Catalog.Levels.TryGet(level, out var info) ? LevelType.Loading : info.Kind switch
        {
            LevelKind.Gameplay => LevelType.Level,
            LevelKind.Bonus => LevelType.Bonus,
            LevelKind.TitleMap or LevelKind.Cinema => LevelType.Map,
            _ => LevelType.Other,
        };

    CrashPhase ReadCrash(IMemory m)
    {
        uint crash = m.ReadU32(GameRegion.CrashPtrAddr);
        // Right after a load the pointer can still show the last level's object.
        if (!IsPointer(crash) || !IsCrash(m, crash)) return CrashPhase.Unknown;

        uint state = m.ReadU32(crash + ObjState);
        uint flags = m.ReadU32(crash + ObjStateFlags);
        if (state == StateWarpOut && (flags & FlagExit) != 0) return CrashPhase.Exiting;
        if (state is StateSpawn or StateForceFall || (flags & FlagScene) != 0) return CrashPhase.Entering;
        if (state is <= StateSpinAirEnd or StateDuck) return CrashPhase.Playable;
        if (state > StateIntro && (m.ReadU32(crash + ObjStatusB) & OnHog) != 0)
        {
            // The first hog state of a level is Crash getting on it; the player rides from the next.
            if (_hogSpawn == NoState) _hogSpawn = state;
            return state == _hogSpawn ? CrashPhase.Entering : CrashPhase.Playable;
        }
        return CrashPhase.Unknown;
    }

    static bool IsCrash(IMemory m, uint obj)
    {
        uint entry = m.ReadU32(obj + ObjGlobal);
        if (!IsPointer(entry)) entry = m.ReadU32(obj + ObjExternal);
        if (!IsPointer(entry)) return false;
        uint header = m.ReadU32(entry + EntryItem0);
        return IsPointer(header) && m.ReadU32(header) == TypeCrash;
    }

    static bool IsPointer(uint p) => (p & 0xFF000000u) == 0x80000000u;

    /// <summary>Cheats or mods that make the level easier or harder.</summary>
    static string? Unfair()
    {
        if (CheatConfig.GodMode || CheatConfig.Fly || CheatConfig.InfiniteLives || CheatConfig.InfiniteWumpa
            || CheatConfig.LevelSelect)
            return "CHEATS";
        return GameplayMod.Value;
    }

    // Mods load once, before the first vblank.
    static readonly Lazy<string?> GameplayMod = new(() =>
        ModLoader.LoadedMods.FirstOrDefault(x => x.Id != SpeedrunTimerMod.Id
            && x.ResolvedCategory is not ("qol" or "textures" or "audio" or "tools" or "assets" or "stub")) is { } mod
            ? $"MOD {mod.Name.ToUpperInvariant()}" : null);
}
