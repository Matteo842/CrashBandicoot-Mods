# Hardcore

One life, no Aku Aku. Die once and it is game over: how many levels can you finish?

Needs launcher 3.0 and the American disc (SCUS-94900). With the European disc the mod turns itself off.

## The rules

- You always have a single life. Extra lives do not help the run.
- Masks give no protection. A mask crate breaks and nothing happens; bosses do not hand you masks either.
  In Lights Out and Fumbling in the Dark the mask still gives light, because the level is black without it, but it does not protect you.
- One death and the game's own Game Over follows. Checkpoints do not help.
- Bonus rounds are as always: dying there costs nothing.

## The run

A run starts in the first level you enter and ends at the game over, or when you go back to the title screen.
The text on the right shows how many **different** levels you finished; the best run is kept.
If you close the game in the middle of a run, the levels finished so far count.

Loading a save state, using a cheat or the level warp makes the run **not valid**: you can go on playing, but it sets no record.
Go back to the title screen to start a new one.

## Your saves

Your saves are safe. The mod never writes to the memory card, and your real number of lives is kept while you play:
if you save during a run, the save has the lives you really have, plus the extra lives you picked up.
After a game over, choose *Continue* and you get them back.

Two things work as in the normal game:

- *Continue* takes you back to the progress of your last save. Levels and gems you never saved are lost, so save when the game offers it.
- A save state made on the Game Over screen itself does not know about your lives: loading it gives the 4 lives of any Continue.

Turn the mod off in the launcher and restart: everything is back to normal.

## Settings

`mods/.data/matteo842.hardcore/settings.json`, read when the game starts:

```json
{
  "oneLife": true,
  "noMask": true,
  "showText": true
}
```

Only runs with both `oneLife` and `noMask` on can set a record. The best run is in `records.json`, in the same folder.
A file with a mistake in it is not deleted: it is renamed (`settings.json.broken-1`) and a new one is made.
