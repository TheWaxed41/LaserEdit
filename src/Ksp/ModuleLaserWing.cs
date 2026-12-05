using System;
using System.Collections.Generic;
using System.Globalization;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    /// <summary>
    /// LaserEdit's procedural wing, all-moving control surface and structural panel (kind = Wing, ControlSurface,
    /// Panel). The shape (WingShape) is saved in the craft; the mesh, collider, lift, mass, cost, fuel and drag cubes
    /// follow it. The blueprint editor (ShapeEditor) opens from the part's menu.
    ///
    /// Model: model/LaserEdit_root/[LaserEdit_ctrl at the pivot]/LaserEdit_mesh + LaserEdit_collider. The control
    /// surface's ModuleControlSurface turns LaserEdit_ctrl (transformName) about its local x axis, the pivot line.
    /// Lift: ModuleLiftingSurface on the part transform (lift along z, the surface normal), deflectionLiftCoeff = area/3.52.
    /// A mirror-symmetry counterpart is rotated by the editor (180° about the chord axis), which turns it upside down;
    /// `mirrored` builds its mesh flipped so asymmetric (wedge) edges come out mirrored.
    /// </summary>
    public class ModuleLaserWing : PartModule, IPartMassModifier, IPartCostModifier
    {
        public const string HingeName = "LaserEdit_hinge";
        /// <summary>The objects Textures Unlimited's sets name (configs/Patches/LaserEdit_TURD.cfg): the surface and
        /// each side's edge (or wall).</summary>
        public const string SurfaceName = "LaserEdit_surface", EdgePrefix = "LaserEdit_edge";
        public const string RootName = "LaserEdit_root", CtrlName = "LaserEdit_ctrl", MeshName = "LaserEdit_mesh", ColliderName = "LaserEdit_collider";

        [KSPField] public string kind = "Wing";
        /// <summary>The curved variant (two straight sides and a curve): from the part config.</summary>
        [KSPField] public bool curved;
        [KSPField(isPersistant = true)] public string shape = "";
        [KSPField(isPersistant = true)] public bool mirrored;
        /// <summary>Before 0.3.1: 0 none, 1 LiquidFuel, 2 LiquidFuel + Oxidizer (read into tankType).</summary>
        [KSPField(isPersistant = true)] public int fuel;
        /// <summary>Wings only: the tank type (TankTypes, LASEREDIT_TANK_TYPE), switched in the part menu.</summary>
        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "Fuel"),
         UI_ChooseOption(scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string tankType = "";
        [KSPField(isPersistant = true)] public string surfaceColor = "0.84,0.85,0.87";
        [KSPField(isPersistant = true)] public string edgeColor = "0.58,0.6,0.63";

        [KSPField(guiActiveEditor = true, guiName = "Area", guiUnits = " m²", guiFormat = "F2")] public float areaInfo;
        [KSPField(guiActiveEditor = true, guiName = "Lift rating", guiFormat = "F2")] public float liftInfo;

        public WingKind Kind { get; private set; }
        public WingShape Shape { get; private set; }

        Transform root, ctrl;
        GameObject meshObj, colliderObj;
        readonly Mesh[] meshes = new Mesh[5]; // the surface, then each side's edge
        Mesh hull;
        Material surfaceMat, edgeMat;
        float dragCubesAt = -1;


        // ---------------- Life cycle ----------------

        public override void OnLoad(ConfigNode node)
        {
            Kind = ParseKind(kind);
            LoadShape();
            if (string.IsNullOrEmpty(tankType)) tankType = fuel == 1 ? "LiquidFuel" : fuel == 2 ? "LFO" : "None";
            Build(); // the part prefab (loading) gets its mesh here, so its icon and drag cube have the default shape
        }

        public override void OnIconCreate() => Build();

        public override void OnStart(StartState state)
        {
            Kind = ParseKind(kind);
            if (Shape == null) LoadShape();
            Build();
            SetupTankChooser();
            ApplyStats();
            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight) dragCubesAt = 0; // next Update
            Events["EditShape"].guiActiveEditor = HighLogic.LoadedSceneIsEditor;
        }

        void Update()
        {
            if (dragCubesAt >= 0 && Time.unscaledTime >= dragCubesAt)
            {
                dragCubesAt = -1;
                RenderDragCubes();
            }
        }

        void OnDestroy()
        {
            foreach (var m in meshes) if (m != null) Destroy(m);
            if (hull != null) Destroy(hull);
            if (surfaceMat != null) Destroy(surfaceMat);
            if (edgeMat != null) Destroy(edgeMat);
        }

        [KSPEvent(guiActiveEditor = true, guiName = "Edit shape")]
        public void EditShape() => ShapeEditor.Open(this);

        static WingKind ParseKind(string k)
        {
            try { return (WingKind)Enum.Parse(typeof(WingKind), k, true); }
            catch { return WingKind.Wing; }
        }

        void LoadShape()
        {
            if (WingShape.TryParse(shape, out var s) && s.Curved == curved && s.Problem() == null) Shape = s;
            else
            {
                if (!string.IsNullOrEmpty(shape)) Log.Warn($"{part?.partInfo?.name}: unreadable or invalid shape \"{shape}\": using the default.");
                Shape = curved ? WingShape.DefaultCurved(Kind) : WingShape.Default(Kind);
                shape = Shape.Serialize();
            }
        }

        // ---------------- Editing (from the blueprint editor) ----------------

        /// <summary>Applies a new shape (already validated) to this part and its symmetry counterparts.
        /// final: the edit is finished (an undo step, drag cubes, the editor told).</summary>
        public void SetShape(WingShape s, bool final)
        {
            foreach (var m in WithCounterparts())
            {
                m.Shape = s.Clone();
                m.shape = m.Shape.Serialize();
                m.Build();
                m.ApplyStats();
                if (final) m.dragCubesAt = Time.unscaledTime + 0.2f;
            }
            if (final) Finished();
        }

        void SetupTankChooser()
        {
            var f = Fields["tankType"];
            var types = TankTypes.All;
            bool show = Kind == WingKind.Wing && HighLogic.LoadedSceneIsEditor && types.Count > 1;
            f.guiActiveEditor = show;
            if (!show) return;
            if (TankTypes.Get(tankType) == null) Log.Warn($"{part.partInfo?.name}: tank type \"{tankType}\" isn't installed: its tanks stay as they are until another fuel is chosen.");
            if (f.uiControlEditor is UI_ChooseOption opt)
            {
                opt.options = types.ConvertAll(t => t.Name).ToArray();
                opt.display = types.ConvertAll(t => t.Title).ToArray();
                opt.onFieldChanged = (field, old) => SetTank(tankType);
            }
        }

        /// <summary>Switches the tank type of this part and its symmetry counterparts (new tanks start full).</summary>
        public void SetTank(string name)
        {
            foreach (var m in WithCounterparts()) { m.tankType = name; m.ApplyStats(); }
            Finished();
        }

        public void SetColors(Color surface, Color edge, bool final)
        {
            foreach (var m in WithCounterparts())
            {
                m.surfaceColor = ColorText(surface); m.edgeColor = ColorText(edge);
                m.ApplyColors();
            }
            if (final) Finished();
        }

        public Color SurfaceColor => ParseColor(surfaceColor, new Color(0.84f, 0.85f, 0.87f));
        public Color EdgeColor => ParseColor(edgeColor, new Color(0.58f, 0.6f, 0.63f));
        /// <summary>The installed tank type, or null (none, not a wing, or a type whose mod was removed).</summary>
        TankMix Tank => Kind == WingKind.Wing ? TankTypes.Get(tankType) : null;
        public double FuelUnits => Tank != null && Shape != null ? Tank.Units(Shape.Volume()) : 0;

        IEnumerable<ModuleLaserWing> WithCounterparts()
        {
            yield return this;
            if (part.symmetryCounterparts == null) yield break;
            foreach (var p in part.symmetryCounterparts)
            {
                var m = p != null ? p.FindModuleImplementing<ModuleLaserWing>() : null;
                if (m != null && m != this) yield return m;
            }
        }

        void Finished()
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null) return;
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            EditorLogic.fetch.SetBackup();
        }

        /// <summary>The editor is about to mirror this part (it's the counterpart of the part being placed or moved):
        /// its mesh is built upside down relative to that part's. Stock still rotates it.</summary>
        public override bool OnWillBeMirrored(ref Quaternion rotation, AttachNode selPartNode, Part partParent)
        {
            var sel = EditorLogic.SelectedPart;
            if (sel != null && sel != part)
            {
                var o = sel.FindModuleImplementing<ModuleLaserWing>();
                // Only for the selected part's own counterparts: the editor also asks the children of a mirrored part.
                if (o != null && sel.symmetryCounterparts.Contains(part) && mirrored == o.mirrored)
                {
                    mirrored = !o.mirrored;
                    if (Shape != null) { Shape = o.Shape.Clone(); shape = Shape.Serialize(); Build(); }
                }
            }
            return false;
        }

        // ---------------- Model ----------------

        void Build()
        {
            if (Shape == null || part == null) return;
            var model = part.transform.Find("model");
            if (model == null) model = part.transform;
            root = Child(model, RootName, Vector3.zero);
            Transform holder = root;
            Vector3 meshPos = Vector3.zero;
            Quaternion meshRot = Quaternion.identity;
            if (Kind == WingKind.ControlSurface)
            {
                // The hinge sits on the turning line with its x axis along it; ModuleControlSurface turns the ctrl
                // below it about that x axis. The mesh undoes the hinge's placement, so it stays where it's drawn.
                Hinge(out Vector3 hp, out Quaternion hr);
                var hinge = Child(root, HingeName, hp);
                hinge.localRotation = hr;
                ctrl = Child(hinge, CtrlName, Vector3.zero);
                holder = ctrl;
                meshRot = Quaternion.Inverse(hr);
                meshPos = -(meshRot * hp);
            }
            var meshT = Child(holder, MeshName, meshPos);
            meshT.localRotation = meshRot;
            meshObj = meshT.gameObject;
            meshObj.layer = part.gameObject.layer;
            var colT = Child(holder, ColliderName, meshPos);
            colT.localRotation = meshRot;
            colliderObj = colT.gameObject;
            colliderObj.layer = part.gameObject.layer;

            var data = WingMesh.Build(Shape, mirrored);
            MakeMaterials();
            bool tu = TextureSwitch;
            for (int i = 0; i < meshes.Length; i++)
            {
                var t = Child(meshT, i == 0 ? SurfaceName : EdgePrefix + (i - 1), Vector3.zero);
                t.gameObject.layer = part.gameObject.layer;
                if (meshes[i] == null) meshes[i] = new Mesh { name = t.name };
                FillPart(meshes[i], data, i == 0 ? data.Surface : data.Side[i - 1]);
                Get<MeshFilter>(t.gameObject).sharedMesh = meshes[i];
                var mr = Get<MeshRenderer>(t.gameObject);
                // With Textures Unlimited's switch on the part, its materials stay (ours only until it applies one).
                if (!tu || mr.sharedMaterial == null) mr.sharedMaterial = i == 0 ? surfaceMat : edgeMat;
            }

            if (hull == null) hull = new Mesh { name = "LaserEdit wing hull" };
            Fill(hull, WingMesh.Hull(Shape, mirrored), false);
            var mc = Get<MeshCollider>(colliderObj);
            mc.sharedMesh = null; // re-cook
            mc.convex = true;
            mc.sharedMesh = hull;
            if (part.collider == null) part.collider = mc;

            areaInfo = (float)Shape.Area();
            liftInfo = Kind == WingKind.Panel ? 0 : (float)Shape.LiftCoefficient();
            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight)
            {
                part.ResetModelRenderersCache();
                part.RefreshHighlighter();
            }
        }

        /// <summary>The control surface's turning line: flat parts the pivot line (at its angle to the span), curved parts
        /// the chosen straight side (0 leading: corner 0 to 1; 3 root: corner 3 to 0).</summary>
        void Hinge(out Vector3 pos, out Quaternion rot)
        {
            if (!Shape.Curved) { pos = new Vector3(0, (float)Shape.PivotY, 0); rot = Quaternion.AngleAxis((float)Shape.PivotAngle, Vector3.forward); return; }
            int a = Shape.Hinge == 3 ? 3 : 0, b = Shape.Hinge == 3 ? 0 : 1;
            double dx = Shape.X[b] - Shape.X[a], dy = Shape.Y[b] - Shape.Y[a];
            pos = new Vector3((float)Shape.X[a], (float)Shape.Y[a], 0);
            rot = Quaternion.AngleAxis((float)(Math.Atan2(dy, dx) * 180 / Math.PI), Vector3.forward);
        }

        internal static T Get<T>(GameObject go) where T : Component
        {
            var c = go.GetComponent<T>();
            return c != null ? c : go.AddComponent<T>();
        }

        internal static Transform Child(Transform parent, string name, Vector3 localPos)
        {
            var t = parent.Find(name);
            if (t == null)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            t.localPosition = localPos;
            if (name != CtrlName) t.localRotation = Quaternion.identity; // the control surface's turn belongs to ModuleControlSurface
            t.localScale = Vector3.one;
            return t;
        }

        /// <summary>Textures Unlimited's texture switch is on this part (LaserEdit_TURD.cfg): it owns the materials,
        /// and the shape window's colours don't apply.</summary>
        public bool TextureSwitch => part != null && part.Modules.Contains("KSPTextureSwitch");

        /// <summary>A mesh of some of the triangles (their vertices only), with normals and tangents.</summary>
        internal static void FillPart(Mesh m, MeshData d, List<int> tris)
        {
            var map = new Dictionary<int, int>();
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new int[tris.Count];
            for (int i = 0; i < tris.Count; i++)
            {
                int k = tris[i];
                if (!map.TryGetValue(k, out int n))
                {
                    n = v.Count; map[k] = n;
                    v.Add(new Vector3((float)d.Pos[3 * k], (float)d.Pos[3 * k + 1], (float)d.Pos[3 * k + 2]));
                    uv.Add(new Vector2((float)d.Uv[2 * k], (float)d.Uv[2 * k + 1]));
                }
                t[i] = n;
            }
            m.Clear();
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
        }

        internal static void Fill(Mesh m, MeshData d, bool render)
        {
            int n = d.VertexCount;
            var v = new Vector3[n];
            var uv = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                v[i] = new Vector3((float)d.Pos[3 * i], (float)d.Pos[3 * i + 1], (float)d.Pos[3 * i + 2]);
                uv[i] = new Vector2((float)d.Uv[2 * i], (float)d.Uv[2 * i + 1]);
            }
            m.Clear();
            m.vertices = v;
            m.uv = uv;
            if (render)
            {
                m.subMeshCount = 2;
                m.SetTriangles(d.Surface, 0);
                m.SetTriangles(d.Edges, 1);
                m.RecalculateNormals();
                m.RecalculateTangents();
            }
            else
            {
                m.subMeshCount = 1;
                m.SetTriangles(d.Surface, 0);
            }
            m.RecalculateBounds();
        }

        void MakeMaterials()
        {
            if (surfaceMat == null)
            {
                var shader = Shader.Find("KSP/Specular");
                if (shader == null) shader = Shader.Find("Diffuse");
                surfaceMat = new Material(shader) { name = "LaserEdit surface" };
                edgeMat = new Material(shader) { name = "LaserEdit edge" };
                surfaceMat.mainTexture = WingTextures.Panel;
                surfaceMat.mainTextureScale = new Vector2(2, 2); // UVs are metres / 4 (B9's surface tiles); the panels repeat every 2 m
                edgeMat.mainTexture = WingTextures.Edge;
                foreach (var m in new[] { surfaceMat, edgeMat })
                {
                    if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.35f, 0.35f, 0.35f));
                    if (m.HasProperty("_Shininess")) m.SetFloat("_Shininess", 0.35f);
                }
            }
            ApplyColors();
        }

        void ApplyColors()
        {
            if (surfaceMat != null) surfaceMat.color = SurfaceColor;
            if (edgeMat != null) edgeMat.color = EdgeColor;
        }

        // ---------------- Lift, mass, cost, fuel ----------------

        void ApplyStats()
        {
            if (Shape == null) return;
            double lift = Shape.LiftCoefficient();
            foreach (var ls in part.FindModulesImplementing<ModuleLiftingSurface>())
                ls.deflectionLiftCoeff = (float)lift;
            areaInfo = (float)Shape.Area();
            liftInfo = Kind == WingKind.Panel ? 0 : (float)lift;
            if (HighLogic.LoadedSceneIsEditor) UpdateResources();
        }

        /// <summary>Wing tanks (editor only; in flight the saved amounts stand): capacity from the inside volume, each
        /// tank kept at the fill it had.</summary>
        void UpdateResources()
        {
            if (Kind == WingKind.Wing && TankTypes.Get(tankType) == null) return; // unknown type: leave the tanks alone
            TankResources.Apply(part, Tank, Shape.Volume());
        }

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            if (Shape == null) return 0;
            var tank = Tank;
            double m = Shape.Mass(Kind) + (tank != null ? tank.Units(Shape.Volume()) * tank.TankMassPerUnit : 0);
            return (float)m - defaultMass;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.FIXED;

        /// <summary>The structure's cost plus full tanks (the editor subtracts the fuel that isn't there).</summary>
        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            if (Shape == null) return 0;
            double c = Shape.Cost(Kind);
            var tank = Tank;
            if (tank != null) c += tank.Units(Shape.Volume()) * tank.TankCostPerUnit;
            if (part.Resources != null)
                foreach (var r in part.Resources)
                    c += r.info.unitCost * r.maxAmount;
            return (float)c - defaultCost;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.FIXED;

        // ---------------- Drag cubes ----------------

        /// <summary>Renders the part's drag cube for its shape (the stock procedural fairing's way). Control surfaces
        /// get the three cubes ModuleControlSurface weights: neutral and fully deflected each way.</summary>
        void RenderDragCubes()
        {
            if (DragCubeSystem.Instance == null || part == null) return;
            try
            {
                var cubes = new List<DragCube>();
                var cs = part.FindModuleImplementing<ModuleControlSurface>();
                if (Kind == WingKind.ControlSurface && ctrl != null && cs != null)
                {
                    var keep = ctrl.localRotation;
                    float range = Mathf.Abs(cs.ctrlSurfaceRange);
                    ctrl.localRotation = Quaternion.identity;
                    cubes.Add(Named(DragCubeSystem.Instance.RenderProceduralDragCube(part), "neutral"));
                    ctrl.localRotation = Quaternion.AngleAxis(range, Vector3.right);
                    cubes.Add(Named(DragCubeSystem.Instance.RenderProceduralDragCube(part), "fullDeflectionPos"));
                    ctrl.localRotation = Quaternion.AngleAxis(-range, Vector3.right);
                    cubes.Add(Named(DragCubeSystem.Instance.RenderProceduralDragCube(part), "fullDeflectionNeg"));
                    ctrl.localRotation = keep;
                }
                else cubes.Add(Named(DragCubeSystem.Instance.RenderProceduralDragCube(part), "Default"));

                part.DragCubes.ClearCubes();
                foreach (var c in cubes) part.DragCubes.Cubes.Add(c);
                part.DragCubes.ResetCubeWeights();
                if (cubes.Count == 3)
                {
                    part.DragCubes.SetCubeWeight("neutral", 1);
                    part.DragCubes.SetCubeWeight("fullDeflectionPos", 0);
                    part.DragCubes.SetCubeWeight("fullDeflectionNeg", 0);
                }
                part.DragCubes.ForceUpdate(true, true);
            }
            catch (Exception e) { Log.Warn($"{part.partInfo?.name}: drag cube failed: {e.Message}"); }
        }

        static DragCube Named(DragCube c, string name) { c.Name = name; return c; }

        // ---------------- Helpers ----------------

        internal static string ColorText(Color c) => string.Format(CultureInfo.InvariantCulture, "{0:0.###},{1:0.###},{2:0.###}", c.r, c.g, c.b);

        internal static Color ParseColor(string s, Color fallback)
        {
            if (string.IsNullOrEmpty(s)) return fallback;
            var p = s.Split(',');
            if (p.Length < 3) return fallback;
            if (float.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float r) &&
                float.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float g) &&
                float.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float b))
                return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b));
            return fallback;
        }

        public override string GetInfo()
        {
            switch (ParseKind(kind))
            {
                case WingKind.Panel: return "Procedural: right-click it in the editor and choose Edit shape.\nNo lift.";
                case WingKind.ControlSurface: return "Procedural: right-click it in the editor and choose Edit shape.\nThe whole surface turns about " + (curved ? "one of its straight sides." : "its pivot line.");
                default: return "Procedural: right-click it in the editor and choose Edit shape.\nCan carry fuel: choose it in the part's menu.";
            }
        }
    }
}
