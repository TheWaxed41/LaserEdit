using System;
using System.Reflection;
using EditorGizmos;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// The private parts of KSP's editor that LaserEdit uses, bound by reflection once (KSP 1.12.5 names, checked by
    /// decompiling Assembly-CSharp). If a member is missing, the features that need it switch off and the log says so.
    /// </summary>
    internal static class EditorAccess
    {
        const BindingFlags Inst = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

        // EditorLogic / EditorLogicBase
        static readonly FieldInfo gizmoOffsetF = Field(typeof(EditorLogic), "gizmoOffset");
        static readonly FieldInfo gizmoRotateF = Field(typeof(EditorLogic), "gizmoRotate");
        static readonly FieldInfo selectedPartF = Field(typeof(EditorLogicBase), "selectedPart");
        static readonly FieldInfo symUpdateModeF = Field(typeof(EditorLogic), "symUpdateMode");
        static readonly FieldInfo symUpdateParentF = Field(typeof(EditorLogic), "symUpdateParent");
        static readonly FieldInfo symUpdateAttachNodeF = Field(typeof(EditorLogic), "symUpdateAttachNode");
        static readonly FieldInfo gizmoPivotF = Field(typeof(EditorLogic), "gizmoPivot");
        static readonly MethodInfo updateSymmetryM = typeof(EditorLogic).GetMethod("UpdateSymmetry", Inst, null,
            new[] { typeof(Part), typeof(int), typeof(Part), typeof(AttachNode) }, null);

        // Gizmos
        static readonly FieldInfo offsetMoveF = Field(typeof(GizmoOffset), "onGizmoMove");
        static readonly FieldInfo offsetStartF = Field(typeof(GizmoOffset), "trfPos0");
        static readonly FieldInfo offsetHostF = Field(typeof(GizmoOffset), "host");
        static readonly FieldInfo offsetSnapF = Field(typeof(GizmoOffset), "gridSnapInterval");
        static readonly FieldInfo offsetSnapFineF = Field(typeof(GizmoOffset), "gridSnapIntervalFine");
        static readonly FieldInfo rotateRotateF = Field(typeof(GizmoRotate), "onGizmoRotate");
        static readonly FieldInfo rotateSnapF = Field(typeof(GizmoRotate), "gridSnapInterval");
        static readonly FieldInfo rotateSnapFineF = Field(typeof(GizmoRotate), "gridSnapIntervalFine");

        static FieldInfo Field(Type t, string name)
        {
            var f = t.GetField(name, Inst);
            if (f == null) Log.Warn($"{t.Name}.{name} not found in this KSP version: the features using it are off.");
            return f;
        }

        /// <summary>Symmetry updates (typed positions and rotations, tool location, snapping).</summary>
        public static bool CanUpdateSymmetry => updateSymmetryM != null && selectedPartF != null;
        /// <summary>LaserEdit's own move-tool handler (snap, grid, unlimited offset, tool location).</summary>
        public static bool CanHookMove => gizmoOffsetF != null && offsetMoveF != null && offsetStartF != null && offsetHostF != null
            && symUpdateModeF != null && symUpdateParentF != null && symUpdateAttachNodeF != null && CanUpdateSymmetry;
        /// <summary>The rotate tool's snap angle and pivot.</summary>
        public static bool CanHookRotate => gizmoRotateF != null && rotateRotateF != null && rotateSnapF != null && rotateSnapFineF != null;

        public static void LogStatus()
        {
            Log.Info($"Editor hooks: move tool {(CanHookMove ? "ok" : "OFF")}, rotate tool {(CanHookRotate ? "ok" : "OFF")}, symmetry {(CanUpdateSymmetry ? "ok" : "OFF")}.");
        }

        public static GizmoOffset Offset(EditorLogic e) => gizmoOffsetF?.GetValue(e) as GizmoOffset;
        public static GizmoRotate Rotate(EditorLogic e) => gizmoRotateF?.GetValue(e) as GizmoRotate;
        public static Part Selected(EditorLogic e) => selectedPartF?.GetValue(e) as Part;
        public static int SymMode(EditorLogic e) => symUpdateModeF != null ? (int)symUpdateModeF.GetValue(e) : 0;
        public static Part SymParent(EditorLogic e) => symUpdateParentF?.GetValue(e) as Part;
        public static AttachNode SymNode(EditorLogic e) => symUpdateAttachNodeF?.GetValue(e) as AttachNode;
        public static void SetGizmoPivot(EditorLogic e, Vector3 p) => gizmoPivotF?.SetValue(e, p);

        public static Callback<Vector3> GetMove(GizmoOffset g) => offsetMoveF.GetValue(g) as Callback<Vector3>;
        public static void SetMove(GizmoOffset g, Callback<Vector3> c) => offsetMoveF.SetValue(g, c);
        public static Vector3 MoveStart(GizmoOffset g) => (Vector3)offsetStartF.GetValue(g);
        public static Transform MoveHost(GizmoOffset g) => offsetHostF.GetValue(g) as Transform;
        public static float StockMoveSnap(GizmoOffset g) => offsetSnapF != null ? (float)offsetSnapF.GetValue(g) : float.NaN;
        public static float StockMoveSnapFine(GizmoOffset g) => offsetSnapFineF != null ? (float)offsetSnapFineF.GetValue(g) : float.NaN;

        public static Callback<Quaternion> GetRotate(GizmoRotate g) => rotateRotateF.GetValue(g) as Callback<Quaternion>;
        public static void SetRotate(GizmoRotate g, Callback<Quaternion> c) => rotateRotateF.SetValue(g, c);
        public static void SetRotateSnap(GizmoRotate g, float coarse, float fine)
        {
            rotateSnapF.SetValue(g, coarse);
            rotateSnapFineF.SetValue(g, fine);
        }

        /// <summary>
        /// Moves a part's symmetry counterparts to match it, with the editor's own code (EditorLogic.UpdateSymmetry),
        /// as the move and rotate tools do. That code expects the part to be the editor's selected part (mirror
        /// symmetry of child parts reads it), so the selected part is set for the call and put back.
        /// </summary>
        public static void UpdateSymmetry(EditorLogic e, Part part, int symMode, Part parent, AttachNode node)
        {
            if (!CanUpdateSymmetry || symMode <= 0 || part.symmetryCounterparts.Count == 0) return;
            // A craft loaded from a file has no potentialParent on its parts; the editor's code reads it.
            if (part.potentialParent == null) part.potentialParent = part.parent;
            foreach (var c in part.symmetryCounterparts)
                if (c != null && c.potentialParent == null) c.potentialParent = c.parent;
            var before = selectedPartF.GetValue(e);
            try
            {
                selectedPartF.SetValue(e, part);
                updateSymmetryM.Invoke(e, new object[] { part, symMode, parent, node });
            }
            finally { selectedPartF.SetValue(e, before); }
        }
    }
}
