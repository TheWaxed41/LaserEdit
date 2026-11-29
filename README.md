# LaserEdit

An editor mod for KSP 1.12.5: precise placement, snapping and grid, whole-craft joint and tank settings, craft
information, and its own procedural parts. It replaces Editor Extensions Redux and Precise Editor. The player README
and changelog are in `package/`.

Built in phases (one version each):

1. **0.1.0, editor tools**: the window (Information / Global / Part tabs), snapping, grid mode, unlimited offset,
   hotkeys, rigid attachment and autostruts for all parts, tank fill, typed positions and angles, the move/rotate tool
   location.
2. The Information tab (delta-v, ISP, mass, TWR, drag, max speed, angular acceleration, centres of mass/lift/thrust),
   in the editor and in flight.
3. Procedural wing, all-moving control surface and structural panel, with the blueprint editor.
4. Procedural fuel and structural tanks.
5. Curved wing, control surface and panel.

## Layout

| Path | What |
|---|---|
| `src/Core/` | Pure logic, no Unity or KSP (unit-tested): `Snap` (rounding, grid, relative offsets, angle presets, number input/format), `Hotkey` (bindings as text), `ToolAnchor` (tool locations on a part's box), `TankFill` |
| `src/Ksp/` | KSP glue: `LaserEditEditor` (editor add-on: toolbar button, hotkeys, input locks, which part the Part tab edits), `MainWindow` (the IMGUI window), `Style` (the dark/orange skin and toolbar icon, made at run time), `GizmoHook` (takes over the move/rotate tool callbacks), `PartMover` (typed moves and rotations with symmetry and undo; tool locations; centring), `EditorAccess` (the editor's private members, by reflection), `CraftTools` (rigid attachment, autostruts, tank fill), `Settings`, `Log` |
| `configs/` | ModuleManager patches and part configs (none yet) |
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

## References

Read for how they work, nothing copied: Editor Extensions Redux (MIT, github.com/linuxgurugamer/EditorExtensionsRedux)
and Precise Editor (GPL-3, github.com/canisin/PreciseEditor). The stock editor's behaviour comes from decompiling
KSP's Assembly-CSharp (ICSharpCode.Decompiler).

## Licence

Code MIT; configs and assets CC BY-SA 4.0 (see `LICENSE`).
