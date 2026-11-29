# LaserEdit changelog

## 0.2.1

- Information tab reordered: Conditions, Stages, Centres, Aerodynamics, Maximum angular acceleration.
- Stages now show "here / vacuum" in one column each, as Kerbal Engineer does, and each stage's mass at its start and
  end; the total row has the craft's wet and dry mass (the separate Mass section is gone).
- The planet's name is centred between its arrows.

## 0.2.0

The Information tab, in the editor and (read-only, for the active vessel) in flight.
- Conditions: any planet, an altitude, and a speed for drag and control surfaces. Shows the pressure, density,
  gravity and speed of sound there.
- Mass: wet and dry.
- Stages: delta-v, ISP and TWR at the chosen planet and altitude and in vacuum, and burn time. Uses stock's staging
  simulation, with ISP and thrust recalculated for the conditions; TWR uses the chosen planet's gravity.
- Aerodynamics: drag flying nose first (stock drag cubes, wings' own drag), maximum speed in level flight and
  climbing straight up (engines' speed and air-density curves included), and a graph of drag, thrust and
  drag + weight against speed.
- Maximum angular acceleration in pitch, yaw and roll, in the air at the chosen speed and in vacuum, from reaction
  wheels, RCS and control surfaces (each can be switched off), with a graph against speed.
- Centres of mass, lift and thrust from the root part, and the distances between them.

## 0.1.2

- Fixed the window flickering when clicked or scrolled.

## 0.1.1

- The window follows KSP's UI scale setting, with larger text.
- Fixed the squashed window: the title no longer sits on the tabs, and the tab's contents get their full height
  (scrolling only when they don't fit on screen). Wrapped hints no longer overlap the rows below them.

## 0.1.0

First version: the editor tools.
- One window (toolbar button) with Information, Global and Part tabs, in the dark theme with orange accents.
- Rotation snap angle (rotate tool and radial placement) and a fine angle for Shift.
- Move snap: relative steps from where the part was grabbed, or a grid through the hangar's origin; a fine step for
  Shift; unlimited move (no stock limit on moving a part clear of its parent).
- Rigid attachment and autostrut mode for every part at once.
- Tanks: every resource on the craft, each set to the same fill in all its tanks.
- Part settings: typed position and rotation, relative to the parent part or the craft, with step buttons; symmetry
  counterparts follow; one undo step each.
- Move/rotate tool location per part: Auto, Center, Left, Right, Back, Front, Top, Bottom.
- Rebindable hotkeys: snap angle up/down, grid mode, centre on parent (along and across), straighten, open the window.
