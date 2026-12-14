using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Кузова и колёса машин из набора Quaternius «Cars Pack» (CC0), лежат в Assets/Resources/Cars.
    /// В исходных файлах кузов — одна сетка в осях Blender (повёрнута на 270°/180°), а задние колёса — одна сетка на обе стороны.
    /// Здесь это приводится к виду, который ждёт VehicleController: ось машины x вправо, y вверх, z вперёд, начало на высоте оси колёс;
    /// каждое колесо — отдельная сетка вокруг собственного центра (заднюю пару режем по x = 0).
    /// Материалы берутся по имени исходного материала: краска красится в нужный цвет, стёкла, фары и пластик общие для всех машин.
    /// </summary>
    public static class CarModels
    {
        public sealed class Model
        {
            public Mesh Body;
            /// <summary>Имя исходного материала на каждый подмеш кузова.</summary>
            public string[] BodyMaterials;
            /// <summary>Передне-левое, передне-правое, задне-левое, задне-правое колесо: каждое вокруг своего центра.</summary>
            public Mesh[] Wheels;
            public string[] WheelMaterials;
            public Vector3[] WheelCentres;
            public float WheelRadius;
            /// <summary>Габариты кузова в осях машины.</summary>
            public Bounds Box;
            /// <summary>Полицейская раскраска: белый и чёрный цвета не перекрашиваются.</summary>
            public bool Livery;
        }

        static readonly Dictionary<string, string> files = new Dictionary<string, string>
        {
            { "sedan", "NormalCar1" }, { "hatchback", "NormalCar2" }, { "suv", "SUV" },
            { "sport", "SportsCar" }, { "coupe", "SportsCar2" }, { "taxi", "Taxi" }, { "police", "Cop" },
        };

        static readonly Dictionary<string, Model> models = new Dictionary<string, Model>();

        /// <summary>Модель по названию: sedan, hatchback, suv, sport, coupe, taxi или police. Собирается один раз и дальше общая.</summary>
        public static Model Get(string style)
        {
            if (style == null || !files.ContainsKey(style)) style = "sedan";
            if (models.TryGetValue(style, out var model)) return model;
            model = Build(files[style], style == "police");
            models[style] = model;
            return model;
        }

        // ---------- Сборка ----------

        static Model Build(string file, bool livery)
        {
            var prefab = Resources.Load<GameObject>("Cars/" + file);
            if (prefab == null) throw new System.InvalidOperationException("Нет модели машины Resources/Cars/" + file);
            var root = prefab.transform;

            MeshFilter body = null, frontLeft = null, frontRight = null, back = null;
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                string n = mf.name;
                if (n.EndsWith("_BackWheels")) back = mf;
                else if (n.EndsWith("_FrontLeftWheel")) frontLeft = mf;
                else if (n.EndsWith("_FrontRightWheel")) frontRight = mf;
                else body = mf;
            }
            if (body == null || frontLeft == null || frontRight == null || back == null)
                throw new System.InvalidOperationException("В модели " + file + " не хватает кузова или колёс");

            var bodyMesh = ToCarSpace(body, root);
            var wheelMeshes = new[]
            {
                ToCarSpace(frontLeft, root), ToCarSpace(frontRight, root),
                null, null,
            };
            var rear = ToCarSpace(back, root);
            wheelMeshes[2] = Side(rear, false);
            wheelMeshes[3] = Side(rear, true);
            if (Application.isPlaying) Object.Destroy(rear); else Object.DestroyImmediate(rear);

            // Центры колёс и радиус считаем по самим сеткам; сетки сдвигаем так, чтобы колесо крутилось вокруг своего центра.
            var centres = new Vector3[4];
            float radius = 0f, centreY = 0f;
            for (int i = 0; i < 4; i++)
            {
                var b = wheelMeshes[i].bounds;
                centres[i] = b.center;
                centreY += b.center.y * 0.25f;
                radius = Mathf.Max(radius, Mathf.Max(b.size.y, b.size.z) * 0.5f);
                Shift(wheelMeshes[i], -b.center);
            }
            // Ось колёс — высота нуля: кузов поднимаем на ту же величину, центры колёс кладём на y = 0.
            Shift(bodyMesh, new Vector3(0f, -centreY, 0f));
            for (int i = 0; i < 4; i++) centres[i].y = 0f;

            return new Model
            {
                Body = bodyMesh,
                BodyMaterials = MaterialNames(body),
                Wheels = wheelMeshes,
                WheelMaterials = MaterialNames(frontLeft),
                WheelCentres = centres,
                WheelRadius = radius,
                Box = bodyMesh.bounds,
                Livery = livery,
            };
        }

        static string[] MaterialNames(MeshFilter mf)
        {
            var renderer = mf.GetComponent<MeshRenderer>();
            int count = mf.sharedMesh.subMeshCount;
            var names = new string[count];
            for (int i = 0; i < count; i++)
            {
                var m = renderer != null && i < renderer.sharedMaterials.Length ? renderer.sharedMaterials[i] : null;
                names[i] = m != null ? m.name : "Black";
            }
            return names;
        }

        /// <summary>Копия сетки в осях корня модели (все повороты узлов применены).</summary>
        static Mesh ToCarSpace(MeshFilter mf, Transform root)
        {
            var src = mf.sharedMesh;
            var m = Matrix4x4.identity;
            for (var t = mf.transform; t != null && t != root; t = t.parent)
                m = Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale) * m;

            var v = src.vertices;
            var n = src.normals;
            for (int i = 0; i < v.Length; i++)
            {
                v[i] = m.MultiplyPoint3x4(v[i]);
                if (i < n.Length) n[i] = m.MultiplyVector(n[i]).normalized;
            }
            var mesh = new Mesh { name = src.name };
            mesh.vertices = v;
            if (n.Length == v.Length) mesh.normals = n;
            mesh.subMeshCount = src.subMeshCount;
            for (int s = 0; s < src.subMeshCount; s++) mesh.SetTriangles(src.GetTriangles(s), s);
            if (n.Length != v.Length) mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Часть сетки по одну сторону от x = 0 (треугольники берутся по их центру), вершины переиндексированы.</summary>
        static Mesh Side(Mesh src, bool right)
        {
            var sv = src.vertices;
            var sn = src.normals;
            var map = new Dictionary<int, int>();
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var subs = new List<int>[src.subMeshCount];
            for (int s = 0; s < subs.Length; s++)
            {
                subs[s] = new List<int>();
                var tris = src.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    float cx = (sv[tris[i]].x + sv[tris[i + 1]].x + sv[tris[i + 2]].x) / 3f;
                    if ((cx > 0f) != right) continue;
                    for (int k = 0; k < 3; k++)
                    {
                        int old = tris[i + k];
                        if (!map.TryGetValue(old, out int fresh))
                        {
                            fresh = v.Count;
                            map[old] = fresh;
                            v.Add(sv[old]);
                            n.Add(sn[old]);
                        }
                        subs[s].Add(fresh);
                    }
                }
            }
            var mesh = new Mesh { name = src.name + (right ? "_R" : "_L") };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.subMeshCount = subs.Length;
            for (int s = 0; s < subs.Length; s++) mesh.SetTriangles(subs[s], s);
            mesh.RecalculateBounds();
            return mesh;
        }

        static void Shift(Mesh mesh, Vector3 by)
        {
            var v = mesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] += by;
            mesh.vertices = v;
            mesh.RecalculateBounds();
        }

        // ---------- Материалы ----------

        static readonly Color PlasticGrey = Palette.Hex("#7C7F85");
        static readonly Color LightTrim = Palette.Hex("#E4E6E9");

        /// <summary>
        /// Материалы для подмешей: имена берутся из исходного файла. Краска (Blue, Orange, Yellow, White...) красится в paint,
        /// «DarkOrange» — в тёмный оттенок той же краски; у полицейской машины белый и чёрный остаются как есть.
        /// </summary>
        public static Material[] Materials(string[] names, Color paint, bool livery, bool wheel)
        {
            var materials = new Material[names.Length];
            for (int i = 0; i < names.Length; i++) materials[i] = MaterialOf(names[i], paint, livery, wheel);
            return materials;
        }

        public static Material SirenOn() => Palette.Surface("siren_blue", Palette.SirenBlue, 0f, 0.5f, 2.5f);
        public static Material SirenOff() => Palette.Surface("siren_blue_off", Palette.SirenBlue * 0.35f, 0f, 0.5f);
        public static Material FlashOn() => Palette.Surface("siren_white", Color.white, 0f, 0.5f, 2.2f);
        public static Material FlashOff() => Palette.Surface("siren_white_off", Palette.Hex("#BFC4CC"), 0f, 0.5f);

        static Material MaterialOf(string name, Color paint, bool livery, bool wheel)
        {
            switch (name)
            {
                case "Windows": return Palette.Surface("glass", Palette.TintedGlass, 0f, 0.92f);
                case "Headlights": return Palette.Surface("head", Palette.Light, 0f, 0.6f, 1.6f);
                case "TailLights": return Palette.Surface("tail", Palette.Accent, 0f, 0.5f, 1.2f);
                case "BlueLights": return SirenOn();
                case "WhiteLights": return FlashOn();
                case "Black":
                    return wheel ? Palette.Surface("rubber", Palette.Tyre, 0f, 0.3f) : Palette.Surface("trim", Palette.TrimPlastic, 0f, 0.35f);
                case "Grey":
                    return wheel ? Palette.Surface("rim", Palette.RimMetal, 0.9f, 0.6f) : Palette.Surface("trim_grey", PlasticGrey, 0.2f, 0.45f);
                case "DarkOrange": return PaintMaterial(Shade(paint, 0.8f));
                case "Material.007": return Palette.Surface("trim_light", LightTrim, 0.1f, 0.5f);
                case "White" when livery: return Palette.Surface("police_white", Palette.CarWhite, 0.2f, 0.6f);
                default: return PaintMaterial(paint);   // Blue, LightBlue, Orange, Yellow, White
            }
        }

        static Material PaintMaterial(Color paint) => Palette.Surface("paint_" + ColorUtility.ToHtmlStringRGB(paint), paint, 0.35f, 0.8f);

        static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);
    }
}
