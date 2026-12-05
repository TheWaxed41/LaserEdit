# LaserEdit 0.6.2

Precise editing for the VAB and SPH: snapping and a grid, typed positions and angles, a movable move/rotate tool,
whole-craft joint and tank settings, craft information for any planet and altitude, and procedural wings, control
surfaces and structural panels.

LaserEdit replaces **Editor Extensions Redux** and **Precise Editor**: remove them (both change the move and rotate
tools, and they'd fight).

## Install

Copy the `LaserEdit` folder into `GameData`. KSP 1.12.5. ModuleManager is only needed to hide B9 Procedural Wings' parts.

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
  - Move snap, grid: the move tool puts a part's position, as the Part tab shows it (relative to the parent part or
    the craft, whichever is chosen there), on a multiple of the grid, whatever its starting position (with a 0.1 m
    grid: 0.1 or -0.2, never 0.05 or -0.0875).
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

## Procedural parts

Bobleft Aerospace & Co. makes three: the **Procedural Wing** (Aero, unlocked with Aviation), the **Procedural
All-Moving Control Surface** (Aero, Stability) and the **Procedural Structural Panel** (Structural, General
Construction). Attach them to the side of something, then right-click and choose **Edit shape**:
- *Top view* (span to the right, nose up; the cross is where the part attaches): click a corner or a side to pick
  it, drag it to move it. A dragged side keeps its angle; its neighbours stretch. Corners snap to the grid (size and
  on/off at the top right). The outline must stay convex; one side may be zero, for a triangle. Click empty space to
  pick nothing. Right-drag pans, the wheel zooms, Fit re-centres.
- *Lower view*: follows the pick. The root or tip section (nose to the left) for the root or tip side or a corner
  on it, or the leading or trailing side seen square on (thickness along the span) for those sides. Drag a box up or
  down for that corner's thickness, the outline for both corners. Thickness is exaggerated; the caption says how
  much and the grid's step. The top view is shaded by thickness: lighter is thicker.
- *Values*: the picked corner's position and thickness, or the picked side's edge profile (< none, round, sharp,
  wedge >) and width; the control surface's pivot line; the colours of the surface and the edges. Typed values apply
  on Enter.
- *Fuel*: in the wing's part menu (Fuel < >): LF + Ox, LiquidFuel, Oxidizer, Monopropellant, Xenon, liquid hydrogen
  when a mod adds it, or none. Capacity follows the inside volume. Other fuels can be added with a patch (see
  `TankTypes.cfg`).
- Edges lie inside the outline you draw. Lift and mass match stock wings of the same area; thicker is heavier.
- Symmetry counterparts follow; each finished change is one undo step.

### Curved wing, control surface and panel

**Procedural Curved Wing**, **Procedural Curved All-Moving Control Surface** and **Procedural Curved Structural
Panel** (same tech as the flat ones): two straight sides meeting at a corner, and a curved side between their ends.
- The curve passes through its middle box: drag it out for a rounded tip or in for a crescent (as long as the curve
  doesn't cross the straight sides). Drag the curve itself to move it whole.
- Thickness at the three corners and at the curve's middle. Picking the curve (or its end corner) shows it along its
  length in the lower view.
- Edges on any of the three sides, curved one included.
- The control surface turns about one of its straight sides: `< Leading side / Root side >` under Hinge (the hinge
  side is shaded in the top view).

### Procedural tanks

The **Procedural Tank** (Fuel tanks, Basic Rocketry) and the **Procedural Structural Tank** (Structural, General
Construction): right-click, **Edit shape**.
- *Top view* (looking down the tank): the picked end's boxes: its radius, or a rectangle's width, depth and corner
  radius; for the top end, its centre (drag it to shift the top sideways). Click the other end's outline to pick it.
- *Side view*: drag the bottom's and the top's width boxes, the top's centre (up and down: height; sideways: offset)
  and the curve points. The side passes through the points (up to two: *Add a point* in the values column).
- Each end is round or a rectangle with rounded corners (`< Round >` in the values column), so one tank can be an
  adapter. Nothing can be zero.
- Fuel: the same list as the wing's, in the part menu (LF + Ox to start). Capacity and tank mass like stock tanks of
  the same volume; the structural tank holds nothing and weighs like stock structural fuselages of the same area.
- Parts on the ends move with them as the tank changes; parts on the side stay on the surface.

With B9 Procedural Wings installed, its parts are hidden from the part list (craft that use them still load).
**Textures.** Without Textures Unlimited the parts use LaserEdit's own panels, coloured in the shape window. With
Textures Unlimited and TURD's B9 Procedural Wings textures (`GameData/TURD/TU_B9_ProcWings`), the parts' menus get
texture switches instead: Surface and Edges on the wings, control surfaces and panels, Tank on the tanks. The options
are B9's (Standard, Reinforced, LSRI, HSRI and their Alt versions, plain or recolourable "Bob Ross"), plus the
Procedural Parts metal when Procedural Parts is installed; recolour them in TU's recolour window.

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
