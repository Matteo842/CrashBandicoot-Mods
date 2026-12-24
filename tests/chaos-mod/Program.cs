int passed = 0, failed = 0;
void Check(bool ok, string what)
{
    if (ok) { passed++; return; }
    failed++;
    Console.WriteLine("FAILED: " + what);
}

const uint Beach = 9, HogWild = 17;
Scene play = new(true, Beach, false, true, false, 0);

ChaosSettings Settings(string json) => ChaosSettings.Parse(json);
string Only(string key, string more = "") =>
    "{ \"seed\": 1, " + more + " \"effects\": {" + string.Join(",", EffectInfo.All.Select(e => $"\"{e.Key}\": {(e.Key == key ? "true" : "false")}")) + "} }";

// ---- settings
{
    var d = Settings(ChaosSettings.DefaultText());
    Check(d.FileOk && d.Messages.Count == 0 && d.Enabled.Count == 8 && d.EverySecondsMin == 20 && d.EverySecondsMax == 30
        && d.EffectSeconds == 8 && d.ShowText && d.Seed == null, "the default file gives the defaults");
    Check(EffectInfo.All.All(e => ChaosSettings.DefaultText().Contains($"\"{e.Key}\": true")), "the default file lists every effect");

    foreach (var bad in new[] { "", "{", "[]", "{\"showText\": 1}", "{\"effects\": []}", "{\"seed\": 1.5}", "{\"everySecondsMin\": \"20\"}", "{\"effectSeconds\": 50, \"noJump\"" })
    {
        var s = Settings(bad);
        Check(!s.FileOk && s.Messages.Count == 1 && s.Enabled.Count == 8 && s.EffectSeconds == 8, $"broken file gives defaults and one message: {bad}");
    }
    var o = Settings("""{ "everySecondsMin": 1, "everySecondsMax": 9999, "effectSeconds": 5, "showText": false, "effects": { "noSpin": false, "wat": true }, "x": 1, } // end""");
    Check(o.FileOk && o.EverySecondsMin == 5 && o.EverySecondsMax == 600 && o.EffectSeconds == 5 && !o.ShowText
        && !o.Enabled.Contains(Effect.NoSpin) && o.Enabled.Count == 7 && o.Messages.Count == 4, "limits, unknown names, comments");
    var x = Settings("""{ "everySecondsMin": 40, "everySecondsMax": 10 }""");
    Check(x.EverySecondsMin == 10 && x.EverySecondsMax == 40 && x.Messages.Count == 1, "minimum over maximum");
}

// ---- timing, the same at every frame rate
(List<(double At, string Text)> Log, ChaosEngine Engine) Run(string json, double fps, double seconds, Scene scene)
{
    var log = new List<(double, string)>();
    double t = 0;
    var e = new ChaosEngine(Settings(json), s => log.Add((t, s)));
    for (int i = 0; i < seconds * fps; i++) { t = i / fps; e.Step(1 / fps, scene, 0); }
    return (log, e);
}
foreach (double fps in new[] { 25.0, 30, 60, 144, 240 })
{
    var log = Run("""{ "seed": 7 }""", fps, 3600, play).Log;
    var starts = log.Where(l => l.Text.StartsWith("start")).ToList();
    var ends = log.Where(l => l.Text.StartsWith("end")).ToList();
    var gaps = starts.Zip(starts.Skip(1), (a, b) => b.At - a.At).ToList();
    Check(starts.Count is > 120 and < 181, $"{fps} fps: effects in an hour: {starts.Count}");
    Check(starts[0].At is > 19.9 and < 30.2 && gaps.All(g => g is > 19.9 and < 30.2), $"{fps} fps: 20 to 30 s apart");
    Check(starts.Zip(ends).All(p => Math.Abs(p.Second.At - p.First.At - (p.First.Text.Contains("noJump") ? 2.5 : 8)) < 0.1), $"{fps} fps: durations");
    var names = starts.Select(s => s.Text.Split(' ', ',')[1]).ToList();
    Check(names.Zip(names.Skip(1)).All(p => p.First != p.Second), $"{fps} fps: never the same twice in a row");
    Check(names.Distinct().Count() == 8, $"{fps} fps: all effects come up");
}
Check(Run("""{ "seed": 5 }""", 60, 600, play).Log.SequenceEqual(Run("""{ "seed": 5 }""", 60, 600, play).Log), "same seed, same run");
Check(!Run("""{ "seed": 5 }""", 60, 600, play).Log.SequenceEqual(Run("""{ "seed": 6 }""", 60, 600, play).Log), "other seed, other run");
Check(!Run("{}", 60, 600, play).Log.SequenceEqual(Run("{}", 60, 600, play).Log), "no seed, always different");
Check(!Run("""{ "seed": 7 }""", 30, 7200, play with { Level = HogWild }).Log.Any(l => l.Text.Contains("noJump")), "no jump block on a hog");
Check(Run(Only("noJump"), 30, 600, play with { Level = HogWild }).Log.Count == 0, "nothing possible, nothing happens");
Check(Run(Only("none"), 30, 600, play).Log.Count == 0, "every effect off");
Check(Run(Only("noSpin"), 30, 100, play).Log.Count(l => l.Text.StartsWith("start")) >= 3, "a single effect may repeat");
Check(Run("""{ "seed": 1, "everySecondsMin": 5, "everySecondsMax": 5, "effectSeconds": 20 }""", 30, 300, play).Log is { Count: > 10 } l2
    && l2.Zip(l2.Skip(1)).All(p => p.First.Text.StartsWith("start") != p.Second.Text.StartsWith("start")), "long effects never overlap");

// ---- one engine, driven by hand
const double Dt = 1 / 60.0;
List<string> said = [];
ChaosEngine Fresh(string json) { said = []; return new ChaosEngine(Settings(json), said.Add); }
void UntilWarning(ChaosEngine e, ushort held = 0) { for (int i = 0; i < 60 * 60 && e.Next == Effect.None; i++) e.Step(Dt, play, held); }
void UntilStart(ChaosEngine e, ushort held = 0) { for (int i = 0; i < 60 * 60 && e.Active == Effect.None; i++) e.Step(Dt, play, held); }
void UntilEnd(ChaosEngine e, ushort held = 0) { for (int i = 0; i < 60 * 60 && e.Active != Effect.None; i++) e.Step(Dt, play, held); }

{   // text and countdown
    var e = Fresh(Only("noSpin"));
    e.Step(Dt, play, 0);
    Check(e.Text == "", "no text before the warning");
    UntilWarning(e); e.Step(Dt, play, 0);
    Check(e.Text == "NEXT: NO SPIN  2" && e.TextIsWarning, "warning: " + e.Text);
    UntilStart(e);
    Check(e.Text == "NO SPIN  8" && !e.TextIsWarning, "countdown: " + e.Text);
    for (int i = 0; i < 66; i++) e.Step(Dt, play, 0);
    Check(e.Text == "NO SPIN  7", "countdown goes down: " + e.Text);
    Check(EffectInfo.All.All(i => $"NEXT: {i.Title}  120".Length <= 48), "texts fit the 48 characters of ModHud");
}
{   // pause: identity, frozen timers, no text
    var e = Fresh(Only("leftRightSwapped"));
    UntilStart(e);
    Check(e.Step(Dt, play, Pad.Left) == Pad.Right && e.MirrorX && !e.MirrorY, "left becomes right");
    for (int i = 0; i < 60 * 600; i++)
        if (e.Step(Dt, play with { Paused = true }, 0xFFFF) != 0xFFFF || e.Text != "" || e.MirrorX) { Check(false, "pause changes something"); break; }
    Check(e.Active == Effect.LeftRightSwapped && said.Count == 1, "ten minutes of pause do not end the effect");
    e.Step(30, play, 0);
    Check(e.Active != Effect.None, "a stopped game does not end the effect");
    int n = 0; while (e.Active != Effect.None && n < 1000) { e.Step(Dt, play, 0); n++; }
    Check(n is > 470 and < 485, $"8 seconds of play in all ({n} frames)");
    for (int i = 0; i < 60 * 600; i++) e.Step(Dt, play with { Paused = true }, 0);
    Check(e.Next == Effect.None && said.Count == 2, "a pause does not bring the next effect closer");
}
{   // outside levels, deaths
    foreach (var (scene, what) in new[] { (default(Scene), "map or menu"), (play with { Playing = false }, "warp in"), (play with { Dead = true, Playing = false }, "dying") })
    {
        var e = Fresh(Only("jumpSpinSwapped"));
        bool same = true;
        for (int i = 0; i < 60 * 300; i++) same &= e.Step(Dt, scene, Pad.Cross) == Pad.Cross && e.Text == "";
        Check(same && said.Count == 0, "nothing happens: " + what);
        UntilStart(e);
        Check(e.Step(Dt, scene, Pad.Cross) == Pad.Cross, "buttons normal during an effect: " + what);
    }
    foreach (var (after, what) in new[] { (play with { Deaths = 1 }, "death"), (play with { Level = 12 }, "new level") })
    {
        var e = Fresh(Only("noSpin", "\"everySecondsMin\": 5, \"everySecondsMax\": 5,"));
        UntilStart(e);
        e.Step(Dt, after, 0);
        Check(e.Active == Effect.None && said.Count == 2, "ends the effect: " + what);
        double quiet = 0;
        while (e.Next == Effect.None && quiet < 100) { e.Step(Dt, after, 0); quiet += Dt; }
        Check(quiet is > 7.8 and < 8.3, $"8 quiet seconds before the next warning: {what} ({quiet:0.0})");
        e = Fresh(Only("noSpin"));
        UntilWarning(e); e.Step(Dt, after, 0);
        Check(e.Next == Effect.None && e.Text == "", "ends the warning: " + what);
    }
}
{   // every effect on the buttons; Start, Select and the rest never change
    ushort Effected(string key, ushort b) { var e = Fresh(Only(key)); UntilStart(e); return e.Step(Dt, play, b); }
    Check(Effected("upDownSwapped", Pad.Up | Pad.Left) == (Pad.Down | Pad.Left), "up becomes down");
    Check(Effected("jumpSpinSwapped", Pad.Jump) == Pad.Spin && Effected("jumpSpinSwapped", Pad.Spin) == Pad.Jump, "jump and spin");
    Check(Effected("noSpin", Pad.Spin | Pad.Jump) == Pad.Jump, "no spin");
    Check(Effected("noJump", Pad.Spin | Pad.Jump) == Pad.Spin, "no jump");
    const ushort Others = unchecked((ushort)~(Pad.Up | Pad.Down | Pad.Left | Pad.Right | Pad.Jump | Pad.Spin));
    foreach (var info in EffectInfo.All)
    {
        var e = Fresh(Only(info.Key));
        UntilStart(e);
        bool kept = true;
        while (e.Active != Effect.None) { kept &= (e.Step(Dt, play, Others) & Others) == Others; if (e.Active != Effect.None) kept &= (e.Step(Dt, play, 0) & Others) == 0; }
        Check(kept, $"{info.Key} leaves Start, Select and the other buttons alone");
        Check(said.Count == 2, $"{info.Key} starts and ends once");
    }
}
{   // jump and spin held across a change
    var e = Fresh(Only("noJump"));
    UntilStart(e, Pad.Jump);
    Check(e.Step(Dt, play, Pad.Jump) == Pad.Jump, "a jump in progress is not cut");
    e.Step(Dt, play, 0);
    Check(e.Step(Dt, play, Pad.Jump) == 0, "the next jump is blocked");
    UntilEnd(e, Pad.Jump);
    Check(e.Step(Dt, play, Pad.Jump) == 0, "no jump by surprise when the block ends");
    e.Step(Dt, play, 0);
    Check(e.Step(Dt, play, Pad.Jump) == Pad.Jump, "jumping works again");

    e = Fresh(Only("jumpSpinSwapped"));
    UntilStart(e, Pad.Jump);
    Check(e.Step(Dt, play, Pad.Jump) == Pad.Jump, "swap: the held jump stays a jump");
    Check(e.Step(Dt, play, Pad.Jump | Pad.Spin) == Pad.Jump, "swap: a new spin press is a jump");
    e.Step(Dt, play, 0);
    Check(e.Step(Dt, play, Pad.Jump) == Pad.Spin, "swap: the next press is swapped");
}
{   // buttons by themselves
    foreach (var (key, button) in new[] { ("randomJumps", Pad.Jump), ("randomSpins", Pad.Spin) })
        foreach (double fps in new[] { 30.0, 240 })
        {
            var e = Fresh(Only(key, "\"effectSeconds\": 60,"));
            UntilStart(e);
            int presses = 0, frames = 0, shortest = 999, now = 0;
            while (e.Active != Effect.None)
            {
                bool down = e.Step(1 / fps, play, 0) == button;
                if (down) { if (now++ == 0) presses++; frames++; }
                else if (now > 0) { shortest = Math.Min(shortest, now); now = 0; }
            }
            Check(presses is >= 18 and <= 50, $"{key} at {fps} fps: {presses} presses in a minute");
            Check(shortest / fps > 0.2 && frames / fps / presses < 0.35, $"{key} at {fps} fps: length of a press");
        }
}
{   // sticky buttons
    var e = Fresh(Only("stickyButtons"));
    UntilStart(e);
    e.Step(Dt, play, Pad.Right | Pad.Jump);
    int n = 0; while ((e.Step(Dt, play, 0) & Pad.Right) != 0) n++;
    Check(n is >= 16 and <= 18, $"held 0.3 s longer ({n} frames)");
    e.Step(Dt, play, Pad.Right);
    Check(e.Step(Dt, play, Pad.Left) == Pad.Left, "the opposite direction lets go at once");
}
{   // stick
    var m = new StickMirror();
    Check(m.Apply(255, false, true) == 0 && m.Apply(0, false, true) == 0, "one reading is mirrored once");
    Check(m.Apply(0, true, false) == 255, "the stick thrown to the other side is mirrored");
    Check(m.Apply(128, false, false) == 127, "centre stays centre");
}

Console.WriteLine($"{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
