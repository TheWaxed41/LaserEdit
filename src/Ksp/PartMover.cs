using System.Collections.Generic;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// Moves and rotates parts in the editor the way the stock tools do: the part's reference transform, its saved
    /// attachment offset (attPos/attRotation), its symmetry counterparts (the editor's own UpdateSymmetry), an undo
    /// step and the editor events other mods listen to.
    /// </summary>
    internal static class PartMover
    {
        /// <summary>The frame values are shown in: the parent part's axes, or the craft's (root part's). The root part
        /// itself is shown in the hangar's (world) axes in both.</summary>
        public static Transform Frame(Part part, bool craft)
        {
            if (part == null) return null;
            if (craft)
            {
                var root = EditorLogic.RootPart;
                return root != null && root != part ? root.transform : null;
            }
            return part.parent != null ? part.parent.transform : null;
        }

        public static Vector3 Position(Part part, bool craft)
        {
            var f = Frame(part, craft);
            var p = part.GetReferenceTransform().position;
            return f != null ? f.InverseTransformPoint(p) : p;
        }

        public static Vector3 Euler(Part part, bool craft)
        {
            var f = Frame(part, craft);
            var r = part.GetReferenceTransform().rotation;
            var local = f != null ? Quaternion.Inverse(f.rotation) * r : r;
            var e = local.eulerAngles;
            return new Vector3((float)Snap.NormalizeDegrees(e.x), (float)Snap.NormalizeDegrees(e.y), (float)Snap.NormalizeDegrees(e.z));
        }

        public static void SetPosition(Part part, Vector3 value, bool craft)
        {
            var f = Frame(part, craft);
            var world = f != null ? f.TransformPoint(value) : value;
            Apply(part, world, part.GetReferenceTransform().rotation, false);
        }

        /// <summary>Sets the rotation from Euler angles in the frame, turning about the part's rotate pivot (its tool
        /// location, or for Auto the point where it's attached), as the rotate tool does.</summary>
        public static void SetEuler(Part part, Vector3 euler, bool craft)
        {
            var f = Frame(part, craft);
            var q = Quaternion.Euler(euler);
            RotateTo(part, f != null ? f.rotation * q : q);
        }

        /// <summary>Moves along one axis of the frame.</summary>
        public static void Nudge(Part part, int axis, float metres, bool craft)
        {
            var v = Position(part, craft);
            v[axis] += metres;
            SetPosition(part, v, craft);
        }

        /// <summary>Turns about one axis of the frame.</summary>
        public static void Turn(Part part, int axis, float degrees, bool craft)
        {
            var f = Frame(part, craft);
            var a = Vector3.zero; a[axis] = 1;
            var worldAxis = f != null ? f.TransformDirection(a) : a;
            RotateTo(part, Quaternion.AngleAxis(degrees, worldAxis) * part.GetReferenceTransform().rotation);
        }

        static void RotateTo(Part part, Quaternion world)
        {
            var rt = part.GetReferenceTransform();
            var pivot = RotatePivot(part);
            var delta = world * Quaternion.Inverse(rt.rotation);
            var pos = pivot + delta * (rt.position - pivot);
            Apply(part, pos, world, true);
        }

        /// <summary>The world point a part turns about: its tool location, or for Auto the attachment node to its
        /// parent (the rotate tool's own pivot), or its origin.</summary>
        public static Vector3 RotatePivot(Part part)
        {
            var rt = part.GetReferenceTransform();
            var anchor = AnchorOf(part);
            if (anchor != ToolAnchor.Auto) return AnchorWorld(part, anchor);
            if (part.parent != null)
            {
                var node = part.FindAttachNodeByPart(part.parent);
                if (node != null) return rt.TransformPoint(node.position);
            }
            return rt.position;
        }

        /// <summary>Puts the part at a world position and rotation and does what the stock tools do after a move.</summary>
        public static void Apply(Part part, Vector3 position, Quaternion rotation, bool rotated)
        {
            var e = EditorLogic.fetch;
            if (e == null || part == null) return;
            var rt = part.GetReferenceTransform();
            if (rotated)
            {
                rt.rotation = rotation;
                // As the rotate tool (EditorLogic.onRotateGizmoUpdate): attRotation follows the new local rotation.
                part.attRotation = part.attRotation * Quaternion.Inverse(part.attRotation0) * part.transform.localRotation;
                part.attRotation0 = part.transform.localRotation;
            }
            rt.position = position;
            part.attPos = rt.localPosition - part.attPos0;
            if (part.symmetryCounterparts.Count > 0)
                EditorAccess.UpdateSymmetry(e, part, part.symmetryCounterparts.Count, part.parent,
                    part.parent != null ? part.FindAttachNodeByPart(part.parent) : null);
            GameEvents.onEditorPartEvent.Fire(rotated ? ConstructionEventType.PartRotated : ConstructionEventType.PartOffset, part);
            if (e.ship != null && e.ship.Contains(part))
            {
                e.SetBackup();
                GameEvents.onEditorShipModified.Fire(e.ship);
            }
            GizmoHook.PartMoved(part);
        }

        // ---- Tool location ----

        static readonly Dictionary<Part, ToolAnchor> anchors = new Dictionary<Part, ToolAnchor>();

        public static ToolAnchor AnchorOf(Part part)
            => part != null && anchors.TryGetValue(part, out var a) ? a : ToolAnchor.Auto;

        /// <summary>Sets the tool location of a part and its symmetry counterparts (kept for this editor session).</summary>
        public static void SetAnchor(Part part, ToolAnchor a)
        {
            if (part == null) return;
            anchors[part] = a;
            foreach (var c in part.symmetryCounterparts) if (c != null) anchors[c] = a;
            GizmoHook.PartMoved(part);
        }

        public static void ForgetParts()
        {
            var dead = new List<Part>();
            foreach (var p in anchors.Keys) if (p == null) dead.Add(p);
            foreach (var p in dead) anchors.Remove(p);
        }

        public static Vector3 AnchorWorld(Part part, ToolAnchor a)
        {
            var rt = part.GetReferenceTransform();
            if (a == ToolAnchor.Auto) return rt.position;
            LocalBounds(part, out var min, out var max);
            ToolAnchors.Point(a, new double[] { min.x, min.y, min.z }, new double[] { max.x, max.y, max.z }, out double x, out double y, out double z);
            return rt.TransformPoint(new Vector3((float)x, (float)y, (float)z));
        }

        /// <summary>The box round the part's own meshes (not its child parts') in its reference transform's axes.</summary>
        public static void LocalBounds(Part part, out Vector3 min, out Vector3 max)
        {
            var rt = part.GetReferenceTransform();
            min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            max = -min;
            bool any = false;
            foreach (var mf in part.GetComponentsInChildren<MeshFilter>(false))
            {
                if (mf.sharedMesh == null || mf.GetComponentInParent<Part>() != part) continue;
                var r = mf.GetComponent<MeshRenderer>();
                if (r == null || !r.enabled) continue;
                Grow(mf.sharedMesh.bounds, mf.transform, rt, ref min, ref max); any = true;
            }
            foreach (var sm in part.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!sm.enabled || sm.GetComponentInParent<Part>() != part) continue;
                Grow(sm.localBounds, sm.transform, rt, ref min, ref max); any = true;
            }
            if (!any) { min = max = Vector3.zero; }
        }

        static void Grow(Bounds b, Transform from, Transform to, ref Vector3 min, ref Vector3 max)
        {
            for (int i = 0; i < 8; i++)
            {
                var c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = to.InverseTransformPoint(from.TransformPoint(c));
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
        }

        // ---- Hotkey actions ----

        /// <summary>Centres a surface-attached part on its parent along one of the parent's axes (EEX's V and H):
        /// 1 = along its length (Y), 2 = across (Z), 0 = across (X).</summary>
        public static bool CenterOnParent(Part part, int axis)
        {
            if (part == null || part.parent == null || part.srfAttachNode == null || part.srfAttachNode.attachedPart != part.parent)
                return false;
            var v = Position(part, false);
            v[axis] = 0;
            SetPosition(part, v, false);
            return true;
        }

        /// <summary>Rounds the part's angles relative to its parent to the snap angle.</summary>
        public static void Straighten(Part part, double step)
        {
            if (part == null) return;
            var e = Euler(part, false);
            for (int i = 0; i < 3; i++) e[i] = (float)Snap.Round(e[i], step);
            SetEuler(part, e, false);
        }

        /// <summary>The part under the mouse in the editor, if any.</summary>
        public static Part UnderMouse()
        {
            var e = EditorLogic.fetch;
            if (e == null || e.editorCamera == null) return null;
            var ray = e.editorCamera.ScreenPointToRay(Input.mousePosition);
            if (!Physics.Raycast(ray, out var hit, 1000f, EditorLogic.LayerMask)) return null;
            var p = hit.collider.GetComponentInParent<Part>();
            return p != null && e.ship != null && e.ship.Contains(p) ? p : null;
        }
    }
}
