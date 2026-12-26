using RecompOne.Runtime.Modding;

/// <summary>The mod's lines on the game picture.</summary>
public static class HardcoreText
{
    const string Run = HardcoreMod.Id + ".run", Best = HardcoreMod.Id + ".best", Message = HardcoreMod.Id + ".note";
    static string? _run, _best;

    public static void Lines(string run, string? best)
    {
        if (run != _run) ModHud.Show(Run, _run = run);
        if (best == _best) return;
        _best = best;
        if (best == null) ModHud.Hide(Best);
        else ModHud.Show(Best, best, HudSpot.TopRight, HudColor.Muted);
    }

    /// <summary>Hides the two lines that stay; a message goes away by itself.</summary>
    public static void Hide()
    {
        if (_run == null) return;
        _run = _best = null;
        ModHud.Hide(Run);
        ModHud.Hide(Best);
    }

    public static void Note(string text, bool good) =>
        ModHud.Show(Message, text, HudSpot.Top, good ? HudColor.Good : HudColor.Normal, seconds: 8);
}
