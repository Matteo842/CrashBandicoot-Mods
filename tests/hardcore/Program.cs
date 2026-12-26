using System.Reflection;
using System.Runtime.CompilerServices;
using RecompOne.Runtime;
using RecompOne.Runtime.Config;
using RecompOne.Runtime.Memory;
using RecompOne.Runtime.Modding;
using static HardcoreGame;

// Tests of the Hardcore mod without the game: rules on synthetic memory, files in a
// temporary folder. Exit code 0 = everything passed.
int failed = 0, passed = 0;
string root = Path.Combine(Path.GetTempPath(), "hardcore-tests-" + Environment.ProcessId);
AppPaths.SetRoot(root);

void Check(bool ok, string what)
{
    if (ok) passed++;
    else { failed++; Console.WriteLine("  FAILED: " + what); }
}
void Test(string name, Action body)
{
    Directory.CreateDirectory(root);
    if (Directory.Exists(AppPaths.ModsDir)) Directory.Delete(AppPaths.ModsDir, true);
    Console.WriteLine(name);
    body();
}
HardcoreSettings On() => new();
string Data(string file) => Path.Combine(ModData.Folder(HardcoreMod.Id), file);

Test("one life: the first death is the game's own game over", () =>
{
    var g = new FakeGame(On(), lives: 37);
    g.Enter(9);
    Check(g.LivesCrashSaw == 0, "Crash sees no lives left");
    Check(g.CrashLives == 37 && g.GlobalLives == 37, "the real lives are in memory between updates");
    g.Die();
    Check(g.R(GameStateAddr) == StateGameOver && g.Screen == ScreenGameOver, "game over");
    Check(g.Run.IsOver, "the run is over");
});

Test("the same death without the mod only costs a life", () =>
{
    var g = new FakeGame(On(), lives: 37, on: false);
    g.Enter(9);
    g.Die();
    Check(g.R(GameStateAddr) != StateGameOver && g.CrashLives == 36, "36 lives, no game over");
});

Test("lives come back after Continue, not after No", () =>
{
    var g = new FakeGame(On(), lives: 37);
    g.Enter(9); g.Die(); g.Continue();
    Check(g.GlobalLives == 37, $"37 lives on the map, got {g.GlobalLives}");
    g = new FakeGame(On(), lives: 2);
    g.Enter(9); g.Die(); g.Continue();
    Check(g.GlobalLives == 4, "never fewer than the game gives");
    g = new FakeGame(On(), lives: 37);
    g.Enter(9); g.Die(); g.NoContinue();
    Check(g.Mod.Owed == null, "nothing owed on the title screen");
    g.NewGame();
    Check(g.GlobalLives == 4, "a new game starts with its own lives");
});

Test("extra lives do not help the run, and are not lost", () =>
{
    var g = new FakeGame(On(), lives: 98);
    g.Enter(12);
    g.ExtraLife();
    Check(g.CrashLives == 99 && g.GlobalLives == 99, "counted for the player");
    g.ExtraLife();
    Check(g.CrashLives == 99, "99 at most");
    g.Frame();
    Check(g.LivesCrashSaw == 0, "Crash still sees none");
    g.Die();
    Check(g.R(GameStateAddr) == StateGameOver, "one death is still the end");
});

Test("a save made at any moment has the real lives", () =>
{
    var g = new FakeGame(On(), lives: 37);
    void Real(string when) => Check(g.LivesASaveWouldStore == 37 && g.GlobalLives == 37, when + $": {g.LivesASaveWouldStore}/{g.GlobalLives}");
    g.Enter(12); Real("in a level");
    g.EnterBonus(36); Real("in a bonus round");
    g.Finish(); Real("map after a bonus round");
    g.Enter(12); g.Finish(StateNewGem); Real("after a gem");
    g.Enter(18); g.LeaveWithPause(); Real("after leaving with the pause menu");
    g.Enter(10); g.Finish(); Real("after a boss");
});

Test("the bytes on the memory card do not change with the mod", () =>
{
    // The launcher's own save code, on a synthetic save block.
    var write = typeof(AppPaths).Assembly.GetType("RecompOne.Runtime.Host.CardLives")!
        .GetMethod("OnWrite", BindingFlags.Public | BindingFlags.Static)!.CreateDelegate<CardWrite>();
    ConfigManager.View.SaveLives = true;
    byte[] Card(bool mod, uint state)
    {
        var g = new FakeGame(On(), lives: 37, on: mod);
        g.Enter(12);
        g.Frame();
        g.W(GameStateAddr, state);
        var block = new byte[0x80];
        uint sum = 0x12345678u;
        for (int i = 0; i < block.Length; i++) { sum += i >= 0x7C ? 0u : block[i]; sum = sum << 3 | sum >> 29; }
        BitConverter.TryWriteBytes(block.AsSpan(0x7C), sum);
        write(g.M, "BASCUS-94900TEST", 0x200, block);
        return block;
    }
    foreach (uint state in new[] { 0u, 0x100u, StateContinue })
    {
        var with = Card(true, state);
        Check(with.AsSpan().SequenceEqual(Card(false, state)), $"same block, state {state:X}");
        Check(BitConverter.ToUInt32(with, 0x2C) == 37 * One, $"37 lives in it, state {state:X}");
    }
});

Test("masks: boxes are used up, nothing protects", () =>
{
    var g = new FakeGame(On());
    g.Enter(9);
    Check(g.BreakMaskBox(), "the box is used up");
    Check(!g.DoctorAlive, "no mask");
    Check(!g.Hit(), "a hit kills");
    g = new FakeGame(On(), on: false);
    g.Enter(9); g.BreakMaskBox();
    Check(g.DoctorAlive && g.Hit(), "without the mod the mask saves Crash");
});

Test("masks: one brought along or given by a boss is sent away", () =>
{
    var g = new FakeGame(On());
    g.W(HealthAddr, One);
    g.Enter(9);
    Check(!g.DoctorAlive && g.MaskKills == 1, "brought along");
    g.LeaveWithPause();
    g.Enter(10);
    Check(!g.DoctorAlive && g.MaskKills == 2, "Papu Papu's");
    Check(!g.Hit(), "a hit kills");
});

Test("masks: in the dark levels they are the lamp, and protect nothing", () =>
{
    var g = new FakeGame(On());
    g.Enter(40);
    g.BreakMaskBox(); g.Frame();
    Check(g.DoctorAlive, "the light stays");
    Check(!g.Hit() && g.DoctorAlive, "a hit kills");
    Check(g.IronBox(), "a falling box hits Crash");
});

Test("bonus rounds and the demo are left alone", () =>
{
    var g = new FakeGame(On(), lives: 7);
    g.Enter(12); g.EnterBonus(36);
    g.Frame();
    Check(g.LivesCrashSaw == 7, "Crash sees his lives in a bonus round");
    g.BreakMaskBox();
    Check(g.DoctorAlive, "masks work there");
    g.Die();
    Check(g.BonusDeaths == 1 && !g.Run.IsOver, "a death there ends nothing");
    g = new FakeGame(On(), lives: 7);
    g.W(DemoAddr, 2);
    g.Enter(12);
    g.Frame();
    Check(g.LivesCrashSaw == 7 && !g.Run.Valid, "the demo is not a run");
    Check(!ModHud.Lines().Any(l => l.Key.StartsWith(HardcoreMod.Id + ".run")), "no text over the demo");
});

Test("levels are counted once each, only when finished", () =>
{
    var g = new FakeGame(On());
    g.Enter(9); g.Finish();
    Check(g.Run.Levels == 1 && g.Run.Valid, "finished");
    g.Enter(12); g.LeaveWithPause();
    Check(g.Run.Levels == 1, "left with the pause menu");
    g.Enter(9); g.Finish();
    Check(g.Run.Levels == 1, "the same level again");
    g.Enter(12); g.Finish(StateNewGem);
    Check(g.Run.Levels == 2, "finished with the box screen");
    g.Enter(31); g.BeatCortex();
    Check(g.Run.Levels == 3, "Cortex");
    Check(ModHud.Lines().All(l => l.Text != "HARDCORE: 3 LEVELS"), "no text over the ending");
});

Test("records: best run, new run after a game over, closing the game", () =>
{
    var g = new FakeGame(On());
    g.Enter(9); g.Finish(); g.Enter(12); g.Finish(); g.Enter(18); g.Die();
    Check(g.Run.IsOver && g.Run.Best == 2, "best is 2");
    Check(ModHud.Lines().Any(l => l.Text == "HARDCORE OVER: 2 LEVELS - NEW BEST"), "the result is on screen");
    g.Continue();
    Check(ModHud.Lines().Any(l => l.Text == "BEST RUN: 2 LEVELS"), "and the best run");
    g.Enter(9);
    Check(g.Run.Valid && g.Run.Levels == 0, "a new run");
    g.Finish(); g.Enter(12); g.Die();
    Check(g.Run.Best == 2, "a shorter run changes nothing");
    g.Continue();
    foreach (uint level in new uint[] { 9, 12, 18 }) { g.Enter(level); g.Finish(); }
    // The game is closed here.
    Check(new HardcoreRun(On()).Best == 3, "closed in the middle: the levels count");
    Check(!File.ReadAllText(Data("records.json")).Contains("currentLevels"), "and only once");
});

Test("not valid: save state, warp, cheats", () =>
{
    void Spoiled(string what, Action<FakeGame> how)
    {
        if (Directory.Exists(AppPaths.ModsDir)) Directory.Delete(AppPaths.ModsDir, true);
        var g = new FakeGame(On(), lives: 5);
        g.Enter(9); g.Finish(); g.Enter(12);
        Check(g.Run.Valid, what + ": valid before");
        how(g);
        g.Frame(); g.Frame();
        Check(!g.Run.Valid, what + ": not valid after");
        g.Die();
        Check(g.Run.Best == 0 && new HardcoreRun(On()).Best == 0, what + ": no record");
        g.Continue();
        g.Enter(9);
        Check(what == "cheat" || g.Run.Valid, what + ": the next run is fine");
    }
    Spoiled("cheat", g => g.Cheat = "CHEATS");
    Spoiled("warp", g => g.Warp(20));
    Spoiled("99 lives", g => { g.PokeCrash(ObjLives, MaxLives); g.W(LivesAddr, MaxLives); });
    Spoiled("99 fruit", g => g.PokeCrash(ObjFruit, MaxLives));
    Spoiled("all gems", g => g.W(GemPoolAddr, 0x2FBDF7BE));
    byte[]? old = null;
    Spoiled("save state", g => { old = g.SaveState(); for (int i = 0; i < 50; i++) g.Frame(); g.LoadState(old); });
    Spoiled("save state of another day", g => { g.W(VBlankAddr, 900_000); });
});

Test("a save state made in a run has the real lives, and works without the mod", () =>
{
    var g = new FakeGame(On(), lives: 37);
    g.Enter(12);
    var state = g.SaveState();
    var plain = new FakeGame(On(), lives: 4, on: false);
    plain.LoadState(state);
    plain.Die();
    Check(plain.CrashLives == 36 && plain.R(GameStateAddr) != StateGameOver, "36 lives, no game over");
});

Test("a slow level load is not a save state", () =>
{
    var g = new FakeGame(On());
    g.Enter(9);
    g.W(VBlankAddr, g.R(VBlankAddr) + 290);
    g.Frame();
    Check(g.Run.Valid, "still valid");
});

Test("each rule can be turned off", () =>
{
    var g = new FakeGame(new HardcoreSettings { OneLife = false }, lives: 5);
    g.Enter(9); g.Finish(); g.Enter(12);
    Check(g.LivesCrashSaw == 5, "all the lives");
    g.Die();
    Check(g.CrashLives == 4 && g.Run.Valid, "a death costs one");
    Check(!g.Hit(), "still no mask");
    g.LeaveWithPause(); g.W(TitleStateAddr, ScreenTitle); g.Frame();
    Check(g.Run.Best == 0, "no record with half the rules");
    g = new FakeGame(new HardcoreSettings { NoMask = false });
    g.Enter(9); g.BreakMaskBox();
    Check(g.DoctorAlive && g.Hit(), "masks work");
    HardcoreText.Hide();
    g = new FakeGame(new HardcoreSettings { ShowText = false });
    g.Enter(9);
    Check(!ModHud.Lines().Any(l => l.Key == HardcoreMod.Id + ".run"), "no text");
});

Test("files: defaults, reading, broken ones kept aside", () =>
{
    var s = HardcoreFiles.LoadSettings();
    Check(s.OneLife && s.NoMask && s.ShowText && File.Exists(Data("settings.json")), "defaults written");
    File.WriteAllText(Data("settings.json"), "{ \"oneLife\": false, // mine\n \"showText\": false, }");
    s = HardcoreFiles.LoadSettings();
    Check(!s.OneLife && s.NoMask && !s.ShowText, "read, a missing one is on");
    foreach (var bad in new[] { "{ \"oneLife\": fal", "[]", "{ \"noMask\": \"yes\" }", "" })
    {
        int before = Directory.GetFiles(ModData.Folder(HardcoreMod.Id), "settings.json.broken-*").Length;
        File.WriteAllText(Data("settings.json"), bad);
        s = HardcoreFiles.LoadSettings();
        Check(s.OneLife && s.NoMask && s.ShowText, $"defaults for '{bad}'");
        Check(File.ReadAllText(Data($"settings.json.broken-{before + 1}")) == bad, $"'{bad}' kept");
    }
    File.WriteAllText(Data("records.json"), "{ \"bestLevels\": -3 }");
    Check(HardcoreFiles.LoadRecords().Best == 0 && File.Exists(Data("records.json.broken-1")), "broken records kept");
    File.WriteAllText(Data("records.json"), "{ \"bestLevels\": 12 }");
    Check(HardcoreFiles.LoadRecords().Best == 12, "records read");
    File.WriteAllText(Data("records.json"), "garbage");
    using (File.Open(Data("records.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
    {
        var r = HardcoreFiles.LoadRecords();
        r.Best = 1;
        HardcoreFiles.Save(r);
    }
    if (OperatingSystem.IsWindows()) // elsewhere an open file can be moved
        Check(File.ReadAllText(Data("records.json")) == "garbage", "a file that cannot be moved is not written over");
});

Test("the game's own compiler accepts the mod", () =>
{
    var sources = Directory.GetFiles(SourceFolder(), "*.cs").Select(p => (p, File.ReadAllText(p))).ToList();
    Check(sources.Count >= 5 && ModCompiler.Compile(HardcoreMod.Id, sources) != null, "compiled");
});

Directory.Delete(root, true);
Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;

static string SourceFolder([CallerFilePath] string here = "") =>
    Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "hardcore");

delegate void CardWrite(IMemory m, string name, int pos, Span<byte> data);
