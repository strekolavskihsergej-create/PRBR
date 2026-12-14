using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Ресурсы людей: тела Universal Base Characters и анимации Universal Animation Library (Quaternius, CC0).
    /// Одежда рисуется прямо в текстуру кожи по маскам (майка, штаны, обувь, рукава): тело одно, цветов много.
    /// </summary>
    public static class People
    {
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static Dictionary<string, AnimationClip> clips;
        static AvatarMask upper;
        static Material personTemplate;

        /// <summary>
        /// Линии кроя в позе Т (метры от пола и от оси тела): подол майки, ворот, верх обуви, конец короткого и длинного рукава.
        /// Шейдер Person считает по ним, где ткань, а где кожа; сетки тел «Tailor» берут те же числа.
        /// </summary>
        public struct BodyCuts
        {
            public float Hem, Neck, Shoe, ShortSleeve, LongSleeve;
        }

        public static BodyCuts Cuts(bool female) => female
            ? new BodyCuts { Hem = 0.935f, Neck = 1.48f, Shoe = 0.088f, ShortSleeve = 0.30f, LongSleeve = 0.60f }
            : new BodyCuts { Hem = 0.965f, Neck = 1.516f, Shoe = 0.102f, ShortSleeve = 0.37f, LongSleeve = 0.66f };

        public static GameObject Prefab(bool female) => Resources.Load<GameObject>("People/UBC_" + (female ? "Female" : "Male"));

        public static readonly string[] MaleHair = { "Hair_Buzzed", "Hair_SimpleParted", "Hair_SimpleParted+Hair_Beard", "Hair_Buzzed+Hair_Beard", "Hair_SimpleParted" };
        public static readonly string[] FemaleHair = { "Hair_Buns", "Hair_Long", "Hair_SimpleParted", "Hair_Long", "Hair_Buns", "Hair_BuzzedFemale" };

        static Material Lit(string key, Texture2D baseMap, Texture2D normal, Color tint, float smooth, float bump)
        {
            if (materials.TryGetValue(key, out var m) && m != null) return m;
            var template = Resources.Load<Material>("Palette/BaseLit");
            m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = key;
            m.SetColor("_BaseColor", tint);
            m.SetTexture("_BaseMap", baseMap);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0f);
            if (normal != null)
            {
                m.SetTexture("_BumpMap", normal);
                m.SetFloat("_BumpScale", bump);
                m.EnableKeyword("_NORMALMAP");
            }
            materials[key] = m;
            return m;
        }

        /// <summary>Материал тела: шейдер Person красит майку, штаны и обувь по маске, так что текстур на каждого человека не печётся.</summary>
        public static Material Body(bool female, Color skinColor, Color shirt, Color pants, bool longSleeve, int style = 0)
        {
            bool dark = skinColor.grayscale < 0.62f;
            string key = "bodymat_" + (female ? "F" : "M") + dark + ColorUtility.ToHtmlStringRGB(skinColor) + ColorUtility.ToHtmlStringRGB(shirt)
                + ColorUtility.ToHtmlStringRGB(pants) + longSleeve + "s" + (style & 0xff);
            if (materials.TryGetValue(key, out var m) && m != null) return m;
            if (personTemplate == null) personTemplate = Resources.Load<Material>("People/Person");
            m = personTemplate != null ? new Material(personTemplate) : new Material(Shader.Find("BlackRussia/Person"));
            m.name = key;
            string kind = female ? "Female" : "Male";
            m.SetTexture("_BaseMap", Resources.Load<Texture2D>("People/Textures/" + kind + (dark ? "_dark" : "_light")));
            var cuts = Cuts(female);
            m.SetVector("_Cuts", new Vector4(cuts.Hem, cuts.Neck, cuts.Shoe, cuts.ShortSleeve));
            m.SetFloat("_LongCut", cuts.LongSleeve);
            m.SetTexture("_BumpMap", Resources.Load<Texture2D>("People/Textures/" + kind + "_n"));
            // Оттенок: одна тёмная и одна светлая текстура кожи растягиваются на все четыре тона палитры.
            var reference = dark ? new Color(0.54f, 0.35f, 0.24f) : new Color(0.91f, 0.73f, 0.56f);
            m.SetColor("_SkinTint", new Color(Mathf.Clamp(skinColor.r / reference.r, 0.75f, 1.3f), Mathf.Clamp(skinColor.g / reference.g, 0.75f, 1.3f),
                Mathf.Clamp(skinColor.b / reference.b, 0.75f, 1.3f), 1f));
            // Палитра игры яркая, как в мультфильме; для живой ткани чуть приглушаем.
            m.SetColor("_ShirtColor", Fabric(shirt));
            m.SetColor("_PantsColor", Fabric(pants));
            // Гардероб по номеру стиля: полоска или куртка на молнии, обувь тёмная, белая или коричневая.
            int look = style & 7;
            int pattern = look < 2 ? 1 : (look < 4 && longSleeve ? 2 : 0);
            var top = Fabric(shirt);
            m.SetFloat("_Pattern", pattern);
            m.SetColor("_PatternColor", pattern == 1
                ? (top.grayscale > 0.5f ? top * 0.5f : Color.Lerp(top, new Color(0.9f, 0.9f, 0.88f), 0.8f))
                : top * 0.45f);
            Color shoe;
            switch ((style >> 3) & 3)
            {
                case 1: shoe = new Color(0.82f, 0.82f, 0.80f); break;
                case 2: shoe = new Color(0.32f, 0.21f, 0.14f); break;
                default: shoe = new Color(0.12f, 0.11f, 0.10f); break;
            }
            m.SetColor("_ShoeColor", shoe);
            m.SetFloat("_LongSleeve", longSleeve ? 1f : 0f);
            materials[key] = m;
            return m;
        }

        static Color Fabric(Color c)
        {
            float g = c.grayscale;
            c = Color.Lerp(c, new Color(g, g, g), 0.12f) * 0.94f;
            c.a = 1f;
            return c;
        }

        public static Material Hair(bool female, Color color)
        {
            int set = female ? 2 : 1;
            var tex = Resources.Load<Texture2D>("People/Textures/Hair" + set);
            var n = Resources.Load<Texture2D>("People/Textures/Hair" + set + "_n");
            return Lit("hair_" + set + ColorUtility.ToHtmlStringRGB(color), tex, n, Color.Lerp(Color.white, color, 0.85f), 0.35f, 0.6f);
        }

        public static Material Eyes() => Lit("eyes", Resources.Load<Texture2D>("People/Textures/Eye"), null, Color.white, 0.8f, 0f);

        /// <summary>Клип по короткому имени, например Idle_Loop или Pistol_Shoot.</summary>
        public static AnimationClip Clip(string name)
        {
            if (clips == null)
            {
                clips = new Dictionary<string, AnimationClip>();
                foreach (var c in Resources.LoadAll<AnimationClip>("People/UAL"))
                {
                    if (c.name.StartsWith("__preview")) continue;
                    int bar = c.name.IndexOf('|');
                    clips[bar >= 0 ? c.name.Substring(bar + 1) : c.name] = c;
                }
            }
            clips.TryGetValue(name, out var clip);
            return clip;
        }

        /// <summary>Маска «голова и руки» по путям костей относительно корня тела (скелет у всех людей один).</summary>
        public static AvatarMask UpperBody(Transform bodyRoot)
        {
            if (upper != null) return upper;
            var paths = new List<string>();
            void Walk(Transform t)
            {
                paths.Add(PathOf(t, bodyRoot));
                foreach (Transform c in t) Walk(c);
            }
            foreach (var t in bodyRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == "clavicle_l" || t.name == "clavicle_r" || t.name == "neck_01") Walk(t);
            upper = new AvatarMask { transformCount = paths.Count };
            for (int i = 0; i < paths.Count; i++)
            {
                upper.SetTransformPath(i, paths[i]);
                upper.SetTransformActive(i, true);
            }
            return upper;
        }

        static string PathOf(Transform t, Transform root)
        {
            string p = t.name;
            for (var u = t.parent; u != null && u != root; u = u.parent) p = u.name + "/" + p;
            return p;
        }

        /// <summary>Кость по имени среди потомков (скелет Quaternius: Head, hand_r и т. д.).</summary>
        public static Transform Bone(Transform bodyRoot, string name)
        {
            foreach (var t in bodyRoot.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
