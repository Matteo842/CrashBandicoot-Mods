# Chaos Mod

In the levels of Crash Bandicoot: Recompiled, every 20 to 30 seconds something goes wrong
with the controls for a few seconds. The name of the next effect shows at the top of the
screen 2 seconds before it starts, then with a countdown while it lasts.

Needs launcher 3.0. Works at every frame rate, on every system.

## Effects

| On screen | What happens |
| --- | --- |
| LEFT AND RIGHT SWAPPED | Left is right and right is left (stick too) |
| UP AND DOWN SWAPPED | Up is down and down is up (stick too) |
| JUMP AND SPIN SWAPPED | The jump button spins, the spin button jumps |
| JUMPY CRASH | Crash also jumps by himself now and then |
| DIZZY CRASH | Crash also spins by himself now and then |
| NO SPIN | The spin button does nothing |
| NO JUMP | The jump button does nothing, for 2.5 seconds at most |
| STICKY BUTTONS | Released buttons stay pressed a moment longer |

An effect does not come twice in a row, unless it is the only one possible.

## Fair play

- Nothing happens in menus, on the map, in demos, while the game loads, in the first seconds
  of a level or bonus round, or right after a death. Dying ends the current effect.
- Pausing stops the clock and gives you the normal buttons. Start and Select are never changed.
- A jump you have already started is not cut short.
- NO JUMP never comes in levels where waiting can kill you: Boulders, Boulder Dash, Hog Wild,
  Whole Hog, Upstream, Up The Creek, Road to Nowhere, The High Road and Slippery Climb.
- The mod changes only the buttons. It does not touch the game's memory or your saves.

## Settings

The first start with the mod makes `mods/.data/matteo842.chaos-mod/settings.json` in the
game's folder. Change it with a text editor, then restart the game. Updates of the mod keep it.

| Option | Default | Meaning |
| --- | --- | --- |
| `everySecondsMin`, `everySecondsMax` | 20, 30 | Seconds from the start of an effect to the next, a random value between the two (5 to 600) |
| `effectSeconds` | 8 | How long an effect lasts (2 to 120) |
| `warningSeconds` | 2 | How early the next effect is announced (1 to 5) |
| `safeSeconds` | 8 | Quiet time at the start of a level and after a death (3 to 60) |
| `showText` | true | Text on screen |
| `seed` | null | A whole number gives the same order of effects in every run |
| `effects` | all true | `false` turns that effect off |

If the file has a mistake, the mod uses the default settings, leaves your file as it is and
writes the reason in the log. Delete the file to get a new one.
