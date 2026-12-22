// Miguel Rodríguez Gallego
using System.Collections.Generic;
using DevTools.Shared;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace DevTools.LevelBrush
{
    /// <summary>
    ///     A placement brush for level dressing: paint trees, rocks and bushes on a terrain, each kind with its own
    ///     spacing, slope and height rules, erase, undo; the ground shows in red where the chosen kind may not go, and
    ///     the panel says why the last dab's darts were turned down. Each kind is merged into one mesh
    /// </summary>
    [DemoScene("LB_LevelBrush")]
    public class LevelBrushDemo : MonoBehaviour
    {
        Heightfield ground;
        Placement placement;
        Mesh groundMesh;
        Mesh[] meshes;
        Material material;
        MaterialPropertyBlock block;
        ShapeBatch shapes;
        OrbitCamera orbit;

        int type, mode; // mode 0 paint, 1 erase
        float radius = 5f, darts = 1.5f;
        bool showForbidden = true, dirtyGround = true, dirtyInstances = true;
        Vector3? cursor;
        Vector3 lastDab;
        float lastDabTime;
        int lastPlaced, lastRemoved;
        Mesh[] merged;
        readonly List<Vector3> mv = new List<Vector3>(), mn = new List<Vector3>();
        readonly List<Color> mc = new List<Color>();
        readonly List<int> mi = new List<int>();
        readonly List<Vector3> ring = new List<Vector3>(65);

        static List<Palette> Kinds() => new List<Palette>
        {
            new Palette { Name = "Tree", Spacing = 3.2f, MaxSlope = 24f, MinHeight = 0f, MaxHeight = 8.5f, MinScale = 0.75f, MaxScale = 1.3f },
            new Palette { Name = "Rock", Spacing = 1.8f, MaxSlope = 55f, MinScale = 0.5f, MaxScale = 1.6f, AlignToGround = true },
            new Palette { Name = "Bush", Spacing = 1.1f, MaxSlope = 32f, MaxHeight = 9.5f, MinScale = 0.6f, MaxScale = 1.2f },
        };

        void Awake()
        {
            shapes = new ShapeBatch();
            ground = new Heightfield(129, 64f, 3);
            placement = new Placement(ground, Kinds(), 1);
            groundMesh = new Mesh { name = "Ground" };
            meshes = new[] { Shapes.Tree(), Shapes.Rock(), Shapes.Bush() };
            merged = new Mesh[meshes.Length];
            for (int k = 0; k < merged.Length; k++) merged[k] = new Mesh { name = "Placed " + meshes[k].name, indexFormat = IndexFormat.UInt32 };
            material = new Material(Shader.Find("Hidden/DevTools/Faceted"));
            block = new MaterialPropertyBlock();

            var cam = Camera.main;
            if (cam != null)
            {
                cam.backgroundColor = new Color32(14, 15, 22, 255);
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.farClipPlane = 400f;
                if (!cam.TryGetComponent(out orbit)) orbit = cam.gameObject.AddComponent<OrbitCamera>();
                orbit.Target = new Vector3(0f, 3f, 2f);
                orbit.Distance = 62f;
                orbit.Yaw = 25f;
                orbit.Pitch = 38f;
                orbit.MinDistance = 8f;
                orbit.MaxDistance = 160f;
            }

            // A first pass over the whole level, so there is something to look at
            for (int k = 0; k < 3; k++) Fill(k);
        }

        void OnDestroy()
        {
            shapes?.Dispose();
            Destroy(groundMesh);
            foreach (var m in meshes) Destroy(m);
            foreach (var m in merged) Destroy(m);
            Destroy(material);
        }

        /// <summary> Dabs over the whole ground in one stroke </summary>
        void Fill(int kind)
        {
            placement.BeginStroke();
            for (float z = -30f; z <= 30f; z += 6f)
                for (float x = -30f; x <= 30f; x += 6f)
                    placement.Paint(new Vector3(x, 0f, z), 4.5f, kind, kind == 0 ? 0.25f : 0.5f);
            placement.EndStroke();
            dirtyInstances = true;
        }

        void Update()
        {
            if (LabInput.KeyDown(Key.Digit1)) Choose(0);
            if (LabInput.KeyDown(Key.Digit2)) Choose(1);
            if (LabInput.KeyDown(Key.Digit3)) Choose(2);
            if (LabInput.KeyDown(Key.E)) mode = 1 - mode;
            if (LabInput.KeyDown(Key.LeftBracket)) radius = Mathf.Max(1f, radius - 1f);
            if (LabInput.KeyDown(Key.RightBracket)) radius = Mathf.Min(14f, radius + 1f);
            bool ctrl = LabInput.KeyHeld(Key.LeftCtrl) || LabInput.KeyHeld(Key.RightCtrl);
            if (ctrl && LabInput.KeyDown(Key.Z)) Undo();
            if (ctrl && LabInput.KeyDown(Key.Y)) Redo();

            cursor = null;
            var cam = Camera.main;
            if (cam == null || LabInput.MouseOverPanel) return;
            var ray = cam.ScreenPointToRay(LabInput.MousePosition);
            cursor = ground.Raycast(ray.origin, ray.direction);
            bool erase = mode == 1 || LabInput.Shift;
            if (LabInput.LeftDown && cursor != null)
            {
                placement.BeginStroke();
                lastPlaced = lastRemoved = 0;
                Dab(cursor.Value, erase);
            }
            else if (LabInput.LeftHeld && cursor != null && ((cursor.Value - lastDab).magnitude > radius * 0.3f || Time.time - lastDabTime > 0.12f))
                Dab(cursor.Value, erase);
            if (LabInput.LeftUp) placement.EndStroke();
        }

        void Dab(Vector3 at, bool erase)
        {
            if (erase) lastRemoved += placement.Erase(at, radius, LabInput.KeyHeld(Key.LeftAlt) ? type : -1);
            else lastPlaced += placement.Paint(at, radius, type, darts);
            lastDab = at;
            lastDabTime = Time.time;
            dirtyInstances = true;
        }

        void Choose(int kind)
        {
            type = kind;
            mode = 0;
            dirtyGround = true;
        }

        void Undo()
        {
            placement.Undo();
            dirtyInstances = true;
        }

        void Redo()
        {
            placement.Redo();
            dirtyInstances = true;
        }

        void LateUpdate()
        {
            if (dirtyGround)
            {
                var t = placement.Types[type];
                Shapes.Ground(ground, groundMesh, showForbidden ? p => ground.Slope(p.x, p.z) > t.MaxSlope || p.y < t.MinHeight || p.y > t.MaxHeight : (System.Func<Vector3, bool>)null);
                dirtyGround = false;
            }
            if (dirtyInstances)
            {
                for (int k = 0; k < meshes.Length; k++) Merge(k);
                dirtyInstances = false;
            }

            block.SetColor("_Color", Color.white);
            Graphics.DrawMesh(groundMesh, Matrix4x4.identity, material, 0, null, 0, block);
            foreach (var m in merged) Graphics.DrawMesh(m, Matrix4x4.identity, material, 0, null, 0, block);

            shapes.Clear();
            if (cursor != null)
            {
                ring.Clear();
                for (int s = 0; s <= 64; s++)
                {
                    float a = s * Mathf.PI * 2f / 64f;
                    float x = cursor.Value.x + Mathf.Cos(a) * radius, z = cursor.Value.z + Mathf.Sin(a) * radius;
                    ring.Add(new Vector3(x, ground.Height(x, z) + 0.15f, z));
                }
                var c = mode == 1 || LabInput.Shift ? new Color(1f, 0.45f, 0.4f) : new Color(0.6f, 0.9f, 1f);
                shapes.Polyline(ring, c);
                shapes.Line(cursor.Value, cursor.Value + Vector3.up * 2f, c);
            }
            shapes.Render();
        }

        /// <summary>
        ///     Every placed thing of one kind copied into one mesh, rebuilt after a change: one draw per kind, and nothing
        ///     that depends on GPU instancing being kept in the build
        /// </summary>
        void Merge(int kind)
        {
            var source = meshes[kind];
            var sv = source.vertices;
            var sn = source.normals;
            var sc = source.colors;
            mv.Clear();
            mn.Clear();
            mc.Clear();
            mi.Clear();
            foreach (var i in placement.Instances)
            {
                if (i.Type != kind) continue;
                var m = i.Matrix;
                int start = mv.Count;
                // Each copy a little lighter or darker, so a forest is not one colour
                float shade = 0.85f + 0.3f * Mathf.Repeat(i.Id * 0.618f, 1f);
                for (int v = 0; v < sv.Length; v++)
                {
                    mv.Add(m.MultiplyPoint3x4(sv[v]));
                    mn.Add(m.MultiplyVector(sn[v]).normalized);
                    mc.Add(sc[v] * shade);
                }
                for (int v = 0; v < sv.Length; v++) mi.Add(start + v);
            }
            var mesh = merged[kind];
            mesh.Clear();
            mesh.SetVertices(mv);
            mesh.SetNormals(mn);
            mesh.SetColors(mc);
            mesh.SetTriangles(mi, 0);
            mesh.RecalculateBounds();
        }

        void OnGUI()
        {
            PanelGUI.Begin();
            PanelGUI.Title("Level Brush", "Paint a level with rules");

            PanelGUI.Header("Brush");
            int chosen = PanelGUI.Toolbar(type, new[] { "Tree (1)", "Rock (2)", "Bush (3)" });
            if (chosen != type) Choose(chosen);
            mode = PanelGUI.Toolbar(mode, new[] { "Paint", "Erase (E)" });
            radius = PanelGUI.Slider("Radius ([ ])", radius, 1f, 14f, "0.0 m");
            darts = PanelGUI.Slider("Tries per m²", darts, 0.2f, 4f, "0.0");

            var t = placement.Types[type];
            PanelGUI.Header($"Rules for {t.Name.ToLowerInvariant()}s");
            float spacing = PanelGUI.Slider("Spacing", t.Spacing, 0.5f, 8f, "0.0 m");
            float slope = PanelGUI.Slider("Steepest ground", t.MaxSlope, 5f, 80f, "0°");
            float low = PanelGUI.Slider("Lowest", t.MinHeight, -1f, 14f, "0.0 m");
            float high = PanelGUI.Slider("Highest", t.MaxHeight, -1f, 14f, "0.0 m");
            t.AlignToGround = PanelGUI.Toggle("Lean with the ground", t.AlignToGround);
            if (slope != t.MaxSlope || low != t.MinHeight || high != t.MaxHeight) dirtyGround = true;
            t.Spacing = spacing;
            t.MaxSlope = slope;
            t.MinHeight = low;
            t.MaxHeight = Mathf.Max(low, high);
            bool forbidden = PanelGUI.Toggle("Show where it may not go (red)", showForbidden);
            if (forbidden != showForbidden)
            {
                showForbidden = forbidden;
                dirtyGround = true;
            }

            PanelGUI.Header("Level");
            PanelGUI.Value("Trees · rocks · bushes", $"{placement.Count(0)} · {placement.Count(1)} · {placement.Count(2)}");
            PanelGUI.Value("This stroke", mode == 1 ? $"{lastRemoved} removed" : $"{lastPlaced} placed");
            var r = placement.Rejected;
            PanelGUI.Value("Last dab turned down", $"slope {r[1]} · height {r[2]} · spacing {r[3]}");
            if (cursor != null) PanelGUI.Value("Under the brush", $"{cursor.Value.y:0.0} m · {ground.Slope(cursor.Value.x, cursor.Value.z):0}°");

            PanelGUI.Header("Edit");
            if (PanelGUI.Button($"Undo stroke (Ctrl+Z){(placement.CanUndo ? "" : " · nothing")}")) Undo();
            if (PanelGUI.Button($"Redo (Ctrl+Y){(placement.CanRedo ? "" : " · nothing")}")) Redo();
            if (PanelGUI.Button($"Fill the level with {t.Name.ToLowerInvariant()}s")) Fill(type);
            if (PanelGUI.Button("Clear"))
            {
                placement.Clear();
                dirtyInstances = true;
            }
            PanelGUI.Muted("Left drag: paint · Shift: erase · Alt with erase: only this kind · right drag: orbit · middle: pan · wheel: zoom");
            PanelGUI.End();
        }
    }
}
