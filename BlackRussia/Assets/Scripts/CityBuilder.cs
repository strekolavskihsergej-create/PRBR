using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Строит город при старте: сетка кварталов, дороги с разметкой, тротуары и здания из модулей Downtown City MegaKit
    /// (Quaternius, CC0). Дорога лежит на y = 0, тротуар на 0,2 м выше. Сетка 10×10 кварталов (420 м) делится на три зоны:
    /// центр (башни и особые здания), середина (смесь) и окраина (низкие дома и парки). Геометрия сетки (Blocks, Cell, Crossings)
    /// — общий язык для машин, пешеходов, полиции и банд: все они считают позиции от неё.
    /// </summary>
    public static class CityBuilder
    {
        public const int Blocks = 10;
        public const float BlockSize = 30f;
        public const float RoadWidth = 12f;
        public const float Cell = BlockSize + RoadWidth;
        /// <summary>Половина стороны застроенной части города (до внешнего края крайних кварталов).</summary>
        public const float Half = Blocks * Cell * 0.5f;
        /// <summary>Перекрёстков в ряду: дороги идут между кварталами.</summary>
        public const int Nodes = Blocks - 1;
        const float Walk = 3f;      // ширина тротуара
        const float Curb = 0.2f;    // высота бордюра над дорогой
        /// <summary>Склеивать ли весь город в статические пакеты: это дублирует каждый меш в памяти, а кварталы и так склеены по материалам.</summary>
        static readonly bool BatchStatics = false;

        /// <summary>Слои для отсечения по расстоянию: деревья и мелочь исчезают дальше PropsRange, тротуары и разметка дальше DetailRange.
        /// Настройка расстояний лежит на камере (<see cref="ApplyCullDistances"/>).</summary>
        public const int PropsLayer = 8, DetailLayer = 9;
        public const float PropsRange = 105f, DetailRange = 165f;

        public static void ApplyCullDistances(Camera cam)
        {
            var d = new float[32];
            d[PropsLayer] = PropsRange;
            d[DetailLayer] = DetailRange;
            cam.layerCullDistances = d;
        }

        static void SetLayer(GameObject go, int layer)
        {
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        /// <summary>World positions of all road crossings (the places jobs happen).</summary>
        public static readonly List<Vector3> Crossings = new List<Vector3>();

        static Transform buildings;
        static Transform root;
        static readonly Dictionary<string, GameObject> archetypes = new Dictionary<string, GameObject>();
        static GameObject holder;

        public static Transform Build(int seed)
        {
            Crossings.Clear();
            archetypes.Clear();
            var rng = new System.Random(seed);
            root = new GameObject("City").transform;
            // Дома лежат отдельно от статически склеенного города, чтобы камера отсекала их по одному.
            buildings = new GameObject("Buildings").transform;
            holder = new GameObject("BuildingTemplates");
            holder.SetActive(false);
            float half = (Blocks - 1) * 0.5f;
            float extent = Blocks * Cell + 40f;

            Collider(root, "Ground", new Vector3(0, -0.5f, 0), new Vector3(extent, 1f, extent));
            Slab(root, "Asphalt", new Vector3(0, 0.0f, 0), extent, extent, Facades.Mat("MI_Asphalt"), 6f);

            for (int i = 0; i < Blocks; i++)
            {
                for (int j = 0; j < Blocks; j++)
                {
                    var c = new Vector3((i - half) * Cell, 0f, (j - half) * Cell);
                    BuildBlock(c, rng);
                }
            }

            for (int i = 0; i < Blocks - 1; i++)
            {
                float rx = (i - half + 0.5f) * Cell;
                for (int j = 0; j < Blocks - 1; j++)
                    Crossings.Add(new Vector3(rx, 0f, (j - half + 0.5f) * Cell));
            }
            Markings(half);

            // Invisible walls keep cars and the hero on the slab.
            float edge = extent * 0.5f - 2f;
            for (int k = 0; k < 4; k++)
            {
                var wall = new GameObject("Boundary" + k);
                wall.transform.SetParent(root, false);
                bool alongX = k < 2;
                float sign = (k % 2 == 0) ? 1f : -1f;
                wall.transform.localPosition = alongX ? new Vector3(0, 3f, sign * edge) : new Vector3(sign * edge, 3f, 0);
                var box = wall.AddComponent<BoxCollider>();
                box.size = alongX ? new Vector3(extent, 6f, 2f) : new Vector3(2f, 6f, extent);
            }

            if (BatchStatics) StaticBatchingUtility.Combine(root.gameObject);
            return root;
        }

        // ---------- квартал ----------

        static Facades.Acc props;

        static void BuildBlock(Vector3 c, System.Random rng)
        {
            props = new Facades.Acc();
            BuildBlockInner(c, rng);
            Street(c, rng);
            var propsGo = props.Finish("Props", BatchStatics);
            SetLayer(propsGo, PropsLayer);
            propsGo.transform.SetParent(root, false);
        }

        /// <summary>Фонари, урны и гидранты на тротуарах квартала.</summary>
        static void Street(Vector3 c, System.Random rng)
        {
            float off = BlockSize * 0.5f - 0.75f;
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                var rot = Quaternion.Euler(0f, yaw, 0f);
                var y = new Vector3(0f, Curb, 0f);
                var lamp = c + rot * new Vector3(0f, 0f, off) + y;
                Props.Lamp(props, lamp, yaw);
                Collider(root, "LampPost", lamp + new Vector3(0f, 3f, 0f), new Vector3(0.3f, 6f, 0.3f));
                if (rng.NextDouble() < 0.5)
                {
                    var bin = c + rot * new Vector3(-8f + (float)rng.NextDouble() * 3f, 0f, off - 0.3f) + y;
                    Props.Bin(props, bin);
                    Collider(root, "Bin", bin + new Vector3(0f, 0.45f, 0f), new Vector3(0.5f, 0.9f, 0.5f));
                }
                if (rng.NextDouble() < 0.4) Props.Hydrant(props, c + rot * new Vector3(9f + (float)rng.NextDouble() * 2f, 0f, off) + y, yaw);
            }
        }

        // ---------- зоны города ----------

        /// <summary>Центр: высокие башни и узнаваемые здания; середина: смесь; окраина: низкая застройка и парки.</summary>
        enum Zone { Core, Mid, Outer }

        /// <summary>Как застраивается каждая зона: границы видов квартала (парк, двор, два дома, башня, остальное — особое здание),
        /// этажность и вкус к фасадам (кирпич, светлая штукатурка, камень, стекло).</summary>
        class ZoneRule
        {
            public double[] Cuts;
            public int[] CourtFloors, LongFloors, TowerFloors;
            public double[] Styles;         // накопленные доли Brick, Pale, Stone; остальное Modern
            public string[] Heroes;
        }

        static readonly ZoneRule[] Rules =
        {
            // Core: башни по 8–12 этажей, дворы повыше, особых зданий много, парков почти нет.
            new ZoneRule { Cuts = new[] { 0.04, 0.14, 0.30, 0.68 }, CourtFloors = new[] { 4, 5, 6 }, LongFloors = new[] { 4, 5, 6 },
                TowerFloors = new[] { 8, 10, 12 }, Styles = new[] { 0.15, 0.35, 0.70 },
                Heroes = new[] { "Building_Large_2", "Building_Medium_2_001", "Building_Large_2" } },
            // Mid: прежняя смесь.
            new ZoneRule { Cuts = new[] { 0.12, 0.36, 0.60, 0.82 }, CourtFloors = new[] { 3, 4, 5 }, LongFloors = new[] { 3, 4, 5 },
                TowerFloors = new[] { 5, 6, 8 }, Styles = new[] { 0.40, 0.65, 0.85 },
                Heroes = new[] { "Building_Large_2", "Building_Medium_2_001", "Building_Small_1" } },
            // Outer: дворы и длинные дома в 2–4 этажа, много парков, из особых зданий только небольшие.
            new ZoneRule { Cuts = new[] { 0.22, 0.50, 0.75, 0.85 }, CourtFloors = new[] { 2, 3, 4 }, LongFloors = new[] { 2, 3, 4 },
                TowerFloors = new[] { 4, 5, 6 }, Styles = new[] { 0.50, 0.90, 0.97 },
                Heroes = new[] { "Building_Small_1", "Building_Medium_2_001" } },
        };

        /// <summary>Зона квартала по удалённости его центра от середины города (в кварталах, считая по большей из осей).</summary>
        static Zone ZoneOf(Vector3 c)
        {
            float r = Mathf.Max(Mathf.Abs(c.x), Mathf.Abs(c.z)) / Cell;
            return r < 2f ? Zone.Core : r < 4f ? Zone.Mid : Zone.Outer;
        }

        static void BuildBlockInner(Vector3 c, System.Random rng)
        {
            Sidewalk(c);
            float inner = BlockSize - Walk * 2f;
            // Подложка квартала: коллайдер на уровне тротуара и бетонное покрытие внутри.
            Collider(root, "Lot", c + new Vector3(0, Curb * 0.5f, 0), new Vector3(BlockSize, Curb, BlockSize));
            var rule = Rules[(int)ZoneOf(c)];
            double kind = rng.NextDouble();
            var lot = c + new Vector3(0, Curb, 0);

            if (kind < rule.Cuts[0]) { Park(lot, inner, rng); StreetTrees(c, rng); return; }
            Slab(root, "Pave", c + new Vector3(0, Curb + 0.01f, 0), inner, inner, Facades.Mat("MI_Concrete"), 4f);
            if (kind < rule.Cuts[1])
            {
                // Четыре дома по углам двора, фасады наружу.
                for (int sx = -1; sx <= 1; sx += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        var style = PickStyle(rng, rule);
                        int floors = rule.CourtFloors[rng.Next(rule.CourtFloors.Length)];
                        Place(5, 5, floors, style, lot + new Vector3(sx * 6f, 0, sz * 6f), sz > 0 ? 0f : 180f);
                    }
            }
            else if (kind < rule.Cuts[2])
            {
                // Два длинных дома вдоль северной и южной улиц.
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    var style = PickStyle(rng, rule);
                    int floors = rule.LongFloors[rng.Next(rule.LongFloors.Length)];
                    Place(11, 5, floors, style, lot + new Vector3(0, 0, sz * 7f), sz > 0 ? 0f : 180f);
                }
            }
            else if (kind < rule.Cuts[3])
            {
                // Башня посередине.
                int floors = rule.TowerFloors[rng.Next(rule.TowerFloors.Length)];
                Place(9, 9, floors, PickStyle(rng, rule), lot, rng.Next(4) * 90f);
            }
            else
            {
                PlaceHero(rule.Heroes[rng.Next(rule.Heroes.Length)], lot, rng.Next(2) * 180f);
            }
            StreetTrees(c, rng);
        }

        static Facades.Style PickStyle(System.Random rng, ZoneRule rule)
        {
            double r = rng.NextDouble();
            if (r < rule.Styles[0]) return Facades.Style.Brick;
            if (r < rule.Styles[1]) return Facades.Style.Pale;
            if (r < rule.Styles[2]) return Facades.Style.Stone;
            return Facades.Style.Modern;
        }

        /// <summary>Ставит копию здания (собирая его в первый раз) и даёт ей коллайдер по габаритам.</summary>
        static void Place(int nx, int nz, int floors, Facades.Style style, Vector3 pos, float yaw)
        {
            string key = nx + "x" + nz + "x" + floors + "_" + style;
            GameObject tpl, low;
            if (!archetypes.TryGetValue(key, out tpl))
            {
                tpl = Facades.Build(nx, nz, floors, style, key.GetHashCode());
                tpl.transform.SetParent(holder.transform, false);
                archetypes[key] = tpl;
                low = Facades.Build(nx, nz, floors, style, key.GetHashCode(), true);
                low.transform.SetParent(holder.transform, false);
                archetypes[key + "_low"] = low;
            }
            else low = archetypes[key + "_low"];
            float w = nx * Facades.Cell, d = nz * Facades.Cell, h = floors * Facades.FloorH + 0.4f;
            var go = WithLod(tpl, low, pos, Quaternion.Euler(0f, yaw, 0f), NearLod);
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, h * 0.5f, 0f);
            box.size = new Vector3(w, h, d);
        }

        /// <summary>Расстояние, с которого вместо подробной версии здания рисуется лёгкая (плоские окна), в метрах.</summary>
        const float NearLod = 36f, HeroNearLod = 48f;

        /// <summary>
        /// Здание из двух версий: подробной вблизи и лёгкой издалека. Расстояние переключения задаётся прямо (switchDist), а не через высоту:
        /// у башни в 36 м высота на экране «большая» и с 60 м, хотя окна уже давно мельче пикселя. Для этого размер группы LOD
        /// фиксирован (14 м), и порог считается от него: относительная высота = размер / (2 · d · tg(fov/2)), fov камеры около 40°.
        /// </summary>
        static GameObject WithLod(GameObject near, GameObject far, Vector3 pos, Quaternion rot, float switchDist)
        {
            var go = new GameObject(near.name);
            go.transform.SetParent(buildings, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var a = Object.Instantiate(near, go.transform); a.transform.localPosition = Vector3.zero; a.transform.localRotation = Quaternion.identity;
            var b = Object.Instantiate(far, go.transform); b.transform.localPosition = Vector3.zero; b.transform.localRotation = Quaternion.identity;
            var lg = go.AddComponent<LODGroup>();
            const float size = 14f;
            float t0 = Mathf.Clamp(size / (2f * Mathf.Tan(20f * Mathf.Deg2Rad) * switchDist), 0.05f, 0.95f);
            lg.SetLODs(new[]
            {
                new LOD(t0, a.GetComponentsInChildren<Renderer>()),
                new LOD(0.01f, b.GetComponentsInChildren<Renderer>()),
            });
            lg.fadeMode = LODFadeMode.None;
            lg.RecalculateBounds();
            lg.size = size;
            return go;
        }

        static void PlaceHero(string name, Vector3 lot, float yaw)
        {
            Vector3 size, centre;
            switch (name)
            {
                case "Building_Large_2": size = new Vector3(20.6f, 28f, 16.6f); centre = new Vector3(-1f, 14f, -8f); break;
                case "Building_Medium_2_001": size = new Vector3(15.1f, 25f, 13.1f); centre = new Vector3(0f, 12.5f, -6f); break;
                default: size = new Vector3(12.5f, 17f, 14.5f); centre = new Vector3(1f, 8.5f, -5f); break;
            }
            GameObject tpl, low;
            if (!archetypes.TryGetValue(name, out tpl))
            {
                tpl = Facades.Hero(name);
                if (tpl == null) return;
                tpl.transform.SetParent(holder.transform, false);
                archetypes[name] = tpl;
                low = Facades.HeroLow(name, centre, size);
                low.transform.SetParent(holder.transform, false);
                archetypes[name + "_low"] = low;
            }
            else low = archetypes[name + "_low"];
            // Опорная точка здания посередине его передней грани, тело уходит в -Z.
            var rot = Quaternion.Euler(0f, yaw, 0f);
            var pos = lot - rot * new Vector3(centre.x, 0f, centre.z);
            var go = WithLod(tpl, low, pos, rot, HeroNearLod);
            go.name = name;
            var box = go.AddComponent<BoxCollider>();
            box.center = centre;
            box.size = size;
            Slab(root, "Pave", lot + new Vector3(0, 0.01f, 0), BlockSize - Walk * 2f, BlockSize - Walk * 2f, Facades.Mat("MI_Concrete"), 4f);
        }

        static void Park(Vector3 lot, float inner, System.Random rng)
        {
            Slab(root, "Grass", lot + new Vector3(0, 0.01f, 0), inner, inner, Palette.Mat(Palette.Grass), 0f);
            int trees = 8 + rng.Next(5);
            for (int t = 0; t < trees; t++)
            {
                var p = lot + new Vector3((float)(rng.NextDouble() - 0.5) * (inner - 4f), 0f, (float)(rng.NextDouble() - 0.5) * (inner - 4f));
                Props.Tree(props, p, rng.Next(360), 6f + (float)rng.NextDouble() * 3f, rng);
                Collider(root, "Trunk", p + new Vector3(0f, 1.5f, 0f), new Vector3(0.45f, 3f, 0.45f));
            }
        }

        static void StreetTrees(Vector3 c, System.Random rng)
        {
            // Деревья в линейку вдоль улицы на кромке тротуара.
            for (int side = 0; side < 4; side++)
            {
                for (int k = 0; k < 2; k++)
                {
                    float along = (k == 0 ? -7f : 7f) + (float)(rng.NextDouble() - 0.5) * 3f;
                    float off = BlockSize * 0.5f - 0.9f;
                    Vector3 p;
                    switch (side)
                    {
                        case 0: p = new Vector3(along, 0, off); break;
                        case 1: p = new Vector3(off, 0, along); break;
                        case 2: p = new Vector3(along, 0, -off); break;
                        default: p = new Vector3(-off, 0, along); break;
                    }
                    if (rng.NextDouble() < 0.7)
                    {
                        var at = c + p + new Vector3(0, Curb, 0);
                        Props.Tree(props, at, rng.Next(360), 5f + (float)rng.NextDouble() * 1.5f, rng);
                        Collider(root, "Trunk", at + new Vector3(0f, 1.5f, 0f), new Vector3(0.4f, 3f, 0.4f));
                    }
                }
            }
        }

        // ---------- тротуары и разметка ----------

        /// <summary>Кольцо тротуара из модулей 3 м вокруг квартала: бордюр смотрит на дорогу, углы скруглены.</summary>
        static void Sidewalk(Vector3 c)
        {
            var acc = new Facades.Acc();
            float h = BlockSize * 0.5f - Walk * 0.5f; // центр крайнего модуля
            int n = Mathf.RoundToInt(BlockSize / Walk);
            for (int side = 0; side < 4; side++)
            {
                float yaw = side * 90f;
                for (int i = 1; i < n - 1; i++)
                {
                    float a = -h + i * Walk;
                    Vector3 p;
                    switch (side)
                    {
                        case 0: p = new Vector3(a, 0, h); break;
                        case 1: p = new Vector3(h, 0, -a); break;
                        case 2: p = new Vector3(-a, 0, -h); break;
                        default: p = new Vector3(-h, 0, a); break;
                    }
                    acc.Add("Sidewalk_Straight_3m", c + p + new Vector3(0, Curb, 0), yaw + SideYaw);
                }
            }
            for (int k = 0; k < 4; k++)
            {
                var p = new Vector3(k == 0 || k == 3 ? h : -h, 0, k < 2 ? h : -h);
                acc.Add("Sidewalk_Corner_Round_3m", c + p + new Vector3(0, Curb, 0), k * 90f + CornerYaw);
            }
            var go = acc.Finish("Sidewalk", BatchStatics);
            SetLayer(go, DetailLayer);
            go.transform.SetParent(root, false);
        }

        /// <summary>Поворот модулей тротуара относительно стороны (подбирается так, чтобы бордюр был у дороги).</summary>
        public static float SideYaw = 0f;
        public static float CornerYaw = 0f;

        static void Markings(float half)
        {
            var acc = new Facades.Acc();
            float y = Curb;     // модули разметки лежат на 0,1 м выше «своей» дороги, а та на 0,2 м ниже нуля
            float len = Half;
            for (int k = 0; k < Blocks - 1; k++)
            {
                float r = (k - half + 0.5f) * Cell;
                for (int n = -Blocks / 2; n < Blocks / 2; n++)
                {
                    foreach (float d in new[] { 14f, 20f, 26f })
                    {
                        float t = n * Cell + d;
                        if (Mathf.Abs(t) > len) continue;
                        // дорога вдоль X (z = r) и дорога вдоль Z (x = r)
                        acc.Add("Decal_DoubleYellow_Straight", new Vector3(t, y, r), 0f);
                        acc.Add("Decal_BrokenLine_Straight", new Vector3(t, y, r + 3f), 0f);
                        acc.Add("Decal_BrokenLine_Straight", new Vector3(t, y, r - 3f), 0f);
                        acc.Add("Decal_DoubleYellow_Straight", new Vector3(r, y, t), 90f);
                        acc.Add("Decal_BrokenLine_Straight", new Vector3(r + 3f, y, t), 90f);
                        acc.Add("Decal_BrokenLine_Straight", new Vector3(r - 3f, y, t), 90f);
                    }
                }
            }
            foreach (var cr in Crossings)
            {
                for (int s = -1; s <= 1; s += 2)
                {
                    acc.Add("Decal_Crosswalk_Wide", new Vector3(cr.x + s * 8.5f, y, cr.z), 0f);
                    acc.Add("Decal_Crosswalk_Wide", new Vector3(cr.x, y, cr.z + s * 8.5f), 90f);
                }
            }
            var go = acc.Finish("Markings", BatchStatics);
            SetLayer(go, DetailLayer);
            go.transform.SetParent(root, false);
        }

        // ---------- мелочи ----------

        /// <summary>Невидимый коллайдер (без меша, чтобы статическая склейка его не трогала).</summary>
        static void Collider(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
        }

        /// <summary>Плоская плита: видна только верхняя грань, UV в метрах (tile — размер повтора текстуры), нужна для асфальта и покрытий.</summary>
        static void Slab(Transform parent, string name, Vector3 center, float w, float d, Material m, float tile)
        {
            var mesh = new Mesh { name = name };
            float x = w * 0.5f, z = d * 0.5f;
            mesh.vertices = new[] { new Vector3(-x, 0, -z), new Vector3(-x, 0, z), new Vector3(x, 0, z), new Vector3(x, 0, -z) };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            float u = tile > 0f ? w / tile : 1f, v = tile > 0f ? d / tile : 1f;
            mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, v), new Vector2(u, v), new Vector2(u, 0) };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = m;
            go.isStatic = true;
            // Покрытия кварталов дальше DetailRange не рисуем; большая плита асфальта остаётся на общем слое.
            if (name == "Pave" || name == "Grass") go.layer = DetailLayer;
        }
    }
}
