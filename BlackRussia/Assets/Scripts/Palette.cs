using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BlackRussia
{
    /// <summary>The single source of colours (see ART.md). Never use Color.* or default materials elsewhere.</summary>
    public static class Palette
    {
        public static readonly Color Asphalt = Hex("#59606E");
        public static readonly Color RoadMark = Hex("#E8D8A0");
        public static readonly Color Sidewalk = Hex("#A9AFB6");
        public static readonly Color Grass = Hex("#6A9A5B");
        public static readonly Color PanelBeige = Hex("#D2BFA0");
        public static readonly Color PanelBlue = Hex("#8FA3B8");
        public static readonly Color Brick = Hex("#B5654A");
        public static readonly Color Roof = Hex("#4A4F5C");
        public static readonly Color Jacket = Hex("#E0A248");
        public static readonly Color Skin = Hex("#F2D3B1");
        public static readonly Color Shadow = Hex("#2B2F3A");
        public static readonly Color Accent = Hex("#E8453C");
        public static readonly Color Sun = Hex("#FFE8C8");
        public static readonly Color SkyTop = Hex("#8FB4D9");
        public static readonly Color SkyHorizon = Hex("#E9D9C0");
        public static readonly Color Leaves = Hex("#4F8148");
        public static readonly Color Trunk = Hex("#6B4F3A");
        public static readonly Color CarBlue = Hex("#4F86C6");
        public static readonly Color CarYellow = Hex("#E7C14A");
        public static readonly Color CarWhite = Hex("#D9DCE0");
        public static readonly Color CarGreen = Hex("#5E9E6B");
        public static readonly Color Tyre = Hex("#1E2128");
        public static readonly Color Glass = Hex("#2F3A4E");
        public static readonly Color Light = Hex("#FFF2C4");
        public static readonly Color PoliceBlue = Hex("#3B6FD4");
        public static readonly Color SirenRed = Hex("#FF2D2D");
        public static readonly Color SirenBlue = Hex("#2F7BFF");
        // Car parts: tinted glass, black plastic trim, chrome, rims and number plates.
        public static readonly Color TintedGlass = Hex("#1C2633");
        public static readonly Color TrimPlastic = Hex("#1E2228");
        public static readonly Color Chrome = Hex("#C9CED6");
        public static readonly Color RimMetal = Hex("#9AA1AB");
        public static readonly Color PlateWhite = Hex("#E9EBEE");
        // Pedestrian wardrobe: kept apart from the hero's amber jacket so the player stays easy to spot.
        public static readonly Color[] NpcCloth = { Hex("#C95A49"), Hex("#4F86C6"), Hex("#6FA37B"), Hex("#8E6BB0"), Hex("#D9C46B"), Hex("#4C5A78"), Hex("#5C6B8C"),
            Hex("#E6E3DA"), Hex("#2A2B30"), Hex("#6B7048"), Hex("#7A2E3A"), Hex("#3F8A8C"), Hex("#9AA0A6"), Hex("#2E3F66"), Hex("#B8B2A2") };
        public static readonly Color[] NpcPants = { Hex("#2B2F3A"), Hex("#3F4E6B"), Hex("#5A4A3A"), Hex("#6B7280"), Hex("#3B5B8C"), Hex("#25324A"), Hex("#8A7A58"), Hex("#1E1F24") };
        public static readonly Color[] NpcHair = { Hex("#2B2F3A"), Hex("#5A3E2B"), Hex("#C7A15A"), Hex("#8A8F98"), Hex("#1F1B19"), Hex("#3E2A1F"), Hex("#7A4A2A"), Hex("#A0522D") };
        // Gangs: Grove, Ballas, Vagos; neutral districts are grey. Used by the map, flags and gang members.
        public static readonly Color[] GangColor = { Hex("#4FA36B"), Hex("#9B59C9"), Hex("#E7B83A") };
        public static readonly Color GangNeutral = Hex("#8A8F98");
        public static readonly Color[] NpcSkin = { Hex("#F2D3B1"), Hex("#E8B98F"), Hex("#B98560"), Hex("#8A5A3C") };

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }

        static readonly Dictionary<Color, Material> cache = new Dictionary<Color, Material>();

        /// <summary>A flat, non-shiny URP Lit material in the given palette colour (shared per colour).</summary>
        public static Material Mat(Color color, float emission = 0f)
        {
            var key = emission > 0f ? new Color(color.r, color.g, color.b, 0.5f) : color;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            // Образцы лежат в Resources: так шейдер URP/Lit и его варианты попадают в сборку.
            // Материал, созданный только из кода, в APK становится розовым (варианты вырезаются).
            m = NewLit(emission > 0f);
            m.name = "Palette_" + ColorUtility.ToHtmlStringRGB(color);
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0f);
            m.SetFloat("_Metallic", 0f);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
            }
            cache[key] = m;
            return m;
        }

        static readonly Dictionary<string, Material> surfaces = new Dictionary<string, Material>();

        /// <summary>
        /// A PBR surface for car parts and other glossy things: metal and smoothness set, cached by key.
        /// Emission above 0 makes it glow (lights, sirens).
        /// </summary>
        public static Material Surface(string key, Color color, float metallic, float smoothness, float emission = 0f)
        {
            if (surfaces.TryGetValue(key, out var m) && m != null) return m;
            m = NewLit(emission > 0f);
            m.name = "Surface_" + key;
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            if (emission > 0f)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", color * emission);
            }
            surfaces[key] = m;
            return m;
        }

        /// <summary>URP Lit, cloned from the sample in Resources (see Mat for why it is not created from code alone).</summary>
        static Material NewLit(bool emissive)
        {
            var template = Resources.Load<Material>(emissive ? "Palette/BaseLitEmissive" : "Palette/BaseLit");
            if (template != null) return new Material(template);
            return new Material(GraphicsSettings.currentRenderPipeline != null
                ? GraphicsSettings.currentRenderPipeline.defaultMaterial.shader
                : Shader.Find("Universal Render Pipeline/Lit"));
        }
    }
}
