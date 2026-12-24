/// <summary>What the game is doing at one pad read.</summary>
/// <param name="InLevel">A level or bonus round is loaded and being played (no menu, map, demo or loading).</param>
/// <param name="Playing">Crash is under the player's control as far as we can tell: not dying, not warping in or out.</param>
/// <param name="Deaths">The game's respawn counter; any change means a death.</param>
public readonly record struct Scene(bool InLevel, uint Level, bool Paused, bool Playing, bool Dead, uint Deaths);

/// <summary>
/// Picks effects, times them and applies them to the buttons. Knows nothing about the
/// game or the launcher, so the tests run it alone. Time comes in as real seconds: the
/// result does not depend on the frame rate.
/// </summary>
public sealed class ChaosEngine(ChaosSettings settings, Action<string> log)
{
    // Longer than any frame: the game was stopped (host menu, loading), so no time passed in it.
    const double LongestStep = 0.5;
    // Pause between the end of an effect and the next warning.
    const double Breath = 1;
    const double PulseSeconds = 0.25;
    const double StickySeconds = 0.3;

    readonly Random _random = settings.Seed is { } seed ? new Random(seed) : new Random();

    bool _inLevel;
    uint _level, _deaths;
    double _wait;                 // until the next effect starts
    EffectInfo? _next, _active;
    Effect _last;
    double _left;                 // of the active effect

    double _pulseIn, _pulseLeft;
    readonly double[] _sticky = new double[16];
    ushort _held;                 // buttons of the previous read
    ushort _kept;                 // jump/spin held across a change of effect...
    ushort _jumpDoes, _spinDoes;  // ...and what each of them still does until released

    public Effect Active => _active?.Id ?? Effect.None;
    public Effect Next => _next?.Id ?? Effect.None;

    /// <summary>Line for the screen, empty when there is nothing to show.</summary>
    public string Text { get; private set; } = "";
    public bool TextIsWarning => _active == null;

    /// <summary>The analog stick must be mirrored as well.</summary>
    public bool MirrorX { get; private set; }
    public bool MirrorY { get; private set; }

    /// <param name="seconds">Real time since the previous call.</param>
    /// <param name="pressed">Buttons the player holds.</param>
    /// <returns>Buttons the game gets.</returns>
    public ushort Step(double seconds, in Scene scene, ushort pressed)
    {
        MirrorX = MirrorY = false;
        Text = "";
        if (!(seconds > 0 && seconds <= LongestStep)) seconds = 0;

        if (!scene.InLevel)
        {
            Stop("left the level");
            _inLevel = false;
            return pressed;
        }
        if (!_inLevel || scene.Level != _level)
        {
            Stop("left the level");
            _inLevel = true;
            _level = scene.Level;
            _deaths = scene.Deaths;
            _wait = Math.Max(Roll(), settings.SafeSeconds + settings.WarningSeconds);
        }
        if (scene.Dead || scene.Deaths != _deaths)
        {
            Stop("Crash died");
            _deaths = scene.Deaths;
            _wait = Math.Max(_wait, settings.SafeSeconds + settings.WarningSeconds);
            return pressed;
        }
        if (scene.Paused || !scene.Playing)
        {
            Array.Clear(_sticky);
            _pulseLeft = 0;
            _held = _kept = 0;
            return pressed;
        }

        Advance(seconds, pressed);
        ushort result = Apply(seconds, pressed);
        _held = pressed;
        MirrorX = Active == Effect.LeftRightSwapped;
        MirrorY = Active == Effect.UpDownSwapped;
        if (_active != null) Text = $"{_active.Title}  {Whole(_left)}";
        else if (_next != null) Text = $"NEXT: {_next.Title}  {Whole(_wait)}";
        return result;
    }

    static int Whole(double seconds) => Math.Max(1, (int)Math.Ceiling(seconds));

    double Roll() => settings.EverySecondsMin
        + _random.NextDouble() * (settings.EverySecondsMax - settings.EverySecondsMin);

    void Advance(double seconds, ushort pressed)
    {
        _wait -= seconds;
        if (_active != null)
        {
            _left -= seconds;
            if (_left > 0) return;
            log($"end: {_active.Key}");
            Switch(null, pressed);
            _wait = Math.Max(_wait, settings.WarningSeconds + Breath);
            return;
        }
        if (_next == null)
        {
            if (_wait > settings.WarningSeconds) return;
            _next = Pick();
            if (_next == null) _wait = Roll();
            return;
        }
        if (_wait > 0) return;

        _left = Math.Min(settings.EffectSeconds, _next.MaxSeconds);
        _last = _next.Id;
        log(FormattableString.Invariant($"start: {_next.Key}, {_left:0.#} s, level {_level}"));
        Switch(_next, pressed);
        _next = null;
        _wait = Roll();
        _pulseIn = 0.5 + _random.NextDouble();
    }

    EffectInfo? Pick()
    {
        var possible = EffectInfo.All.Where(e => settings.Enabled.Contains(e.Id) && e.AllowedIn(_level)).ToList();
        // Never the same twice in a row, unless it is the only one there is.
        if (possible.Count > 1) possible.RemoveAll(e => e.Id == _last);
        return possible.Count == 0 ? null : possible[_random.Next(possible.Count)];
    }

    void Stop(string why)
    {
        if (_active != null) log($"end: {_active.Key} ({why})");
        _active = _next = null;
        Array.Clear(_sticky);
        _pulseLeft = 0;
        _held = _kept = 0;
    }

    /// <summary>
    /// Jump and spin held at this moment keep doing what they did until released: a jump
    /// in progress is not cut short, and nothing is pressed that the player did not press.
    /// </summary>
    void Switch(EffectInfo? to, ushort pressed)
    {
        ushort held = (ushort)(pressed & _held & (Pad.Jump | Pad.Spin) & ~_kept);
        if ((held & Pad.Jump) != 0) _jumpDoes = Map(Active, Pad.Jump);
        if ((held & Pad.Spin) != 0) _spinDoes = Map(Active, Pad.Spin);
        _kept |= held;
        _active = to;
        Array.Clear(_sticky);
        _pulseLeft = 0;
    }

    ushort Apply(double seconds, ushort pressed)
    {
        _kept &= pressed;
        ushort result = Map(Active, (ushort)(pressed & ~_kept));
        if ((_kept & Pad.Jump) != 0) result |= _jumpDoes;
        if ((_kept & Pad.Spin) != 0) result |= _spinDoes;
        return Active switch
        {
            Effect.RandomJumps => Pulse(seconds, result, Pad.Jump),
            Effect.RandomSpins => Pulse(seconds, result, Pad.Spin),
            Effect.StickyButtons => Stick(seconds, result),
            _ => result,
        };
    }

    static ushort Map(Effect effect, ushort b) => effect switch
    {
        Effect.LeftRightSwapped => Swap(b, Pad.Left, Pad.Right),
        Effect.UpDownSwapped => Swap(b, Pad.Up, Pad.Down),
        Effect.JumpSpinSwapped => Swap(b, Pad.Jump, Pad.Spin),
        Effect.NoSpin => (ushort)(b & ~Pad.Spin),
        Effect.NoJump => (ushort)(b & ~Pad.Jump),
        _ => b,
    };

    static ushort Swap(ushort b, ushort one, ushort two)
    {
        int r = b & ~(one | two);
        if ((b & one) != 0) r |= two;
        if ((b & two) != 0) r |= one;
        return (ushort)r;
    }

    /// <summary>Presses a button by itself every 1 to 3 seconds, long enough for a 30 FPS game to see it.</summary>
    ushort Pulse(double seconds, ushort b, ushort button)
    {
        if (_pulseLeft > 0) _pulseLeft -= seconds;
        else if ((_pulseIn -= seconds) <= 0)
        {
            _pulseLeft = PulseSeconds;
            _pulseIn = 1 + _random.NextDouble() * 2;
        }
        return _pulseLeft > 0 ? (ushort)(b | button) : b;
    }

    /// <summary>Released buttons stay down a moment longer; the opposite direction lets go at once.</summary>
    ushort Stick(double seconds, ushort b)
    {
        int r = b;
        for (int i = 0; i < 16; i++)
        {
            int bit = 1 << i;
            if ((bit & (Pad.Up | Pad.Down | Pad.Left | Pad.Right | Pad.Jump | Pad.Spin)) == 0) continue;
            if ((b & bit) != 0) _sticky[i] = StickySeconds;
            else if ((b & Opposite(bit)) != 0) _sticky[i] = 0;
            else if (_sticky[i] > 0 && (_sticky[i] -= seconds) > 0) r |= bit;
        }
        return (ushort)r;
    }

    static int Opposite(int bit) => bit switch
    {
        Pad.Up => Pad.Down,
        Pad.Down => Pad.Up,
        Pad.Left => Pad.Right,
        Pad.Right => Pad.Left,
        _ => 0,
    };
}

/// <summary>
/// Mirrors one axis of the stick (0..255). The pad event can come twice for one reading of the
/// stick, so a value that was already mirrored must not be mirrored back.
/// </summary>
public struct StickMirror
{
    int _written;
    bool _any;

    /// <param name="low">The direction button of the low end (left, up) is held.</param>
    /// <param name="high">The direction button of the high end (right, down) is held.</param>
    public byte Apply(byte value, bool low, bool high)
    {
        // Same value as written last time: ours, unless the buttons, which always follow
        // the real stick, say that the stick really is there now.
        if (_any && value == _written && !(value < 128 ? low && !high : high && !low)) return value;
        _any = true;
        _written = 255 - value;
        return (byte)_written;
    }

    public void Reset() => _any = false;
}
