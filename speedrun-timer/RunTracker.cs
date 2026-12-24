namespace SpeedrunTimer;

public enum LevelType
{
    /// <summary>No level in memory (between two levels).</summary>
    Loading,
    /// <summary>A normal level or a boss.</summary>
    Level,
    Bonus,
    /// <summary>Title and island map, or the story intro: where a level is entered from.</summary>
    Map,
    /// <summary>Level end screen, ending.</summary>
    Other,
}

public enum CrashPhase
{
    /// <summary>Dead, or no Crash in memory.</summary>
    Unknown,
    /// <summary>He is there, but the player cannot move him yet (warp in, opening scene, first fall).</summary>
    Entering,
    Playable,
    /// <summary>The level's exit has taken him, or the boss is beaten.</summary>
    Exiting,
}

/// <summary>What the game says at one vblank.</summary>
public readonly record struct Sample
{
    public uint Level { get; init; }
    public LevelType Type { get; init; }
    public CrashPhase Crash { get; init; }

    /// <summary>The game's own clock. It runs on while paused and is set back on resume.</summary>
    public uint Ticks { get; init; }

    /// <summary>The PC's clock, in seconds.</summary>
    public double Real { get; init; }

    public bool Paused { get; init; }

    /// <summary>Memory card screen after a bonus round.</summary>
    public bool SaveScreen { get; init; }

    /// <summary>The title screen's demo is playing.</summary>
    public bool Demo { get; init; }

    public bool GameOver { get; init; }

    /// <summary>A Dev Menu warp waits.</summary>
    public bool WarpPending { get; init; }

    /// <summary>The current level is about to load again. Only a warp does that.</summary>
    public bool ReloadQueued { get; init; }

    /// <summary>The level in memory was loaded by a Dev Menu warp.</summary>
    public bool Warped { get; init; }

    /// <summary>The game is about to load a level.</summary>
    public bool LoadQueued { get; init; }

    /// <summary>Something is on that makes a run unfair (cheats, gameplay mods), or null.</summary>
    public string? Unfair { get; init; }
}

public enum RunState
{
    /// <summary>No run: menus, demo, or a cancelled run.</summary>
    None,
    /// <summary>In a level, Crash cannot move yet.</summary>
    Ready,
    Running,
    Finished,
}

public enum RunEvent { None, Started, Finished, Cancelled }

/// <summary>
/// Follows one level run from <see cref="Sample"/>s. Knows nothing of the game's memory.
/// <para>Start: the first sample where the player can move Crash after the level loaded.</para>
/// <para>Stop: the first sample where the exit has taken Crash.</para>
/// </summary>
public sealed class RunTracker
{
    /// <summary>The game never moves more than this in one frame (retail limit, 0.1 s).</summary>
    const int MaxStep = 102;

    /// <summary>A step back up to this size is not a loaded save state (0.25 s).</summary>
    const int BackSlack = 255;

    /// <summary>The clock may run this far ahead of the PC's clock (1 s).</summary>
    const int AheadSlack = 1020;

    public const string WarpReason = "LEVEL WARP";
    public const string NotFromMapReason = "NOT FROM THE MAP";

    readonly int _ticksPerSecond;

    bool _hasLast;
    uint _lastTicks;       // last sample
    double _lastReal;
    bool _lastPaused;
    uint _playTicks;       // last sample that was not paused
    uint _level;           // last level that was not Loading
    LevelType _type = LevelType.Other;
    bool _entered;         // Crash was seen entering, so the next Playable is really this level's
    bool _spawned;         // Crash was seen in this level: a leftover one from the bonus round is still exiting
    bool _expectWarp;
    long _ticks;
    double _startReal;

    /// <param name="ticksPerSecond">Speed of the game's clock: 1020 on the US disc, 1000 on the European one.</param>
    public RunTracker(int ticksPerSecond) => _ticksPerSecond = ticksPerSecond;

    public RunState State { get; private set; }
    public uint Level { get; private set; }

    /// <summary>Why this run cannot be a record, or null.</summary>
    public string? Unranked { get; private set; }

    /// <summary>Why the last run was cancelled.</summary>
    public string CancelReason { get; private set; } = "";

    /// <summary>Game time: what counts.</summary>
    public long GameMs => _ticks * 1000 / _ticksPerSecond;

    /// <summary>Real time from start to end, with pauses and loading.</summary>
    public long RealMs { get; private set; }

    public RunEvent Update(in Sample s)
    {
        bool jumped = ClockJumped(s);
        // On resume the game sets its clock back to the pause: count on from the last played sample.
        int step = _hasLast && !s.Paused ? (int)(s.Ticks - _playTicks) : 0;
        if (step < 0 || (_lastPaused && step > MaxStep)) step = 0;
        _hasLast = true;
        _lastTicks = s.Ticks;
        _lastReal = s.Real;
        _lastPaused = s.Paused;
        if (!s.Paused) _playTicks = s.Ticks;

        if (jumped)
        {
            // This level goes on from somewhere else: no run until the next one is entered.
            if (s.Type != LevelType.Loading) Arrive(s);
            _expectWarp = false;
            return Cancel("save state loaded");
        }
        if (s.Demo)
        {
            if (s.Type != LevelType.Loading) (_level, _type) = (s.Level, LevelType.Other);
            return Cancel("demo");
        }
        if (s.WarpPending || (s.ReloadQueued && State == RunState.Running))
        {
            _expectWarp = true;
            return Cancel("level warp");
        }
        if (s.Type == LevelType.Loading) return RunEvent.None;

        bool moved = s.Level != _level;
        if (_expectWarp && !s.LoadQueued)
        {
            _expectWarp = false;
            Arrive(s);
            if (s.Type == LevelType.Level) return Begin(s, WarpReason);
            return Cancel("level warp");
        }
        if (moved)
        {
            var from = _type;
            Arrive(s);
            step = 0; // loading does not count
            bool active = State is RunState.Ready or RunState.Running;
            switch (s.Type)
            {
                case LevelType.Bonus when active && from == LevelType.Level:
                case LevelType.Level when active && from == LevelType.Bonus && s.Level == Level:
                    break;
                case LevelType.Level:
                    return Begin(s, s.Warped ? WarpReason : from == LevelType.Map ? null : NotFromMapReason);
                default:
                    return Cancel("left the level");
            }
        }
        if (s.GameOver) return Cancel("game over");

        if (s.Crash is CrashPhase.Entering or CrashPhase.Playable) _spawned = true;
        switch (State)
        {
            case RunState.Ready:
                Unranked ??= s.Unfair;
                if (s.Type != LevelType.Level) break;
                if (s.Crash == CrashPhase.Entering) _entered = true;
                if (!_entered || s.Crash != CrashPhase.Playable) break;
                State = RunState.Running;
                _startReal = s.Real;
                return RunEvent.Started;

            case RunState.Running:
                Unranked ??= s.Unfair;
                if (!(s.SaveScreen && s.Type == LevelType.Bonus)) _ticks += Math.Min(step, MaxStep);
                RealMs = (long)((s.Real - _startReal) * 1000);
                if (s.Type != LevelType.Level || s.Crash != CrashPhase.Exiting || !_spawned) break;
                State = RunState.Finished;
                return RunEvent.Finished;
        }
        return RunEvent.None;
    }

    void Arrive(in Sample s) => (_level, _type, _spawned) = (s.Level, s.Type, false);

    RunEvent Begin(in Sample s, string? unranked)
    {
        bool cancelled = State is RunState.Ready or RunState.Running;
        if (cancelled) CancelReason = "another level";
        State = RunState.Ready;
        Level = s.Level;
        Unranked = unranked ?? s.Unfair;
        _entered = s.Crash == CrashPhase.Entering;
        _ticks = 0;
        RealMs = 0;
        return cancelled ? RunEvent.Cancelled : RunEvent.None;
    }

    RunEvent Cancel(string reason)
    {
        bool active = State is RunState.Ready or RunState.Running;
        State = RunState.None;
        if (!active) return RunEvent.None;
        CancelReason = reason;
        return RunEvent.Cancelled;
    }

    /// <summary>
    /// A loaded save state replaces the game's memory, its clock included. The clock then
    /// goes back, or ahead of the PC's: neither happens in play.
    /// </summary>
    bool ClockJumped(in Sample s)
    {
        if (!_hasLast) return false;
        int d = (int)(s.Ticks - _lastTicks);
        double ahead = Math.Max(0, s.Real - _lastReal) * _ticksPerSecond + AheadSlack;
        if (d >= -BackSlack && d <= ahead) return false;
        // Resume: the clock is set back to the moment of the pause.
        if (_lastPaused && !s.Paused && Math.Abs((int)(s.Ticks - _playTicks)) <= BackSlack) return false;
        return true;
    }
}
