using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace BlackRussia
{
    /// <summary>
    /// Человек на теле Universal Base Characters: одежда нарисована в текстуре, волосы насажены на голову,
    /// походка идёт из клипов Universal Animation Library (ожидание, шаг, бег, спринт) через PlayableGraph.
    /// SetAim накладывает на верх тела позу с пистолетом (маска рук и корпуса), ноги продолжают идти.
    /// </summary>
    public class Humanoid
    {
        /// <summary>Облики прохожих и NPC: первая буква — пол, последняя — волосы и размер.</summary>
        public static readonly string[] CitizenModels =
        {
            "male-a", "male-b", "male-c", "male-d", "male-e", "male-f", "male-g",
            "female-a", "female-b", "female-c", "female-d", "female-e", "female-f",
        };

        public Transform Root;   // the whole body; Pedestrian tips it over when knocked down

        Animator anim;
        PlayableGraph graph;
        AnimationMixerPlayable loco;
        AnimationLayerMixerPlayable layers;
        AnimationClipPlayable idle, walk, jog, sprint, aimClip, shootClip;
        Transform rightHand;
        Transform pelvis;
        Transform[] armUp = new Transform[2], armLow = new Transform[2], armEnd = new Transform[2], legUp = new Transform[2], legLow = new Transform[2];
        Transform[] fingersL, fingersR;
        Quaternion[] fingerBindL, fingerBindR;
        Renderer bodyRenderer;
        float aimTarget, aimAmount, shootUntil;
        readonly float[] w = new float[4];
        bool graphReady;

        /// <summary>0 with the arms at the sides, 1 with the pistol up.</summary>
        public float AimAmount => aimAmount;
        public Transform RightHand => rightHand;
        /// <summary>Правая кисть занята (пистолет): пальцы остаются сжатыми.</summary>
        public bool RightHandBusy;

        public static Humanoid Build(Transform parent, Color jacket, Color pants, Color hair, Color skin, string model = null)
        {
            if (string.IsNullOrEmpty(model)) model = "male-a";
            bool female = model.StartsWith("female");
            int seed = model.GetHashCode() & 0x7fffffff;
            var h = new Humanoid { Root = new GameObject("Visual").transform };
            h.Root.SetParent(parent, false);

            var prefab = People.Prefab(female);
            if (prefab == null) return h;
            var body = Object.Instantiate(prefab, h.Root);
            body.name = "Body";
            body.transform.localPosition = Vector3.zero;
            body.transform.localRotation = Quaternion.identity;
            // Супергеройские пропорции поджимаем до обычных людей.
            float height = female ? 0.93f : 0.90f;
            float girth = female ? 0.93f : 0.95f;
            height *= 0.96f + (seed % 9) * 0.01f;
            girth *= 0.97f + ((seed >> 4) % 7) * 0.01f;
            body.transform.localScale = new Vector3(girth, height, girth);

            h.anim = body.GetComponent<Animator>();
            if (h.anim == null) h.anim = body.AddComponent<Animator>();
            h.anim.runtimeAnimatorController = null;
            h.anim.applyRootMotion = false;
            h.anim.cullingMode = AnimatorCullingMode.CullCompletely;

            bool longSleeve = (seed % 2) == 0 || jacket.grayscale < 0.2f;
            // Одним «стилем» считаем сочетание облика и цветов: одинаково одетых людей в толпе мало.
            int style = (seed * 31 + Mathf.RoundToInt(jacket.r * 255f) * 7 + Mathf.RoundToInt(jacket.g * 255f) * 13 + Mathf.RoundToInt(pants.b * 255f) * 17 + Mathf.RoundToInt(hair.g * 255f) * 3) & 0x7fffffff;
            if (skin == Palette.Skin) skin = Palette.NpcSkin[(seed >> 3) % 3];   // вызывающие часто передают одну светлую кожу
            var bodyMat = People.Body(female, skin, jacket, pants, longSleeve, style);
            var hairMat = People.Hair(female, hair);
            var tailored = Resources.Load<Mesh>("People/" + (female ? "Female" : "Male") + "_Body");
            foreach (var smr in body.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.updateWhenOffscreen = false;
                smr.quality = SkinQuality.Bone2;
                if (smr.name.StartsWith("Super"))
                {
                    // Сетка для обычных людей (тоньше конечности, гладкий торс), а не супергеройская из пакета.
                    if (tailored != null) smr.sharedMesh = tailored;
                    smr.sharedMaterial = bodyMat; h.bodyRenderer = smr;
                }
                else if (smr.name.StartsWith("Eyebrow")) smr.sharedMaterial = hairMat;
                else if (smr.name.StartsWith("Eye")) smr.sharedMaterial = People.Eyes();
            }

            // Волосы: статичная модель в системе координат героя; пока тело в исходной позе, цепляем её к кости головы.
            var head = People.Bone(body.transform, "Head");
            var styles = female ? People.FemaleHair : People.MaleHair;
            if (head != null)
                foreach (var part in styles[(style >> 6) % styles.Length].Split('+'))
                {
                    var hairPrefab = Resources.Load<GameObject>("People/Hair/" + part);
                    if (hairPrefab == null) continue;
                    var hg = Object.Instantiate(hairPrefab, body.transform);
                    // Часть причёсок (пучки, женская стрижка) экспортирована в сантиметрах: у корня масштаб 0,01 и поворот на 90°.
                    // Их собственный масштаб и поворот надо сохранить, иначе голова получит 30-метровую шапку.
                    hg.transform.localPosition = Vector3.zero;
                    hg.transform.localRotation = hairPrefab.transform.localRotation;
                    hg.transform.localScale = hairPrefab.transform.localScale;
                    hg.transform.SetParent(head, true);
                    // Короткая стрижка лежит вплотную к черепу и «тонет» в нём (z-конфликт): чуть увеличиваем её вокруг головы.
                    if (part.Contains("Buzzed") || part.Contains("Beard"))
                    {
                        hg.transform.localPosition *= 1.035f;
                        hg.transform.localScale *= 1.035f;
                    }
                    foreach (var r in hg.GetComponentsInChildren<Renderer>()) r.sharedMaterial = hairMat;
                }
            h.rightHand = People.Bone(body.transform, "hand_r");
            h.pelvis = People.Bone(body.transform, "pelvis");
            CacheFingers(body.transform, "_l", out h.fingersL, out h.fingerBindL);
            CacheFingers(body.transform, "_r", out h.fingersR, out h.fingerBindR);
            for (int side = 0; side < 2; side++)
            {
                string sx = side == 0 ? "_l" : "_r";
                h.armUp[side] = People.Bone(body.transform, "upperarm" + sx);
                h.armLow[side] = People.Bone(body.transform, "lowerarm" + sx);
                h.armEnd[side] = People.Bone(body.transform, "hand" + sx);
                h.legUp[side] = People.Bone(body.transform, "thigh" + sx);
                h.legLow[side] = People.Bone(body.transform, "calf" + sx);
            }
            h.BuildGraph(body.transform);
            var host = h.Root.gameObject.AddComponent<HumanoidHost>();
            host.Owner = h;
            return h;
        }

        /// <summary>Кости пальцев и их позы покоя (в позе Т пальцы прямые): к ним руки возвращаются из кулака.</summary>
        static void CacheFingers(Transform bodyRoot, string side, out Transform[] bones, out Quaternion[] bind)
        {
            var list = new System.Collections.Generic.List<Transform>();
            foreach (var t in bodyRoot.GetComponentsInChildren<Transform>(true))
                if (t.name.EndsWith(side) && (t.name.StartsWith("index_0") || t.name.StartsWith("middle_0") || t.name.StartsWith("ring_0")
                    || t.name.StartsWith("pinky_0") || t.name.StartsWith("thumb_0")) && !t.name.Contains("leaf")) list.Add(t);
            bones = list.ToArray();
            bind = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) bind[i] = bones[i].localRotation;
        }

        static void OpenHand(Transform[] bones, Quaternion[] bind, float amount)
        {
            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = Quaternion.Slerp(bones[i].localRotation, bind[i], amount);
        }

        void BuildGraph(Transform bodyRoot)
        {
            var cIdle = People.Clip("Idle_Loop");
            var cWalk = People.Clip("Walk_Loop");
            var cJog = People.Clip("Jog_Fwd_Loop");
            var cSprint = People.Clip("Sprint_Loop");
            var cAim = People.Clip("Pistol_Idle_Loop");
            var cShoot = People.Clip("Pistol_Shoot");
            if (cIdle == null || cWalk == null) return;

            graph = PlayableGraph.Create("Human");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Out", anim);
            idle = AnimationClipPlayable.Create(graph, cIdle);
            walk = AnimationClipPlayable.Create(graph, cWalk);
            jog = AnimationClipPlayable.Create(graph, cJog != null ? cJog : cWalk);
            sprint = AnimationClipPlayable.Create(graph, cSprint != null ? cSprint : (cJog != null ? cJog : cWalk));
            loco = AnimationMixerPlayable.Create(graph, 4);
            graph.Connect(idle, 0, loco, 0);
            graph.Connect(walk, 0, loco, 1);
            graph.Connect(jog, 0, loco, 2);
            graph.Connect(sprint, 0, loco, 3);
            loco.SetInputWeight(0, 1f);
            layers = AnimationLayerMixerPlayable.Create(graph, 3);
            graph.Connect(loco, 0, layers, 0);
            layers.SetInputWeight(0, 1f);
            if (cAim != null)
            {
                aimClip = AnimationClipPlayable.Create(graph, cAim);
                graph.Connect(aimClip, 0, layers, 1);
                layers.SetLayerMaskFromAvatarMask(1, People.UpperBody(bodyRoot));
                layers.SetInputWeight(1, 0f);
            }
            if (cShoot != null)
            {
                shootClip = AnimationClipPlayable.Create(graph, cShoot);
                shootClip.SetDuration(cShoot.length);
                graph.Connect(shootClip, 0, layers, 2);
                layers.SetLayerMaskFromAvatarMask(2, People.UpperBody(bodyRoot));
                layers.SetInputWeight(2, 0f);
            }
            // Каждому человеку своя фаза, чтобы толпа не качалась в такт.
            idle.SetTime(Random.value * cIdle.length);
            walk.SetTime(Random.value * cWalk.length);
            jog.SetTime(Random.value * (cJog != null ? cJog.length : 1f));
            sprint.SetTime(Random.value * (cSprint != null ? cSprint.length : 1f));
            output.SetSourcePlayable(layers);
            graph.Play();
            graph.Evaluate(0f);
            graphReady = true;
        }

        public void Dispose()
        {
            if (graphReady && graph.IsValid()) graph.Destroy();
            graphReady = false;
        }

        /// <summary>Raise both arms to hold the pistol (true) or let them go back to walking (false).</summary>
        public void SetAim(bool on) => aimTarget = on ? 1f : 0f;

        /// <summary>Короткая отдача при выстреле: поверх позы с пистолетом проигрывается клип выстрела.</summary>
        public void Shoot()
        {
            if (!graphReady || !shootClip.IsValid()) return;
            shootClip.SetTime(0.0);
            shootUntil = Time.time + 0.35f;
        }

        /// <summary>Шаг и бег по скорости (maxSpeed — предел этого героя); на месте человек стоит и дышит.</summary>
        public void Animate(float speed, float maxSpeed)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.1f);
            aimAmount = Mathf.MoveTowards(aimAmount, aimTarget, Mathf.Max(dt, 0.02f) * 4f);
            if (!graphReady) return;
            // Тело вне кадра не анимируем: на телефоне это главная экономия.
            if (bodyRenderer != null && !bodyRenderer.isVisible) return;

            // Вес клипов: стоим → идём → трусим → спринт.
            float t0 = Mathf.Clamp01(speed / 1.2f);
            float tJog = Mathf.Clamp01((speed - 2.6f) / 1.6f);
            float tSprint = Mathf.Clamp01((speed - 5.5f) / 2f);
            float wIdle = 1f - t0;
            float wWalk = t0 * (1f - tJog);
            float wJog = t0 * tJog * (1f - tSprint);
            float wSprint = t0 * tJog * tSprint;
            float k = 1f - Mathf.Exp(-12f * Mathf.Max(dt, 0.02f));
            w[0] = Mathf.Lerp(w[0], wIdle, k); w[1] = Mathf.Lerp(w[1], wWalk, k);
            w[2] = Mathf.Lerp(w[2], wJog, k); w[3] = Mathf.Lerp(w[3], wSprint, k);
            for (int i = 0; i < 4; i++) loco.SetInputWeight(i, w[i]);
            walk.SetSpeed(Mathf.Clamp(speed / 1.5f, 0.6f, 1.7f));
            jog.SetSpeed(Mathf.Clamp(speed / 4f, 0.7f, 1.5f));
            sprint.SetSpeed(Mathf.Clamp(speed / 7f, 0.8f, 1.4f));

            if (aimClip.IsValid()) layers.SetInputWeight(1, aimAmount);
            if (shootClip.IsValid()) layers.SetInputWeight(2, Time.time < shootUntil ? 1f : 0f);
            graph.Evaluate(dt);
            // В покое клип Idle_Loop — боевая стойка: руки с кулаками, ноги широко. Для прохожего опускаем руки и сводим ноги.
            Relax(w[0] * (1f - aimAmount));
            // Кисти: клипы сжимают кулаки, живой человек держит пальцы расслабленно (наполовину разогнутыми).
            float open = 0.55f * (1f - aimAmount);
            if (fingersL != null) OpenHand(fingersL, fingerBindL, open);
            if (fingersR != null && !RightHandBusy) OpenHand(fingersR, fingerBindR, open);
        }

        /// <summary>Поворачивает руки и бёдра к вертикали в мировых осях, поэтому оси костей знать не нужно. k — вес покоя 0..1.</summary>
        void Relax(float k)
        {
            if (k < 0.02f || pelvis == null) return;
            var down = -Root.up;
            var fwd = Root.forward;
            for (int side = 0; side < 2; side++)
            {
                var up = armUp[side]; var low = armLow[side]; var end = armEnd[side];
                if (up != null && low != null && end != null)
                {
                    var outward = Vector3.ProjectOnPlane(up.position - pelvis.position, Root.up).normalized;
                    Aim(up, low.position - up.position, (down + outward * 0.10f).normalized, 0.70f * k);
                    Aim(low, end.position - low.position, (down + fwd * 0.12f).normalized, 0.65f * k);
                }
                var th = legUp[side]; var ca = legLow[side];
                if (th != null && ca != null)
                    Aim(th, ca.position - th.position, down, 0.55f * k);
            }
        }

        static void Aim(Transform bone, Vector3 current, Vector3 target, float amount)
        {
            if (current.sqrMagnitude < 1e-8f) return;
            var to = Vector3.Slerp(current.normalized, target, amount);
            bone.rotation = Quaternion.FromToRotation(current, to) * bone.rotation;
        }
    }

    /// <summary>Освобождает граф анимации вместе с телом.</summary>
    public class HumanoidHost : MonoBehaviour
    {
        public Humanoid Owner;
        void OnDestroy() { Owner?.Dispose(); }
    }
}
