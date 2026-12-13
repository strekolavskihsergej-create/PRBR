using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlackRussia
{
    /// <summary>
    /// Procedural human. One skinned mesh over a 15-bone rig: skin, top, trousers, hair and shoes are submeshes,
    /// so every character takes the palette colours of its clothes. Built in code (no third-party models), once per look;
    /// all people with one look share the mesh. Proportions follow a 1.78 m reference and scale with the height.
    /// </summary>
    public static class HumanBuilder
    {
        public enum Bone { Hips, Chest, Head, ThighL, ThighR, ShinL, ShinR, FootL, FootR, ArmUL, ArmUR, ArmFL, ArmFR, HandL, HandR, Count }
        public enum Mat { Skin, Cloth, Pants, Hair, Shoes, Count }

        /// <summary>Parent bone of each bone; -1 for the root (Hips). Parents always come before children.</summary>
        public static readonly int[] Parent = { -1, 0, 1, 0, 0, 3, 4, 5, 6, 1, 1, 9, 10, 11, 12 };

        /// <summary>One look. Hair: none, short, bob, long, bun.</summary>
        public sealed class Spec
        {
            public bool Female, Beard, ShortSleeves;
            public float Height = 1.78f, Broad = 1f;
            public string Hair = "short";
        }

        public sealed class Model
        {
            public Mesh Mesh;
            public Vector3[] Rest;               // bone positions in the body's space, metres
            public float Height, ThighLen, ShinLen, AnkleHeight;
        }

        static readonly Dictionary<string, Spec> presets = new Dictionary<string, Spec>
        {
            ["male-a"] = new Spec { Height = 1.82f, Broad = 1.00f, Hair = "short" },
            ["male-b"] = new Spec { Height = 1.78f, Broad = 1.10f, Hair = "short", Beard = true },
            ["male-c"] = new Spec { Height = 1.74f, Broad = 0.95f, Hair = "none", ShortSleeves = true },
            ["male-d"] = new Spec { Height = 1.86f, Broad = 1.04f, Hair = "short", ShortSleeves = true },
            ["male-e"] = new Spec { Height = 1.80f, Broad = 1.16f, Hair = "short", Beard = true },
            ["male-f"] = new Spec { Height = 1.72f, Broad = 0.98f, Hair = "long" },
            ["male-g"] = new Spec { Height = 1.84f, Broad = 1.02f, Hair = "short", Beard = true },
            ["female-a"] = new Spec { Female = true, Height = 1.66f, Broad = 0.96f, Hair = "long" },
            ["female-b"] = new Spec { Female = true, Height = 1.70f, Broad = 1.00f, Hair = "bun" },
            ["female-c"] = new Spec { Female = true, Height = 1.62f, Broad = 0.92f, Hair = "bob", ShortSleeves = true },
            ["female-d"] = new Spec { Female = true, Height = 1.72f, Broad = 1.04f, Hair = "long" },
            ["female-e"] = new Spec { Female = true, Height = 1.68f, Broad = 0.98f, Hair = "bun", ShortSleeves = true },
            ["female-f"] = new Spec { Female = true, Height = 1.64f, Broad = 0.94f, Hair = "bob" },
            ["worker"] = new Spec { Height = 1.80f, Broad = 1.06f, Hair = "short" },
        };

        // Torso profile (reference units, 0.84 m crotch .. 1.445 m neck base): half widths and half depths.
        static readonly float[] TorsoY = { 0.84f, 0.94f, 1.02f, 1.08f, 1.20f, 1.30f, 1.37f, 1.41f, 1.445f };
        static readonly float[] MaleW = { 0.165f, 0.185f, 0.165f, 0.160f, 0.175f, 0.190f, 0.195f, 0.150f, 0.065f };
        static readonly float[] MaleD = { 0.105f, 0.115f, 0.105f, 0.100f, 0.112f, 0.118f, 0.112f, 0.095f, 0.065f };
        static readonly float[] FemaleW = { 0.180f, 0.200f, 0.140f, 0.135f, 0.155f, 0.165f, 0.170f, 0.120f, 0.060f };
        static readonly float[] FemaleD = { 0.100f, 0.110f, 0.090f, 0.090f, 0.110f, 0.120f, 0.100f, 0.080f, 0.060f };

        static readonly Dictionary<string, Model> cache = new Dictionary<string, Model>();

        /// <summary>The body for a look name (unknown names fall back to male-a). Built once, then shared.</summary>
        public static Model Get(string name)
        {
            if (string.IsNullOrEmpty(name) || !presets.ContainsKey(name)) name = "male-a";
            if (!cache.TryGetValue(name, out var model))
            {
                model = Build(presets[name], name);
                cache[name] = model;
            }
            return model;
        }

        static Model Build(Spec s, string name)
        {
            float k = s.Height / 1.78f;
            float wk = Mathf.Lerp(1f, k, 0.6f) * s.Broad;     // widths: a little with height, mostly with build
            float hk = Mathf.Lerp(1f, k, 0.5f);               // head size
            Vector3[] rest = RestPose(s);
            float[] ws = s.Female ? FemaleW : MaleW;
            float[] ds = s.Female ? FemaleD : MaleD;
            var bd = new Builder();

            // Torso: trousers up to the waist, shirt or jacket above it.
            bd.Tube(new Vector3(0f, 0.84f * k, 0f), new Vector3(0f, 1.445f * k, 0f), Vector3.right, 12, 12, 0.9f,
                t => Profile(Yref(t), TorsoY, ws) * wk,
                t => Profile(Yref(t), TorsoY, ds) * wk,
                p => TrunkWeight(p, k),
                t => Yref(t) < 1.02f ? Mat.Pants : Mat.Cloth);

            // Neck, then the head: an ellipsoid with a narrower jaw.
            bd.Tube(new Vector3(0f, 1.38f * k, 0f), new Vector3(0f, 1.56f * k, 0f), Vector3.right, 3, 10, 1f,
                t => 0.05f * wk, t => 0.048f * wk,
                p => NeckWeight(p, k), t => Mat.Skin);

            float hw = (s.Female ? 0.076f : 0.079f) * hk;     // half width of the head
            float hd = (s.Female ? 0.095f : 0.100f) * hk;     // half depth of the head
            float hy = 1.655f * k;                            // eye line
            bd.Tube(new Vector3(0f, 1.545f * k, 0f), new Vector3(0f, 1.777f * k, 0f), Vector3.right, 10, 14, 1f,
                t => hw * Ell(t) * Mathf.Lerp(0.8f, 1f, Smooth(t / 0.5f)),
                t => hd * Ell(t) * Mathf.Lerp(0.9f, 1f, Smooth(t / 0.5f)),
                p => Pure(Bone.Head), t => Mat.Skin);

            // Nose and ears.
            bd.Tube(new Vector3(0f, hy, hd * 0.8f), new Vector3(0f, hy, hd + 0.025f), Vector3.right, 5, 8, 1f,
                t => 0.017f * hk * Ell(t), t => 0.024f * hk * Ell(t), p => Pure(Bone.Head), t => Mat.Skin);
            foreach (float side in new[] { -1f, 1f })
                bd.Tube(new Vector3(side * hw * 0.9f, hy, 0f), new Vector3(side * hw * 1.08f, hy, 0f), Vector3.forward, 4, 8, 1f,
                    t => 0.02f * hk * Ell(t), t => 0.028f * hk * Ell(t), p => Pure(Bone.Head), t => Mat.Skin);

            // Hair: a cap from the hairline up, then the length or the bun.
            if (s.Hair != "none")
            {
                bd.Tube(new Vector3(0f, 1.70f * k, 0f), new Vector3(0f, 1.80f * k, 0f), Vector3.right, 6, 12, 1f,
                    t => (hw + 0.011f) * Cap(t, k), t => (hd + 0.010f) * Cap(t, k),
                    p => Pure(Bone.Head), t => Mat.Hair);
                if (s.Hair == "bob" || s.Hair == "long")
                {
                    float bottom = s.Hair == "long" ? 1.36f : 1.56f;
                    float taper = s.Hair == "long" ? 0.10f : 0f;
                    // Set back from the face: it frames the sides and the back of the head, not the jaw or the chest.
                    bd.Tube(new Vector3(0f, 1.73f * k, -0.045f), new Vector3(0f, bottom * k, -0.045f), Vector3.right, 6, 12, 1f,
                        t => (hw + 0.016f) * (1f - taper * t), t => hd * 0.92f * (1f - taper * t),
                        p => HairWeight(p, k), t => Mat.Hair);
                }
                if (s.Hair == "bun")
                    bd.Tube(new Vector3(0f, 1.765f * k, -0.075f), new Vector3(0f, 1.80f * k, -0.075f), Vector3.right, 5, 10, 1f,
                        t => 0.036f * Ell(t), t => 0.036f * Ell(t), p => Pure(Bone.Head), t => Mat.Hair);
            }
            if (s.Beard)
                bd.Tube(new Vector3(0f, 1.548f * k, 0f), new Vector3(0f, 1.66f * k, 0f), Vector3.right, 6, 16, 1f,
                    t => (hw + 0.004f) * Mathf.Sqrt(0.3f + 0.7f * t), t => (hd + 0.006f) * Mathf.Sqrt(0.3f + 0.7f * t),
                    p => Pure(Bone.Head), t => Mat.Hair);

            // Arms and legs, left and right.
            foreach (bool left in new[] { true, false })
            {
                Bone uA = left ? Bone.ArmUL : Bone.ArmUR, fA = left ? Bone.ArmFL : Bone.ArmFR, hA = left ? Bone.HandL : Bone.HandR;
                Bone th = left ? Bone.ThighL : Bone.ThighR, sh = left ? Bone.ShinL : Bone.ShinR, ft = left ? Bone.FootL : Bone.FootR;
                bool shortSleeves = s.ShortSleeves;

                Limb(bd, rest[(int)uA], rest[(int)fA],
                    t => (0.056f - 0.008f * t + 0.004f * Mathf.Sin(Mathf.PI * t)) * wk,
                    t => (0.052f - 0.008f * t + 0.004f * Mathf.Sin(Mathf.PI * t)) * wk,
                    uA, Bone.Chest, fA, t => shortSleeves && t > 0.55f ? Mat.Skin : Mat.Cloth);

                Limb(bd, rest[(int)fA], rest[(int)hA],
                    t => (0.040f - 0.008f * t) * wk, t => (0.036f - 0.007f * t) * wk,
                    fA, uA, hA, t => shortSleeves ? Mat.Skin : Mat.Cloth);

                Vector3 wrist = rest[(int)hA];
                Vector3 tip = wrist + new Vector3(Mathf.Sign(wrist.x) * 0.008f, -0.17f * k, 0.01f);
                Limb(bd, wrist, tip,
                    t => (0.034f * (1f - 0.25f * t) + 0.003f * Mathf.Sin(Mathf.PI * t)) * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(t, 6f))),
                    t => (0.016f * (1f - 0.3f * t)) * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow(t, 6f))),
                    hA, fA, null, t => Mat.Skin);

                Limb(bd, rest[(int)th], rest[(int)sh],
                    t => (0.094f - 0.030f * Mathf.Pow(t, 0.7f)) * wk,
                    t => (0.088f - 0.028f * Mathf.Pow(t, 0.7f)) * wk,
                    th, Bone.Hips, sh, t => Mat.Pants);

                Limb(bd, rest[(int)sh], rest[(int)ft],
                    t => (0.058f - 0.016f * t + 0.008f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t / 0.7f))) * wk,
                    t => (0.054f - 0.014f * t + 0.007f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t / 0.7f))) * wk,
                    sh, th, ft, t => Mat.Pants);

                // Shoe: from heel to toe, sole on the ground, the ankle inside it.
                float fx = rest[(int)ft].x;
                bd.Tube(new Vector3(fx, 0.058f, -0.06f), new Vector3(fx, 0.058f, 0.19f), Vector3.right, 6, 10, 1f,
                    t => 0.05f * wk * Ell(t), t => 0.058f * Ell(t), p => Pure(ft), t => Mat.Shoes);
            }

            var bind = new Matrix4x4[(int)Bone.Count];
            for (int i = 0; i < bind.Length; i++) bind[i] = Matrix4x4.Translate(-rest[i]);

            return new Model
            {
                Mesh = bd.ToMesh("Human_" + name, bind),
                Rest = rest,
                Height = s.Height,
                ThighLen = rest[(int)Bone.Hips].y - rest[(int)Bone.ShinL].y,
                ShinLen = rest[(int)Bone.ShinL].y - rest[(int)Bone.FootL].y,
                AnkleHeight = rest[(int)Bone.FootL].y,
            };
        }

        /// <summary>Joint positions in the body's space. Right is +x, the figure faces +z.</summary>
        static Vector3[] RestPose(Spec s)
        {
            float k = s.Height / 1.78f;
            float hx = (s.Female ? 0.105f : 0.10f) * k;     // hip joints
            float sx = (s.Female ? 0.175f : 0.19f) * k;     // shoulder joints
            var r = new Vector3[(int)Bone.Count];
            r[(int)Bone.Hips] = new Vector3(0f, 0.94f * k, 0f);
            r[(int)Bone.Chest] = new Vector3(0f, 1.05f * k, 0f);
            r[(int)Bone.Head] = new Vector3(0f, 1.50f * k, 0f);
            r[(int)Bone.ThighL] = new Vector3(-hx, 0.94f * k, 0f);
            r[(int)Bone.ThighR] = new Vector3(hx, 0.94f * k, 0f);
            r[(int)Bone.ShinL] = new Vector3(-hx, 0.47f * k, 0f);
            r[(int)Bone.ShinR] = new Vector3(hx, 0.47f * k, 0f);
            r[(int)Bone.FootL] = new Vector3(-hx, 0.08f * k, 0f);
            r[(int)Bone.FootR] = new Vector3(hx, 0.08f * k, 0f);
            r[(int)Bone.ArmUL] = new Vector3(-sx, 1.335f * k, 0f);
            r[(int)Bone.ArmUR] = new Vector3(sx, 1.335f * k, 0f);
            r[(int)Bone.ArmFL] = new Vector3(-(sx + 0.045f * k), 1.06f * k, 0f);
            r[(int)Bone.ArmFR] = new Vector3(sx + 0.045f * k, 1.06f * k, 0f);
            r[(int)Bone.HandL] = new Vector3(-(sx + 0.075f * k), 0.82f * k, 0f);
            r[(int)Bone.HandR] = new Vector3(sx + 0.075f * k, 0.82f * k, 0f);
            return r;
        }

        /// <summary>A limb between two joints: its own bone, blended to the parent near the proximal joint and to the child near the distal one.</summary>
        static void Limb(Builder bd, Vector3 a, Vector3 b, Func<float, float> rx, Func<float, float> rz,
                         Bone self, Bone? parent, Bone? child, Func<float, Mat> mat)
        {
            int pi = parent.HasValue ? (int)parent.Value : -1;
            int ci = child.HasValue ? (int)child.Value : -1;
            int si = (int)self;
            bd.Tube(a, b, Perp((b - a).normalized), 6, 10, 1f, rx, rz,
                p => LimbWeight(p, a, b, si, pi, ci, 0.22f), mat);
        }

        static BW LimbWeight(Vector3 p, Vector3 a, Vector3 b, int self, int parent, int child, float band)
        {
            Vector3 ab = b - a;
            float s = Vector3.Dot(p - a, ab) / ab.sqrMagnitude;
            if (s < 0.5f)
            {
                float o = parent >= 0 ? 0.5f * Smooth((band - s) / band) : 0f;
                return o > 0f ? new BW(self, parent, 1f - o) : new BW(self, self, 1f);
            }
            float c = child >= 0 ? 0.5f * Smooth((s - (1f - band)) / band) : 0f;
            return c > 0f ? new BW(self, child, 1f - c) : new BW(self, self, 1f);
        }

        /// <summary>Torso: hips below the waist, chest above; blended across the waist.</summary>
        static BW TrunkWeight(Vector3 p, float k)
        {
            float t = Smooth((p.y / k - 0.98f) / 0.12f);
            return new BW((int)Bone.Hips, (int)Bone.Chest, 1f - t);
        }

        /// <summary>Neck: chest at the base, head at the top.</summary>
        static BW NeckWeight(Vector3 p, float k)
        {
            float t = Smooth((p.y / k - 1.42f) / 0.07f);
            return new BW((int)Bone.Chest, (int)Bone.Head, 1f - t);
        }

        /// <summary>Long hair: follows the head at the top, the shoulders at the bottom.</summary>
        static BW HairWeight(Vector3 p, float k)
        {
            float t = Smooth((p.y / k - 1.46f) / 0.08f);
            return new BW((int)Bone.Chest, (int)Bone.Head, 1f - t);
        }

        /// <summary>Hair cap profile over t in [0,1] from the hairline (0) to the crown (1), in the scaled body.</summary>
        static float Cap(float t, float k)
        {
            float y = Mathf.Lerp(1.72f, 1.80f, t) * k;
            float r = (y - 1.67f * k) / (0.13f * k);
            return Mathf.Sqrt(Mathf.Max(0f, 1f - r * r));
        }

        static Vector3 Perp(Vector3 dir)
        {
            var x = Vector3.Cross(dir, Vector3.forward);
            return x.sqrMagnitude < 1e-6f ? Vector3.right : x;
        }

        static float Yref(float t) => Mathf.Lerp(0.84f, 1.445f, t);

        /// <summary>Piecewise-linear profile over the torso key heights.</summary>
        static float Profile(float y, float[] ys, float[] vs)
        {
            if (y <= ys[0]) return vs[0];
            for (int i = 1; i < ys.Length; i++)
                if (y <= ys[i]) return Mathf.Lerp(vs[i - 1], vs[i], (y - ys[i - 1]) / (ys[i] - ys[i - 1]));
            return vs[vs.Length - 1];
        }

        /// <summary>Ellipse profile: 0 at both ends, 1 in the middle.</summary>
        static float Ell(float t) => Mathf.Sqrt(Mathf.Max(0f, 1f - (2f * t - 1f) * (2f * t - 1f)));

        static float Smooth(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        static BW Pure(Bone b) => new BW((int)b, (int)b, 1f);

        /// <summary>Two-bone weight: bone A with weight Wa, bone B with 1 - Wa.</summary>
        public struct BW
        {
            public readonly int A, B;
            public readonly float Wa;
            public BW(int a, int b, float wa) { A = a; B = b; Wa = wa; }
        }

        /// <summary>Collects vertices and triangles per material; the tubes are the only primitive.</summary>
        sealed class Builder
        {
            readonly List<Vector3> verts = new List<Vector3>();
            readonly List<BW> weights = new List<BW>();
            readonly List<int>[] tris = new List<int>[(int)Mat.Count];

            public Builder()
            {
                for (int i = 0; i < tris.Length; i++) tris[i] = new List<int>();
            }

            int Add(Vector3 p, BW w)
            {
                verts.Add(p);
                weights.Add(w);
                return verts.Count - 1;
            }

            /// <summary>Adds a triangle, flipped if needed so its normal points away from the tube's axis.</summary>
            void Tri(int a, int b, int c, Vector3 centre, Mat m)
            {
                Vector3 pa = verts[a], pb = verts[b], pc = verts[c];
                Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                Vector3 outward = (pa + pb + pc) / 3f - centre;
                if (Vector3.Dot(n, outward) < 0f) { int t = b; b = c; c = t; }
                var list = tris[(int)m];
                list.Add(a); list.Add(b); list.Add(c);
            }

            /// <summary>
            /// A surface of rings from a to b. rx, rz give the radii (along side and its perpendicular) at t in [0,1];
            /// exp below 1 makes the section boxier (chest). Ends taper to zero radius to close themselves.
            /// </summary>
            public void Tube(Vector3 a, Vector3 b, Vector3 side, int rings, int sides, float exp,
                             Func<float, float> rx, Func<float, float> rz, Func<Vector3, BW> weight, Func<float, Mat> mat)
            {
                Vector3 dir = (b - a).normalized;
                Vector3 x = side.normalized;
                Vector3 y = Vector3.Cross(dir, x).normalized;
                var ring = new int[rings, sides];
                for (int r = 0; r < rings; r++)
                {
                    float t = r / (float)(rings - 1);
                    Vector3 c = Vector3.Lerp(a, b, t);
                    float ax = rx(t), az = rz(t);
                    for (int j = 0; j < sides; j++)
                    {
                        float th = j * Mathf.PI * 2f / sides;
                        float cs = Mathf.Cos(th), sn = Mathf.Sin(th);
                        Vector3 p = c + x * (ax * Mathf.Sign(cs) * Mathf.Pow(Mathf.Abs(cs), exp))
                                      + y * (az * Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), exp));
                        ring[r, j] = Add(p, weight(p));
                    }
                }
                for (int r = 0; r < rings - 1; r++)
                {
                    float t = (r + 0.5f) / (rings - 1);
                    Vector3 c = Vector3.Lerp(a, b, t);
                    Mat m = mat(t);
                    for (int j = 0; j < sides; j++)
                    {
                        int j1 = (j + 1) % sides;
                        Tri(ring[r, j], ring[r + 1, j], ring[r, j1], c, m);
                        Tri(ring[r, j1], ring[r + 1, j], ring[r + 1, j1], c, m);
                    }
                }
            }

            public Mesh ToMesh(string name, Matrix4x4[] bind)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
                var bw = new BoneWeight[verts.Count];
                for (int i = 0; i < bw.Length; i++)
                {
                    BW w = weights[i];
                    bw[i] = new BoneWeight { boneIndex0 = w.A, weight0 = w.Wa, boneIndex1 = w.B, weight1 = 1f - w.Wa };
                }
                mesh.SetVertices(verts);
                mesh.boneWeights = bw;
                mesh.bindposes = bind;
                mesh.subMeshCount = tris.Length;
                for (int i = 0; i < tris.Length; i++) mesh.SetTriangles(tris[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
