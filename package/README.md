# LaserEdit 0.2.1

Precise editing for the VAB and SPH: snapping and a grid, typed positions and angles, a movable move/rotate tool,
whole-craft joint and tank settings, and craft information for any planet and altitude. LaserEdit's own procedural
parts are on the way.

LaserEdit replaces **Editor Extensions Redux** and **Precise Editor**: remove them (both change the move and rotate
tools, and they'd fight).

## Install

Copy the `LaserEdit` folder into `GameData`. KSP 1.12.5. No other dependencies for now.

## The window

The LaserEdit button in the editor's toolbar opens one window with three tabs.

**Information** (also in flight, from the toolbar there, for the active vessel):
- *Conditions*: the planet (any, modded ones included), the altitude, and a speed for drag and control surfaces. In
  flight, Here takes the vessel's planet, altitude and speed.
- *Stages*: delta-v, ISP and TWR as "here / vacuum" (here: the chosen planet and altitude), each stage's mass at its
  start / end, and burn time; the total row has the craft's delta-v and its wet / dry mass. Stock's staging
  simulation decides what burns when (turn on delta-v in KSP's settings); LaserEdit recalculates ISP and thrust for
  the conditions, and TWR uses the chosen planet's gravity.
- *Centres*: mass, lift and thrust in metres from the root part (x right, y towards the nose, z down), and how far
  lift and thrust are from the centre of mass.
- *Aerodynamics*: drag flying nose first at the chosen speed (stock drag model), the maximum speed in level flight
  (thrust = drag) and climbing straight up (thrust = drag + weight) with the first stage's engines, and a graph.
  Jets are assumed to get enough intake air.
- *Maximum angular acceleration*: pitch, yaw and roll in the air (at the chosen speed) and in vacuum, from reaction
  wheels, RCS and control surfaces (buttons switch each on and off), with a graph against speed.

**Global**
- *Snap*: the stock snap toggle (C) switches LaserEdit's snapping on and off too.
  - Rotation snap: the angle the rotate tool and radial placement snap to (Shift: the fine angle).
  - Move snap, relative: the move tool moves in steps from where the part was when you grabbed it (Shift: the
    fine step).
  - Move snap, grid: part origins snap to a grid of the chosen size through the hangar's origin, whatever their
    starting position (with a 0.1 m grid, an origin can be at 0.1 but not 0.05).
  - Unlimited move: the move tool can take a part clear of the part it's attached to.
- *Joints*: rigid attachment on or off, and an autostrut mode, for every part at once (parts with a forced autostrut
  mode are left alone). They're advanced tweakables: turn those on in KSP's settings to see them on parts.
- *Tanks*: every resource on the craft, with a slider that sets all tanks holding it to the same fill. Empty all /
  Fill all.
- *Hotkeys*: click one and press the new key (Esc cancels, Backspace clears).

**Part**: right-click a part, or pick it up with the move or rotate tool.
- Position and rotation: type exact values (Enter applies), or step with − and + by the snap values (Shift: fine).
  Relative to the parent part or to the craft (the root part's origin and axes). Symmetry counterparts follow, and each
  change is one undo step.
- Move/rotate tool location: Auto (stock), Center, Left, Right, Back, Front, Top, Bottom. These are points on the
  part's box in its own axes (Top/Bottom along its length). The rotate tool turns the part about that point. Kept until
  you leave the editor.

## Hotkeys

| Default | Does |
|---|---|
| B / Shift+B | Next / previous rotation snap angle (1, 2.5, 5, 10, 15, 22.5, 30, 45, 90°) |
| G | Grid mode on/off |
| V | Centre the surface-attached part under the mouse along its parent's length |
| H / Shift+H | Centre it across its parent (Z / X) |
| T | Straighten the part under the mouse: its angles to its parent rounded to the snap angle |
| (none) | Open/close the window |

Stock keys still work: C snap on/off, Space reset rotation, Shift fine steps.

## Settings

`GameData/LaserEdit/PluginData/settings.cfg`. Problems: look for `[LaserEdit]` lines in `KSP.log`.

## Licence

Code MIT; configs and assets CC BY-SA 4.0.
