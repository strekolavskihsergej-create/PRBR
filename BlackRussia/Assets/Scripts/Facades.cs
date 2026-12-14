using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlackRussia
{
    /// <summary>
    /// Собирает здания из модулей Downtown City MegaKit (Quaternius, CC0): стены по 2 м, этаж 3 м.
    /// Каждое здание склеивается в несколько мешей (по одному на материал) и потом ставится на карту копиями.
    /// Передняя (внешняя) грань модуля смотрит в +Z, толщина уходит в -Z; угловой модуль: грани +Z и +X.
    /// </summary>
    public static class Facades
    {
        public const float Cell = 2f;
        public const float FloorH = 3f;

        public enum Style { Brick, Pale, Stone, Modern }

        sealed class Src { public Mesh mesh; public Material[] mats; public Matrix4x4 local; }

        static readonly Dictionary<string, Src> srcs = new Dictionary<string, Src>();
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static Mesh cube;

        public static Material Mat(string name)
        {
            if (mats.TryGetValue(name, out var m)) return m;
            m = Resources.Load<Material>("Downtown/Models/Materials/" + name);
            if (m == null) m = Palette.Mat(Palette.Sidewalk);
            mats[name] = m;
            return m;
        }

        static Src Get(string name)
        {
            if (srcs.TryGetValue(name, out var s)) return s;
            var prefab = Resources.Load<GameObject>("Downtown/Models/" + name);
            if (prefab != null)
            {
                var mf = prefab.GetComponentInChildren<MeshFilter>();
                var mr = prefab.GetComponentInChildren<MeshRenderer>();
                if (mf != null && mr != null)
                    s = new Src
                    {
                        mesh = mf.sharedMesh,
                        mats = mr.sharedMaterials,
                        local = prefab.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix
                    };
            }
            srcs[name] = s;
            return s;
        }

        /// <summary>Складывает модули в списки по материалам и в конце склеивает их в готовый объект.</summary>
        public sealed class Acc
        {
            readonly Dictionary<Material, List<CombineInstance>> parts = new Dictionary<Material, List<CombineInstance>>();
            readonly Dictionary<string, string> swap;

            public Acc(Dictionary<string, string> swap = null) { this.swap = swap; }

            void Push(Material m, Mesh mesh, int sub, Matrix4x4 t)
            {
                if (!parts.TryGetValue(m, out var list)) parts[m] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = t });
            }

            public void Add(string piece, Vector3 pos, float yaw)
            {
                var s = Get(piece);
                if (s == null) return;
                var t = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one) * s.local;
                int n = Mathf.Min(s.mats.Length, s.mesh.subMeshCount);
                for (int i = 0; i < n; i++)
                {
                    var m = s.mats[i];
                    if (m == null) continue;
                    if (swap != null && swap.TryGetValue(m.name, out var to)) m = Mat(to);
                    Push(m, s.mesh, i, t);
                }
            }

            /// <summary>Склеивает готовый читаемый меш (деревья, фонари) под своим материалом.</summary>
            public void AddMesh(Mesh mesh, Material m, Matrix4x4 t) => Push(m, mesh, 0, t);

            public void AddBox(Vector3 center, Vector3 size, Material m, float yaw = 0f)
            {
                Push(m, Cube(), 0, Matrix4x4.TRS(center, Quaternion.Euler(0f, yaw, 0f), size));
            }

            public GameObject Finish(string name, bool keepReadable = true)
            {
                var root = new GameObject(name);
                foreach (var kv in parts)
                {
                    var mesh = new Mesh { name = name + "_" + kv.Key.name, indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(kv.Value.ToArray(), true, true);
                    // URP/Lit не читает цвет вершин и вторую развёртку (света запечённого нет), а тангенты нужны только при карте нормалей:
                    // это 12–28 байт из 60 на каждой вершине, а в городе миллионы вершин.
                    mesh.colors32 = null;
                    mesh.uv2 = null;
                    if (!kv.Key.IsKeywordEnabled("_NORMALMAP")) mesh.tangents = null;
                    mesh.RecalculateBounds();
                    mesh.UploadMeshData(!keepReadable);
                    var go = new GameObject(kv.Key.name);
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterial = kv.Key;
                }
                return root;
            }
        }

        /// <summary>Единичный куб с планарными UV (в метрах), читаемый, чтобы его можно было склеивать.</summary>
        static Mesh Cube()
        {
            if (cube != null) return cube;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
            void Face(Vector3 c, Vector3 u, Vector3 w)
            {
                int b = v.Count;
                var nor = Vector3.Cross(u, w).normalized;
                v.Add(c - u * 0.5f - w * 0.5f); v.Add(c - u * 0.5f + w * 0.5f); v.Add(c + u * 0.5f + w * 0.5f); v.Add(c + u * 0.5f - w * 0.5f);
                for (int i = 0; i < 4; i++) n.Add(nor);
                uv.Add(new Vector2(0, 0)); uv.Add(new Vector2(0, 1)); uv.Add(new Vector2(1, 1)); uv.Add(new Vector2(1, 0));
                tri.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
            }
            Face(new Vector3(0, 0.5f, 0), Vector3.right, Vector3.forward);
            Face(new Vector3(0, -0.5f, 0), Vector3.forward, Vector3.right);
            Face(new Vector3(0, 0, 0.5f), Vector3.up, Vector3.right);
            Face(new Vector3(0, 0, -0.5f), Vector3.right, Vector3.up);
            Face(new Vector3(0.5f, 0, 0), Vector3.forward, Vector3.up);
            Face(new Vector3(-0.5f, 0, 0), Vector3.up, Vector3.forward);
            cube = new Mesh { name = "FacadeCube" };
            cube.SetVertices(v); cube.SetNormals(n); cube.SetUVs(0, uv); cube.SetTriangles(tri, 0);
            return cube;
        }

        static Dictionary<string, string> Swap(Style s)
        {
            switch (s)
            {
                case Style.Pale: return new Dictionary<string, string> { { "MI_RedBrick", "MI_RedBrick_Pale" } };
                case Style.Stone: return new Dictionary<string, string> { { "MI_RedBrick", "MI_Concrete" }, { "MI_RedBrick_Pale", "MI_Concrete" } };
                default: return null;
            }
        }

        // Позиция модуля на грани: сторона 0 — север (+Z), по часовой стрелке 1 — восток, 2 — юг, 3 — запад.
        static Vector3 EdgePos(int side, int i, float W, float D)
        {
            float a = (i + 0.5f) * Cell;
            switch (side)
            {
                case 0: return new Vector3(-W / 2f + a, 0f, D / 2f);
                case 1: return new Vector3(W / 2f, 0f, D / 2f - a);
                case 2: return new Vector3(W / 2f - a, 0f, -D / 2f);
                default: return new Vector3(-W / 2f, 0f, -D / 2f + a);
            }
        }

        // Угловой модуль: опорная точка в середине его передней грани; углы по часовой с северо-востока.
        static Vector3 CornerPos(int c, float W, float D)
        {
            switch (c)
            {
                case 0: return new Vector3(W / 2f - 1f, 0f, D / 2f);
                case 1: return new Vector3(W / 2f, 0f, -D / 2f + 1f);
                case 2: return new Vector3(-W / 2f + 1f, 0f, -D / 2f);
                default: return new Vector3(-W / 2f, 0f, D / 2f - 1f);
            }
        }

        /// <summary>Здание nx × nz модулей по 2 м и floors этажей, центр основания в нуле, вход (+Z) на севере.</summary>
        public static GameObject Build(int nx, int nz, int floors, Style style, int seed, bool low = false)
        {
            var rng = new System.Random(seed);
            var acc = new Acc(Swap(style));
            float W = nx * Cell, D = nz * Cell;

            string ground, groundWall, upper, plain, corner, corniceC, corniceAngle;
            switch (style)
            {
                case Style.Modern:
                    ground = "Metal_FirstFloor_Window"; groundWall = "Metal_FirstFloor_Wall"; upper = "Metal_FullWindow"; plain = "Metal_Plain_3";
                    corner = "Trim_Corner"; corniceC = "Cornice_Metal_Center"; corniceAngle = "Cornice_Metal_90Angle_L"; break;
                case Style.Stone:
                    ground = "Trim_FirstFloor_Window_001"; groundWall = "Trim_FirstFloor_Wall"; upper = "Brick_Window_Square_Single"; plain = "Brick_Plain_3";
                    corner = "Brick_Corner_Plain"; corniceC = "Cornice_Brick_Center"; corniceAngle = "Cornice_Brick_90Angle_L"; break;
                default:
                    ground = "Trim_FirstFloor_Window_001"; groundWall = "Trim_FirstFloor_Wall"; upper = "Brick_Window_Square_Single"; plain = "Brick_Plain_3";
                    corner = "Brick_Corner_Plain"; corniceC = "Cornice_Brick_Center"; corniceAngle = "Cornice_Brick_90Angle_L"; break;
            }

            for (int f = 0; f < floors; f++)
            {
                float y = f * FloorH;
                for (int side = 0; side < 4; side++)
                {
                    int n = side % 2 == 0 ? nx : nz;
                    float yaw = side * 90f;
                    for (int i = 1; i < n - 1; i++)
                    {
                        string piece;
                        if (f == 0)
                        {
                            bool door = side == 0 && i == n / 2;
                            piece = door ? "DoorFrame_Trim" : (i % 3 == 0 ? groundWall : ground);
                        }
                        else piece = (i % 4 == 3 && style != Style.Modern) ? plain : upper;
                        var p = EdgePos(side, i, W, D);
                        if (low && !piece.Contains("Plain") && !piece.Contains("Wall"))
                        {
                            // Издалека окно — плоская тёмная плитка на глухой стене: в десять раз меньше треугольников.
                            bool shop = f == 0;
                            acc.Add(style == Style.Modern ? "Metal_Plain_3" : "Brick_Plain_3", new Vector3(p.x, y, p.z), yaw);
                            var outward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                            acc.AddBox(new Vector3(p.x, y + (shop ? 1.3f : 1.5f), p.z) + outward * 0.04f, new Vector3(1.1f, shop ? 1.7f : 1.25f, 0.06f), GlassLow(), yaw);
                        }
                        else acc.Add(piece, new Vector3(p.x, y, p.z), yaw);
                    }
                }
                for (int c = 0; c < 4; c++)
                {
                    var p = CornerPos(c, W, D);
                    acc.Add(corner, new Vector3(p.x, y, p.z), c * 90f);
                }
            }

            // Карниз по верху стен и плоская кровля.
            float top = floors * FloorH;
            for (int side = 0; side < 4; side++)
            {
                int n = side % 2 == 0 ? nx : nz;
                for (int i = 1; i < n - 1; i++)
                {
                    var p = EdgePos(side, i, W, D);
                    acc.Add(corniceC, new Vector3(p.x, top, p.z), side * 90f);
                }
            }
            for (int c = 0; c < 4; c++)
            {
                var p = CornerPos(c, W, D);
                acc.Add(corniceAngle, new Vector3(p.x, top, p.z), c * 90f);
            }
            acc.AddBox(new Vector3(0f, top + 0.05f, 0f), new Vector3(W - 0.3f, 0.2f, D - 0.3f), Mat("MI_Concrete"));
            // Пара кондиционеров на крыше для живости.
            int units = 1 + rng.Next(3);
            for (int k = 0; k < units; k++)
                acc.Add("Prop_ACUnit", new Vector3((float)(rng.NextDouble() - 0.5) * (W - 4f), top + 0.15f, (float)(rng.NextDouble() - 0.5) * (D - 4f)), rng.Next(4) * 90f);

            return acc.Finish("Building_" + style + "_" + nx + "x" + nz + "x" + floors + (low ? "_low" : ""), false);
        }

        static Material glassLow;
        static Material GlassLow()
        {
            if (glassLow == null) glassLow = Palette.Surface("glass_low", new Color(0.16f, 0.2f, 0.25f), 0.3f, 0.75f);
            return glassLow;
        }

        /// <summary>Дальняя версия готового здания: окрашенный параллелепипед по его габаритам (центр в системе здания).</summary>
        public static GameObject HeroLow(string name, Vector3 centre, Vector3 size)
        {
            var acc = new Acc();
            acc.AddBox(centre, size * 0.985f, Palette.Surface("hero_low", new Color(0.46f, 0.30f, 0.25f), 0f, 0.1f));
            return acc.Finish(name + "_low", false);
        }

        /// <summary>Готовое здание из набора (3 штуки) как есть; null, если модели нет.</summary>
        public static GameObject Hero(string name)
        {
            var s = Get(name);
            if (s == null) return null;
            var acc = new Acc();
            acc.Add(name, Vector3.zero, 0f);
            return acc.Finish(name, false);
        }
    }
}
