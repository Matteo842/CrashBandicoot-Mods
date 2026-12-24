/// <summary>
/// One run: from the first level entered to the game over (or to the title screen).
/// Counts different levels, so playing the same one twice does not help.
/// </summary>
public sealed class HardcoreRun
{
    enum Phase { None, Going, NotValid, Over }

    readonly HardcoreSettings _settings;
    readonly HardcoreRecords _records;
    readonly HashSet<uint> _levels = [];
    Phase _phase;
    // Something outside the rules happened before the run began.
    string? _spoiled;

    public HardcoreRun(HardcoreSettings settings)
    {
        _settings = settings;
        _records = HardcoreFiles.LoadRecords();
        // The game was closed in the middle of a run: its levels still count.
        if (_records.Current is not int last) return;
        _records.Current = null;
        _records.Best = Math.Max(_records.Best, last);
        HardcoreFiles.Save(_records);
    }

    public int Levels => _levels.Count;
    public int Best => _records.Best;
    public bool Valid => _phase == Phase.Going;
    public bool IsOver => _phase == Phase.Over;

    // Half of the rules is a fine way to play, but not a hardcore record.
    bool Ranked => _settings.OneLife && _settings.NoMask;

    /// <summary>Crash is in a level.</summary>
    public void Playing()
    {
        if (_phase is Phase.Going or Phase.NotValid) return;
        _levels.Clear();
        _phase = _spoiled == null ? Phase.Going : Phase.NotValid;
        Console.WriteLine(_spoiled == null ? "[hardcore] run started" : $"[hardcore] run not valid: {_spoiled}");
    }

    public void LevelFinished(uint level)
    {
        if (_phase != Phase.Going || !_levels.Add(level)) return;
        Console.WriteLine($"[hardcore] level {level} finished, {Count(Levels)}");
        if (!Ranked) return;
        _records.Current = Levels;
        HardcoreFiles.Save(_records);
    }

    /// <summary>A save state, a cheat or a warp: the game goes on, the run does not count.</summary>
    public void Spoil(string why)
    {
        _spoiled ??= why;
        if (_phase != Phase.Going) return;
        _phase = Phase.NotValid;
        Console.WriteLine($"[hardcore] run not valid: {why}");
        if (_settings.ShowText) HardcoreText.Note($"RUN NOT VALID: {why}", good: false);
        if (_records.Current == null) return;
        _records.Current = null;
        HardcoreFiles.Save(_records);
    }

    public void GameOver()
    {
        bool counted = _phase == Phase.Going;
        if (counted) Finish("HARDCORE OVER");
        _phase = counted ? Phase.Over : Phase.None;
        _spoiled = null;
    }

    /// <summary>Back on the title screen.</summary>
    public void Stopped()
    {
        _spoiled = null;
        if (_phase == Phase.None) return;
        if (_phase == Phase.Going) Finish("RUN ENDED");
        _phase = Phase.None;
    }

    void Finish(string title)
    {
        bool best = Ranked && Levels > _records.Best;
        if (best) _records.Best = Levels;
        if (best || _records.Current != null)
        {
            _records.Current = null;
            HardcoreFiles.Save(_records);
        }
        Console.WriteLine($"[hardcore] {title}: {Count(Levels)}, best {_records.Best}");
        if (_settings.ShowText)
            HardcoreText.Note($"{title}: {Count(Levels)}{(best ? " - NEW BEST" : "")}", best);
    }

    public void Show(bool visible)
    {
        if (!visible || !_settings.ShowText)
        {
            HardcoreText.Hide();
            return;
        }
        HardcoreText.Lines(_phase switch
        {
            Phase.Going => $"HARDCORE: {Count(Levels)}",
            Phase.NotValid => "HARDCORE: NOT VALID",
            Phase.Over => $"HARDCORE OVER: {Count(Levels)}",
            _ => "HARDCORE",
        }, _phase is Phase.None or Phase.Over ? $"BEST RUN: {Count(_records.Best)}" : null);
    }

    static string Count(int levels) => levels == 1 ? "1 LEVEL" : $"{levels} LEVELS";
}
