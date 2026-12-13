using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Procedural car models built in code from real proportions, so there are no imported assets and no licence to track.
    /// The body is one lofted shell: a rounded cross-section at each station along the length, shaped by a plan outline
    /// (width along the length), a belt line (where the glass starts) and a roof line. Trim, stripe and glass are cut
    /// out of the shell along their exact lines, so the edges are smooth; lamps, grille and plates sit on the nose and tail.
    /// Wheels are a squarish rubber tyre around the axle, with a dark disc, silver spokes and a hub cap.
    /// Units are metres. Car space: origin at axle height on the centre line, +x right, +y up, +z forward.
    /// </summary>
    public static class CarBodyBuilder
    {
        /// <summary>Material slots. Submeshes are written in this order, so a material array follows it.</summary>
        public enum Part { Paint, Glass, Trim, Chrome, Head, Tail, Stripe, Red, Blue, Plate, Rubber, Rim }

        const int PartCount = 12;
        const float Section = 0.67f;   // cross-section exponent: 2/3 is a superellipse with n = 3 (boxy, rounded corners)

        public sealed class Model
        {
            public Mesh Body;
            public Part[] BodyParts;
            public Mesh Wheel;
            public Part[] WheelParts;
            /// <summary>Front-left, front-right, rear-left, rear-right, in car space.</summary>
            public Vector3[] WheelCentres;
            public float WheelRadius;
            /// <summary>Body bounds in car space.</summary>
            public Bounds Box;
        }

        sealed class Spec
        {
            public float Length, Width, WheelBase, Track, WheelRadius, TyreWidth;
            /// <summary>Height of the underside at the middle of the car, above the road.</summary>
            public float Clearance;
            /// <summary>How far the glass house is pulled in from the body side, 0..1.</summary>
            public float Tumble;
            /// <summary>
            /// Plan outline exponent: 4 is a rounded nose, 12 is a flat front (vans). The higher, the boxier the ends.
            /// </summary>
            public float Plan = 4f;
            /// <summary>Roof and bonnet line: (p, height above the road). p is -1 at the tail and +1 at the nose.</summary>
            public Vector2[] Top;
            /// <summary>Belt line, where the glass starts: (p, height). Keep it below Top.</summary>
            public Vector2[] Belt;
            public bool Stripe, TaxiSign, RoofRack;
        }

        static readonly Dictionary<string, Model> models = new Dictionary<string, Model>();

        /// <summary>The model for a style: "sedan", "hatchback", "suv", "van", "taxi" or "police". Built once, then shared.</summary>
        public static Model Get(string style)
        {
            style = style ?? "sedan";
            if (models.TryGetValue(style, out var model)) return model;
            model = Build(SpecFor(style));
            models[style] = model;
            return model;
        }

        /// <summary>Materials for a mesh's submeshes. The paint colour applies to the Paint slot only.</summary>
        public static Material[] Materials(Part[] parts, Color paint)
        {
            var materials = new Material[parts.Length];
            for (int i = 0; i < parts.Length; i++) materials[i] = MaterialOf(parts[i], paint);
            return materials;
        }

        static Material MaterialOf(Part part, Color paint)
        {
            switch (part)
            {
                case Part.Paint: return Palette.Surface("paint_" + ColorUtility.ToHtmlStringRGB(paint), paint, 0.35f, 0.8f);
                case Part.Glass: return Palette.Surface("glass", Palette.TintedGlass, 0f, 0.92f);
                case Part.Trim: return Palette.Surface("trim", Palette.TrimPlastic, 0f, 0.35f);
                case Part.Chrome: return Palette.Surface("chrome", Palette.Chrome, 1f, 0.9f);
                case Part.Head: return Palette.Surface("head", Palette.Light, 0f, 0.6f, 1.6f);
                case Part.Tail: return Palette.Surface("tail", Palette.Accent, 0f, 0.5f, 1.2f);
                case Part.Stripe: return Palette.Surface("stripe", Palette.PoliceBlue, 0.2f, 0.6f);
                case Part.Red: return Palette.Surface("siren_red", Palette.SirenRed, 0f, 0.5f, 2.5f);
                case Part.Blue: return Palette.Surface("siren_blue", Palette.SirenBlue, 0f, 0.5f, 2.5f);
                case Part.Plate: return Palette.Surface("plate", Palette.PlateWhite, 0f, 0.5f);
                case Part.Rubber: return Palette.Surface("rubber", Palette.Tyre, 0f, 0.3f);
                default: return Palette.Surface("rim", Palette.RimMetal, 0.9f, 0.6f);
            }
        }

        // ---------- Styles: real sizes in metres, and the outline along the length ----------

        static Spec SpecFor(string style)
        {
            switch (style)
            {
                case "hatchback":
                    return new Spec
                    {
                        Length = 4.0f, Width = 1.72f, WheelBase = 2.5f, Track = 1.46f, WheelRadius = 0.31f, TyreWidth = 0.19f,
                        Clearance = 0.18f, Tumble = 0.09f, Plan = 4f,
                        Top = new[] { V(-1f, 1.08f), V(-0.92f, 1.25f), V(-0.72f, 1.42f), V(-0.3f, 1.45f), V(0.1f, 1.45f), V(0.55f, 0.97f), V(0.85f, 0.9f), V(1f, 0.78f) },
                        Belt = new[] { V(-1f, 0.92f), V(-0.8f, 0.98f), V(-0.4f, 0.99f), V(0f, 0.98f), V(0.3f, 0.97f), V(0.55f, 0.92f), V(0.85f, 0.82f), V(1f, 0.72f) },
                    };
                case "suv":
                    return new Spec
                    {
                        Length = 4.7f, Width = 1.9f, WheelBase = 2.8f, Track = 1.62f, WheelRadius = 0.36f, TyreWidth = 0.245f,
                        Clearance = 0.22f, Tumble = 0.06f, Plan = 7f, RoofRack = true,
                        Top = new[] { V(-1f, 1.58f), V(-0.95f, 1.72f), V(-0.75f, 1.75f), V(0f, 1.75f), V(0.45f, 1.1f), V(0.8f, 0.98f), V(1f, 0.9f) },
                        Belt = new[] { V(-1f, 0.93f), V(-0.6f, 1.0f), V(0f, 1.04f), V(0.35f, 1.02f), V(0.6f, 0.98f), V(0.85f, 0.9f), V(1f, 0.84f) },
                    };
                case "van":
                    return new Spec
                    {
                        Length = 4.9f, Width = 1.9f, WheelBase = 3.1f, Track = 1.62f, WheelRadius = 0.36f, TyreWidth = 0.235f,
                        Clearance = 0.2f, Tumble = 0.04f, Plan = 12f,
                        Top = new[] { V(-1f, 1.9f), V(-0.6f, 1.92f), V(0.5f, 1.92f), V(0.75f, 1.88f), V(0.92f, 1.6f), V(1f, 1.25f) },
                        Belt = new[] { V(-1f, 1.15f), V(-0.5f, 1.2f), V(0.2f, 1.22f), V(0.6f, 1.18f), V(0.85f, 1.0f), V(1f, 0.9f) },
                    };
                case "taxi":
                    {
                        var taxi = Sedan();
                        taxi.TaxiSign = true;
                        return taxi;
                    }
                case "police":
                    {
                        var police = Sedan();
                        police.Stripe = true;
                        return police;
                    }
                default:
                    return Sedan();
            }
        }

        static Spec Sedan() => new Spec
        {
            Length = 4.7f, Width = 1.82f, WheelBase = 2.75f, Track = 1.52f, WheelRadius = 0.33f, TyreWidth = 0.205f,
            Clearance = 0.19f, Tumble = 0.10f, Plan = 4f,
            Top = new[] { V(-1f, 0.86f), V(-0.85f, 0.95f), V(-0.6f, 0.99f), V(-0.25f, 1.43f), V(0.1f, 1.44f), V(0.55f, 0.98f), V(0.85f, 0.91f), V(1f, 0.80f) },
            Belt = new[] { V(-1f, 0.72f), V(-0.85f, 0.80f), V(-0.6f, 0.90f), V(-0.25f, 0.94f), V(0.2f, 0.96f), V(0.5f, 0.93f), V(0.8f, 0.86f), V(1f, 0.74f) },
        };

        static Vector2 V(float p, float y) => new Vector2(p, y);

        // ---------- Build ----------

        static Model Build(Spec s)
        {
            var v = new List<Vector3>();
            var t = NewTris();
            BuildShell(s, v, t);
            AddRoofKit(s, v, t);
            var body = new Mesh { name = "CarBody" };
            var bodyParts = Finish(body, v, t, s.WheelRadius);

            var wv = new List<Vector3>();
            var wt = NewTris();
            BuildWheel(wv, wt, s.WheelRadius, s.TyreWidth);
            var wheel = new Mesh { name = "CarWheel" };
            var wheelParts = Finish(wheel, wv, wt, 0f);

            float hx = s.Track * 0.5f, hz = s.WheelBase * 0.5f;
            return new Model
            {
                Body = body,
                BodyParts = bodyParts,
                Wheel = wheel,
                WheelParts = wheelParts,
                WheelCentres = new[] { new Vector3(-hx, 0f, hz), new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz) },
                WheelRadius = s.WheelRadius,
                Box = body.bounds,
            };
        }

        /// <summary>
        /// The body: one loft from nose to tail. Each station is a superellipse section whose width follows the plan outline,
        /// whose top follows the roof line and whose bottom follows the clearance. Vertices are welded by position, so the
        /// normals come out smooth; each quad is then cut along the trim, stripe and glass lines.
        /// </summary>
        static void BuildShell(Spec s, List<Vector3> v, List<int>[] t)
        {
            const int stations = 36, around = 36;
            float halfL = s.Length * 0.5f, halfW = s.Width * 0.5f, halfBase = s.WheelBase * 0.5f, R = s.WheelRadius;
            var map = new Dictionary<Vector3Int, int>();
            var grid = new int[stations + 1, around];
            var centres = new Vector3[stations + 1];

            for (int si = 0; si <= stations; si++)
            {
                float p = Mathf.Cos(Mathf.PI * si / stations);   // dense at both ends, where the nose and the tail curve
                float z = p * halfL;
                float top = Sample(s.Top, p), belt = Sample(s.Belt, p), bottom = Bottom(s, p);
                float a = halfW * PlanFactor(s, p);
                float yc = (top + bottom) * 0.5f, h = (top - bottom) * 0.5f;
                float dz = Mathf.Min(Mathf.Abs(z - halfBase), Mathf.Abs(z + halfBase));   // distance to the nearest axle
                centres[si] = new Vector3(0f, yc, z);

                for (int j = 0; j < around; j++)
                {
                    float th = 2f * Mathf.PI * j / around;
                    float y = yc + h * Superellipse(Mathf.Sin(th), Section);
                    float x = a * Superellipse(Mathf.Cos(th), Section);
                    // The glass house is narrower than the body side.
                    x *= 1f - s.Tumble * Mathf.SmoothStep(belt, top, y);
                    // Wheel arches: the side is pulled in around each axle, up to the arch top.
                    float arch = (1f - Mathf.SmoothStep(R + 0.02f, R + 0.12f, dz)) * (1f - Mathf.SmoothStep(2f * R + 0.02f, 2f * R + 0.14f, y));
                    x *= 1f - 0.075f * arch / Mathf.Max(a, 0.1f);
                    grid[si, j] = Weld(v, map, new Vector3(x, y, z));
                }
            }

            for (int si = 0; si < stations; si++)
            {
                for (int j = 0; j < around; j++)
                {
                    int j1 = (j + 1) % around;
                    int a0 = grid[si, j], a1 = grid[si, j1];
                    int b0 = grid[si + 1, j], b1 = grid[si + 1, j1];
                    Vector3 inside = (centres[si] + centres[si + 1]) * 0.5f;
                    Vector3 centroid = (v[a0] + v[a1] + v[b0] + v[b1]) * 0.25f;

                    // Lamps, grille and plates: whole quads on the nose and the tail.
                    if (DetailOf(s, halfL, centroid, Normal(v[a0], v[b0], v[a1], inside), out Part detail))
                    {
                        AddTri(t, detail, v, a0, b0, a1, inside);
                        AddTri(t, detail, v, a1, b0, b1, inside);
                        continue;
                    }

                    // Everything else: cut the quad along the lines, so each material's edge is smooth.
                    var pieces = new List<List<Vector3>> { new List<Vector3> { v[a0], v[b0], v[b1], v[a1] } };
                    pieces = Carve(pieces, q => Bottom(s, PAt(q, halfL)) + 0.1f - q.y, Part.Trim, v, map, t, inside);
                    if (s.Stripe)
                    {
                        pieces = Carve(pieces, q =>
                        {
                            float p = PAt(q, halfL);
                            return Mathf.Min(q.y - 0.5f, Mathf.Min(0.62f - q.y, Mathf.Abs(q.x) - 0.55f * halfW * PlanFactor(s, p)));
                        }, Part.Stripe, v, map, t, inside);
                    }
                    pieces = Carve(pieces, q =>
                    {
                        float p = PAt(q, halfL);
                        return Mathf.Min(q.y - (Sample(s.Belt, p) + 0.02f), Sample(s.Top, p) - 0.06f - q.y);
                    }, Part.Glass, v, map, t, inside);
                    foreach (var poly in pieces) Emit(poly, Part.Paint, v, map, t, inside);
                }
            }
        }

        /// <summary>Lamps, grille and plates on the nose and tail, judged from the quad's centre and outward normal.</summary>
        static bool DetailOf(Spec s, float halfL, Vector3 c, Vector3 n, out Part part)
        {
            float p = PAt(c, halfL);
            float top = Sample(s.Top, p), belt = Sample(s.Belt, p), bottom = Bottom(s, p);
            float ax = Mathf.Abs(c.x);
            part = Part.Paint;
            if (p > 0.7f && n.z > 0.45f)
            {
                if (ax < 0.22f && c.y > bottom + 0.06f && c.y < bottom + 0.2f) { part = Part.Plate; return true; }
                if (ax < 0.36f && c.y > belt - 0.2f && c.y < belt + 0.02f) { part = Part.Trim; return true; }
                if (ax > 0.4f && c.y > belt - 0.16f && c.y < belt + 0.02f) { part = Part.Head; return true; }
            }
            if (p < -0.7f && n.z < -0.45f)
            {
                if (ax < 0.22f && c.y > bottom + 0.06f && c.y < bottom + 0.2f) { part = Part.Plate; return true; }
                if (ax > 0.4f && c.y > belt - 0.2f && c.y < belt - 0.02f) { part = Part.Tail; return true; }
            }
            return false;
        }

        /// <summary>Roof kit: taxi sign and SUV roof rails. Heights above the road, like the shell.</summary>
        static void AddRoofKit(Spec s, List<Vector3> v, List<int>[] t)
        {
            if (s.TaxiSign)
            {
                float roof = Sample(s.Top, -0.1f);
                AddBox(v, t, Part.Head, new Vector3(-0.22f, roof + 0.02f, -0.2f), new Vector3(0.22f, roof + 0.16f, 0.2f));
            }
            if (s.RoofRack)
            {
                float rail = Sample(s.Top, -0.4f);
                foreach (float side in new[] { -0.66f, 0.66f })
                    AddBox(v, t, Part.Trim, new Vector3(side - 0.03f, rail - 0.02f, -1.6f), new Vector3(side + 0.03f, rail + 0.06f, 0.1f));
            }
        }

        /// <summary>A tyre with a dark disc, five spokes and a hub cap on each face. Centred on the axle (x).</summary>
        static void BuildWheel(List<Vector3> v, List<int>[] t, float radius, float tyreWidth)
        {
            const int K = 24, M = 10, Hub = 16;
            float rimR = radius - 0.12f;                    // the rim sits 12 cm inside the tread
            float rc = (radius + rimR) * 0.5f, ht = (radius - rimR) * 0.5f, hw = tyreWidth * 0.5f;

            // Tyre: a lathe of a squarish section around the axle.
            for (int k = 0; k < K; k++)
            {
                float al = 2f * Mathf.PI * k / K;
                for (int m = 0; m < M; m++)
                {
                    float ph = 2f * Mathf.PI * m / M;
                    float sr = rc + ht * Superellipse(Mathf.Sin(ph), 0.5f);
                    v.Add(new Vector3(hw * Superellipse(Mathf.Cos(ph), 0.35f), sr * Mathf.Cos(al), sr * Mathf.Sin(al)));
                }
            }
            for (int k = 0; k < K; k++)
            {
                int k1 = (k + 1) % K;
                float mid = 2f * Mathf.PI * (k + 0.5f) / K;
                var inside = new Vector3(0f, rc * Mathf.Cos(mid), rc * Mathf.Sin(mid));
                for (int m = 0; m < M; m++)
                {
                    int m1 = (m + 1) % M;
                    int a0 = k * M + m, a1 = k * M + m1, b0 = k1 * M + m, b1 = k1 * M + m1;
                    AddTri(t, Part.Rubber, v, a0, b0, a1, inside);
                    AddTri(t, Part.Rubber, v, a1, b0, b1, inside);
                }
            }

            foreach (float side in new[] { -1f, 1f })
            {
                // Dark disc inside the tyre.
                float discX = side * 0.05f;
                int fan = v.Count;
                v.Add(new Vector3(discX, 0f, 0f));
                for (int k = 0; k < K; k++)
                {
                    float al = 2f * Mathf.PI * k / K;
                    v.Add(new Vector3(discX, rimR * Mathf.Cos(al), rimR * Mathf.Sin(al)));
                }
                for (int k = 0; k < K; k++) AddTri(t, Part.Rubber, v, fan, fan + 1 + k, fan + 1 + (k + 1) % K, Vector3.zero);

                // Five silver spokes on the disc.
                float spokeX = side * 0.058f;
                for (int sp = 0; sp < 5; sp++)
                {
                    float al = 2f * Mathf.PI * (sp + 0.5f) / 5f;
                    var dir = new Vector3(0f, Mathf.Cos(al), Mathf.Sin(al));
                    var tan = new Vector3(0f, -Mathf.Sin(al), Mathf.Cos(al));
                    AddQuad(v, t, Part.Rim, Vector3.zero,
                        SpokePoint(spokeX, dir, tan, 0.05f, -0.02f), SpokePoint(spokeX, dir, tan, rimR - 0.02f, -0.035f),
                        SpokePoint(spokeX, dir, tan, rimR - 0.02f, 0.035f), SpokePoint(spokeX, dir, tan, 0.05f, 0.02f));
                }

                // Hub cap.
                float capX = side * 0.07f;
                int cap = v.Count;
                v.Add(new Vector3(capX, 0f, 0f));
                for (int k = 0; k < Hub; k++)
                {
                    float al = 2f * Mathf.PI * k / Hub;
                    v.Add(new Vector3(capX, 0.06f * Mathf.Cos(al), 0.06f * Mathf.Sin(al)));
                }
                for (int k = 0; k < Hub; k++) AddTri(t, Part.Rim, v, cap, cap + 1 + k, cap + 1 + (k + 1) % Hub, Vector3.zero);
            }
        }

        /// <summary>Writes the vertices (shifted to car space by shiftY) and one submesh per used part, then the normals.</summary>
        static Part[] Finish(Mesh mesh, List<Vector3> v, List<int>[] t, float shiftY)
        {
            var verts = new Vector3[v.Count];
            for (int i = 0; i < verts.Length; i++) verts[i] = new Vector3(v[i].x, v[i].y - shiftY, v[i].z);
            var used = new List<Part>();
            for (int p = 0; p < PartCount; p++)
                if (t[p].Count > 0) used.Add((Part)p);

            mesh.Clear();
            mesh.vertices = verts;
            mesh.subMeshCount = used.Count;
            for (int k = 0; k < used.Count; k++) mesh.SetTriangles(t[(int)used[k]].ToArray(), k);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return used.ToArray();
        }

        // ---------- Cutting the shell ----------

        /// <summary>
        /// Cuts each piece by the region f >= 0. The inside part gets the material; the outside part is returned for the next rule.
        /// Edges are cut where f crosses zero, so the boundary runs smoothly across the quads instead of stepping.
        /// </summary>
        static List<List<Vector3>> Carve(List<List<Vector3>> pieces, System.Func<Vector3, float> f, Part part,
            List<Vector3> v, Dictionary<Vector3Int, int> map, List<int>[] t, Vector3 inside)
        {
            var outside = new List<List<Vector3>>();
            foreach (var poly in pieces)
            {
                var inPart = Cut(poly, f, true);
                var outPart = Cut(poly, f, false);
                if (inPart.Count >= 3) Emit(inPart, part, v, map, t, inside);
                if (outPart.Count >= 3) outside.Add(outPart);
            }
            return outside;
        }

        /// <summary>Sutherland-Hodgman style cut of a polygon by the sign of f.</summary>
        static List<Vector3> Cut(List<Vector3> poly, System.Func<Vector3, float> f, bool keepInside)
        {
            var result = new List<Vector3>(poly.Count + 2);
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector3 a = poly[i], b = poly[(i + 1) % n];
                float fa = f(a), fb = f(b);
                bool aIn = keepInside ? fa >= 0f : fa < 0f;
                bool bIn = keepInside ? fb >= 0f : fb < 0f;
                if (aIn) result.Add(a);
                if (aIn != bIn) result.Add(Vector3.Lerp(a, b, fa / (fa - fb)));
            }
            return result;
        }

        /// <summary>Fans a convex-enough polygon into triangles. Vertices are welded, so neighbouring quads share them.</summary>
        static void Emit(List<Vector3> poly, Part part, List<Vector3> v, Dictionary<Vector3Int, int> map, List<int>[] t, Vector3 inside)
        {
            if (poly.Count < 3) return;
            var idx = new int[poly.Count];
            for (int k = 0; k < poly.Count; k++) idx[k] = Weld(v, map, poly[k]);
            for (int k = 1; k + 1 < poly.Count; k++) AddTri(t, part, v, idx[0], idx[k], idx[k + 1], inside);
        }

        /// <summary>Index of a vertex at this position, adding it on first use.</summary>
        static int Weld(List<Vector3> v, Dictionary<Vector3Int, int> map, Vector3 p)
        {
            var key = new Vector3Int(Mathf.RoundToInt(p.x * 10000f), Mathf.RoundToInt(p.y * 10000f), Mathf.RoundToInt(p.z * 10000f));
            if (map.TryGetValue(key, out int index)) return index;
            v.Add(p);
            map[key] = v.Count - 1;
            return v.Count - 1;
        }

        // ---------- Helpers ----------

        /// <summary>Catmull-Rom through the (p, height) keys, so the outline is smooth between them.</summary>
        static float Sample(Vector2[] k, float p)
        {
            if (p <= k[0].x) return k[0].y;
            if (p >= k[k.Length - 1].x) return k[k.Length - 1].y;
            int i = 0;
            while (p > k[i + 1].x) i++;
            var p1 = k[i];
            var p2 = k[i + 1];
            var p0 = k[Mathf.Max(i - 1, 0)];
            var p3 = k[Mathf.Min(i + 2, k.Length - 1)];
            float t = (p - p1.x) / (p2.x - p1.x);
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1.y + (p2.y - p0.y) * t
                + (2f * p0.y - 5f * p1.y + 4f * p2.y - p3.y) * t2
                + (3f * p1.y - p0.y - 3f * p2.y + p3.y) * t3);
        }

        /// <summary>Underside height at p: the clearance in the middle, rising to the bumpers at the ends.</summary>
        static float Bottom(Spec s, float p) => s.Clearance + 0.07f * Mathf.Pow(Mathf.Abs(p), 4f);

        /// <summary>Plan outline at p, 0..1 of the half width.</summary>
        static float PlanFactor(Spec s, float p) => Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Pow(Mathf.Abs(p), s.Plan)), 0.25f);

        static float PAt(Vector3 q, float halfL) => Mathf.Clamp(q.z / halfL, -1f, 1f);

        static float Superellipse(float c, float e) => Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), e);

        static List<int>[] NewTris()
        {
            var t = new List<int>[PartCount];
            for (int i = 0; i < PartCount; i++) t[i] = new List<int>();
            return t;
        }

        /// <summary>Outward unit normal of a triangle, judged from a point inside the solid.</summary>
        static Vector3 Normal(Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) n = -n;
            return n.normalized;
        }

        /// <summary>Adds a triangle, turned so that it faces away from the point inside.</summary>
        static void AddTri(List<int>[] t, Part part, List<Vector3> v, int a, int b, int c, Vector3 inside)
        {
            if (Vector3.Dot(Vector3.Cross(v[b] - v[a], v[c] - v[a]), (v[a] + v[b] + v[c]) / 3f - inside) < 0f)
            {
                int swap = b;
                b = c;
                c = swap;
            }
            var list = t[(int)part];
            list.Add(a);
            list.Add(b);
            list.Add(c);
        }

        static void AddQuad(List<Vector3> v, List<int>[] t, Part part, Vector3 inside, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            int i = v.Count;
            v.Add(a);
            v.Add(b);
            v.Add(c);
            v.Add(d);
            AddTri(t, part, v, i, i + 1, i + 2, inside);
            AddTri(t, part, v, i, i + 2, i + 3, inside);
        }

        /// <summary>A flat-shaded box with its own faces (its vertices are not welded, so the edges stay sharp).</summary>
        static void AddBox(List<Vector3> v, List<int>[] t, Part part, Vector3 lo, Vector3 hi)
        {
            var c = (lo + hi) * 0.5f;
            AddQuad(v, t, part, c, new Vector3(hi.x, lo.y, lo.z), new Vector3(hi.x, hi.y, lo.z), new Vector3(hi.x, hi.y, hi.z), new Vector3(hi.x, lo.y, hi.z));
            AddQuad(v, t, part, c, new Vector3(lo.x, lo.y, hi.z), new Vector3(lo.x, hi.y, hi.z), new Vector3(lo.x, hi.y, lo.z), new Vector3(lo.x, lo.y, lo.z));
            AddQuad(v, t, part, c, new Vector3(lo.x, hi.y, lo.z), new Vector3(lo.x, hi.y, hi.z), new Vector3(hi.x, hi.y, hi.z), new Vector3(hi.x, hi.y, lo.z));
            AddQuad(v, t, part, c, new Vector3(lo.x, lo.y, lo.z), new Vector3(hi.x, lo.y, lo.z), new Vector3(hi.x, lo.y, hi.z), new Vector3(lo.x, lo.y, hi.z));
            AddQuad(v, t, part, c, new Vector3(lo.x, lo.y, hi.z), new Vector3(hi.x, lo.y, hi.z), new Vector3(hi.x, hi.y, hi.z), new Vector3(lo.x, hi.y, hi.z));
            AddQuad(v, t, part, c, new Vector3(hi.x, lo.y, lo.z), new Vector3(lo.x, lo.y, lo.z), new Vector3(lo.x, hi.y, lo.z), new Vector3(hi.x, hi.y, lo.z));
        }

        static Vector3 SpokePoint(float x, Vector3 dir, Vector3 tan, float r, float w) =>
            new Vector3(x, 0f, 0f) + dir * r + tan * w;
    }
}
