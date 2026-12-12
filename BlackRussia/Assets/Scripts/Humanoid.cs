using UnityEngine;

namespace BlackRussia
{
    /// <summary>A low-poly person built from cubes. Limbs hang from hip/shoulder pivots so they swing like limbs, not like spinning bars.</summary>
    public class Humanoid
    {
        public Transform Root;
        Transform torso, legL, legR, armL, armR;
        float phase;

        /// <summary>Модели Kenney Mini Characters (CC0) для прохожих.</summary>
        public static readonly string[] CitizenModels =
        {
            "character-male-a", "character-male-b", "character-male-c", "character-male-d", "character-male-e", "character-male-f", "character-male-g",
            "character-female-a", "character-female-b", "character-female-c", "character-female-d", "character-female-e", "character-female-f",
        };

        // Модель 0,67 м ростом, по масштабу города нужен человек около 1,8 м.
        const float ModelScale = 2.7f;
        Animator anim;

        public static Humanoid Build(Transform parent, Color jacket, Color pants, Color hair, Color skin, string model = null)
        {
            var h = new Humanoid { Root = new GameObject("Visual").transform };
            h.Root.SetParent(parent, false);

            if (model != null)
            {
                var prefab = Resources.Load<GameObject>("Kenney/Characters/" + model);
                var ctrl = Resources.Load<RuntimeAnimatorController>("Kenney/Characters/CharacterAnimator");
                if (prefab != null && ctrl != null)
                {
                    var m = Object.Instantiate(prefab, h.Root);
                    m.name = "Model";
                    m.transform.localPosition = Vector3.zero;
                    m.transform.localScale = Vector3.one * ModelScale;
                    foreach (var c in m.GetComponentsInChildren<Collider>()) Object.Destroy(c);
                    if (!m.TryGetComponent(out h.anim)) h.anim = m.AddComponent<Animator>();
                    h.anim.runtimeAnimatorController = ctrl;
                    h.anim.applyRootMotion = false;
                    h.anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
                    return h;
                }
            }

            h.torso = Part(h.Root, "Torso", new Vector3(0, 1.1f, 0), new Vector3(0.62f, 0.7f, 0.36f), jacket);
            Part(h.Root, "Head", new Vector3(0, 1.67f, 0), new Vector3(0.38f, 0.38f, 0.38f), skin).localRotation = Quaternion.Euler(0, 45f, 0);
            Part(h.Root, "Hair", new Vector3(0, 1.88f, -0.02f), new Vector3(0.42f, 0.14f, 0.42f), hair).localRotation = Quaternion.Euler(0, 45f, 0);
            h.legL = Limb(h.Root, "LegL", new Vector3(-0.16f, 0.8f, 0), new Vector3(0.22f, 0.8f, 0.24f), pants);
            h.legR = Limb(h.Root, "LegR", new Vector3(0.16f, 0.8f, 0), new Vector3(0.22f, 0.8f, 0.24f), pants);
            h.armL = Limb(h.Root, "ArmL", new Vector3(-0.42f, 1.43f, 0), new Vector3(0.16f, 0.62f, 0.2f), jacket);
            h.armR = Limb(h.Root, "ArmR", new Vector3(0.42f, 1.43f, 0), new Vector3(0.16f, 0.62f, 0.2f), jacket);
            return h;
        }

        static Transform Limb(Transform parent, string name, Vector3 pivotPos, Vector3 size, Color color)
        {
            var pivot = new GameObject(name + "Pivot").transform;
            pivot.SetParent(parent, false);
            pivot.localPosition = pivotPos;
            Part(pivot, name, new Vector3(0, -size.y * 0.5f, 0), size, color);
            return pivot;
        }

        static Transform Part(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            return go.transform;
        }

        /// <summary>Walk cycle scaled by speed; at rest the body breathes so nobody reads as a statue.</summary>
        public void Animate(float speed, float maxSpeed)
        {
            if (anim != null)
            {
                anim.SetFloat("Speed", speed, 0.1f, Time.deltaTime);
                return;
            }
            if (speed > 0.2f)
            {
                phase += Time.deltaTime * speed * 1.9f;
                float swing = Mathf.Sin(phase) * Mathf.Clamp(speed / maxSpeed, 0.35f, 1f) * 42f;
                legL.localRotation = Quaternion.Euler(swing, 0, 0);
                legR.localRotation = Quaternion.Euler(-swing, 0, 0);
                armL.localRotation = Quaternion.Euler(-swing, 0, 0);
                armR.localRotation = Quaternion.Euler(swing, 0, 0);
                torso.localPosition = new Vector3(0, 1.1f + Mathf.Abs(Mathf.Sin(phase)) * 0.04f, 0);
            }
            else
            {
                legL.localRotation = legR.localRotation = armL.localRotation = armR.localRotation = Quaternion.identity;
                torso.localPosition = new Vector3(0, 1.1f + Mathf.Sin(Time.time * 3.8f) * 0.012f, 0);
            }
        }
    }
}
