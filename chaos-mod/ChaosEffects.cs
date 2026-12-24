/// <summary>Buttons as the engine sees them: bit set = pressed (the game's pad is the other way round).</summary>
public static class Pad
{
    public const ushort Up = 1 << 4, Right = 1 << 5, Down = 1 << 6, Left = 1 << 7;
    public const ushort Cross = 1 << 14, Square = 1 << 15;
    public const ushort Jump = Cross, Spin = Square;
}

public enum Effect
{
    None,
    LeftRightSwapped,
    UpDownSwapped,
    JumpSpinSwapped,
    RandomJumps,
    RandomSpins,
    NoSpin,
    NoJump,
    StickyButtons,
}

/// <param name="Key">Name in settings.json.</param>
/// <param name="Title">Text on screen.</param>
/// <param name="MaxSeconds">Never lasts longer than this, whatever the settings say.</param>
public sealed record EffectInfo(Effect Id, string Key, string Title, double MaxSeconds = double.MaxValue)
{
    // Levels where being unable to jump for a moment can be deadly by itself: chases
    // (Boulders, Boulder Dash), hog rides (Hog Wild, Whole Hog), ground that sinks, falls
    // or slides away (Upstream, Up The Creek, Road to Nowhere, The High Road, Slippery Climb).
    static readonly uint[] JumpNeeded = [14, 19, 17, 30, 15, 24, 20, 22, 46];

    public bool AllowedIn(uint level) => Id != Effect.NoJump || Array.IndexOf(JumpNeeded, level) < 0;

    public static readonly EffectInfo[] All =
    [
        new(Effect.LeftRightSwapped, "leftRightSwapped", "LEFT AND RIGHT SWAPPED"),
        new(Effect.UpDownSwapped, "upDownSwapped", "UP AND DOWN SWAPPED"),
        new(Effect.JumpSpinSwapped, "jumpSpinSwapped", "JUMP AND SPIN SWAPPED"),
        new(Effect.RandomJumps, "randomJumps", "JUMPY CRASH"),
        new(Effect.RandomSpins, "randomSpins", "DIZZY CRASH"),
        new(Effect.NoSpin, "noSpin", "NO SPIN"),
        new(Effect.NoJump, "noJump", "NO JUMP", MaxSeconds: 2.5),
        new(Effect.StickyButtons, "stickyButtons", "STICKY BUTTONS"),
    ];
}
