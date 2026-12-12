using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>Builds the low-poly city at start-up: a grid of blocks separated by roads. All colours come from Palette.</summary>
    public static class CityBuilder
    {
        public const int Blocks = 6;
        public const float BlockSize = 30f;
        public const float RoadWidth = 12f;
        public const float Cell = BlockSize + RoadWidth;

        /// <summary>World positions of all road crossings (the places jobs happen).</summary>
        public static readonly List<Vector3> Crossings = new List<Vector3>();

        public static Transform Build(int seed)
        {
            Crossings.Clear();
            var rng = new System.Random(seed);
            var root = new GameObject("City").transform;
            // Дома лежат отдельно от статически склеенного города, чтобы камера отсекала их по одному.
            buildings = new GameObject("Buildings").transform;
            float half = (Blocks - 1) * 0.5f;
            float extent = Blocks * Cell + 40f;

            // One big asphalt slab; blocks are raised on top of it.
            Cube(root, "Ground", new Vector3(0, -0.5f, 0), new Vector3(extent, 1f, extent), Palette.Asphalt, true);

            for (int i = 0; i < Blocks; i++)
            {
                for (int j = 0; j < Blocks; j++)
                {
                    var c = new Vector3((i - half) * Cell, 0f, (j - half) * Cell);
                    Cube(root, "Sidewalk", c + new Vector3(0, 0.15f, 0), new Vector3(BlockSize, 0.3f, BlockSize), Palette.Sidewalk, true);
                    BuildLot(root, c, rng);
                }
            }

            // Road crossings and centre lines
            for (int i = 0; i < Blocks - 1; i++)
            {
                float rx = (i - half + 0.5f) * Cell;
                for (int j = 0; j < Blocks - 1; j++)
                    Crossings.Add(new Vector3(rx, 0f, (j - half + 0.5f) * Cell));
            }
            float len = Blocks * Cell;
            for (int k = 0; k < Blocks - 1; k++)
            {
                float r = (k - half + 0.5f) * Cell;
                for (float t = -len / 2f + 4f; t < len / 2f; t += 8f)
                {
                    Cube(root, "Mark", new Vector3(r, 0.02f, t), new Vector3(0.4f, 0.04f, 3.5f), Palette.RoadMark, false);
                    Cube(root, "Mark", new Vector3(t, 0.02f, r), new Vector3(3.5f, 0.04f, 0.4f), Palette.RoadMark, false);
                }
            }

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

            StaticBatchingUtility.Combine(root.gameObject);
            return root;
        }

        static void BuildLot(Transform root, Vector3 c, System.Random rng)
        {
            double kind = rng.NextDouble();
            if (kind < 0.18) { BuildPark(root, c, rng); return; }

            if (BuildRing(c, rng)) return;

            // Courtyard-style block: 1-2 buildings with a flat roof slab each.
            Color[] walls = { Palette.PanelBeige, Palette.PanelBlue, Palette.Brick };
            var wall = walls[rng.Next(walls.Length)];
            if (kind < 0.55)
            {
                float h = 14f + (float)rng.NextDouble() * 22f;
                Building(root, c, new Vector3(BlockSize - 6f, h, BlockSize - 6f), wall);
            }
            else
            {
                float w = (BlockSize - 8f) * 0.5f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float h = 8f + (float)rng.NextDouble() * 14f;
                    var wc = walls[rng.Next(walls.Length)];
                    Building(root, c + new Vector3(s * (w * 0.5f + 1.5f), 0, 0), new Vector3(w, h, BlockSize - 8f), wc);
                }
            }
        }

        static Transform buildings;

        // Модели Kenney City Kit (CC0): коммерческие дома и частные дома.
        static readonly string[] Commercial = { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n" };
        static readonly string[] Skyscrapers = { "a", "b", "c", "d", "e" };
        static readonly string[] Houses = { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "l", "m", "n", "o", "p", "q", "r", "s", "t", "u" };

        /// <summary>Квартал из 8 домов фасадами на улицу и высоткой или двориком в центре. false, если моделей нет.</summary>
        static bool BuildRing(Vector3 c, System.Random rng)
        {
            bool commercial = rng.NextDouble() < 0.6;
            string kit = commercial ? "Commercial" : "Suburban";
            string[] names = commercial ? Commercial : Houses;
            string Pick() => "Kenney/" + kit + "/" + (commercial ? "building-" : "building-type-") + names[rng.Next(names.Length)];
            if (Resources.Load<GameObject>(Pick()) == null) return false;

            const float inset = 3f;
            float cell = (BlockSize - inset * 2f) / 3f;
            float width = cell - 0.6f;
            for (int gx = -1; gx <= 1; gx++)
            {
                for (int gz = -1; gz <= 1; gz++)
                {
                    var pos = c + new Vector3(gx * cell, 0.3f, gz * cell);
                    if (gx == 0 && gz == 0)
                    {
                        if (commercial && rng.NextDouble() < 0.6)
                            PlaceModel("Kenney/Commercial/building-skyscraper-" + Skyscrapers[rng.Next(Skyscrapers.Length)], pos, 0f, width);
                        else
                            PlaceModel("Kenney/Suburban/tree-large", pos, rng.Next(4) * 90f, cell * 0.9f);
                        continue;
                    }
                    float yaw = gz != 0 ? (gz > 0 ? 0f : 180f) : (gx > 0 ? 90f : 270f);
                    PlaceModel(Pick(), pos, yaw, width);
                }
            }
            return true;
        }

        /// <summary>Ставит модель на землю, масштабирует до заданной ширины и даёт ей коробочный коллайдер.</summary>
        static void PlaceModel(string path, Vector3 pos, float yaw, float width)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) return;
            var go = Object.Instantiate(prefab, buildings);
            go.name = prefab.name;
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) { Object.Destroy(go); return; }
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            float s = width / Mathf.Max(b.size.x, b.size.z);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.transform.localScale = Vector3.one * s;
            if (path.EndsWith("tree-large")) return;
            var box = go.AddComponent<BoxCollider>();
            // Границы сняты у начала координат до масштаба, поэтому это локальные размеры модели.
            box.center = b.center;
            box.size = b.size;
        }

        static void Building(Transform root, Vector3 c, Vector3 size, Color wall)
        {
            Cube(root, "Building", c + new Vector3(0, 0.3f + size.y * 0.5f, 0), size, wall, true);
            Cube(root, "Roof", c + new Vector3(0, 0.3f + size.y + 0.25f, 0), new Vector3(size.x + 0.8f, 0.5f, size.z + 0.8f), Palette.Roof, false);
            // A darker plinth gives the facade a low-poly "layered" read from street level.
            Cube(root, "Plinth", c + new Vector3(0, 0.3f + 1.2f, 0), new Vector3(size.x + 0.4f, 2.4f, size.z + 0.4f), Palette.Roof, false);
        }

        static void BuildPark(Transform root, Vector3 c, System.Random rng)
        {
            Cube(root, "Grass", c + new Vector3(0, 0.34f, 0), new Vector3(BlockSize - 2f, 0.08f, BlockSize - 2f), Palette.Grass, false);
            int trees = 7 + rng.Next(4);
            for (int t = 0; t < trees; t++)
            {
                var p = c + new Vector3((float)(rng.NextDouble() - 0.5) * (BlockSize - 8f), 0.3f, (float)(rng.NextDouble() - 0.5) * (BlockSize - 8f));
                float s = 0.8f + (float)rng.NextDouble() * 0.7f;
                Cube(root, "Trunk", p + new Vector3(0, 1.2f * s, 0), new Vector3(0.5f * s, 2.4f * s, 0.5f * s), Palette.Trunk, false);
                // A cube tipped onto its corner reads as a faceted low-poly crown (Unity's sphere is too smooth for this style).
                var crown = Cube(root, "Crown", p + new Vector3(0, 3.6f * s, 0), new Vector3(2.6f * s, 2.6f * s, 2.6f * s), Palette.Leaves, false);
                crown.transform.rotation = Quaternion.Euler(35f, (float)rng.NextDouble() * 90f, 45f);
            }
        }

        static GameObject Cube(Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool collider)
            => Shape(PrimitiveType.Cube, parent, name, pos, scale, color, collider);

        static GameObject Shape(PrimitiveType type, Transform parent, string name, Vector3 pos, Vector3 scale, Color color, bool collider)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color);
            if (!collider) Object.Destroy(go.GetComponent<Collider>());
            go.isStatic = true;
            return go;
        }
    }
}
