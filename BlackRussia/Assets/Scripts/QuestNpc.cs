using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>A named person who stands on the sidewalk and hands out one quest. A yellow diamond floats over them while the quest is on offer.</summary>
    public class QuestNpc : MonoBehaviour
    {
        public static readonly List<QuestNpc> All = new List<QuestNpc>();
        public static Transform Watcher;

        public string Title;
        public string QuestId;
        Humanoid human;
        Transform diamond, label;

        public static QuestNpc Create(string title, string questId, Vector3 pos, float yaw, Color jacket, Color hair, string model = null)
        {
            var go = new GameObject("Npc " + title);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            var npc = go.AddComponent<QuestNpc>();
            npc.Title = title;
            npc.QuestId = questId;
            npc.human = Humanoid.Build(go.transform, jacket, Palette.NpcPants[1], hair, Palette.Skin, model);

            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var lab = new GameObject("Name");
            lab.transform.SetParent(go.transform, false);
            lab.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var tm = lab.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = title;
            tm.fontSize = 64;
            tm.characterSize = 0.06f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            lab.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            npc.label = lab.transform;

            var d = GameObject.CreatePrimitive(PrimitiveType.Cube);
            d.name = "QuestMark";
            Destroy(d.GetComponent<Collider>());
            d.GetComponent<Renderer>().sharedMaterial = Palette.Mat(Palette.CarYellow, 1.6f);
            d.transform.SetParent(go.transform, false);
            d.transform.localScale = Vector3.one * 0.38f;
            npc.diamond = d.transform;
            return npc;
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        void Update()
        {
            human.Animate(0f, 1f);

            // Turn to the hero when they come close.
            if (Watcher != null)
            {
                var d = Watcher.position - transform.position; d.y = 0f;
                if (d.sqrMagnitude < 10f * 10f && d.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 200f * Time.deltaTime);
            }

            bool offer = QuestSystem.Instance != null && QuestSystem.Instance.IsAvailable(QuestId);
            if (diamond.gameObject.activeSelf != offer) diamond.gameObject.SetActive(offer);
            if (offer)
            {
                diamond.localPosition = new Vector3(0f, 2.85f + Mathf.Sin(Time.time * 2.5f) * 0.08f, 0f);
                diamond.rotation = Quaternion.Euler(35f, Time.time * 90f, 45f);
            }

            var cam = Camera.main;
            if (cam != null) label.rotation = cam.transform.rotation;
        }
    }
}
