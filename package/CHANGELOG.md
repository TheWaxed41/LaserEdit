# LaserEdit changelog

## 0.6.4

- New hotkey T: turns surface attachment off (or back on) for the part you're placing, as Editor Extensions did.
  Straighten moved to Shift+T (also for settings saved before).

## 0.6.3

- The flat control surface's pivot line has a node at each end of the part (hollow boxes); drag either up or down to
  move and angle the line (it turns about the other node). The values column gives where the line crosses the
  root and tip ends instead of a chord position and an angle.

## 0.6.2

- Shape window: a picked side has a Thickness value; typing one sets both its corners (and a curved side's middle).
- The flat control surface's pivot line can be turned: drag the hollow box past its root end, or type its Angle
  (from the span, up to 80° either way). The solid box still moves it.

## 0.6.1

- Grid mode snaps positions in the Part tab's frame (relative to the parent part or the craft, as chosen there)
  instead of the hangar's, so the position the Part tab shows is always a multiple of the grid.

## 0.6.0

- Edges have straight borders: each edge is its own strip along its side (mitred where two edges meet) and the flat
  middle its own region, instead of a grid whose squares were coloured as edge or surface (the blocky borders on
  slanted and curved sides).
- Edges are textured along their length and round their profile (as B9 Procedural Wings' edges), with their own
  built-in texture.
- Textures Unlimited: with TURD's B9 Procedural Wings textures installed, B9's texture sets (default and
  recolourable) for the surface, the edges and the tanks, switched in the part menu; Procedural Parts' metal too
  when it's installed.

## 0.5.0

Curved procedural parts (phase 5), by Bobleft Aerospace & Co.:
- Procedural Curved Wing, Curved All-Moving Control Surface and Curved Structural Panel: two straight sides and a
  curved side through a middle point you drag, bending out or in.
- Thickness at the three corners and the curve's middle; edges on any side; the lower view shows the curve along its
  length when it's picked.
- The curved control surface turns about the straight side you choose (leading or root).

## 0.4.1

- Procedural parts can be shaped when they aren't attached to the craft (loose in the editor or held); the shape
  window now closes only when the part is deleted.

## 0.4.0

Procedural tanks (phase 4), by Bobleft Aerospace & Co.:
- Procedural Tank (Basic Rocketry) and Procedural Structural Tank (General Construction).
- Each end round or a rectangle (width, depth, corner radius); height; the top can be offset sideways; up to two
  points the side curves through. Shape window with a top and a side view, grid snapping and typed values.
- Fuel from the same list as wings (part menu); stock-like capacity, tank mass and cost by volume; structural tanks
  by outside area.
- Stack nodes follow the ends and take their size; attached parts move with the ends, surface-attached parts stay on
  the side.

## 0.3.2

- Shape window: the view under the top view follows what's picked. The root or tip section for the root or tip side
  (or a corner on it), the leading or trailing side seen square on (thickness along the span) for those sides. Drag a
  box for one corner, the outline for both; the view keeps its scale during a drag.
- The top view is shaded by thickness (lighter is thicker, edges included); the lower view has a grid.
- Clicks on LaserEdit's windows no longer pick or select the part behind them (in move and rotate mode the editor
  picks parts without honouring input locks; invisible UI panels now sit under the windows).
- Information tab: the stages table's columns fit their contents, values centred under their headings.

## 0.3.1

- Shape window: lines are drawn inside the views (they were misplaced, or spilled out of the window, at UI scales
  other than 100%); lighter blue.
- Pick corners and sides by clicking them in the top view (the pick buttons are gone); drag a side to move it at the
  same angle.
- Side view: drag the root or tip outline to thicken that side; with a side picked, its two corners move together.
- The edge profile is picked with < > arrows; the window's title is the part's name.
- Wing fuel moved to the part menu, with more fuels (Monopropellant, Xenon, Oxidizer, liquid hydrogen if installed)
  and room for modded ones (LASEREDIT_TANK_TYPE nodes, TankTypes.cfg). Craft from 0.3.0 keep their fuel.

## 0.3.0

Procedural parts, made by Bobleft Aerospace & Co.:
- Procedural Wing (Aviation), Procedural All-Moving Control Surface (Stability), Procedural Structural Panel (General
  Construction).
- Right-click one in the editor and choose Edit shape: a blueprint window with a top view and a side view, on a grid
  the corners snap to. Drag the corners (any four-cornered convex outline; one side may be zero, for a triangle),
  the thickness at each corner, and the control surface's pivot line; or type exact values.
- An edge on any side: round, sharp or wedge, of any width, inside the outline (the outline is the exact silhouette).
- Lift and mass like stock for the same area (lift rating = area / 3.52 m²); panels weigh like stock structural
  panels; both scale with thickness.
- Wings can carry LiquidFuel or LiquidFuel + Oxidizer, by their inside volume.
- Built-in stock-like panel texture, with a colour for the surface and one for the edges.
- Symmetry counterparts follow every change; mirrored ones are mirrored (wedge edges stay on the right side).
- When B9 Procedural Wings is installed, its parts leave the part list (craft using them still load).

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
