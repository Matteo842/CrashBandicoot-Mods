using RecompOne.Runtime.Config;
using RecompOne.Runtime.Context;
using RecompOne.Runtime.Dispatch;
using RecompOne.Runtime.Host;
using RecompOne.Runtime.Host.Cheats;
using RecompOne.Runtime.Memory;
using RecompOne.Runtime.Modding;

/// <summary>
/// One life and no Aku Aku. This file only connects the game's functions to
/// <see cref="HardcoreGame"/>; the addresses are those of the NTSC-U disc (SCUS-94900).
/// </summary>
public sealed class HardcoreMod : IMod
{
    public const string Id = "matteo842.hardcore";

    const uint NsInit = 0x80015B58u;             // loads a level, its id is in A1
    const uint GoolUpdateObjects = 0x8001D5ECu;  // updates every object, once per frame
    const uint GoolSendEvent = 0x80024040u;      // (sender, recipient, event, argc, argv)

    static HardcoreGame? _game;

    // Interpolated FPS: between two steps of the game there are passes that only draw, on a
    // copy of the memory that is thrown away. Nothing done there would last, so stay out.
    static HardcoreGame? Game => FramePacing.InterpRenderPass ? null : _game;

    public void OnLoad()
    {
        // The three functions above have no known address on the European disc.
        if (GameRegion.IsPal)
        {
            Console.WriteLine("[hardcore] off: the European disc is not supported");
            return;
        }
        var settings = HardcoreFiles.LoadSettings();
        _game = new HardcoreGame(settings, new HardcoreRun(settings));
        Console.WriteLine($"[hardcore] on: one life {settings.OneLife}, no mask {settings.NoMask}, text {settings.ShowText}");
    }

    public void OnUnload()
    {
        _game = null;
        HardcoreText.Hide();
    }

    [PreHook("main", Address = NsInit)]
    static bool BeforeLevelLoad(CpuContext c, IMemory m)
    {
        Game?.LevelLoad(m, c.A1, HostCheats());
        return true;
    }

    [PreHook("main", Address = GoolUpdateObjects)]
    static bool BeforeObjects(CpuContext c, IMemory m)
    {
        Game?.BeforeObjects(m, Environment.TickCount64, HostCheats());
        return true;
    }

    [PostHook("main", Address = GoolUpdateObjects)]
    static void AfterObjects(CpuContext c, IMemory m) =>
        Game?.AfterObjects(m, Environment.TickCount64, doctor => SendAway(c, m, doctor));

    [PreHook("main", Address = GoolSendEvent)]
    static bool BeforeEvent(CpuContext c, IMemory m)
    {
        if (Game is not { } game) return true;
        uint recipient = c.A1;
        if (game.FilterEvent(m, c.A0, ref recipient, c.A2) == HardcoreGame.EventAnswer.Accepted)
        {
            c.V0 = 0xFFFFFF01u; // the function's own "success"
            return false;
        }
        c.A1 = recipient;
        return true;
    }

    static string? HostCheats()
    {
        if (CheatManager.WarpPending) return "LEVEL WARP";
        return CheatConfig.InfiniteLives || CheatConfig.InfiniteWumpa || CheatConfig.LevelSelect
            || CheatConfig.GodMode || CheatConfig.Fly ? "CHEATS" : null;
    }

    /// <summary>The event the game itself uses to remove Aku Aku (DoctC KillDoctor).</summary>
    static void SendAway(CpuContext c, IMemory m, uint doctor)
    {
        const uint eventKillDoctor = 0x1300u;
        var saved = c.Snapshot();
        try
        {
            uint sp = (c.SP - 0x40u) & ~7u;
            m.WriteU32(sp + 0x10u, 0u); // argv: none
            c.SP = sp;
            c.A0 = 0u;
            c.A1 = doctor;
            c.A2 = eventKillDoctor;
            c.A3 = 0u;
            Dispatcher.Call(c, m, GoolSendEvent);
        }
        finally
        {
            c.Restore(saved);
        }
    }
}
