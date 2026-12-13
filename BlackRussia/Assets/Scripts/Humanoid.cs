using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// A person on a procedural skinned body (HumanBuilder). Walks and runs with a stride: the knees bend in the swing,
    /// the hips drop so the lower leg stays on the ground, the arms swing against the legs. At rest the chest breathes.
    /// SetAim raises both arms to hold a pistol.
    /// </summary>
    public class Humanoid
    {
        /// <summary>Looks for passers-by and NPCs (see HumanBuilder presets).</summary>
        public static readonly string[] CitizenModels =
        {
            "male-a", "male-b", "male-c", "male-d", "male-e", "male-f", "male-g",
            "female-a", "female-b", "female-c", "female-d", "female-e", "female-f",
        };

        public Transform Root;   // the whole body; Pedestrian tips it over when knocked down

        HumanBuilder.Model model;
        Transform[] bones;
        float phase, breathOffset, aimTarget, aimAmount;

        /// <summary>0 with the arms at the sides, 1 with the pistol up.</summary>
        public float AimAmount => aimAmount;
        public Transform RightHand => bones[(int)HumanBuilder.Bone.HandR];

        public static Humanoid Build(Transform parent, Color jacket, Color pants, Color hair, Color skin, string model = null)
        {
            var m = HumanBuilder.Get(model);
            var h = new Humanoid { Root = new GameObject("Visual").transform, model = m, breathOffset = Random.value * 6.28f };
            h.Root.SetParent(parent, false);

            // Bones at their rest places, each one under its parent.
            h.bones = new Transform[(int)HumanBuilder.Bone.Count];
            for (int i = 0; i < h.bones.Length; i++)
            {
                int p = HumanBuilder.Parent[i];
                var bone = new GameObject(((HumanBuilder.Bone)i).ToString()).transform;
                bone.SetParent(p < 0 ? h.Root : h.bones[p], false);
                bone.localPosition = m.Rest[i] - (p < 0 ? Vector3.zero : m.Rest[p]);
                h.bones[i] = bone;
            }

            var body = new GameObject("Body").transform;
            body.SetParent(h.Root, false);
            var smr = body.gameObject.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = m.Mesh;
            smr.bones = h.bones;
            smr.rootBone = h.bones[0];
            smr.sharedMaterials = Materials(jacket, pants, hair, skin);
            smr.quality = SkinQuality.Bone2;
            smr.updateWhenOffscreen = false;
            smr.localBounds = new Bounds(new Vector3(0f, m.Height * 0.5f, 0f), new Vector3(1.3f, m.Height * 1.4f, 1.3f));
            return h;
        }

        static Material[] Materials(Color jacket, Color pants, Color hair, Color skin)
        {
            var mats = new Material[(int)HumanBuilder.Mat.Count];
            mats[(int)HumanBuilder.Mat.Skin] = Palette.Surface("skin_" + Hex(skin), skin, 0f, 0.35f);
            mats[(int)HumanBuilder.Mat.Cloth] = Palette.Surface("cloth_" + Hex(jacket), jacket, 0f, 0.5f);
            mats[(int)HumanBuilder.Mat.Pants] = Palette.Surface("pants_" + Hex(pants), pants, 0f, 0.55f);
            mats[(int)HumanBuilder.Mat.Hair] = Palette.Surface("hair_" + Hex(hair), hair, 0f, 0.3f);
            mats[(int)HumanBuilder.Mat.Shoes] = Palette.Surface("shoes", new Color(0.12f, 0.10f, 0.09f), 0f, 0.45f);
            return mats;
        }

        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        /// <summary>Raise both arms to hold the pistol (true) or let them go back to walking (false).</summary>
        public void SetAim(bool on) => aimTarget = on ? 1f : 0f;

        /// <summary>Walk cycle scaled by speed (maxSpeed is the top speed of this character); at rest the body breathes.</summary>
        public void Animate(float speed, float maxSpeed)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            float blend = 1f - Mathf.Exp(-14f * Mathf.Max(dt, 0.02f));   // smooth into each new pose
            float run = Mathf.InverseLerp(0.6f * maxSpeed, maxSpeed, speed);
            float gait = Mathf.Clamp01(speed / 0.5f);                   // 0 standing, 1 walking or running

            phase += dt * speed * Mathf.Lerp(4.2f, 1.3f, run);          // radians per metre walked
            float p = phase;
            float amp = Mathf.Lerp(0.42f, 0.8f, run) * gait;            // thigh swing, radians
            float knee = Mathf.Lerp(0.5f, 1.3f, run) * gait;            // knee bend during the swing
            float thL = amp * Mathf.Sin(p), thR = -thL;
            float kL = knee * Mathf.Max(0f, Mathf.Cos(p + 0.6f));
            float kR = knee * Mathf.Max(0f, Mathf.Cos(p + Mathf.PI + 0.6f));

            // The hips drop so that the leg reaching furthest down stays on the ground.
            float hip = Mathf.Max(Drop(thL, kL), Drop(thR, kR)) + model.AnkleHeight;
            float lean = 0.10f * run * gait + 0.015f * Mathf.Sin(Time.time * 2.2f + breathOffset);
            float yaw = 6f * gait * Mathf.Sin(p);                        // hips turn with the stride, degrees
            float elbow = 0.15f + Mathf.Lerp(0.1f, 1.1f, run) * gait;   // forearm bend, radians
            float armSwing = 0.8f * gait;

            var hips = bones[(int)HumanBuilder.Bone.Hips];
            hips.localRotation = Quaternion.Slerp(hips.localRotation, Quaternion.Euler(0f, yaw, 0f), blend);
            hips.localPosition = Vector3.Lerp(hips.localPosition, new Vector3(0f, hip, 0f), blend);
            Turn(HumanBuilder.Bone.Chest, Quaternion.Euler(Deg(lean), -yaw * 0.6f, 0f), blend);
            Turn(HumanBuilder.Bone.Head, Quaternion.Euler(-Deg(lean) * 0.6f, -yaw * 0.4f, 0f), blend);

            Turn(HumanBuilder.Bone.ThighL, Quaternion.Euler(Deg(-thL), 0f, 0f), blend);
            Turn(HumanBuilder.Bone.ThighR, Quaternion.Euler(Deg(-thR), 0f, 0f), blend);
            Turn(HumanBuilder.Bone.ShinL, Quaternion.Euler(Deg(kL), 0f, 0f), blend);
            Turn(HumanBuilder.Bone.ShinR, Quaternion.Euler(Deg(kR), 0f, 0f), blend);
            // The foot keeps flat: it takes back the shin's angle.
            Turn(HumanBuilder.Bone.FootL, Quaternion.Euler(Deg(thL - kL), 0f, 0f), blend);
            Turn(HumanBuilder.Bone.FootR, Quaternion.Euler(Deg(thR - kR), 0f, 0f), blend);

            aimAmount = Mathf.MoveTowards(aimAmount, aimTarget, Mathf.Max(dt, 0.02f) * 3f);
            Turn(HumanBuilder.Bone.ArmUL, Quaternion.Slerp(Quaternion.Euler(Deg(armSwing * thL), 0f, 0f),
                Quaternion.Euler(-80f, 0f, 12f), aimAmount), blend);
            Turn(HumanBuilder.Bone.ArmUR, Quaternion.Slerp(Quaternion.Euler(Deg(armSwing * thR), 0f, 0f),
                Quaternion.Euler(-85f, 0f, -10f), aimAmount), blend);
            Turn(HumanBuilder.Bone.ArmFL, Quaternion.Slerp(Quaternion.Euler(-Deg(elbow), 0f, 0f),
                Quaternion.Euler(-35f, 0f, 0f), aimAmount), blend);
            Turn(HumanBuilder.Bone.ArmFR, Quaternion.Slerp(Quaternion.Euler(-Deg(elbow), 0f, 0f),
                Quaternion.Euler(-8f, 0f, 0f), aimAmount), blend);
        }

        /// <summary>Height of the hip above a foot whose thigh is at angle th and whose knee bends by kn.</summary>
        float Drop(float th, float kn) => model.ThighLen * Mathf.Cos(th) + model.ShinLen * Mathf.Cos(th - kn);

        void Turn(HumanBuilder.Bone bone, Quaternion target, float blend)
        {
            var t = bones[(int)bone];
            t.localRotation = Quaternion.Slerp(t.localRotation, target, blend);
        }

        static float Deg(float rad) => rad * Mathf.Rad2Deg;
    }
}
