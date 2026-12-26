using System.IO;
using SpeedrunTimer;

int failed = 0, passed = 0;

void Check(string what, bool ok)
{
    if (ok) { passed++; return; }
    failed++;
    Console.WriteLine($"FAIL  {what}");
}

void Same<T>(string what, T got, T want) => Check($"{what}: got {got}, want {want}", Equals(got, want));

const uint Beach = 9, Jungle = 12, Map = 25, LevelEnd = 45, Tawna = 36;

// ---- The clock at several frame rates ----
foreach (int fps in (int[])[30, 60, 75, 144, 240])
{
    var g = new Game(fps);
    g.EnterFromMap(Beach);
    Same($"{fps}: ready before Crash can move", g.Run.State, RunState.Ready);
    Same($"{fps}: no time before the start", g.Run.GameMs, 0L);
    g.Crash = CrashPhase.Playable;
    g.Step();
    Same($"{fps}: running", g.Run.State, RunState.Running);
    g.Play(63.25);
    g.Crash = CrashPhase.Exiting;
    g.Step();
    Same($"{fps}: finished", g.Run.State, RunState.Finished);
    Check($"{fps}: 63.25 s measured as {g.Run.GameMs} ms", Math.Abs(g.Run.GameMs - 63250) <= 35);
    Check($"{fps}: ranked", g.Run.Unranked == null);
    long final = g.Run.GameMs;
    g.Play(2);
    Same($"{fps}: the final time stands", g.Run.GameMs, final);
    g.Load(LevelEnd, LevelType.Other);
    Same($"{fps}: over after the level end screen", g.Run.State, RunState.None);
    Same($"{fps}: one start, one finish, no cancel", string.Join(' ', g.Events), "Started Finished");
}

// ---- European disc: 20 ticks per vblank at 50 Hz ----
{
    var g = new Game(25, pal: true);
    g.Start(Beach);
    g.Play(30);
    Check($"PAL: 30 s measured as {g.Run.GameMs} ms", Math.Abs(g.Run.GameMs - 30000) <= 45);
}

// ---- Pause: game time stands still, real time does not ----
foreach (int fps in (int[])[30, 144])
{
    var g = new Game(fps);
    g.Start(Beach);
    g.Play(10);
    for (int i = 0; i < 5; i++) { g.Pause(20); g.Play(1); }
    Check($"{fps}: pauses not counted ({g.Run.GameMs} ms)", Math.Abs(g.Run.GameMs - 15000) <= 35);
    Check($"{fps}: real time has them ({g.Run.RealMs} ms)", Math.Abs(g.Run.RealMs - 115000) <= 100);
    Same($"{fps}: still running", g.Run.State, RunState.Running);
}

// ---- A stall of the PC adds at most what the game itself moves ----
{
    var g = new Game(60);
    g.Start(Beach);
    g.Real += 3;
    g.Ticks += 3 * 1020;
    g.Sample();
    Same("stall: 0.1 s at most", g.Run.GameMs, 100L);
    Same("stall: run goes on", g.Run.State, RunState.Running);
}

// ---- Deaths ----
{
    var g = new Game(60);
    g.Start(Beach);
    g.Play(5);
    g.Crash = CrashPhase.Unknown; g.Play(3);
    g.Crash = CrashPhase.Entering; g.Play(2);
    g.Crash = CrashPhase.Playable; g.Play(5);
    Check($"death: clock runs on ({g.Run.GameMs} ms)", Math.Abs(g.Run.GameMs - 15000) <= 35);
    g.GameOver = true; g.Step();
    Same("game over cancels", (g.Run.State, g.Run.CancelReason), (RunState.None, "game over"));
}

// ---- Bonus round: played time counts, loading and save screen do not ----
{
    var g = new Game(60);
    g.Start(Beach);
    g.Play(10);
    g.Load(Tawna, LevelType.Bonus, seconds: 4);
    Same("bonus: run goes on", g.Run.State, RunState.Running);
    g.Crash = CrashPhase.Exiting; g.Play(20);
    Same("bonus: its exit is not the level's", g.Run.State, RunState.Running);
    g.SaveScreen = true; g.Play(30); g.SaveScreen = false;
    g.Load(Beach, LevelType.Level, seconds: 4, crash: CrashPhase.Exiting);
    Same("bonus: the Crash who left it, still in memory, does not end the level", g.Run.State, RunState.Running);
    g.Crash = CrashPhase.Entering; g.Play(1);
    g.Crash = CrashPhase.Playable; g.Play(10);
    Check($"bonus: 41 s ({g.Run.GameMs} ms)", Math.Abs(g.Run.GameMs - 41000) <= 80);
    g.Crash = CrashPhase.Exiting; g.Step();
    Check("bonus: ranked finish", g.Run is { State: RunState.Finished, Unranked: null });

    g = new Game(60);
    g.Start(Beach);
    g.Load(Tawna, LevelType.Bonus);
    g.Load(Map, LevelType.Map);
    Same("bonus, then the map: cancelled", g.Run.State, RunState.None);
    g.Load(Tawna, LevelType.Bonus);
    Same("bonus without a level: no run", g.Run.State, RunState.None);
}

// ---- Leaving, demo, stale Crash ----
{
    var g = new Game(60);
    g.Start(Beach); g.Play(3);
    g.Load(Map, LevelType.Map);
    Same("map cancels", (g.Run.State, g.Run.CancelReason), (RunState.None, "left the level"));
    g.EnterFromMap(Jungle);
    Check("a new run after it", g.Run is { State: RunState.Ready, Level: Jungle, Unranked: null, GameMs: 0 });

    g = new Game(60);
    g.Load(Map, LevelType.Map);
    g.Demo = true;
    g.Load(Beach, LevelType.Level); g.Crash = CrashPhase.Entering; g.Step(); g.Crash = CrashPhase.Playable; g.Play(5);
    Same("demo: no run", g.Run.State, RunState.None);
    g.Demo = false; g.Play(1);
    Same("demo ends in the level: still no run", g.Run.State, RunState.None);

    g = new Game(60);
    g.Load(Map, LevelType.Map);
    g.Load(Beach, LevelType.Level);
    g.Crash = CrashPhase.Playable; g.Play(1);
    Same("last level's Crash does not start the clock", g.Run.State, RunState.Ready);

    g = new Game(60);
    g.Crash = CrashPhase.Playable;
    g.Load(Beach, LevelType.Level);
    Same("no map before: not ranked", g.Run.Unranked, RunTracker.NotFromMapReason);
}

// ---- Save states ----
foreach (int fps in (int[])[30, 144])
{
    var g = new Game(fps);
    g.Start(Beach); g.Play(5);
    uint saved = g.Ticks;
    g.Play(10);
    g.Ticks = saved; g.Step();
    Same($"{fps}: older state cancels", (g.Run.State, g.Run.CancelReason), (RunState.None, "save state loaded"));
    g.Crash = CrashPhase.Entering; g.Play(1); g.Crash = CrashPhase.Playable; g.Play(5);
    g.Crash = CrashPhase.Exiting; g.Step();
    Same($"{fps}: no finish after it", g.Run.State, RunState.None);
    g.EnterFromMap(Beach);
    Check($"{fps}: next entry counts again", g.Run is { State: RunState.Ready, Unranked: null });

    g = new Game(fps);
    g.Start(Beach); g.Play(5);
    g.Ticks += 500_000; g.Step();
    Same($"{fps}: state of a longer session cancels", g.Run.State, RunState.None);

    g = new Game(fps);
    g.Start(Beach); g.Play(20);
    saved = g.Ticks - 8000;
    g.Paused = true; g.Play(3);
    g.Paused = false; g.Ticks = saved; g.Step();
    Same($"{fps}: state loaded from the pause menu cancels", g.Run.State, RunState.None);

    // On the map: load a state made at the start of a level.
    g = new Game(fps);
    g.Load(Map, LevelType.Map); g.Play(60);
    g.Ticks -= 20_000; g.Level = Beach; g.Type = LevelType.Level; g.Crash = CrashPhase.Entering; g.Step();
    g.Crash = CrashPhase.Playable; g.Play(1);
    Same($"{fps}: state of a level loaded on the map: no run", g.Run.State, RunState.None);
}

// ---- Dev Menu warp ----
{
    var g = new Game(60);
    g.Load(Map, LevelType.Map);
    g.WarpPending = true; g.Step(); g.WarpPending = false;
    g.LoadQueued = true; g.Step(); g.LoadQueued = false;
    g.Load(Beach, LevelType.Level);
    Same("warp from the map: not ranked", g.Run.Unranked, RunTracker.WarpReason);
    g.Crash = CrashPhase.Entering; g.Step(); g.Crash = CrashPhase.Playable; g.Play(2);
    Same("warp: the clock runs", g.Run.State, RunState.Running);

    g.WarpPending = true; g.Step(); g.WarpPending = false;
    Same("warp out of a run cancels it", g.Run.State, RunState.None);
    g.LoadQueued = true; g.Step();
    Same("warp: nothing before the level loads", g.Run.State, RunState.None);
    g.LoadQueued = false; g.Crash = CrashPhase.Unknown; g.Step();
    Check("warp to the same level: a new run from zero", g.Run is { State: RunState.Ready, GameMs: 0 });

    g = new Game(60);
    g.Start(Beach); g.Play(5);
    g.LoadQueued = g.ReloadQueued = true; g.Step(); g.LoadQueued = g.ReloadQueued = false; g.Step();
    Same("reload without a visible warp", (g.Run.State, g.Run.Unranked), (RunState.Ready, RunTracker.WarpReason));

    g = new Game(60);
    g.Load(Map, LevelType.Map);
    g.Warped = true;
    g.Load(Beach, LevelType.Level);
    Same("warp seen only by its level", g.Run.Unranked, RunTracker.WarpReason);
}

// ---- Cheats and mods ----
{
    var g = new Game(60);
    g.Start(Beach); g.Play(2);
    g.Unfair = "CHEATS"; g.Step(); g.Unfair = null; g.Play(2);
    g.Crash = CrashPhase.Exiting; g.Step();
    Check("a cheat for one moment is enough", g.Run is { State: RunState.Finished, Unranked: "CHEATS" });
    g.EnterFromMap(Beach);
    Check("the next run is clean", g.Run.Unranked == null);
}

// ---- Records ----
{
    var dir = Directory.CreateTempSubdirectory("speedrun-timer-test-").FullName;
    var logs = new List<string>();
    bool Write(string name, string text) { File.WriteAllText(Path.Combine(dir, name), text); return true; }
    RecordBook Book() => new(new DataFile(dir, RecordBook.FileName, Write, logs.Add));
    LevelRecord Rec(uint level, long ms, string region = "NTSC-U") => new(level, "N. Sanity Beach", region, ms, ms + 5, "2026-12-24 10:00");
    string records = Path.Combine(dir, RecordBook.FileName);

    var book = Book();
    Check("first finish is a record", book.Offer(Rec(Beach, 60000), out var old) && old == null);
    Check("slower is not", !book.Offer(Rec(Beach, 60010), out old) && old!.GameMs == 60000);
    Check("equal is not", !book.Offer(Rec(Beach, 60000), out _));
    Check("faster is", book.Offer(Rec(Beach, 59000), out old) && old!.GameMs == 60000);
    Check("another region is separate", book.Offer(Rec(Beach, 70000, "PAL"), out old) && old == null);
    Check("another level is separate", book.Offer(Rec(Jungle, 80000), out _));
    Check("saved", book.Save());
    book = Book();
    Same("read back", (book.Count, book.Best(Beach, "NTSC-U"), book.Best(Beach, "PAL")!.GameMs),
        (3, Rec(Beach, 59000), 70000L));
    Same("nothing to say", logs.Count, 0);

    string[] broken =
    [
        "", "{", "[]", "null", "{}", "{\"version\":2,\"records\":[]}", "{\"version\":1,\"records\":{}}",
        "{\"version\":1,\"records\":[5]}", "{\"version\":1,\"records\":[{\"level\":9,\"region\":\"PAL\",\"gameMs\":\"x\"}]}",
        "{\"version\":1,\"records\":[{\"level\":-9,\"region\":\"PAL\",\"gameMs\":5}]}",
        "{\"version\":1,\"version\":1,\"records\":[]}",
        "{\"version\":1,\"records\":[{\"level\":9,\"region\":\"PAL\",\"gameMs\":5},{\"level\":9,\"region\":\"PAL\",\"gameMs\":6}]}",
    ];
    foreach (var text in broken)
    {
        foreach (var f in Directory.GetFiles(dir)) File.Delete(f);
        File.WriteAllText(records, text);
        logs.Clear();
        book = Book();
        var aside = Directory.GetFiles(dir, "records.broken-*.json");
        Check($"broken file kept aside: {text}",
            book.Count == 0 && logs.Count == 1 && aside.Length == 1 && File.ReadAllText(aside[0]) == text && !File.Exists(records));
        book.Offer(Rec(Beach, 1000), out _);
        Check($"a new file after it: {text}", book.Save() && Book().Count == 1);
    }

    File.WriteAllText(records, "keep me");
    using (new FileStream(records, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
    {
        book = Book();
        book.Offer(Rec(Beach, 1000), out _);
        Check("a locked file is not written over", !book.Save());
    }
    Same("and is still there", File.ReadAllText(records), "keep me");

    // Settings
    DataFile Settings() => new(dir, TimerSettings.FileName, Write, logs.Add);
    string settings = Path.Combine(dir, TimerSettings.FileName);
    Same("default settings", TimerSettings.Load(Settings()), new TimerSettings());
    Check("a settings file is made", File.Exists(settings));
    Same("and reads the same", TimerSettings.Load(Settings()), new TimerSettings());
    File.WriteAllText(settings, "{ \"showBest\": false, /* tenths */ \"decimals\": 1, }");
    Same("own settings", TimerSettings.Load(Settings()), new TimerSettings(ShowBest: false, Decimals: 1));
    File.WriteAllText(settings, "{ \"showBest\": \"maybe\" }");
    Same("broken settings: defaults", TimerSettings.Load(Settings()), new TimerSettings());
    Same("and kept aside", Directory.GetFiles(dir, "settings.broken-*.json").Length, 1);
    Directory.Delete(dir, true);
}

// ---- Text ----
Same("time", TimeText.Time(83456, 2), "1:23.45");
Same("tenths are cut", TimeText.Time(83999, 1), "1:23.9");
Same("zero", TimeText.Time(0, 2), "0:00.00");
Same("an hour", TimeText.Time(3723040, 2), "1:02:03.04");
Same("faster", TimeText.Difference(58800, 60000, 2), "-1.20");
Same("slower by a minute", TimeText.Difference(125000, 60000, 1), "+1:05.0");
Same("faster by less than shown", TimeText.Difference(59001, 59009, 2), "-0.00");

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

/// <summary>A pretend game: the same clock rules as the real one, at a chosen frame rate.</summary>
sealed class Game(int fps, bool pal = false)
{
    public readonly RunTracker Run = new(pal ? 1000 : 1020);
    public readonly List<RunEvent> Events = [];
    public uint Level = 25, Ticks = 5000;
    public LevelType Type = LevelType.Other;
    public CrashPhase Crash;
    public double Real = 100;
    public bool Paused, SaveScreen, Demo, GameOver, WarpPending, ReloadQueued, Warped, LoadQueued;
    public string? Unfair;
    double _fraction;
    bool _wasPaused;
    uint _pausedAt;

    // 30 FPS and PAL: a sample per vblank, whole vblank steps. Above: a sample per frame.
    double Rate => pal ? 50 : fps <= 30 ? 60 : fps;

    /// <summary>One vblank (or frame) of game.</summary>
    public void Step()
    {
        // The game's own pause: the clock runs on, then goes back to the press.
        if (Paused && !_wasPaused) _pausedAt = Ticks;
        if (!Paused && _wasPaused && Ticks > _pausedAt) Ticks = _pausedAt;
        _wasPaused = Paused;
        Real += 1 / Rate;
        _fraction += (pal ? 1000 : 1020) / Rate;
        uint whole = (uint)_fraction;
        _fraction -= whole;
        Ticks += whole;
        Sample();
    }

    public void Sample()
    {
        var e = Run.Update(new Sample
        {
            Level = Level, Type = Type, Crash = Crash, Ticks = Ticks, Real = Real, Paused = Paused,
            SaveScreen = SaveScreen, Demo = Demo, GameOver = GameOver, WarpPending = WarpPending,
            ReloadQueued = ReloadQueued, Warped = Warped, LoadQueued = LoadQueued, Unfair = Unfair,
        });
        if (e != RunEvent.None) Events.Add(e);
    }

    public void Play(double seconds) { for (int i = (int)Math.Round(seconds * Rate); i > 0; i--) Step(); }

    public void Pause(double seconds) { Paused = true; Play(seconds); Paused = false; }

    public void Load(uint level, LevelType type, double seconds = 1, CrashPhase crash = CrashPhase.Unknown)
    {
        (Level, Type) = (0, LevelType.Loading);
        Play(seconds);
        (Level, Type, Crash, GameOver) = (level, type, crash, false);
        Step();
    }

    public void EnterFromMap(uint level)
    {
        Load(25, LevelType.Map);
        Load(level, LevelType.Level);
        Crash = CrashPhase.Entering;
        Play(1.5);
    }

    public void Start(uint level)
    {
        EnterFromMap(level);
        Crash = CrashPhase.Playable;
        Step();
    }
}
