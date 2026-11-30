# LaserEdit

An editor mod for KSP 1.12.5: precise placement, snapping and grid, whole-craft joint and tank settings, craft
information, and its own procedural parts. It replaces Editor Extensions Redux and Precise Editor. The player README
and changelog are in `package/`.

Built in phases (one version each):

1. **0.1.0, editor tools**: the window (Information / Global / Part tabs), snapping, grid mode, unlimited offset,
   hotkeys, rigid attachment and autostruts for all parts, tank fill, typed positions and angles, the move/rotate tool
   location.
2. **0.2.0, the Information tab** (delta-v, ISP, mass, TWR, drag, max speed, angular acceleration, centres of
   mass/lift/thrust), in the editor and in flight.
3. **0.3.0, procedural wing, all-moving control surface and structural panel**, with the blueprint editor.
4. **0.4.0, procedural fuel and structural tanks**, with their own shape window.
5. **0.5.0, curved wing, control surface and panel** (the same module and window as the flat ones).

## Layout

| Path | What |
|---|---|
| `src/Core/` | Pure logic, no Unity or KSP (unit-tested): `Snap` (rounding, grid, relative offsets, angle presets, number input/format), `Hotkey` (bindings as text), `ToolAnchor` (tool locations on a part's box), `TankFill`, `Flight` (rocket equation, combined ISP, TWR, gravity, dynamic pressure, max-speed root finding, interpolation), `Inertia` (inertia tensor from point masses and boxes), `Units` (display, graph axes), `TankMix` (a tank type's resources and capacity), `TankShape` + `TankMesh` (procedural tank: ends, curve, offset, volume, area, mesh, hull, save format), `WingShape` (procedural outline, thickness, edges, validation, save format, lift/mass/cost/volume) and `WingMesh` (the mesh, collision hull and sections) |
| `src/Ksp/` | KSP glue: `LaserEditEditor` (editor add-on: toolbar button, hotkeys, input locks, which part the Part tab edits), `LaserEditFlight` (flight add-on: Information only), `MainWindow` + `InfoTab` (the IMGUI window), `InfoCalc` (the Information tab's numbers: `Craft`, `Conditions`, `EngineModel`, drag/lift), `Graph` (line graphs drawn into a texture), `ModuleLaserWing` (the procedural parts), `ShapeEditor` (the blueprint window), `Canvas` (software-drawn pictures for it), `ClickBlocker` (uGUI panels under the windows), `TankTypes` (fuel types from config), `TankResources` (sizing a part's tanks), `ModuleLaserTank` + `TankEditor` (the procedural tanks and their window), `WingTextures` (the panel texture), `NumberFields` (typed values for both windows), `Style` (the dark/orange skin and toolbar icon, made at run time), `GizmoHook` (takes over the move/rotate tool callbacks), `PartMover` (typed moves and rotations with symmetry and undo; tool locations; centring), `EditorAccess` (the editor's private members, by reflection), `CraftTools` (rigid attachment, autostruts, tank fill), `Settings`, `Log` |
| `configs/` | `TankTypes.cfg` (LASEREDIT_TANK_TYPE: the fuels), `Parts/` (the eight procedural parts), `Patches/HideB9ProceduralWings.cfg` |
| `assets/` | `Parts/empty.mu`, the empty model the procedural parts name (made by `tools/blender/empty_model.py`, committed) |
| `package/` | Player README and CHANGELOG (shipped) |
| `tests/` | Console test program for `src/Core` |
| `tools/` | `build.py` (plugin), `package.py` (assemble + zip, `--deploy`), `make.py` (all of it), `release.py` (GitHub release), `localconfig.py` |

## Build

`config.local.json` (copy `config.example.json`) sets `kspRoot`, a KSP folder holding `KSP_x64_Data/Managed` (or set
the `KSP_ROOT` environment variable). Needs Python 3 and the .NET SDK 8+.

```
python3 tools/make.py              # plugin + tests + package -> release/LaserEdit-<version>.zip
python3 tools/make.py --deploy     # ...and install into kspRoot's GameData (KSP must be closed; settings are kept)
```

Windows: `py tools\make.py --deploy`. Single steps: `python3 tools/build.py`;
`DOTNET_ROLL_FORWARD=Major dotnet run --project tests/LaserEdit.Tests.csproj -c Release`; `python3 tools/package.py`.

## How it hooks into the editor

No Harmony and no compile-time references to other mods. The editor's private members are bound by reflection in
`EditorAccess` (names from decompiling KSP 1.12.5's Assembly-CSharp); if one is missing, that feature switches off
and `KSP.log` says so (`[LaserEdit]` lines).

- **Move tool.** The stock gizmo (`EditorGizmos.GizmoOffset`) calls a private `onGizmoMove` callback
  (`EditorLogic.onOffsetGizmoUpdate`), which puts the part at the gizmo. `GizmoHook` swaps in its own handler, which
  does the same work (part position, `attPos`, the stock offset limit, `EditorLogic.UpdateSymmetry`, the
  `PartOffsetting` event) plus:
  - snapping: relative steps (the drag's length rounded to the step) or grid mode (every coordinate of the part's
    origin rounded to the grid, which passes through the hangar's world origin). The gizmo's own snapping (`useGrid`)
    is switched off so the drag arrives unsnapped. Snap follows the stock snap toggle (`GameSettings.VAB_USE_ANGLE_SNAP`,
    key C); Shift (`Editor_fineTweak`) uses the fine step;
  - the unlimited offset (the stock limit, `EditorGeometryUtil.TestPartBoundsSeparate`, is skipped);
  - the tool location: the gizmo sits at an anchor on the part's box and the part keeps its distance from it.
- **Rotate tool.** The stock snap is kept, with LaserEdit's angles written into the gizmo's private
  `gridSnapInterval`/`gridSnapIntervalFine` each frame (`EditorLogic.srfAttachAngleSnap` too, for radial placement).
  The stock `onGizmoRotate` runs first; with a tool location other than Auto the part is then moved so the anchor
  stays put, and symmetry is updated again. `EditorLogic.gizmoPivot` is set to the anchor so stock's own pivot
  correction agrees.
- **Typed values** (`PartMover.Apply`) do what the tools do: the reference transform, `attPos`/`attRotation`,
  `UpdateSymmetry`, the editor events, an undo step (`SetBackup`) and `onEditorShipModified`. `UpdateSymmetry` reads
  `EditorLogic.selectedPart` (mirror symmetry of child parts), so it's set to the edited part for the call.
  Parts loaded from a craft file have no `potentialParent`, which the symmetry code reads: it's set to the parent.
- **Frames.** In the editor a part's transform is a child of its parent part's (`Part.setParent`), so "relative to
  the parent part" is the parent's transform; "relative to the craft" is the root part's. The root part itself is
  shown in the hangar's axes.
- **Input.** While the mouse is over the window the editor's clicks are locked; while a field has the keyboard, the
  editor's keys are (WASD would turn the selected part). Hotkeys don't fire then, nor when the stock snap key
  wouldn't (`EDITOR_SYM_SNAP_UI` locked).

## The Information tab (`InfoCalc`)

Stock models, at LaserEdit's own planet, altitude and speed rather than the part's live state:
- **Stages**: stock's staging simulation (`ShipConstruct.vesselDeltaV` / `Vessel.VesselDeltaV`) decides what burns
  when and the masses (`DeltaVStageInfo.deltaVCalcs`: active engines, start and end mass). Fuel flow doesn't depend on
  ISP in KSP, so the masses hold; ISP and thrust are recalculated (`EngineModel`, after
  `ModuleEngines.RequiredPropellantMass`/`ModifyFlow`: atmosphere ISP curve, `atmCurveIsp`, `velCurveIsp`, flow
  multipliers `atmCurve`(ρ × 0.8163) and `velCurve`(Mach), `flowMultCap`, thrust limiter). Vacuum values are stock's.
  The stock DV app's own situation (`DeltaVGlobals.DeltaVAppValues`) is left alone.
- **Drag** (`FlightIntegrator.UpdateAerodynamics`): per part, q (kPa) × `DragCubes.AreaDrag` (after `SetDrag` with the
  flow direction and Mach) × `DragCubeMultiplier` × `DragCurvePseudoReynolds`(ρv) × `DragMultiplier`; plus lifting
  surfaces' own drag (`dragCurve` × `dragMachCurve` × `deflectionLiftCoeff` × q (Pa) × `LiftDragMultiplier`). In the
  editor the drag cubes are first brought up to date as when a vessel loads (`ForceUpdate`, `SetDragWeights`,
  `SetPartOcclusion`); in flight they're put back to the vessel's airflow afterwards. Sampled every 20 m/s and
  interpolated for the maximum speeds (lowest speed where thrust − drag (− weight) ≤ 0) and the graph.
- **Angular acceleration**: torque over the moment of inertia about the centre of mass (each part a point mass plus a
  solid box of its mesh bounds). Wheels: Pitch/Yaw/RollTorque × authority. RCS: each nozzle's force (−up, or
  −forward with `useZaxis`) × thrust limiter × ISP(p)/ISP(0), the smaller of the two directions. Control surfaces:
  the change in lift (`ModuleLiftingSurface.GetLiftVector`'s formula) of `ctrlSurfaceArea` deflected by
  `ctrlSurfaceRange` × authority about the surface's right axis, at its `CoLOffset`, for each axis it doesn't ignore.
- **Centres**: stock `EditorMarker_CoL.FindCoL` (1° angle of attack, as the stock marker) and
  `EditorMarker_CoT.FindCoT`; the centre of mass as `EditorMarker_CoM` (physicsless parts at their parent).

## Procedural parts (`ModuleLaserWing`, `WingShape`, `WingMesh`)

- **Shape**: four corners in the part's XY plane (x span, away from the part it's attached to; y chord, towards the
  nose), a thickness per corner (bilinear in between), an edge per side (Round: ellipse; Sharp: parabolic biconvex;
  Wedge: flat bottom), all inside the outline. Convex, at most one zero side, sides ≤ 40 m, thickness 0.01–3 m
  (`WingShape.Problem`). Saved as one persistent string (`shape`).
- **Mesh**: top and bottom height fields on a grid denser inside the edge bands, walls on sides without an edge, two
  submeshes (surface, edges). The tests check that every face points outward (Unity normal = Cross(b − a, c − a)),
  for every profile, flipped or not. Collider: an 8-point convex prism. UVs: metres / 2.
- **Model**: `model/LaserEdit_root/[LaserEdit_ctrl]/LaserEdit_mesh` + `LaserEdit_collider`, built in `OnLoad` (so the
  prefab, its icon and its first drag cube have the default shape) and in `OnStart` with a mesh of its own (clones
  share the prefab's). The control surface's `ModuleControlSurface` turns `LaserEdit_ctrl`, placed on the pivot line.
- **Attaching**: `node_attach` points −x, so radial attachment points the span (+x) out of the surface and the chord
  (+y) along the parent's up; lift is along z (the part transform, `ModuleLiftingSurface` default).
- **Mirror symmetry**: the editor turns a mirrored counterpart 180° about its chord axis (upside down);
  `OnWillBeMirrored` sets the counterpart's `mirrored` so its mesh is built flipped (only for the selected part's own
  counterparts: the editor also calls it on children of mirrored parts).
- **Stats**: `deflectionLiftCoeff` = area / 3.52 (B9's formula); mass and cost through `IPartMassModifier`/
  `IPartCostModifier` (cost includes full tanks: `ShipConstruct.GetShipCosts` subtracts the missing fuel); wing tanks
  from `LASEREDIT_TANK_TYPE` nodes (`TankTypes`: units per m³ of inside volume, resource ratios, tank mass per unit;
  types whose resources aren't defined are skipped), switched by a `UI_ChooseOption` field (`tankType`) that applies
  to counterparts itself; fill kept when resized; editor only. 0.3.0's `fuel` int is read into `tankType`.
- **Drag cubes**: `DragCubeSystem.RenderProceduralDragCube` after each finished edit and once after start (as the stock
  procedural fairing); the control surface gets `neutral`, `fullDeflectionPos`, `fullDeflectionNeg`, which
  `ModuleControlSurface` weights.
- **Blueprint window** (`ShapeEditor`): IMGUI; each view is drawn in software into a texture (`Canvas`, anti-aliased
  lines) and shown with one `DrawTexture`. Rotated GUI textures (`GUIUtility.RotateAroundPivot`) were misplaced under
  the UI-scale `GUI.matrix` and escaped the group's clipping. The top view is shaded by the real thickness (a 24x24
  (u,v) grid of colour-blended triangles); the lower view shows one side: root/tip section or leading/trailing side.
- **Click-through**: `EditorLogic`'s move/rotate pick events (`on_offsetSelect`, `on_rotateSelect`) check only
  `EventSystem.IsPointerOverGameObject`, not input locks, so `ClickBlocker` puts transparent raycast-target uGUI
  panels (own overlay canvas) under the IMGUI windows. Every edit is
  validated and applied live; a finished one is an undo step (`SetBackup`) and `onEditorShipModified`.

## Curved parts (`WingShape.Curved`)

The same module (`curved = True` in the part config), mesh builder and window as the flat parts. Corner 0 is where
the straight sides meet (side 0 to corner 1, side 3 from corner 3); side 1 is a quadratic Bezier from corner 1 to
corner 3 through (CX, CY) at its middle (control point 2·mid − (end + end)/2); corner 2 is kept on corner 3
(`Normalize`), so side 2 has no length. The patch is a Coons patch: the bilinear one plus u × (curve − straight line)
at the tip boundary, for position and for thickness (CT at the curve's middle). `Problem` adds a fold check: the signed
Jacobian keeps the outline's orientation over a 16×16 sample (inward curves allowed up to that). Saved as a fourth
`|cx,cy,ct,hinge` group. The control surface's hinge transform (`LaserEdit_hinge`) sits on the chosen straight side
with its x axis along it (flat parts: on the pivot line); `LaserEdit_ctrl` below it turns, the mesh below that undoes
the hinge's placement. Tests: the curve passes through its middle, straight sides stay straight, faces outward
(walls: a step along the normal leaves the outline), inward/outward area, refused folds.

## Procedural tanks (`ModuleLaserTank`, `TankShape`, `TankMesh`, `TankEditor`)

- **Shape**: part space y up the axis, bottom centre (0, -H/2, 0), top centre (offsetX, H/2, offsetZ). Each end is a
  64-point outline, 16 per quarter with the same structure (side, 8-step corner arc, side; a circle is sampled
  evenly), so ends of different types blend point by point. Up to two curve points (height, half-width): the
  half-width along the height is a non-uniform Catmull-Rom curve through the ends and points, and each section is
  the blended outline scaled to it. Saved as `H;end;end;offX,offZ[;h,w][;h,w]`, an end `R,r` or `Q,w,d,c`.
  `TankShape.Problem`: nothing zero (0.01 m minimum), points in order inside the height, the curve kept off the axis.
- **Mesh**: 2 rings (33 with curve points), side in submesh 0, end fans in submesh 1; hull: 16 points per ring, up
  to 7 rings (convex). Faces tested outward (and the test checked to fail on a flipped winding).
- **Nodes**: `top`/`bottom` stack nodes on the end centres, sized from the end (0.625/1.25/2.5/3.75/5 m); the surface
  node on the side at mid-height. On an edit the node attached to the parent goes first and moves this part (so the
  parent stays put); children on the other node move by the node's change; surface-attached children keep their
  height fraction, angle and distance outside the surface.
- **Stats**: tanks `unitsPerM3` of the tank type × outside volume (stock FL-T400: 2.3 m³, 400 units), tank mass per
  unit of the type (no fuel: as LF + Ox), structure 137 funds/m³; structural tanks 0.0102 t and 7 funds per m² of
  outside area (stock Mk1 structural fuselage).

## References

Read for how they work, nothing copied: Editor Extensions Redux (MIT, github.com/linuxgurugamer/EditorExtensionsRedux),
Precise Editor (GPL-3, github.com/canisin/PreciseEditor) and B9 Procedural Wings Modified (CC BY-NC-SA 4.0,
github.com/B9-Procedural-Wings/B9-PWings-Modified: its lift formula and how its Textures Unlimited sets are wired). The stock editor's behaviour comes from decompiling
KSP's Assembly-CSharp (ICSharpCode.Decompiler).

## Licence

Code MIT; configs and assets CC BY-SA 4.0 (see `LICENSE`).
