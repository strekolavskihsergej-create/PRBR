using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlackRussia
{
    /// <summary>
    /// Уличные мелочи, нарисованные кодом: деревья с лиственной текстурой, фонари, урны, гидранты.
    /// Меши строятся один раз и ставятся копиями в общий склеенный меш квартала (Facades.Acc).
    /// </summary>
    public static class Props
    {
        sealed class MeshBuilder
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                var n = Vector3.Cross(b - a, d - a).normalized;
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                for (int k = 0; k < 4; k++) N.Add(n);
                UV.Add(Vector2.zero); UV.Add(Vector2.up); UV.Add(Vector2.one); UV.Add(Vector2.right);
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }

            public void Box(Vector3 c, Vector3 s)
            {
                var h = s * 0.5f;
                Vector3 P(int x, int y, int z) => c + new Vector3(x * h.x, y * h.y, z * h.z);
                Quad(P(-1, -1, 1), P(-1, 1, 1), P(1, 1, 1), P(1, -1, 1));
                Quad(P(1, -1, -1), P(1, 1, -1), P(-1, 1, -1), P(-1, -1, -1));
                Quad(P(1, -1, 1), P(1, 1, 1), P(1, 1, -1), P(1, -1, -1));
                Quad(P(-1, -1, -1), P(-1, 1, -1), P(-1, 1, 1), P(-1, -1, 1));
                Quad(P(-1, 1, 1), P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1));
                Quad(P(-1, -1, -1), P(-1, -1, 1), P(1, -1, 1), P(1, -1, -1));
            }

            /// <summary>Усечённый конус от p0 к p1; нижний и верхний радиус r0 и r1.</summary>
            public void Tube(Vector3 p0, Vector3 p1, float r0, float r1, int sides, bool capTop = true)
            {
                var axis = (p1 - p0).normalized;
                var side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                var up = Vector3.Cross(side, axis);
                int b = V.Count;
                for (int ring = 0; ring < 2; ring++)
                {
                    var p = ring == 0 ? p0 : p1;
                    float r = ring == 0 ? r0 : r1;
                    for (int s = 0; s <= sides; s++)
                    {
                        float a = s / (float)sides * Mathf.PI * 2f;
                        var dir = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                        V.Add(p + dir * r);
                        N.Add(dir);
                        UV.Add(new Vector2(s / (float)sides * 2f, ring));
                    }
                }
                int row = sides + 1;
                for (int s = 0; s < sides; s++)
                {
                    T.Add(b + s); T.Add(b + s + row); T.Add(b + s + 1);
                    T.Add(b + s + 1); T.Add(b + s + row); T.Add(b + s + row + 1);
                }
                if (capTop && r1 > 0.001f)
                {
                    int c = V.Count;
                    V.Add(p1); N.Add(axis); UV.Add(new Vector2(0.5f, 0.5f));
                    for (int s = 0; s <= sides; s++)
                    {
                        V.Add(V[b + row + s]); N.Add(axis); UV.Add(new Vector2(0.5f, 0.5f));
                    }
                    for (int s = 0; s < sides; s++) { T.Add(c); T.Add(c + s + 2); T.Add(c + s + 1); }
                }
            }

            /// <summary>Неровный шар из икосферы (80 граней), плоские грани с мягкими нормалями и планарными UV для листвы.</summary>
            public void Blob(Vector3 centre, Vector3 radius, int seed)
            {
                float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
                var vs = new List<Vector3>
                {
                    new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                    new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                    new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
                };
                for (int i = 0; i < vs.Count; i++) vs[i] = vs[i].normalized;
                int[] f =
                {
                    0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
                    3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
                };
                var mid = new Dictionary<long, int>();
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) + b : ((long)b << 32) + a;
                    if (mid.TryGetValue(key, out int m)) return m;
                    vs.Add(((vs[a] + vs[b]) * 0.5f).normalized);
                    return mid[key] = vs.Count - 1;
                }
                var faces = new List<int>();
                for (int i = 0; i < f.Length; i += 3)
                {
                    int a = f[i], b = f[i + 1], c = f[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    faces.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                // Бугры: каждая точка сдвигается шумом по направлению от центра.
                var pos = new Vector3[vs.Count];
                var nor = new Vector3[vs.Count];
                for (int i = 0; i < vs.Count; i++)
                {
                    var d = vs[i];
                    float n = Mathf.PerlinNoise(d.x * 2.1f + seed * 1.7f, d.y * 2.1f + d.z * 1.3f + seed * 0.9f);
                    float k = 0.82f + n * 0.4f;
                    pos[i] = centre + Vector3.Scale(d * k, radius);
                    nor[i] = (d + Vector3.up * 0.45f).normalized;      // крона светлее сверху
                }
                for (int i = 0; i < faces.Count; i += 3)
                {
                    int a = faces[i], b = faces[i + 1], c = faces[i + 2];
                    var fn = Vector3.Cross(pos[b] - pos[a], pos[c] - pos[a]).normalized;
                    // Планарная проекция по доминирующей оси грани.
                    var an = new Vector3(Mathf.Abs(fn.x), Mathf.Abs(fn.y), Mathf.Abs(fn.z));
                    int bi = V.Count;
                    foreach (int vi in new[] { a, b, c })
                    {
                        var p = pos[vi];
                        Vector2 uv = an.y >= an.x && an.y >= an.z ? new Vector2(p.x, p.z) : an.x >= an.z ? new Vector2(p.z, p.y) : new Vector2(p.x, p.y);
                        V.Add(p); N.Add(nor[vi]); UV.Add(uv * 0.55f);
                    }
                    T.Add(bi); T.Add(bi + 1); T.Add(bi + 2);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 60000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetUVs(0, UV); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        static Mesh[] treeLeaf, treeBark;
        static Mesh lampMetal, lampBulb, bin, hydrant;
        static Material leafMat, barkMat, metalMat, bulbMat, binMat, hydrantMat;

        static void Init()
        {
            if (treeLeaf != null) return;
            leafMat = MakeLeaf();
            barkMat = Palette.Surface("tree_bark", new Color(0.26f, 0.20f, 0.15f), 0f, 0.12f);
            metalMat = Palette.Surface("lamp_metal", new Color(0.16f, 0.17f, 0.18f), 0.4f, 0.45f);
            bulbMat = Palette.Mat(new Color(1f, 0.93f, 0.75f), 1.6f);
            binMat = Palette.Surface("street_bin", new Color(0.12f, 0.2f, 0.16f), 0.2f, 0.4f);
            hydrantMat = Palette.Surface("hydrant", new Color(0.62f, 0.12f, 0.09f), 0.2f, 0.45f);

            treeLeaf = new Mesh[4]; treeBark = new Mesh[4];
            for (int v = 0; v < 4; v++)
            {
                var rng = new System.Random(100 + v * 17);
                var leaves = new MeshBuilder(); var bark = new MeshBuilder();
                float trunkH = 2.2f + (float)rng.NextDouble() * 0.7f;
                float lean = ((float)rng.NextDouble() - 0.5f) * 0.25f;
                var top = new Vector3(lean, trunkH, lean * 0.6f);
                bark.Tube(new Vector3(0f, -0.1f, 0f), new Vector3(0f, trunkH * 0.5f, 0f), 0.2f, 0.15f, 8, false);
                bark.Tube(new Vector3(0f, trunkH * 0.5f, 0f), top, 0.15f, 0.1f, 8);
                int blobs = 6 + rng.Next(3);
                float spread = v % 2 == 0 ? 1.35f : 0.95f;        // раскидистые и стройные кроны
                for (int i = 0; i < blobs; i++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    float r = (float)Mathf.Sqrt((float)rng.NextDouble()) * spread;
                    float y = trunkH + 0.5f + (float)rng.NextDouble() * (v % 2 == 0 ? 2.1f : 2.9f);
                    var c = new Vector3(Mathf.Cos(a) * r + lean, y, Mathf.Sin(a) * r);
                    float rad = 0.95f + (float)rng.NextDouble() * 0.55f;
                    leaves.Blob(c, new Vector3(rad, rad * 0.85f, rad), rng.Next(1000));
                    // ветка к центру кроны
                    bark.Tube(top, c - (c - top).normalized * 0.4f, 0.07f, 0.04f, 5);
                }
                treeLeaf[v] = leaves.ToMesh("TreeLeaves" + v);
                treeBark[v] = bark.ToMesh("TreeBark" + v);
            }

            var m = new MeshBuilder(); var bulb = new MeshBuilder();
            m.Tube(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.7f, 0f), 0.17f, 0.11f, 8);
            m.Tube(new Vector3(0f, 0.7f, 0f), new Vector3(0f, 6.0f, 0f), 0.075f, 0.055f, 8);
            m.Tube(new Vector3(0f, 5.95f, 0f), new Vector3(0f, 6.28f, 0.95f), 0.05f, 0.045f, 6);
            m.Box(new Vector3(0f, 6.3f, 1.15f), new Vector3(0.3f, 0.09f, 0.7f));
            bulb.Box(new Vector3(0f, 6.24f, 1.15f), new Vector3(0.22f, 0.03f, 0.55f));
            lampMetal = m.ToMesh("LampMetal");
            lampBulb = bulb.ToMesh("LampBulb");

            var b = new MeshBuilder();
            b.Tube(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.85f, 0f), 0.24f, 0.26f, 10);
            bin = b.ToMesh("Bin");

            var hy = new MeshBuilder();
            hy.Tube(new Vector3(0f, 0f, 0f), new Vector3(0f, 0.6f, 0f), 0.11f, 0.1f, 8);
            hy.Tube(new Vector3(0f, 0.6f, 0f), new Vector3(0f, 0.72f, 0f), 0.12f, 0.04f, 8);
            hy.Tube(new Vector3(-0.16f, 0.42f, 0f), new Vector3(0.16f, 0.42f, 0f), 0.045f, 0.045f, 6);
            hydrant = hy.ToMesh("Hydrant");
        }

        /// <summary>Лист-на-листе: тёмная основа и россыпь светлых и тёмных листьев пяти оттенков зелёного.</summary>
        static Material MakeLeaf()
        {
            const int N = 128;
            var px = new Color32[N * N];
            var rng = new System.Random(7);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(24, 46, 20, 255);
            var greens = new[]
            {
                new Color32(42, 78, 30, 255), new Color32(58, 98, 38, 255), new Color32(74, 112, 44, 255),
                new Color32(34, 62, 26, 255), new Color32(96, 128, 52, 255),
            };
            for (int k = 0; k < 900; k++)
            {
                int cx = rng.Next(N), cy = rng.Next(N);
                float ang = (float)rng.NextDouble() * Mathf.PI;
                float ra = 3f + (float)rng.NextDouble() * 3.5f, rb = 1.4f + (float)rng.NextDouble() * 1.4f;
                var col = greens[rng.Next(greens.Length)];
                float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
                for (int dy = -7; dy <= 7; dy++)
                    for (int dx = -7; dx <= 7; dx++)
                    {
                        float u = (dx * ca + dy * sa) / ra, w = (-dx * sa + dy * ca) / rb;
                        if (u * u + w * w > 1f) continue;
                        px[((cy + dy + N) % N) * N + (cx + dx + N) % N] = col;
                    }
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "LeavesProc", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            tex.SetPixels32(px);
            tex.Apply(true, true);
            var template = Resources.Load<Material>("Palette/BaseLit");
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = "tree_leaves";
            m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Smoothness", 0.12f);
            m.SetFloat("_Metallic", 0f);
            return m;
        }

        public static void Tree(Facades.Acc acc, Vector3 pos, float yaw, float height, System.Random rng)
        {
            Init();
            int v = rng.Next(4);
            float s = height / 6.6f;
            var t = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), new Vector3(s, s * (0.9f + (float)rng.NextDouble() * 0.2f), s));
            acc.AddMesh(treeBark[v], barkMat, t);
            acc.AddMesh(treeLeaf[v], leafMat, t);
        }

        /// <summary>Фонарь: рука тянется в +Z (yaw ставит её над дорогой).</summary>
        public static void Lamp(Facades.Acc acc, Vector3 pos, float yaw)
        {
            Init();
            var t = Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one);
            acc.AddMesh(lampMetal, metalMat, t);
            acc.AddMesh(lampBulb, bulbMat, t);
        }

        public static void Bin(Facades.Acc acc, Vector3 pos)
        {
            Init();
            acc.AddMesh(bin, binMat, Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one));
        }

        public static void Hydrant(Facades.Acc acc, Vector3 pos, float yaw)
        {
            Init();
            acc.AddMesh(hydrant, hydrantMat, Matrix4x4.TRS(pos, Quaternion.Euler(0f, yaw, 0f), Vector3.one));
        }
    }
}
