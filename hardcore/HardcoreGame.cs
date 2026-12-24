using RecompOne.Runtime.Catalogs;
using RecompOne.Runtime.Memory;

/// <summary>
/// The rules, on the game's memory.
///
/// Lives. Crash's object holds the lives of the level being played; a global holds them
/// between levels, and that is what a memory card save stores. When Crash dies with no
/// lives left, the game itself starts its game over. So the mod only has to make Crash
/// see "no lives left" while the objects run:
///   before the objects are updated: remember the real lives, show Crash zero;
///   after the objects are updated:  put the real lives back.
/// Memory card saves, save states and the launcher all run outside that window, so none
/// of them can ever see the reduced number.
///
/// Aku Aku. A mask that arrives is taken but gives nothing, a mask that is already there
/// is sent away, and a hit is never passed to a mask, so it always reaches Crash.
/// </summary>
public sealed class HardcoreGame
{
    public enum EventAnswer { Continue, Accepted }

    // GOOL globals.
    public const uint HealthAddr = 0x800618F0u;       // masks carried to the next level
    public const uint LivesAddr = 0x800618ECu;
    public const uint GameStateAddr = 0x800618D0u;
    public const uint TitleStateAddr = 0x800618D4u;   // screen of level 25
    public const uint GemPoolAddr = 0x80061988u;
    public const uint DemoAddr = 0x80061A30u;         // not 0 while a demo plays
    // Engine variables.
    public const uint CrashPtrAddr = 0x800566B4u;
    public const uint LevelIdAddr = 0x80056710u;
    public const uint NextLevelAddr = 0x80056714u;    // -1 = none
    public const uint VBlankAddr = 0x800549F0u;       // only goes up
    // Object fields.
    public const uint ObjGlobal = 0x20u, ObjState = 0x2Cu, ObjCreator = 0x70u, ObjAccepted = 0xF4u,
        ObjFruit = 0x160u, ObjLives = 0x164u;

    public const uint One = 0x100u, MaxLives = 99u * One; // counters have 8 bits after the point
    public const uint StateGameOver = 0x200u, StateContinue = 0x300u, StateNewGem = 0x500u;
    public const uint ScreenTitle = 5u, ScreenGameOver = 12u, ScreenMap = 15u;
    public const uint LevelMenus = 25u, LevelEnding = 57u;
    public const uint TypeCrash = 0u, TypeDoctor = 5u;
    public const uint DoctorDie = 3u, DoctorDead = 4u;
    public const uint EventHit = 0x300u, EventMask = 0x600u;
    const uint None = uint.MaxValue;

    readonly HardcoreSettings _settings;
    readonly HardcoreRun _run;

    // Lives, between BeforeObjects and AfterObjects.
    bool _lent;
    uint _crash, _realLives, _stateBefore;
    // Crash of this level has copied the global: from here on his number is the right one.
    bool _settled;
    // Lives to give back when the player picks Continue on the game over screen.
    uint? _owed;
    int _sendAwayTries;

    // What the last update left behind, to notice changes the game did not make.
    bool _known;
    uint _vblank, _nextLevel, _level, _crashThen, _livesThen, _fruitThen, _gemsThen, _globalLivesThen, _healthThen;
    long _time;

    public HardcoreGame(HardcoreSettings settings, HardcoreRun run)
    {
        _settings = settings;
        _run = run;
    }

    /// <summary>Real lives still to be given back after a game over (tests).</summary>
    public uint? Owed => _owed;

    /// <summary>The game is about to load level <paramref name="level"/>.</summary>
    public void LevelLoad(IMemory m, uint level, string? cheat)
    {
        _settled = false;
        _sendAwayTries = 0;
        if (cheat != null) _run.Spoil(cheat);
        // The game asks for a level from an object, inside the update. A level that comes
        // from nowhere is a warp (the engine's own load of the menus is not a level).
        else if (IsPlayed(level) && _known && _nextLevel == None) _run.Spoil("LEVEL WARP");
    }

    public void BeforeObjects(IMemory m, long now, string? cheat)
    {
        _lent = false;
        uint level = m.ReadU32(LevelIdAddr);
        if (cheat != null) _run.Spoil(cheat);
        LookForChanges(m, level, now);

        _stateBefore = m.ReadU32(GameStateAddr);
        if (!IsPlayed(level) || m.ReadU32(DemoAddr) != 0 || _stateBefore == StateGameOver) return;
        if (!TryGetCrash(m, out uint crash)) return;
        uint lives = m.ReadU32(crash + ObjLives);
        if (!IsCount(lives) || !IsCount(m.ReadU32(crash + ObjFruit))) return;
        if (!_settled)
        {
            // A fresh Crash starts with the global's number. Until they agree, hands off.
            if (lives != m.ReadU32(LivesAddr)) return;
            _settled = true;
        }
        _run.Playing();
        _crash = crash;
        _realLives = lives;
        _lent = true;
        if (_settings.OneLife) m.WriteU32(crash + ObjLives, 0u);
    }

    public void AfterObjects(IMemory m, long now, Action<uint> sendAway)
    {
        uint level = m.ReadU32(LevelIdAddr);
        uint state = m.ReadU32(GameStateAddr);
        if (_lent)
        {
            _lent = false;
            bool over = state == StateGameOver;
            if (_settings.OneLife) GiveBack(m, over);
            if (over) _run.GameOver();
            else if (IsFinished(m, state)) _run.LevelFinished(level);
            if (_settings.NoMask && !over) SendMaskAway(m, level, sendAway);
        }
        else if (level == LevelMenus) Menus(m);

        _run.Show(TextFor(m, level));
        Remember(m, level, now);
    }

    void GiveBack(IMemory m, bool over)
    {
        uint total = _realLives;
        if (TryGetCrash(m, out uint crash) && crash == _crash)
        {
            // Lives picked up in this update do not help the run, but they are the player's.
            uint earned = m.ReadU32(crash + ObjLives);
            if (IsCount(earned)) total = Math.Min(MaxLives, total + earned);
            m.WriteU32(crash + ObjLives, total);
        }
        // The game copies Crash's number to the global when it leaves a level; at a game over
        // it writes 0 there, and Continue starts again with 4.
        if (over) _owed = total;
        else m.WriteU32(LivesAddr, total);
    }

    /// <summary>Title, game over screen and map: all of them are level 25.</summary>
    void Menus(IMemory m)
    {
        uint screen = m.ReadU32(TitleStateAddr);
        if (_owed is uint owed && screen != ScreenGameOver)
        {
            _owed = null;
            // Map = Continue. Anything else = the title, where a new game has its own lives.
            uint lives = m.ReadU32(LivesAddr);
            if (screen == ScreenMap && IsCount(lives) && owed > lives) m.WriteU32(LivesAddr, owed);
        }
        if (screen == ScreenTitle) _run.Stopped();
    }

    bool IsFinished(IMemory m, uint state)
    {
        // Leaving with the pause menu is state 0x400. Cortex goes straight to the ending.
        if (state != _stateBefore && state is StateContinue or StateNewGem) return true;
        return _nextLevel != LevelEnding && m.ReadU32(NextLevelAddr) == LevelEnding;
    }

    void SendMaskAway(IMemory m, uint level, Action<uint> sendAway)
    {
        if (MaskIsLight(level) || _sendAwayTries >= 10) return;
        if (!TryGetCrash(m, out uint crash)) return;
        uint doctor = m.ReadU32(crash + ObjCreator);
        if (!IsObject(m, doctor, TypeDoctor)) return;
        if (m.ReadU32(doctor + ObjState) is 0u or DoctorDie or DoctorDead) return;
        _sendAwayTries++;
        sendAway(doctor);
    }

    /// <summary>GoolSendEvent is about to run. May change the recipient.</summary>
    public EventAnswer FilterEvent(IMemory m, uint sender, ref uint recipient, uint what)
    {
        if (what is not (EventHit or EventMask) || !_settings.NoMask) return EventAnswer.Continue;
        uint level = m.ReadU32(LevelIdAddr);
        if (!IsPlayed(level) || m.ReadU32(DemoAddr) != 0) return EventAnswer.Continue;
        if (!IsObject(m, recipient, TypeDoctor)) return EventAnswer.Continue;

        uint crash = m.ReadU32(CrashPtrAddr);
        if (what == EventHit)
        {
            // Crash asks his mask to take the hit: nobody there, so he takes it himself.
            // A falling iron box asks the mask directly: it hits Crash instead.
            recipient = sender == crash ? 0u : crash;
            return EventAnswer.Continue;
        }
        if (MaskIsLight(level)) return EventAnswer.Continue;
        // "Taken": the box or the mask on the ground goes away, and nothing else happens.
        if (IsPointer(sender)) m.WriteU32(sender + ObjAccepted, 1u);
        return EventAnswer.Accepted;
    }

    /// <summary>Lights Out and Fumbling in the Dark: the mask is the lamp. It stays, but protects nothing.</summary>
    static bool MaskIsLight(uint level) => level is 40u or 42u;

    // ---- changes the game did not make ----

    void LookForChanges(IMemory m, uint level, long now)
    {
        if (!_known) return;
        // A save state replaces the whole memory, so the vblank counter jumps.
        int step = (int)(m.ReadU32(VBlankAddr) - _vblank);
        if (step < 0 || step > 300 + (now - _time) * 6 / 5)
        {
            _owed = null;
            _settled = true; // that Crash may be in the middle of a level
            _run.Spoil("SAVE STATE");
            return;
        }
        if (level != _level) return;
        // One-shot cheats write while the game draws.
        if (IsPlayed(level) && _crashThen != 0 && TryGetCrash(m, out uint crash) && crash == _crashThen
            && (m.ReadU32(crash + ObjLives) != _livesThen || m.ReadU32(crash + ObjFruit) != _fruitThen))
            _run.Spoil("CHEATS");
        uint gems = m.ReadU32(GemPoolAddr) & ~_gemsThen;
        bool map = level == LevelMenus && m.ReadU32(TitleStateAddr) == ScreenMap;
        if ((map || IsPlayed(level)) && System.Numerics.BitOperations.PopCount(gems) > 1) _run.Spoil("CHEATS");
        uint lives = m.ReadU32(LivesAddr), health = m.ReadU32(HealthAddr);
        if (map && (lives != _globalLivesThen && lives == MaxLives || health != _healthThen && health == 2u * One))
            _run.Spoil("CHEATS");
    }

    void Remember(IMemory m, uint level, long now)
    {
        _known = true;
        _time = now;
        _level = level;
        _vblank = m.ReadU32(VBlankAddr);
        _nextLevel = m.ReadU32(NextLevelAddr);
        _gemsThen = m.ReadU32(GemPoolAddr);
        _globalLivesThen = m.ReadU32(LivesAddr);
        _healthThen = m.ReadU32(HealthAddr);
        _crashThen = 0;
        if (!IsPlayed(level) || !TryGetCrash(m, out uint crash)) return;
        _crashThen = crash;
        _livesThen = m.ReadU32(crash + ObjLives);
        _fruitThen = m.ReadU32(crash + ObjFruit);
    }

    bool TextFor(IMemory m, uint level)
    {
        if (m.ReadU32(DemoAddr) != 0) return false;
        if (level == LevelMenus)
            return m.ReadU32(TitleStateAddr) is ScreenTitle or ScreenGameOver or ScreenMap;
        return Catalog.Levels.TryGet(level, out var info)
            && info.Kind is LevelKind.Gameplay or LevelKind.Bonus or LevelKind.Complete;
    }

    // ---- reading objects ----

    static bool IsPlayed(uint level) =>
        Catalog.Levels.TryGet(level, out var info) && info.Kind == LevelKind.Gameplay;

    static bool IsCount(uint v) => v <= MaxLives && v % One == 0;

    static bool IsPointer(uint p) => (p & 0xFFE00003u) == 0x80000000u;

    /// <summary>Crash's object, once his spawn code (state 0) has filled it in.</summary>
    static bool TryGetCrash(IMemory m, out uint crash)
    {
        crash = m.ReadU32(CrashPtrAddr);
        return IsObject(m, crash, TypeCrash) && m.ReadU32(crash + ObjState) != 0;
    }

    static bool IsObject(IMemory m, uint obj, uint type)
    {
        if (!IsPointer(obj) || m.ReadU32(obj) is 0u or 2u) return false; // free, or a list head
        uint entry = m.ReadU32(obj + ObjGlobal);
        if (!IsPointer(entry)) return false;
        uint header = m.ReadU32(entry + 0x10u);
        if (!IsPointer(header)) header += entry; // still an offset
        return IsPointer(header) && m.ReadU32(header) == type;
    }
}
