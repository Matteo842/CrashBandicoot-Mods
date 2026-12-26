# Speedrun Timer

A clock for every level, with your best time. Needs launcher 3.0 or newer. Windows, Linux, macOS and Android.

- **Top right:** the time of this run, and your best for the level under it.
- **At the end of the level:** the final time, and **NEW RECORD** with the difference when you beat your best.
- **Grey time:** this run cannot become a record (see below).

The mod only reads the game. It does not change it, and it never uses the network.

## What is timed

| | |
| --- | --- |
| **Start** | The first moment you can move Crash after the level has loaded: his warp in, his first fall or the opening scene of N. Sanity Beach is over. On the hog: when the ride starts. |
| **Stop** | The moment the exit platform takes Crash. Against a boss: the moment the game sends the winning Crash off. |
| **Deaths** | The clock runs on, also while Crash comes back. |
| **Pause** | Does not count. |
| **Loading** | Does not count. |
| **Bonus rounds** | Count, as a part of the level you chose to play. Loading them and the save screen after them do not count. |

The start and the stop are the ones fans use for
[Crash 1 time trials](https://spyrospeedruns.proboards.com/thread/5/crash-bandicoot-1-time-trials): from the floor to
the platform. Those rules say nothing about bonus rounds. A full-game run does not stop its clock for them, so this one
does not either.

### Game time, not a stopwatch

The clock is the game's own: the one that moves Crash. It gives the same time at 30 FPS, 60 FPS and any higher rate, it
stands still in the pause, and a slow disc or a slow PC does not cost you time. When the game itself runs slower than
real time ("25 FPS (PAL speed)"), the clock runs slower with it, so nobody wins or loses by it.

The real time from start to stop, with pauses and loading, is kept too: `realMs` in `records.json`.

### No time at all

These end the run: leaving to the map, game over, loading a save state, a Dev Menu warp. The title screen's demo is not
timed. After loading a save state the clock comes back with the next level you enter from the map.

### No record (grey time)

- a cheat was on, even for a moment;
- the level was entered with a Dev Menu warp;
- another mod that changes the game is on: every mod whose category is not quality of life, textures, audio or tools.
  The message at the end names it.

The launcher's own options (frame rate, widescreen, analog movement, help mask after deaths and so on) are allowed.

## Files

They are in `mods/.data/matteo842.speedrun-timer/` and survive updates of the mod.

**`records.json`** holds one best time per level, with its date. US and European discs have their own records.

- *Reset everything:* close the game and delete the file.
- *Reset one level:* close the game and remove that level's `{ ... }` block (and the comma before or after it).

**`settings.json`** is read again every time a level starts:

| Setting | Default | |
| --- | --- | --- |
| `showTime` | `true` | The running time, top right. |
| `showBest` | `true` | Your best, under it. |
| `showResult` | `true` | The large message at the end of the level. |
| `decimals` | `2` | `2` = hundredths, `1` = tenths. |

Records are kept also when everything is hidden.

If one of the files is broken, the mod keeps it as `records.broken-<date>.json` (or `settings.broken-...`), says so in
the log, and starts a new one.

## Discs

US (SCUS-94900) and European (SCES-00344).

Code license: [MIT](../LICENSE).
