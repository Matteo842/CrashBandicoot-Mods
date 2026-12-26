using RecompOne.Runtime.Memory;
using static HardcoreGame;

/// <summary>
/// The parts of the game the mod touches, on empty memory: only numbers made up here, no
/// game data. Each step does what the real one does, in the same order:
/// level load, objects (with the mod around them), then drawing and saving.
/// </summary>
sealed class FakeGame
{
    const uint CrashObj = 0x80090000u, DoctorObj = 0x80091000u, BoxObj = 0x80092000u;
    const uint CrashCode = 0x800A0000u, DoctorCode = 0x800A1000u, BoxCode = 0x800A2000u;
    public const uint InitLivesAddr = 0x80061908u;
    const uint Playing = 0x100u, Left = 0x400u, None = uint.MaxValue;

    public readonly PSMemory M = new();
    public readonly HardcoreGame Mod;
    public readonly HardcoreRun Run;
    public string? Cheat;
    public int BonusDeaths, MaskKills;
    public uint LivesCrashSaw = None;
    readonly bool _on;
    long _now = 1000;

    public FakeGame(HardcoreSettings settings, uint lives = 4, bool on = true)
    {
        _on = on;
        Run = new HardcoreRun(settings);
        Mod = new HardcoreGame(settings, Run);
        Entry(CrashCode, TypeCrash);
        Entry(DoctorCode, TypeDoctor);
        Entry(BoxCode, 34);
        W(InitLivesAddr, 4 * One);
        W(LivesAddr, lives * One);
        W(NextLevelAddr, None);
        W(VBlankAddr, 5000);
        W(LevelIdAddr, LevelMenus);
        W(TitleStateAddr, ScreenTitle);
        Frame();
    }

    void Entry(uint at, uint type) { W(at + 0x10, 0x40); W(at + 0x40, type); }
    public uint R(uint a) => M.ReadU32(a);
    public void W(uint a, uint v) => M.WriteU32(a, v);

    public uint GlobalLives => R(LivesAddr) / One;
    public uint CrashLives => R(CrashObj + ObjLives) / One;
    public uint Screen => R(TitleStateAddr);
    public uint Level => R(LevelIdAddr);
    public bool DoctorAlive => R(DoctorObj + ObjState) == 1;

    /// <summary>What CardLives stores: Crash's own number while the state is PLAYING, else the global.</summary>
    public uint LivesASaveWouldStore => R(GameStateAddr) == Playing ? CrashLives : GlobalLives;

    /// <summary>One turn of the main loop. <paramref name="objects"/> is what the objects do in it.</summary>
    public void Frame(Action? objects = null)
    {
        uint next = R(NextLevelAddr), state = R(GameStateAddr);
        if (next == None && Level != LevelMenus && state is StateGameOver or StateContinue or Left) next = LevelMenus;
        if (next != None) Load(next);

        if (_on) Mod.BeforeObjects(M, _now, Cheat);
        LivesCrashSaw = CrashLives;
        if (R(CrashPtrAddr) != 0 && R(CrashObj + ObjState) == 0) SpawnCrash();
        objects?.Invoke();
        if (_on) Mod.AfterObjects(M, _now, d => { MaskKills++; W(d + ObjState, DoctorDead); });

        _now += 33;
        W(VBlankAddr, R(VBlankAddr) + 2);
    }

    void Load(uint level)
    {
        if (_on) Mod.LevelLoad(M, level, Cheat);
        W(NextLevelAddr, None);
        W(LevelIdAddr, level);
        bool hasCrash = level is not (LevelMenus or 45 or 56 or LevelEnding);
        W(CrashPtrAddr, hasCrash ? CrashObj : 0);
        for (uint i = 0; i < 0x200; i += 4) W(CrashObj + i, 0xCDCDCDCD); // slots are not cleared
        W(CrashObj, 1); W(CrashObj + ObjGlobal, CrashCode); W(CrashObj + ObjState, 0);
        W(BoxObj, 1); W(BoxObj + ObjGlobal, BoxCode);
        if (level != LevelMenus) W(GameStateAddr, 0);
        W(HealthAddr, level is 8 or 10 or 23 or 27 or 31 or 33 ? 2 * One : R(HealthAddr));
    }

    void SpawnCrash()
    {
        W(CrashObj + ObjLives, R(LivesAddr));
        W(CrashObj + ObjFruit, 0);
        W(CrashObj + ObjState, 41);
        W(CrashObj + ObjCreator, DoctorObj);
        W(DoctorObj, 1); W(DoctorObj + ObjGlobal, DoctorCode);
        W(DoctorObj + ObjState, R(HealthAddr) != 0 ? 1u : DoctorDead);
    }

    void SetState(uint state)
    {
        W(GameStateAddr, state);
        if (state == StateGameOver)
        {
            W(TitleStateAddr, ScreenGameOver); W(LivesAddr, 0); W(HealthAddr, 0);
        }
        else
        {
            W(LivesAddr, R(CrashObj + ObjLives));
            W(HealthAddr, DoctorAlive ? One : 0);
        }
    }

    // ---- what the player does ----

    public void Enter(uint level)
    {
        W(TitleStateAddr, ScreenMap); W(GameStateAddr, 0);
        Frame(() => W(NextLevelAddr, level));
        Frame(); Frame();
    }

    /// <summary>The end of a death: WillC WillyDoKill, then the last checkpoint.</summary>
    public void Die() => Frame(() =>
    {
        if (Level is 36 or 37 or 51 or 52) { BonusDeaths++; SetState(Playing); }
        else if (R(CrashObj + ObjLives) != 0) W(CrashObj + ObjLives, R(CrashObj + ObjLives) - One);
        else SetState(StateGameOver);
    });

    /// <summary>GoolSendEvent, with the mod in front.</summary>
    bool Send(uint from, uint to, uint what)
    {
        if (_on && Mod.FilterEvent(M, from, ref to, what) == EventAnswer.Accepted) return R(from + ObjAccepted) != 0;
        bool taken = false;
        if (to == DoctorObj && what == EventMask) { W(DoctorObj + ObjState, 1); taken = true; }
        if (to == DoctorObj && what == EventHit && DoctorAlive) { W(DoctorObj + ObjState, DoctorDead); taken = true; }
        if (to == CrashObj && what == EventHit) taken = _boxHitCrash = true;
        W(from + ObjAccepted, taken ? 1u : 0u);
        return taken;
    }
    bool _boxHitCrash;

    /// <summary>True when the mask box was used up.</summary>
    public bool BreakMaskBox()
    {
        bool taken = false;
        Frame(() => taken = Send(BoxObj, DoctorObj, EventMask));
        return taken;
    }

    /// <summary>An enemy touches Crash. True = a mask saved him.</summary>
    public bool Hit()
    {
        bool saved = false;
        Frame(() => saved = Send(CrashObj, DoctorObj, EventHit));
        return saved;
    }

    /// <summary>An iron box falls on Crash and picks the mask as target. True = Crash was hit.</summary>
    public bool IronBox()
    {
        _boxHitCrash = false;
        Frame(() => Send(BoxObj, DoctorObj, EventHit));
        return _boxHitCrash;
    }

    public void ExtraLife() => Frame(() => W(CrashObj + ObjLives, R(CrashObj + ObjLives) + One));
    public void Finish(uint how = StateContinue)
    {
        Frame(() => { SetState(how); W(NextLevelAddr, how == StateNewGem ? 45u : LevelMenus); });
        if (how == StateNewGem) { Frame(); Frame(() => { W(GameStateAddr, StateContinue); W(NextLevelAddr, LevelMenus); }); }
        W(TitleStateAddr, ScreenMap);
        Frame();
    }
    public void LeaveWithPause() { Frame(() => { SetState(Left); W(NextLevelAddr, LevelMenus); }); W(TitleStateAddr, ScreenMap); Frame(); }
    public void BeatCortex() { Frame(() => W(NextLevelAddr, LevelEnding)); Frame(); }
    public void EnterBonus(uint level)
    {
        Frame(() => { SetState(Playing); W(NextLevelAddr, level); });
        Frame(); Frame();
    }
    /// <summary>GamOC GameOver_Menu: Continue resets the lives and goes to the map.</summary>
    public void Continue() { Frame(); Frame(() => { W(LivesAddr, R(InitLivesAddr)); W(TitleStateAddr, ScreenMap); }); Frame(); }
    public void NoContinue() { Frame(); Frame(() => W(TitleStateAddr, ScreenTitle)); Frame(); }
    public void NewGame() { Frame(() => { W(LivesAddr, R(InitLivesAddr)); W(TitleStateAddr, ScreenMap); }); Frame(); }

    // ---- what the launcher does, while the game draws ----

    public byte[] SaveState() => M.Ram.ToArray();
    public void LoadState(byte[] ram) => M.LoadBytes(0x80000000u, ram);
    public void Warp(uint level) => W(NextLevelAddr, level);
    public void PokeCrash(uint field, uint v) => W(CrashObj + field, v);
}
