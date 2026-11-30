using System;
using EditorGizmos;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// Takes over the stock move and rotate tools' callbacks while they're attached to a part.
    ///
    /// Move tool: the gizmo's onGizmoMove (stock: EditorLogic.onOffsetGizmoUpdate) is replaced by OnMove, which does
    /// the same work plus LaserEdit's snapping (relative steps or the grid of the Part tab's frame), the optional unlimited offset and
    /// the tool location (the gizmo sits at an anchor point; the part keeps its distance from it). The gizmo's own
    /// snapping is switched off (useGrid) so the drag arrives unsnapped.
    ///
    /// Rotate tool: the stock snapping is kept, with LaserEdit's angles written into the gizmo. The stock callback runs
    /// first; with a tool location other than Auto the part is then moved so the anchor stays where it was.
    ///
    /// If a handler throws, the stock callback is put back and the error logged.
    /// </summary>
    internal sealed class GizmoHook : MonoBehaviour
    {
        static GizmoHook instance;

        GizmoOffset offset; Callback<Vector3> stockMove; Vector3 moveAnchor; // gizmo position - part position
        GizmoRotate rotate; Callback<Quaternion> stockRotate; Vector3 pivotWorld, pivotLocal; ToolAnchor rotateAnchor;
        bool loggedStock;

        void Awake() { instance = this; }
        void OnDestroy() { if (instance == this) instance = null; }

        /// <summary>A part was moved by LaserEdit (typed value, hotkey, new tool location): re-place the gizmos.</summary>
        public static void PartMoved(Part part)
        {
            if (instance != null) instance.Replace(part);
        }

        void LateUpdate()
        {
            var e = EditorLogic.fetch;
            if (e == null) return;
            var s = Settings.Current;
            e.srfAttachAngleSnap = (float)s.RotateSnap;
            e.srfAttachAngleSnapFine = (float)s.RotateSnapFine;
            if (EditorAccess.CanHookMove) TrackOffset(e);
            if (EditorAccess.CanHookRotate) TrackRotate(e, s);
        }

        void TrackOffset(EditorLogic e)
        {
            var g = EditorAccess.Offset(e);
            if (g != offset)
            {
                offset = g;
                stockMove = null;
                if (g != null)
                {
                    stockMove = EditorAccess.GetMove(g);
                    EditorAccess.SetMove(g, OnMove);
                    if (!loggedStock)
                    {
                        loggedStock = true;
                        Log.Info($"Stock move tool snap {EditorAccess.StockMoveSnap(g)} m (fine {EditorAccess.StockMoveSnapFine(g)} m); LaserEdit's own snapping replaces it.");
                    }
                }
            }
            if (g == null) return;
            g.useGrid = false; // LaserEdit snaps in OnMove (the stock event turns it back on when snap is toggled)
            if (!g.IsDragging) PlaceOffset(EditorAccess.Selected(e));
        }

        void PlaceOffset(Part part)
        {
            if (offset == null || part == null) return;
            var rt = part.GetReferenceTransform();
            var a = PartMover.AnchorOf(part);
            moveAnchor = a == ToolAnchor.Auto ? Vector3.zero : PartMover.AnchorWorld(part, a) - rt.position;
            offset.transform.position = rt.position + moveAnchor;
            if (offset.CoordSpace == Space.Self) offset.transform.rotation = rt.rotation * Quaternion.Inverse(part.initRotation);
        }

        void TrackRotate(EditorLogic e, Settings s)
        {
            var g = EditorAccess.Rotate(e);
            if (g != rotate)
            {
                rotate = g;
                stockRotate = null;
                if (g != null)
                {
                    stockRotate = EditorAccess.GetRotate(g);
                    EditorAccess.SetRotate(g, OnRotate);
                    rotateAnchor = ToolAnchor.Auto;
                    PlaceRotate(e, EditorAccess.Selected(e), false);
                }
            }
            if (g == null) return;
            EditorAccess.SetRotateSnap(g, (float)s.RotateSnap, (float)s.RotateSnapFine);
            if (!g.IsDragging)
            {
                var part = EditorAccess.Selected(e);
                var a = PartMover.AnchorOf(part);
                // Back to Auto from an anchor: the stock pivot (attachment node) is recomputed, as after a move.
                if (a != ToolAnchor.Auto) PlaceRotate(e, part, false);
                else if (rotateAnchor != ToolAnchor.Auto) PlaceRotate(e, part, true);
            }
        }

        /// <summary>Puts the rotate gizmo (and the editor's pivot) at the part's pivot. With Auto, stock's pivot is
        /// kept unless the part was moved by LaserEdit (then it's recomputed the stock way).</summary>
        void PlaceRotate(EditorLogic e, Part part, bool moved)
        {
            if (rotate == null || part == null) return;
            var a = PartMover.AnchorOf(part);
            rotateAnchor = a;
            if (a == ToolAnchor.Auto && !moved) return;
            var rt = part.GetReferenceTransform();
            pivotWorld = PartMover.RotatePivot(part);
            pivotLocal = rt.InverseTransformPoint(pivotWorld);
            rotate.transform.position = pivotWorld;
            EditorAccess.SetGizmoPivot(e, pivotWorld);
            if (rotate.CoordSpace == Space.Self) rotate.transform.rotation = rt.rotation * Quaternion.Inverse(part.initRotation);
        }

        void Replace(Part part)
        {
            var e = EditorLogic.fetch;
            if (e == null || part == null || EditorAccess.Selected(e) != part) return;
            if (offset != null && !offset.IsDragging) PlaceOffset(part);
            if (rotate != null && !rotate.IsDragging) PlaceRotate(e, part, true);
        }

        void OnMove(Vector3 dPos)
        {
            var g = offset;
            try
            {
                var e = EditorLogic.fetch;
                var part = EditorAccess.Selected(e);
                if (part == null || g == null) { stockMove?.Invoke(dPos); return; }
                var s = Settings.Current;
                var rt = part.GetReferenceTransform();
                bool snap = GameSettings.VAB_USE_ANGLE_SNAP, fine = GameSettings.Editor_fineTweak.GetKey();
                Vector3 start = EditorAccess.MoveStart(g) - moveAnchor; // the part's position when the drag began
                Vector3 pos;
                if (snap && s.GridMode)
                {
                    // In the Part tab's frame (the parent part, or the craft's root part; the root part itself: the
                    // hangar), so the position it shows is always a multiple of the grid.
                    var f = PartMover.Frame(part, s.CraftFrame);
                    Vector3 local = start + dPos;
                    if (f != null) local = f.InverseTransformPoint(local);
                    double x = local.x, y = local.y, z = local.z;
                    Snap.Grid(ref x, ref y, ref z, s.GridSize);
                    pos = new Vector3((float)x, (float)y, (float)z);
                    if (f != null) pos = f.TransformPoint(pos);
                }
                else
                {
                    double x = dPos.x, y = dPos.y, z = dPos.z;
                    if (snap) Snap.Offset(ref x, ref y, ref z, fine ? s.MoveSnapFine : s.MoveSnap);
                    pos = start + new Vector3((float)x, (float)y, (float)z);
                }
                rt.position = pos;
                g.transform.position = pos + moveAnchor;
                if (!s.UnlimitedOffset && part != EditorLogic.RootPart) KeepTouching(part, rt, g, fine);
                part.attPos = rt.localPosition - part.attPos0;
                int sym = EditorAccess.SymMode(e);
                if (sym != 0) EditorAccess.UpdateSymmetry(e, part, sym, EditorAccess.SymParent(e), EditorAccess.SymNode(e));
                GameEvents.onEditorPartEvent.Fire(ConstructionEventType.PartOffsetting, part);
            }
            catch (Exception ex)
            {
                Log.Error("Move tool handler failed, stock move tool restored: " + ex);
                if (g != null && stockMove != null) { EditorAccess.SetMove(g, stockMove); stockMove(dPos); }
            }
        }

        /// <summary>The stock offset limit (EditorLogic.onOffsetGizmoUpdate): a part can't be moved clear of the part
        /// it's attached to.</summary>
        void KeepTouching(Part part, Transform rt, GizmoOffset g, bool fine)
        {
            float threshold = fine ? GameSettings.VAB_FINE_OFFSET_THRESHOLD : 0.1f;
            var refParent = part.GetReferenceParent();
            if (refParent == null) return;
            if (part.surfaceAttachGO != null) part.surfaceAttachGO.SetActive(true);
            try
            {
                if (!EditorGeometryUtil.TestPartBoundsSeparate(part, refParent, threshold, out var gap)) return;
                bool pull = true;
                if (part.attachMode == AttachModes.STACK && part.parent != null)
                {
                    var childToParent = part.FindAttachNodeByPart(part.parent);
                    var parentToChild = part.parent.FindAttachNodeByPart(part);
                    if (childToParent != null && parentToChild != null)
                    {
                        var diff = parentToChild.position - (rt.localPosition + part.attRotation * childToParent.position);
                        pull = diff.sqrMagnitude > threshold * (parentToChild.size + 1);
                    }
                }
                if (pull)
                {
                    rt.position -= gap;
                    g.transform.position = rt.position + moveAnchor;
                }
            }
            finally
            {
                if (part.surfaceAttachGO != null) part.surfaceAttachGO.SetActive(false);
            }
        }

        void OnRotate(Quaternion dRot)
        {
            var g = rotate;
            try
            {
                stockRotate?.Invoke(dRot);
                if (rotateAnchor == ToolAnchor.Auto || g == null) return;
                var e = EditorLogic.fetch;
                var part = EditorAccess.Selected(e);
                if (part == null) return;
                var rt = part.GetReferenceTransform();
                rt.position += pivotWorld - rt.TransformPoint(pivotLocal);
                g.transform.position = pivotWorld;
                int sym = EditorAccess.SymMode(e);
                if (sym != 0) EditorAccess.UpdateSymmetry(e, part, sym, EditorAccess.SymParent(e), EditorAccess.SymNode(e));
            }
            catch (Exception ex)
            {
                Log.Error("Rotate tool handler failed, stock rotate tool restored: " + ex);
                if (g != null && stockRotate != null) EditorAccess.SetRotate(g, stockRotate);
            }
        }
    }
}
