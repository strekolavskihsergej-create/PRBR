using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    public enum PlaceStyle { Booth, Person, Flag }

    /// <summary>
    /// A service point on a sidewalk corner: job centre, ATM, shop, gang leader, territory flag.
    /// The hero walks up, the action button shows <see cref="Prompt"/>, and pressing it runs <see cref="Use"/>.
    /// </summary>
    public class Place : MonoBehaviour
    {
        public static readonly List<Place> All = new List<Place>();

        public string Title, Prompt, MapTag;
        public Color Tint;
        public System.Action Use;
        public float Reach = 3.2f;
        Transform label;
        Humanoid human;
        Renderer tintRenderer, ringRenderer;

        public static Place Create(string title, string prompt, string mapTag, Vector3 pos, float yaw, Color tint, System.Action use,
            PlaceStyle style = PlaceStyle.Booth, string npcModel = null)
        {
            var go = new GameObject("Place " + title);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var p = go.AddComponent<Place>();
            p.Title = title; p.Prompt = prompt; p.MapTag = mapTag; p.Tint = tint; p.Use = use;
            float labelY;

            switch (style)
            {
                case PlaceStyle.Person:
                    p.human = Humanoid.Build(go.transform, tint, Palette.NpcPants[0], Palette.NpcHair[0], Palette.Skin, npcModel);
                    p.tintRenderer = Part(go.transform, "Mark", new Vector3(0f, 2.9f, 0f), Vector3.one * 0.38f, tint, 1.4f, false);
                    p.ringRenderer = Part(go.transform, "Ring", new Vector3(0f, 0.02f, 0f), new Vector3(2.2f, 0.04f, 2.2f), tint, 0.6f, false);
                    labelY = 2.5f;
                    break;
                case PlaceStyle.Flag:
                    Part(go.transform, "Pole", new Vector3(0f, 2.2f, 0f), new Vector3(0.14f, 4.4f, 0.14f), Palette.Shadow, 0f, true);
                    p.tintRenderer = Part(go.transform, "Banner", new Vector3(0.75f, 3.7f, 0f), new Vector3(1.4f, 0.9f, 0.06f), tint, 0.5f, false);
                    p.ringRenderer = Part(go.transform, "Ring", new Vector3(0f, 0.02f, 0f), new Vector3(2.6f, 0.04f, 2.6f), tint, 0.6f, false);
                    labelY = 5.0f;
                    break;
                default:
                    Part(go.transform, "Base", new Vector3(0f, 0.8f, 0f), new Vector3(0.9f, 1.6f, 0.9f), tint, 0f, true);
                    Part(go.transform, "Sign", new Vector3(0f, 1.95f, 0f), new Vector3(1.3f, 0.5f, 0.2f), Palette.Light, 1.4f, false);
                    p.ringRenderer = Part(go.transform, "Ring", new Vector3(0f, 0.02f, 0f), new Vector3(2.4f, 0.04f, 2.4f), tint, 0.6f, false);
                    labelY = 2.7f;
                    break;
            }

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var lab = new GameObject("Name");
            lab.transform.SetParent(go.transform, false);
            lab.transform.localPosition = new Vector3(0f, labelY, 0f);
            var tm = lab.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = title;
            tm.fontSize = 64;
            tm.characterSize = 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            lab.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            p.label = lab.transform;
            return p;
        }

        static Renderer Part(Transform parent, string name, Vector3 localPos, Vector3 scale, Color color, float emission, bool collider)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = name;
            if (!collider) Destroy(c.GetComponent<Collider>());
            var r = c.GetComponent<Renderer>();
            r.sharedMaterial = Palette.Mat(color, emission);
            c.transform.SetParent(parent, false);
            c.transform.localPosition = localPos;
            c.transform.localScale = scale;
            return r;
        }

        /// <summary>Recolours the banner, marker and ground ring (a territory changing hands).</summary>
        public void SetTint(Color color, string title = null)
        {
            Tint = color;
            if (tintRenderer != null) tintRenderer.sharedMaterial = Palette.Mat(color, 0.8f);
            if (ringRenderer != null) ringRenderer.sharedMaterial = Palette.Mat(color, 0.6f);
            if (title != null)
            {
                Title = title;
                label.GetComponent<TextMesh>().text = title;
            }
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            if (human != null)
            {
                human.Animate(0f, 1f);
                if (QuestNpc.Watcher != null)
                {
                    var d = QuestNpc.Watcher.position - transform.position; d.y = 0f;
                    if (d.sqrMagnitude < 10f * 10f && d.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 200f * Time.deltaTime);
                }
            }
            var cam = Camera.main;
            if (cam != null) label.rotation = cam.transform.rotation;
        }
    }
}
