using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// Universal Base Characters и Universal Animation Library (Quaternius, CC0): настройка импорта.
    /// Тела и анимации читаются как Generic: у них один скелет, и клипы ложатся на кости по именам.
    /// </summary>
    public static class PeopleImport
    {
        const string Root = "Assets/Resources/People";

        static void Tex(string file, TextureImporterType type, bool srgb, int max, bool readable)
        {
            var ti = AssetImporter.GetAtPath(Root + "/Textures/" + file) as TextureImporter;
            if (ti == null) return;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.maxTextureSize = max;
            ti.isReadable = readable;
            ti.mipmapEnabled = true;
            ti.SaveAndReimport();
        }


        // Маски одежды по UV: R — майка и плечи, G — штаны, B — обувь, A — предплечья (длинный рукав). Остальное — кожа.
        static int Group(string bone)
        {
            string b = bone.ToLowerInvariant();
            if (b.Contains("foot") || b.Contains("ball")) return 2;
            if (b.Contains("thigh") || b.Contains("calf") || b.Contains("pelvis") || b == "root") return 1;
            if (b.Contains("lowerarm")) return 3;
            if (b.Contains("spine") || b.Contains("clavicle") || b.Contains("upperarm")) return 0;
            return -1;
        }

        [MenuItem("Tools/Black Russia/Make clothing masks")]
        public static string MakeMasks()
        {
            const int N = 1024;
            var report = new List<string>();
            foreach (var kind in new[] { "Male", "Female" })
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/UBC_" + kind + ".fbx");
                SkinnedMeshRenderer body = null;
                foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>())
                    if (r.name.StartsWith("Super")) body = r;
                var mesh = body.sharedMesh;
                var bw = mesh.boneWeights;
                var uv = mesh.uv;
                // Вес каждой группы одежды в вершине (сумма весов костей группы); по пикселю он интерполируется,
                // поэтому граница майки и штанов идёт плавной линией, а не зубцами по рёбрам треугольников.
                var gw = new float[mesh.vertexCount, 4];
                for (int i = 0; i < gw.GetLength(0); i++)
                {
                    var w = bw[i];
                    void Add(int bone, float weight) { if (weight <= 0f) return; int g = Group(body.bones[bone].name); if (g >= 0) gw[i, g] += weight; }
                    Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1); Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);
                }
                var px = new Color32[N * N];
                var cover = new bool[N * N];
                var tri = mesh.triangles;
                for (int t = 0; t < tri.Length; t += 3)
                {
                    int a = tri[t], b = tri[t + 1], c = tri[t + 2];
                    var pa = new Vector2(uv[a].x * N, uv[a].y * N);
                    var pb = new Vector2(uv[b].x * N, uv[b].y * N);
                    var pc = new Vector2(uv[c].x * N, uv[c].y * N);
                    int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.x, pb.x, pc.x)) - 1), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(pa.x, pb.x, pc.x)) + 1);
                    int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(pa.y, pb.y, pc.y)) - 1), y1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(pa.y, pb.y, pc.y)) + 1);
                    float den = (pb.y - pc.y) * (pa.x - pc.x) + (pc.x - pb.x) * (pa.y - pc.y);
                    if (Mathf.Abs(den) < 1e-6f) continue;
                    for (int y = y0; y <= y1; y++)
                        for (int x = x0; x <= x1; x++)
                        {
                            float fx = x + 0.5f, fy = y + 0.5f;
                            float l1 = ((pb.y - pc.y) * (fx - pc.x) + (pc.x - pb.x) * (fy - pc.y)) / den;
                            float l2 = ((pc.y - pa.y) * (fx - pc.x) + (pa.x - pc.x) * (fy - pc.y)) / den;
                            float l3 = 1f - l1 - l2;
                            if (l1 < -0.02f || l2 < -0.02f || l3 < -0.02f) continue;
                            l1 = Mathf.Clamp01(l1); l2 = Mathf.Clamp01(l2); l3 = Mathf.Clamp01(l3);
                            // Ткань там, где вес одежды в сумме больше половины; какая именно — решает наибольший вес (пупок не остаётся голым).
                            float best = 0f, sum = 0f; int g = -1;
                            for (int k = 0; k < 4; k++)
                            {
                                float v = gw[a, k] * l1 + gw[b, k] * l2 + gw[c, k] * l3;
                                sum += v;
                                if (v > best) { best = v; g = k; }
                            }
                            if (sum < 0.5f) g = -1;
                            int idx = y * N + x;
                            var col = new Color32(0, 0, 0, 0);
                            if (g == 0) col.r = 255; else if (g == 1) col.g = 255; else if (g == 2) col.b = 255; else if (g == 3) col.a = 255;
                            px[idx] = col; cover[idx] = true;
                        }
                }
                // Заливаем зазоры между островами ближайшими закрашенными соседями, чтобы фильтрация не оставляла швов.
                for (int pass = 0; pass < 4; pass++)
                {
                    var nc = (bool[])cover.Clone(); var np = (Color32[])px.Clone();
                    for (int y = 1; y < N - 1; y++)
                        for (int x = 1; x < N - 1; x++)
                        {
                            int i = y * N + x;
                            if (cover[i]) continue;
                            foreach (int d in new[] { -1, 1, -N, N })
                                if (cover[i + d]) { np[i] = px[i + d]; nc[i] = true; break; }
                        }
                    cover = nc; px = np;
                }
                var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                tex.SetPixels32(px);
                File.WriteAllBytes(Root + "/Textures/" + kind + "_mask.png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                report.Add(kind + " mask done");
            }
            AssetDatabase.Refresh();
            foreach (var kind in new[] { "Male", "Female" })
            {
                var ti = AssetImporter.GetAtPath(Root + "/Textures/" + kind + "_mask.png") as TextureImporter;
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = false;
                ti.isReadable = true;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            return string.Join("; ", report);
        }

        [MenuItem("Tools/Black Russia/Import people")]
        public static string Run()
        {
            foreach (var s in new[] { "Male_dark", "Male_light", "Female_dark", "Female_light" }) Tex(s + ".png", TextureImporterType.Default, true, 1024, false);
            foreach (var s in new[] { "Male_n", "Female_n", "Hair1_n", "Hair2_n" }) Tex(s + ".png", TextureImporterType.NormalMap, false, 1024, false);
            foreach (var s in new[] { "Hair1", "Hair2", "Eye" }) Tex(s + ".png", TextureImporterType.Default, true, 512, false);

            // Маски одежды: без сжатия и без mip, чтобы края зон не мылились.
            foreach (var kind in new[] { "Male", "Female" })
            {
                var ti = AssetImporter.GetAtPath(Root + "/Textures/" + kind + "_mask.png") as TextureImporter;
                if (ti == null) continue;
                ti.sRGBTexture = false;
                ti.isReadable = false;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 512;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.SaveAndReimport();
            }
            AssetDatabase.Refresh();
            var shader = Shader.Find("BlackRussia/Person");
            if (shader != null && AssetDatabase.LoadAssetAtPath<Material>(Root + "/Person.mat") == null)
                AssetDatabase.CreateAsset(new Material(shader), Root + "/Person.mat");

            var log = new List<string>();
            foreach (var path in new[] { Root + "/UBC_Male.fbx", Root + "/UBC_Female.fbx", Root + "/UAL.fbx" })
            {
                var mi = AssetImporter.GetAtPath(path) as ModelImporter;
                if (mi == null) { log.Add("нет " + path); continue; }
                mi.importCameras = false;
                mi.importLights = false;
                mi.bakeAxisConversion = true;
                // Generic: скелеты тел и анимаций одинаковые, кости совпадают по именам. Humanoid давал «W»-ноги из-за позы покоя тела.
                mi.animationType = ModelImporterAnimationType.Generic;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.motionNodeName = "";
                mi.isReadable = !path.EndsWith("UAL.fbx");
                mi.importAnimation = path.EndsWith("UAL.fbx");
                if (path.EndsWith("UAL.fbx"))
                {
                    var clips = mi.defaultClipAnimations;
                    foreach (var c in clips)
                    {
                        c.loopTime = c.name.EndsWith("_Loop");
                    }
                    mi.clipAnimations = clips;
                }
                mi.SaveAndReimport();
                log.Add(path);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Hair" }))
            {
                var mi = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as ModelImporter;
                if (mi == null) continue;
                mi.importAnimation = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.animationType = ModelImporterAnimationType.None;
                mi.isReadable = false;
                mi.SaveAndReimport();
            }
            return "People: " + string.Join(", ", log);
        }
    }
}
