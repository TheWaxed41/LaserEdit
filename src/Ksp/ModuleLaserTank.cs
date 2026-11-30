using System;
using System.Collections.Generic;
using LaserEdit.Core;
using UnityEngine;

namespace LaserEdit
{
    public enum TankKind { Tank, Structural }

    /// <summary>
    /// LaserEdit's procedural tank and structural tank (kind = Tank, Structural). The shape (TankShape) is saved in the
    /// craft; the mesh, collider, stack nodes, mass, cost, fuel and drag cube follow it. The shape window (TankEditor)
    /// opens from the part's menu. When the shape changes in the editor, parts on the stack nodes move with them (the
    /// parent stays put: this part moves instead) and surface-attached parts keep their place on the side.
    /// </summary>
    public class ModuleLaserTank : PartModule, IPartMassModifier, IPartCostModifier
    {
        public const string RootName = "LaserEdit_root", MeshName = "LaserEdit_mesh", ColliderName = "LaserEdit_collider";
        /// <summary>The objects Textures Unlimited's tank sets name (LaserEdit_TURD.cfg).</summary>
        public const string SideName = "LaserEdit_tankside", EndsName = "LaserEdit_tankends";
        public bool TextureSwitch => part != null && part.Modules.Contains("KSPTextureSwitch");
        /// <summary>Tank structure cost per m³ (stock FL-T400: about 316 funds dry for 2.3 m³).</summary>
        public const double TankCostPerM3 = 137;
        /// <summary>Structural tanks by outside area (stock Mk1 structural fuselage: 0.1 t and 70 funds for 9.8 m²).</summary>
        public const double StructuralMassPerM2 = 0.0102, StructuralCostPerM2 = 7;

        [KSPField] public string kind = "Tank";
        [KSPField(isPersistant = true)] public string shape = "";
        [KSPField(isPersistant = true, guiActiveEditor = true, guiName = "Fuel"),
         UI_ChooseOption(scene = UI_Scene.Editor, affectSymCounterparts = UI_Scene.None)]
        public string tankType = "LFO";
        [KSPField(isPersistant = true)] public string sideColor = "0.86,0.86,0.86";
        [KSPField(isPersistant = true)] public string endColor = "0.55,0.56,0.58";

        [KSPField(guiActiveEditor = true, guiName = "Volume", guiUnits = " m³", guiFormat = "F2")] public float volumeInfo;

        public TankKind Kind { get; private set; }
        public TankShape Shape { get; private set; }

        GameObject meshObj, colliderObj;
        readonly Mesh[] meshes = new Mesh[2]; // side, ends
        Mesh hull;
        Material sideMat, endMat;
        float dragCubesAt = -1;
        double vol, area; // of Shape, worked out in Build

        // ---------------- Life cycle ----------------

        public override void OnLoad(ConfigNode node)
        {
            Kind = ParseKind(kind);
            LoadShape();
            Build();
            UpdateNodes(null);
        }

        public override void OnIconCreate() => Build();

        public override void OnStart(StartState state)
        {
            Kind = ParseKind(kind);
            if (Shape == null) LoadShape();
            Build();
            UpdateNodes(null);
            SetupTankChooser();
            ApplyStats();
            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight) dragCubesAt = 0;
            Events["EditShape"].guiActiveEditor = HighLogic.LoadedSceneIsEditor;
        }

        void Update()
        {
            if (dragCubesAt >= 0 && Time.unscaledTime >= dragCubesAt)
            {
                dragCubesAt = -1;
                RenderDragCube();
            }
        }

        void OnDestroy()
        {
            foreach (var m in meshes) if (m != null) Destroy(m);
            if (hull != null) Destroy(hull);
            if (sideMat != null) Destroy(sideMat);
            if (endMat != null) Destroy(endMat);
        }

        [KSPEvent(guiActiveEditor = true, guiName = "Edit shape")]
        public void EditShape() => TankEditor.Open(this);

        static TankKind ParseKind(string k)
        {
            try { return (TankKind)Enum.Parse(typeof(TankKind), k, true); }
            catch { return TankKind.Tank; }
        }

        void LoadShape()
        {
            if (TankShape.TryParse(shape, out var s) && s.Problem() == null) Shape = s;
            else
            {
                if (!string.IsNullOrEmpty(shape)) Log.Warn($"{part?.partInfo?.name}: unreadable or invalid tank shape \"{shape}\": using the default.");
                Shape = TankShape.Default();
                shape = Shape.Serialize();
            }
        }

        // ---------------- Editing ----------------

        /// <summary>Applies a new shape (already validated) to this part and its symmetry counterparts, moving what's
        /// attached. final: the edit is finished (an undo step, drag cubes, the editor told).</summary>
        public void SetShape(TankShape s, bool final)
        {
            foreach (var m in WithCounterparts())
            {
                var old = m.Shape;
                m.Shape = s.Clone();
                m.shape = m.Shape.Serialize();
                m.Build();
                m.UpdateNodes(old);
                m.ApplyStats();
                if (final) m.dragCubesAt = Time.unscaledTime + 0.2f;
            }
            if (final) Finished();
        }

        public void SetColors(Color side, Color end)
        {
            foreach (var m in WithCounterparts())
            {
                m.sideColor = ModuleLaserWing.ColorText(side); m.endColor = ModuleLaserWing.ColorText(end);
                m.ApplyColors();
            }
        }

        public Color SideColor => ModuleLaserWing.ParseColor(sideColor, new Color(0.86f, 0.86f, 0.86f));
        public Color EndColor => ModuleLaserWing.ParseColor(endColor, new Color(0.55f, 0.56f, 0.58f));

        void SetupTankChooser()
        {
            var f = Fields["tankType"];
            var types = TankTypes.All;
            bool show = Kind == TankKind.Tank && HighLogic.LoadedSceneIsEditor && types.Count > 1;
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

        public void SetTank(string name)
        {
            foreach (var m in WithCounterparts()) { m.tankType = name; m.ApplyStats(); }
            Finished();
        }

        /// <summary>The installed tank type, or null (structural, none, or a type whose mod was removed).</summary>
        TankMix Tank => Kind == TankKind.Tank ? TankTypes.Get(tankType) : null;
        public double FuelUnits => Tank != null && Shape != null ? Tank.Units(vol) : 0;

        IEnumerable<ModuleLaserTank> WithCounterparts()
        {
            yield return this;
            if (part.symmetryCounterparts == null) yield break;
            foreach (var p in part.symmetryCounterparts)
            {
                var m = p != null ? p.FindModuleImplementing<ModuleLaserTank>() : null;
                if (m != null && m != this) yield return m;
            }
        }

        public void Finished()
        {
            if (!HighLogic.LoadedSceneIsEditor || EditorLogic.fetch == null) return;
            GameEvents.onEditorShipModified.Fire(EditorLogic.fetch.ship);
            EditorLogic.fetch.SetBackup();
        }

        // ---------------- Nodes and attached parts ----------------

        /// <summary>Puts the stack nodes on the ends (sized to them) and the surface node on the side. With the shape
        /// it replaced (editor edits), what's attached moves along.</summary>
        void UpdateNodes(TankShape old)
        {
            if (Shape == null || part == null) return;
            bool move = old != null && HighLogic.LoadedSceneIsEditor;
            Shape.Centre(1, out double tx, out double ty, out double tz);
            Shape.Centre(0, out double bx, out double by, out double bz);
            var bottom = part.FindAttachNode("bottom");
            var top = part.FindAttachNode("top");
            // The parent's node first: this part moves, carrying its children; then the children's nodes.
            var order = new List<(AttachNode n, Vector3 pos, int size)>();
            if (bottom != null) order.Add((bottom, new Vector3((float)bx, (float)by, (float)bz), TankShape.NodeSize(Shape.Bottom)));
            if (top != null) order.Add((top, new Vector3((float)tx, (float)ty, (float)tz), TankShape.NodeSize(Shape.Top)));
            order.Sort((a, b) => (a.n.attachedPart == part.parent && part.parent != null ? 0 : 1) - (b.n.attachedPart == part.parent && part.parent != null ? 0 : 1));
            var surfaceKids = move ? SurfaceChildren(old) : null;
            foreach (var (n, pos, size) in order)
            {
                var delta = pos - n.position;
                n.position = pos;
                n.originalPosition = pos;
                n.size = size;
                if (!move || delta.sqrMagnitude < 1e-12 || n.attachedPart == null) continue;
                var world = part.transform.TransformVector(delta);
                if (n.attachedPart == part.parent) part.transform.position -= world;
                else if (n.attachedPart.parent == part) n.attachedPart.transform.position += world;
            }
            if (part.srfAttachNode != null)
            {
                Shape.Centre(0.5, out double mx, out double my, out double mz);
                var p = new Vector3((float)(mx + Shape.SurfaceDistance(0.5, 0)), (float)my, (float)mz);
                part.srfAttachNode.position = p;
                part.srfAttachNode.originalPosition = p;
                part.srfAttachNode.orientation = part.srfAttachNode.originalOrientation = Vector3.right;
            }
            if (surfaceKids != null) MoveSurfaceChildren(old, surfaceKids);
        }

        /// <summary>Children attached to this part's side, with where they sit in the old shape: height fraction,
        /// angle round the axis and how far outside the surface.</summary>
        List<(Part p, double t, double phi, double outside)> SurfaceChildren(TankShape old)
        {
            var list = new List<(Part, double, double, double)>();
            foreach (var c in part.children)
            {
                if (c == null || c.srfAttachNode == null || c.srfAttachNode.attachedPart != part) continue;
                var lp = part.transform.InverseTransformPoint(c.transform.position);
                double t = Math.Max(0, Math.Min(1, (lp.y + old.Height / 2) / old.Height));
                old.Centre(t, out double ax, out _, out double az);
                double dx = lp.x - ax, dz = lp.z - az, phi = Math.Atan2(dz, dx);
                double outside = Math.Sqrt(dx * dx + dz * dz) - old.SurfaceDistance(t, phi);
                list.Add((c, t, phi, outside));
            }
            return list;
        }

        void MoveSurfaceChildren(TankShape old, List<(Part p, double t, double phi, double outside)> kids)
        {
            foreach (var (c, t, phi, outside) in kids)
            {
                Shape.Centre(t, out double ax, out double ay, out double az);
                double r = Shape.SurfaceDistance(t, phi) + outside;
                var lp = new Vector3((float)(ax + r * Math.Cos(phi)), (float)ay, (float)(az + r * Math.Sin(phi)));
                c.transform.position = part.transform.TransformPoint(lp);
            }
        }

        // ---------------- Model ----------------

        void Build()
        {
            if (Shape == null || part == null) return;
            var model = part.transform.Find("model");
            if (model == null) model = part.transform;
            var root = ModuleLaserWing.Child(model, RootName, Vector3.zero);
            var meshT = ModuleLaserWing.Child(root, MeshName, Vector3.zero);
            meshObj = meshT.gameObject;
            meshObj.layer = part.gameObject.layer;
            var colT = ModuleLaserWing.Child(root, ColliderName, Vector3.zero);
            colliderObj = colT.gameObject;
            colliderObj.layer = part.gameObject.layer;

            var data = TankMesh.Build(Shape);
            MakeMaterials();
            bool tu = part.Modules.Contains("KSPTextureSwitch");
            for (int i = 0; i < meshes.Length; i++)
            {
                var t = ModuleLaserWing.Child(meshT, i == 0 ? SideName : EndsName, Vector3.zero);
                t.gameObject.layer = part.gameObject.layer;
                if (meshes[i] == null) meshes[i] = new Mesh { name = t.name };
                ModuleLaserWing.FillPart(meshes[i], data, i == 0 ? data.Surface : data.Edges);
                ModuleLaserWing.Get<MeshFilter>(t.gameObject).sharedMesh = meshes[i];
                var mr = ModuleLaserWing.Get<MeshRenderer>(t.gameObject);
                if (!tu || mr.sharedMaterial == null) mr.sharedMaterial = i == 0 ? sideMat : endMat;
            }

            if (hull == null) hull = new Mesh { name = "LaserEdit tank hull" };
            ModuleLaserWing.Fill(hull, TankMesh.Hull(Shape), false);
            var mc = ModuleLaserWing.Get<MeshCollider>(colliderObj);
            mc.sharedMesh = null;
            mc.convex = true;
            mc.sharedMesh = hull;
            if (part.collider == null) part.collider = mc;

            vol = Shape.Volume();
            area = Shape.SurfaceArea();
            volumeInfo = (float)vol;
            if (HighLogic.LoadedSceneIsEditor || HighLogic.LoadedSceneIsFlight)
            {
                part.ResetModelRenderersCache();
                part.RefreshHighlighter();
            }
        }

        void MakeMaterials()
        {
            if (sideMat == null)
            {
                var shader = Shader.Find("KSP/Specular");
                if (shader == null) shader = Shader.Find("Diffuse");
                sideMat = new Material(shader) { name = "LaserEdit tank side" };
                endMat = new Material(shader) { name = "LaserEdit tank end" };
                foreach (var m in new[] { sideMat, endMat })
                {
                    m.mainTexture = WingTextures.Panel;
                    m.mainTextureScale = new Vector2(2, 2); // UVs are metres / 4; the panels repeat every 2 m
                    if (m.HasProperty("_SpecColor")) m.SetColor("_SpecColor", new Color(0.35f, 0.35f, 0.35f));
                    if (m.HasProperty("_Shininess")) m.SetFloat("_Shininess", 0.35f);
                }
            }
            ApplyColors();
        }

        void ApplyColors()
        {
            if (sideMat != null) sideMat.color = SideColor;
            if (endMat != null) endMat.color = EndColor;
        }

        // ---------------- Mass, cost, fuel ----------------

        void ApplyStats()
        {
            if (Shape == null) return;
            if (HighLogic.LoadedSceneIsEditor)
            {
                if (Kind == TankKind.Tank && TankTypes.Get(tankType) == null) return; // unknown type: leave the tanks alone
                TankResources.Apply(part, Tank, vol);
            }
        }

        public float GetModuleMass(float defaultMass, ModifierStagingSituation sit)
        {
            if (Shape == null) return 0;
            double m;
            if (Kind == TankKind.Structural) m = area * StructuralMassPerM2;
            else
            {
                var t = Tank ?? TankTypes.Get("LFO");
                m = t != null ? t.Units(vol) * t.TankMassPerUnit : vol * 170 * 0.000625;
            }
            return (float)Math.Max(0.001, m) - defaultMass;
        }

        public ModifierChangeWhen GetModuleMassChangeWhen() => ModifierChangeWhen.FIXED;

        /// <summary>The structure's cost plus full tanks (the editor subtracts the fuel that isn't there).</summary>
        public float GetModuleCost(float defaultCost, ModifierStagingSituation sit)
        {
            if (Shape == null) return 0;
            double c = Kind == TankKind.Structural ? area * StructuralCostPerM2 : vol * TankCostPerM3;
            var tank = Tank;
            if (tank != null) c += tank.Units(vol) * tank.TankCostPerUnit;
            if (part.Resources != null)
                foreach (var r in part.Resources)
                    c += r.info.unitCost * r.maxAmount;
            return (float)c - defaultCost;
        }

        public ModifierChangeWhen GetModuleCostChangeWhen() => ModifierChangeWhen.FIXED;

        void RenderDragCube()
        {
            if (DragCubeSystem.Instance == null || part == null) return;
            try
            {
                var cube = DragCubeSystem.Instance.RenderProceduralDragCube(part);
                cube.Name = "Default";
                part.DragCubes.ClearCubes();
                part.DragCubes.Cubes.Add(cube);
                part.DragCubes.ResetCubeWeights();
                part.DragCubes.ForceUpdate(true, true);
            }
            catch (Exception e) { Log.Warn($"{part.partInfo?.name}: drag cube failed: {e.Message}"); }
        }

        public override string GetInfo()
            => ParseKind(kind) == TankKind.Structural
                ? "Procedural: right-click it in the editor and choose Edit shape.\nHolds nothing; light for its size."
                : "Procedural: right-click it in the editor and choose Edit shape.\nChoose its fuel in the part's menu.";
    }
}
