using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BlackRussia.EditorTools
{
    /// <summary>
    /// «Портной»: тела Universal Base Characters в бесплатной версии только «супергеройские», с рельефными мышцами.
    /// Здесь делается копия сетки для обычных людей: конечности и торс утончаются относительно костей (кости не двигаются,
    /// поэтому скиннинг и анимации остаются теми же), а мышечный рельеф сглаживается фильтром Таубина без усадки.
    /// Голова, кисти и стопы не трогаются. Результат: Resources/People/Male_Body.asset и Female_Body.asset.
    /// </summary>
    public static class PeopleTailor
    {
        const string Root = "Assets/Resources/People";

        struct Limb
        {
            public string Bone, Tail;
            public float Scale;
        }

        [MenuItem("Tools/Black Russia/Tailor bodies")]
        public static string Run()
        {
            var report = new List<string>();
            foreach (var female in new[] { false, true }) report.Add(Tailor(female));
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return string.Join("; ", report);
        }

        static string Tailor(bool female)
        {
            string kind = female ? "Female" : "Male";
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/UBC_" + kind + ".fbx");
            SkinnedMeshRenderer body = null;
            foreach (var r in go.GetComponentsInChildren<SkinnedMeshRenderer>()) if (r.name.StartsWith("Super")) body = r;
            var src = body.sharedMesh;
            var mesh = Object.Instantiate(src);
            mesh.name = kind + "_Body";

            var verts = src.vertices;
            var normals = src.normals;
            var weights = src.boneWeights;
            var poses = src.bindposes;
            int n = verts.Length;

            // Положение костей в пространстве сетки (поза Т).
            var bonePos = new Dictionary<string, Vector3>();
            var boneIndex = new Dictionary<string, int>();
            for (int i = 0; i < body.bones.Length; i++)
            {
                boneIndex[body.bones[i].name] = i;
                bonePos[body.bones[i].name] = poses[i].inverse.MultiplyPoint3x4(Vector3.zero);
            }

            float arm = female ? 0.86f : 0.80f, fore = female ? 0.92f : 0.88f, thigh = female ? 0.90f : 0.84f, calf = female ? 0.92f : 0.88f;
            var limbs = new List<Limb>();
            foreach (var side in new[] { "_l", "_r" })
            {
                limbs.Add(new Limb { Bone = "upperarm" + side, Tail = "lowerarm" + side, Scale = arm });
                limbs.Add(new Limb { Bone = "lowerarm" + side, Tail = "hand" + side, Scale = fore });
                limbs.Add(new Limb { Bone = "thigh" + side, Tail = "calf" + side, Scale = thigh });
                limbs.Add(new Limb { Bone = "calf" + side, Tail = "foot" + side, Scale = calf });
            }
            float torsoX = female ? 0.93f : 0.86f, torsoZ = female ? 0.94f : 0.88f;
            float torsoCentreZ = bonePos["spine_02"].z;

            // Вес каждой кости в вершине → группы.
            var limbOf = new Dictionary<int, int>();
            for (int l = 0; l < limbs.Count; l++) limbOf[boneIndex[limbs[l].Bone]] = l;
            var torsoBones = new HashSet<int>();
            foreach (var nm in new[] { "root", "pelvis", "spine_01", "spine_02", "spine_03", "clavicle_l", "clavicle_r" }) torsoBones.Add(boneIndex[nm]);
            var fixedBones = new HashSet<int>();
            for (int i = 0; i < body.bones.Length; i++)
            {
                string nm = body.bones[i].name;
                if (nm == "neck_01" || nm == "Head" || nm.StartsWith("hand") || nm.Contains("index") || nm.Contains("middle") || nm.Contains("pinky")
                    || nm.Contains("ring") || nm.Contains("thumb") || nm.StartsWith("foot") || nm.StartsWith("ball")) fixedBones.Add(i);
            }

            var pos = new Vector3[n];
            var keep = new float[n]; // доля вершины, которую можно сглаживать (1 — одежда и конечности, 0 — голова, кисти, стопы)
            for (int v = 0; v < n; v++)
            {
                var w = weights[v];
                var p = verts[v];
                var shifted = p;
                float wFixed = 0f, wTorso = 0f;
                void Acc(int bone, float weight)
                {
                    if (weight <= 0f) return;
                    if (fixedBones.Contains(bone)) { wFixed += weight; return; }
                    if (torsoBones.Contains(bone)) { wTorso += weight; return; }
                    if (limbOf.TryGetValue(bone, out int li))
                    {
                        var lm = limbs[li];
                        var a = bonePos[lm.Bone]; var b = bonePos[lm.Tail];
                        var ab = b - a;
                        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                        var c = a + ab * t;
                        shifted += weight * ((c + (p - c) * lm.Scale) - p);
                    }
                }
                Acc(w.boneIndex0, w.weight0); Acc(w.boneIndex1, w.weight1); Acc(w.boneIndex2, w.weight2); Acc(w.boneIndex3, w.weight3);
                if (wTorso > 0f)
                {
                    var t = new Vector3(p.x * torsoX, p.y, (p.z - torsoCentreZ) * torsoZ + torsoCentreZ);
                    shifted += wTorso * (t - p);
                }
                pos[v] = shifted;
                keep[v] = Mathf.Clamp01(1f - wFixed);
            }

            // Сварка вершин по положению: швы UV не должны рвать сглаживание.
            var canon = new int[n];
            var map = new Dictionary<Vector3Int, int>();
            var cpos = new List<Vector3>();
            var ckeep = new List<float>();
            for (int v = 0; v < n; v++)
            {
                var key = new Vector3Int(Mathf.RoundToInt(verts[v].x * 10000f), Mathf.RoundToInt(verts[v].y * 10000f), Mathf.RoundToInt(verts[v].z * 10000f));
                if (!map.TryGetValue(key, out int c)) { c = cpos.Count; map[key] = c; cpos.Add(pos[v]); ckeep.Add(keep[v]); }
                canon[v] = c;
            }
            int cn = cpos.Count;
            var nb = new HashSet<int>[cn];
            for (int i = 0; i < cn; i++) nb[i] = new HashSet<int>();
            var tri = src.triangles;
            for (int t = 0; t < tri.Length; t += 3)
            {
                int a = canon[tri[t]], b = canon[tri[t + 1]], c = canon[tri[t + 2]];
                nb[a].Add(b); nb[a].Add(c); nb[b].Add(a); nb[b].Add(c); nb[c].Add(a); nb[c].Add(b);
            }

            // Фильтр Таубина: шаг сглаживания λ и обратный шаг μ, чтобы объём не усыхал.
            var cur = cpos.ToArray();
            var next = new Vector3[cn];
            for (int it = 0; it < 40; it++)
            {
                float lambda = (it % 2 == 0) ? 0.5f : -0.53f;
                for (int i = 0; i < cn; i++)
                {
                    if (ckeep[i] <= 0f || nb[i].Count == 0) { next[i] = cur[i]; continue; }
                    var avg = Vector3.zero;
                    foreach (var j in nb[i]) avg += cur[j];
                    avg /= nb[i].Count;
                    next[i] = cur[i] + (avg - cur[i]) * (lambda * ckeep[i]);
                }
                var tmp = cur; cur = next; next = tmp;
            }

            var outVerts = new Vector3[n];
            for (int v = 0; v < n; v++) outVerts[v] = cur[canon[v]];

            // Нормали по сваренным вершинам: гладкие, без швов; на голове, кистях и стопах остаются родные.
            var cnorm = new Vector3[cn];
            for (int t = 0; t < tri.Length; t += 3)
            {
                var fn = Vector3.Cross(outVerts[tri[t + 1]] - outVerts[tri[t]], outVerts[tri[t + 2]] - outVerts[tri[t]]);
                cnorm[canon[tri[t]]] += fn; cnorm[canon[tri[t + 1]]] += fn; cnorm[canon[tri[t + 2]]] += fn;
            }
            var outNormals = new Vector3[n];
            for (int v = 0; v < n; v++)
            {
                var nn = cnorm[canon[v]].normalized;
                outNormals[v] = Vector3.Slerp(normals[v], nn, keep[v]).normalized;
            }

            // Вес «надувания» одежды хранится в цвете вершины: R — майка, G — штаны, A — предплечья (длинный рукав).
            // Считается по положению вершины в позе Т, поэтому у дубликатов на швах UV он один и тот же и сетка не трескается.
            var cuts = People.Cuts(female);
            var colors = new Color32[n];
            for (int v = 0; v < n; v++)
            {
                var p = verts[v];
                float ax = Mathf.Abs(p.x);
                float collar = cuts.Neck + 0.6f * Mathf.Max(0f, ax - 0.07f);
                float above = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cuts.Hem - 0.07f, cuts.Hem + 0.07f, p.y));
                float torso = above * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(collar - 0.03f, collar + 0.03f, p.y)));
                float beyondShort = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cuts.ShortSleeve - 0.05f, cuts.ShortSleeve + 0.05f, ax));
                float beyondLong = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cuts.LongSleeve - 0.04f, cuts.LongSleeve + 0.02f, ax));
                float shirt = torso * (1f - beyondShort);
                float forearm = torso * beyondShort * (1f - beyondLong);
                float pants = (1f - above) * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(cuts.Shoe - 0.01f, cuts.Shoe + 0.05f, p.y));
                // B — расширение к подолу: у майки растёт вниз от груди, у штанин — вниз от бедра; считается по позе Т, а не по анимированной позе.
                float flareShirt = Mathf.Clamp01((1.32f - p.y) / 0.40f);
                float flarePants = Mathf.Clamp01((0.60f - p.y) / 0.50f);
                float flare = Mathf.Lerp(flarePants, flareShirt, above);
                colors[v] = new Color32((byte)Mathf.RoundToInt(shirt * 255f), (byte)Mathf.RoundToInt(pants * 255f), (byte)Mathf.RoundToInt(flare * 255f), (byte)Mathf.RoundToInt(forearm * 255f));
            }
            mesh.vertices = outVerts;
            mesh.normals = outNormals;
            mesh.colors32 = colors;
            // Положение вершины в позе Т (до утончения) уходит во второй набор UV: шейдер по нему режет ткань и кожу ровными линиями.
            mesh.SetUVs(1, new List<Vector3>(verts));
            mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset(Root + "/" + kind + "_Body.asset");
            AssetDatabase.CreateAsset(mesh, Root + "/" + kind + "_Body.asset");
            return kind + ": " + n + " вершин, " + cn + " после сварки";
        }
    }
}
