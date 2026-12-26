using System.Globalization;
using RecompOne.Runtime.Catalogs;
using RecompOne.Runtime.Events;
using RecompOne.Runtime.Host;
using RecompOne.Runtime.Modding;

namespace SpeedrunTimer;

/// <summary>
/// Level timer with personal bests. It only reads the game: see <see cref="RunTracker"/> for
/// when the clock runs and README.md for the rules.
/// </summary>
public sealed class SpeedrunTimerMod : IMod
{
    public const string Id = "matteo842.speedrun-timer";
    const string TimeLine = Id + ".time", BestLine = Id + ".best";
    const string ResultLine = Id + ".result", NoteLine = Id + ".note";
    const double ResultSeconds = 6;

    readonly GameReader _reader = new();
    RunTracker _run = null!;
    RecordBook _records = null!;
    TimerSettings _settings = new();
    string _region = "";
    LevelRecord? _best;
    uint _bestLevel;
    bool _shown;
    bool _failed;

    public void OnLoad()
    {
        _region = GameRegion.IsPal ? "PAL" : "NTSC-U";
        // 17 per vblank at 60 Hz, 20 at 50 Hz.
        _run = new RunTracker(GameRegion.IsPal ? 1000 : 1020);
        _records = new RecordBook(File(RecordBook.FileName));
        _settings = TimerSettings.Load(File(TimerSettings.FileName));
        Event.AddListener<VSyncEvent>(OnVSync);
        Log($"on, {_region} disc, {_records.Count} record(s)");
    }

    public void OnUnload()
    {
        Event.RemoveListener<VSyncEvent>(OnVSync);
        HideTimes();
        ModHud.Hide(ResultLine);
        ModHud.Hide(NoteLine);
    }

    static DataFile File(string name) =>
        new(ModData.Folder(Id), name, (file, text) => ModData.Write(Id, file, text), Log);

    static void Log(string text) => Console.WriteLine($"[speedrun-timer] {text}");

    void OnVSync(VSyncEvent e)
    {
        if (_failed) return;
        try
        {
            Update(e);
        }
        catch (Exception ex)
        {
            _failed = true;
            HideTimes();
            Log($"stopped: {ex}");
        }
    }

    void Update(VSyncEvent e)
    {
        var before = _run.State;
        var what = _run.Update(_reader.Read(e.Memory));
        if (_run.State == RunState.Ready && (before != RunState.Ready || _bestLevel != _run.Level))
        {
            // Settings are read again at every level, so a change needs no restart.
            _settings = TimerSettings.Load(File(TimerSettings.FileName));
            _bestLevel = _run.Level;
            _best = _records.Best(_run.Level, _region);
        }
        switch (what)
        {
            case RunEvent.Started:
                Log($"start: {LevelName(_run.Level)}{(_run.Unranked is { } why ? $" (no record: {why})" : "")}");
                break;
            case RunEvent.Cancelled:
                Log($"cancelled: {_run.CancelReason}");
                break;
            case RunEvent.Finished:
                Finish();
                break;
        }
        ShowTimes();
    }

    void Finish()
    {
        long ms = _run.GameMs;
        string time = TimeText.Time(ms, _settings.Decimals), note;
        var color = HudColor.Normal;
        if (_run.Unranked is { } why)
        {
            note = $"NO RECORD: {why}";
            color = HudColor.Muted;
        }
        else
        {
            var run = new LevelRecord(_run.Level, LevelName(_run.Level), _region, ms, _run.RealMs,
                DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            bool isNew = _records.Offer(run, out var old);
            string diff = old == null ? "" : TimeText.Difference(ms, old.GameMs, _settings.Decimals);
            note = isNew ? $"NEW RECORD {diff}".TrimEnd() : diff;
            if (isNew)
            {
                color = HudColor.Good;
                _best = run;
                if (!_records.Save())
                {
                    note += " (NOT SAVED)";
                    Log("the record could not be saved");
                }
            }
        }
        Log($"finish: {LevelName(_run.Level)} {TimeText.Time(ms, 2)} game, {TimeText.Time(_run.RealMs, 2)} real, {note}");
        if (!_settings.ShowResult) return;
        ModHud.Show(ResultLine, time, HudSpot.Top, color, ResultSeconds);
        ModHud.Show(NoteLine, note, HudSpot.Top, color, ResultSeconds);
    }

    void ShowTimes()
    {
        if (_run.State == RunState.None)
        {
            HideTimes();
            return;
        }
        // Lines stack in the order they first appear: the time goes first.
        _shown = true;
        if (_settings.ShowTime)
            ModHud.Show(TimeLine, TimeText.Time(_run.GameMs, _settings.Decimals), HudSpot.TopRight,
                _run.Unranked == null ? HudColor.Normal : HudColor.Muted);
        else ModHud.Hide(TimeLine);
        if (_settings.ShowBest && _best != null)
            ModHud.Show(BestLine, $"BEST {TimeText.Time(_best.GameMs, _settings.Decimals)}", HudSpot.TopRight, HudColor.Good);
        else ModHud.Hide(BestLine);
    }

    void HideTimes()
    {
        if (!_shown) return;
        _shown = false;
        ModHud.Hide(TimeLine);
        ModHud.Hide(BestLine);
    }

    static string LevelName(uint level) =>
        Catalog.Levels.TryGet(level, out var info) ? info.Name : $"Level {level}";
}
