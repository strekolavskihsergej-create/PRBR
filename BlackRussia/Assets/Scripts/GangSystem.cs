using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Gangs and turf (idea from the np-gangmap territory map and the gang factions of SP-RP). The city is 5×5 districts,
    /// each held by one of three gangs or by nobody. Join a gang at its leader, then capture districts by holding the flag:
    /// defenders chase the hero, the police take notice. Owned districts pay into the bank account; rival gangs keep
    /// grabbing neighbouring districts on their own, so the map keeps moving.
    /// </summary>
    public class GangSystem : MonoBehaviour
    {
        public static GangSystem Instance;
        public static bool Busy => Instance != null && Instance.capturing != null;

        public static readonly string[] GangName = { "Грув-стрит", "Баллас", "Вагос" };
        // Ряды с юга на север, внутри ряда с запада на восток: индекс = (ряд + 2) · 5 + (столбец + 2).
        public static readonly string[] DistrictName =
        {
            "Порт", "Верфи", "Южный рынок", "Депо", "Промзона",
            "Рыбацкий", "Слобода", "Вокзал", "Заводской", "Гаражи",
            "Западные дворы", "Парковый", "Центр", "Университет", "Восточные дворы",
            "Дачи", "Спальный", "Бульвар", "Деловой", "Новостройки",
            "Лесной", "Набережная", "Холмы", "Северный", "Высотки",
        };
        // Запад — «Грув-стрит», восток — «Баллас», север — «Вагос»; центр и юг ничьи.
        static readonly int[] StartOwner =
        {
            -1, -1, -1, -1, -1,
             0, -1, -1, -1,  1,
             0,  0, -1,  1,  1,
             0,  2,  2,  2,  1,
             0,  2,  2,  2,  1,
        };

        public const int Side = 5, Gangs = 3, Districts = Side * Side;
        const string GangKey = "br.gang", TurfKey = "br.turf";
        const float IncomeEvery = 60f, IncomePerDistrict = 60f, AiEvery = 100f;
        // Охранники живут только рядом с героем: на 25 районов людей не напасёшься. Строим ближе BuildRange, убираем дальше KeepRange.
        const float BuildRange = 95f, KeepRange = 130f;
        // Defenders wait this long after the capture starts (time to shoot them where they stand), then run at the hero.
        // They are slower than a running hero; two pistol hits keep one down for DownSeconds.
        const float GraceSeconds = 5f, DefenderSpeed = 2.8f, DownSeconds = 10f;

        public class District
        {
            public int Index, Col, Row; // Col/Row in -2..2
            public int Owner = -1;
            public Vector3 Flag;
            public Place FlagPlace;
            public readonly List<Member> Members = new List<Member>();
        }

        public class Member
        {
            public Transform Root;
            public Humanoid Human;
            public Vector3 Post;
            public int Hp = 2;        // two pistol hits knock a defender down
            public float DownUntil;   // lies on the ground until this time
            public float Pose;        // 0 standing .. 1 lying
        }

        /// <summary>The defenders of the district being captured who are still on their feet: targets for the pistol.</summary>
        public IEnumerable<Member> Defenders()
        {
            if (capturing == null) yield break;
            foreach (var m in capturing.Members)
                if (m.Root != null && Time.time >= m.DownUntil) yield return m;
        }

        /// <summary>A pistol hit on a defender: the second hit knocks them down for a while, and the capture goes on.</summary>
        public void Hit(Member m)
        {
            if (--m.Hp > 0) return;
            m.Hp = 2;
            m.DownUntil = Time.time + DownSeconds;
            ui.Toast("Защитник сбит. Держитесь у флага!", 1.8f);
        }

        static void SetPose(Member m, float t)
        {
            m.Human.Root.localRotation = Quaternion.Euler(-85f * t, 0f, 0f);
            m.Human.Root.localPosition = new Vector3(0f, 0.18f * t, 0f);
        }

        public readonly District[] Turf = new District[Districts];
        public int MyGang { get; private set; } = -1;

        PlayerController player;
        TouchUi ui;
        District capturing;
        float progress, duration, nextIncome, nextAi, nextMembers;
        Transform membersRoot;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public static Color ColorOf(int owner) => owner < 0 ? Palette.GangNeutral : Palette.GangColor[owner];
        public static string NameOf(int owner) => owner < 0 ? "Ничей район" : GangName[owner];

        public int CountOf(int gang)
        {
            int n = 0;
            foreach (var d in Turf) if (d.Owner == gang) n++;
            return n;
        }

        public void Init(PlayerController p, TouchUi u)
        {
            Instance = this;
            player = p;
            ui = u;
            MyGang = PlayerPrefs.GetInt(GangKey, -1);
            membersRoot = new GameObject("GangMembers").transform;

            string saved = PlayerPrefs.GetString(TurfKey, "");
            for (int i = 0; i < Districts; i++)
            {
                var d = new District { Index = i, Col = i % Side - Side / 2, Row = i / Side - Side / 2 };
                d.Owner = StartOwner[i];
                if (saved.Length == Districts && saved[i] >= '0' && saved[i] <= '2') d.Owner = saved[i] - '0';
                else if (saved.Length == Districts && saved[i] == 'n') d.Owner = -1;
                // The flag stands on the south-east sidewalk corner of the district's central crossing.
                d.Flag = new Vector3(84f * d.Col + 8f, 0.3f, 84f * d.Row - 8f);
                var dd = d;
                d.FlagPlace = Place.Create(DistrictName[i], "Захватить", "Ф", d.Flag, 0f, ColorOf(d.Owner), () => UseFlag(dd), PlaceStyle.Flag);
                d.FlagPlace.Reach = 4.5f; // a thumb on a phone does not stop on a metre: be forgiving
                Turf[i] = d;
                RebuildMembers(d);
            }

            // Leaders: where to join a gang.
            MakeLeader(0, new Vector3(-76f, 0.3f, 8f), 180f, "male-b");
            MakeLeader(1, new Vector3(76f, 0.3f, -8f), 0f, "male-e");
            MakeLeader(2, new Vector3(-8f, 0.3f, 76f), 90f, "male-g");

            nextIncome = Time.time + IncomeEvery;
            nextAi = Time.time + AiEvery;
        }

        /// <summary>Re-reads the gang and district owners after a cloud load.</summary>
        public void Reload()
        {
            MyGang = PlayerPrefs.GetInt(GangKey, -1);
            string saved = PlayerPrefs.GetString(TurfKey, "");
            if (saved.Length != Districts) return;
            for (int i = 0; i < Districts; i++)
            {
                int owner = saved[i] == 'n' ? -1 : saved[i] - '0';
                if (owner < -1 || owner >= Gangs) continue;
                if (Turf[i].Owner != owner && Turf[i] != capturing) SetOwner(Turf[i], owner);
            }
            // SetOwner saves the in-memory state as it goes; write the loaded value back once more.
            PlayerPrefs.SetString(TurfKey, saved);
        }

        void MakeLeader(int gang, Vector3 pos, float yaw, string model)
        {
            Place.Create("Лидер: " + GangName[gang], "Поговорить", "Г", pos, yaw, Palette.GangColor[gang], () => TalkToLeader(gang), PlaceStyle.Person, model);
        }

        void Save()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var d in Turf) if (d == null) return; else sb.Append(d.Owner < 0 ? 'n' : (char)('0' + d.Owner));
            PlayerPrefs.SetString(TurfKey, sb.ToString());
            PlayerPrefs.SetInt(GangKey, MyGang);
        }

        // ---- Leaders ----

        void TalkToLeader(int gang)
        {
            string stats = $"Районов у банды: {CountOf(gang)} из {Districts}.";
            if (MyGang == gang)
            {
                ui.ShowMenu("Лидер: " + GangName[gang], "Свой человек! " + stats + $"\nКаждый район приносит ₽{IncomePerDistrict:0} в минуту на счёт. Захватывай новые — держись у флага, пока идёт шкала.",
                    new[] { "Покинуть банду", "Закрыть" }, i =>
                    {
                        if (i == 0) { MyGang = -1; Save(); ui.Toast("Вы покинули банду.", 2.5f); }
                        ui.CloseMenu();
                    });
            }
            else if (MyGang >= 0)
            {
                ui.ShowMenu("Лидер: " + GangName[gang], "Ты чужак, ты из «" + GangName[MyGang] + "». Уходи, пока цел.", new[] { "Закрыть" }, i => ui.CloseMenu());
            }
            else
            {
                ui.ShowMenu("Лидер: " + GangName[gang], "Хочешь в банду? " + stats + "\nБудешь брать районы и получать долю. Но полиция смотрит на такие дела косо.",
                    new[] { "Вступить", "Закрыть" }, i =>
                    {
                        if (i == 0)
                        {
                            MyGang = gang; Save();
                            ui.Toast("Вы в банде «" + GangName[gang] + "»! Флаги районов (Ф на карте): подойдите и нажмите «Захватить».", 5f);
                        }
                        ui.CloseMenu();
                    });
            }
        }

        // ---- Capturing ----

        void UseFlag(District d)
        {
            if (capturing != null) return;
            if (QuestSystem.Busy) { ui.Toast("Сначала закончите задание.", 2.5f); return; }
            if (MyGang < 0) { ui.Toast("Сначала вступите в банду — поговорите с лидером.", 3f); return; }
            if (d.Owner == MyGang) { ui.Toast($"{DistrictName[d.Index]}: район вашей банды.", 2.5f); return; }
            if (player.Vehicle != null) { ui.Toast("Выйдите из машины, чтобы захватить флаг.", 2.5f); return; }
            capturing = d;
            progress = 0f;
            duration = d.Owner < 0 ? 15f : 25f;
            foreach (var m in d.Members) { m.Hp = 2; m.DownUntil = 0f; m.Pose = 0f; }
            ui.Toast(d.Owner < 0 ? "Захват района! Держитесь у флага." : $"Захват у «{GangName[d.Owner]}»! Стреляйте в защитников («Огонь»).", 4f);
        }

        void StopCapture(string toast)
        {
            var d = capturing;
            capturing = null;
            ui.SetObjective("");
            ui.HideProgress();
            if (d != null)
                foreach (var m in d.Members)
                {
                    m.Root.SetPositionAndRotation(m.Post, Quaternion.Euler(0f, 180f, 0f));
                    m.Hp = 2; m.DownUntil = 0f; m.Pose = 0f;
                    SetPose(m, 0f);
                    m.Human.Animate(0f, 1f);
                }
            if (toast != null) ui.Toast(toast, 3f);
        }

        void Finish(District d)
        {
            bool wasRival = d.Owner >= 0;
            SetOwner(d, MyGang);
            Wallet.Add(300);
            ui.SetMoney(Wallet.Money);
            StopCapture($"Район «{DistrictName[d.Index]}» ваш!  +₽300");
            // The police only notice once the shooting is over: a stationary capture must not end in arrest halfway.
            if (wasRival) WantedSystem.Report(d.Flag, "Бандитские разборки!", true);
        }

        void SetOwner(District d, int owner)
        {
            d.Owner = owner;
            d.FlagPlace.SetTint(ColorOf(owner));
            RebuildMembers(d);
            Save();
        }

        void ClearMembers(District d)
        {
            foreach (var m in d.Members) if (m.Root != null) Destroy(m.Root.gameObject);
            d.Members.Clear();
        }

        /// <summary>Нужны ли району живые охранники: хозяин есть, герой рядом (или идёт захват).</summary>
        bool WantMembers(District d)
        {
            if (d.Owner < 0) return false;
            if (d == capturing || player == null) return true;
            var p = player.transform.position;
            float dx = p.x - d.Flag.x, dz = p.z - d.Flag.z;
            float r = d.Members.Count > 0 ? KeepRange : BuildRange;
            return dx * dx + dz * dz < r * r;
        }

        void RebuildMembers(District d)
        {
            ClearMembers(d);
            if (!WantMembers(d)) return;
            // The flag is a corner post: one guard along each of the two sidewalks.
            Vector3[] offsets = { new Vector3(2.5f, 0f, 0f), new Vector3(0f, 0f, -2.5f) };
            string[] models = { "male-c", "male-a" };
            for (int i = 0; i < 2; i++)
            {
                var go = new GameObject("Member " + GangName[d.Owner]);
                go.transform.SetParent(membersRoot, false);
                var pos = d.Flag + offsets[i];
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 180f, 0f));
                var h = Humanoid.Build(go.transform, ColorOf(d.Owner), Palette.NpcPants[0], Palette.NpcHair[0], Palette.Skin, models[i]);
                // A tinted diamond above the head is the gang colour; the models share one palette texture.
                var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mark.name = "GangMark";
                Destroy(mark.GetComponent<Collider>());
                mark.GetComponent<Renderer>().sharedMaterial = Palette.Mat(ColorOf(d.Owner), 1.2f);
                mark.transform.SetParent(go.transform, false);
                mark.transform.localPosition = new Vector3(0f, 2.55f, 0f);
                mark.transform.localScale = Vector3.one * 0.3f;
                mark.transform.localRotation = Quaternion.Euler(35f, 0f, 45f);
                h.Animate(0f, 1f);
                d.Members.Add(new Member { Root = go.transform, Human = h, Post = pos });
            }
        }

        // ---- Rival gangs fight over the map on their own ----

        void AiTurn()
        {
            var options = new List<KeyValuePair<District, int>>();
            for (int g = 0; g < Gangs; g++)
            {
                if (g == MyGang) continue;
                foreach (var d in Turf)
                {
                    if (d.Owner == g) continue;
                    foreach (var n in Turf)
                        if (n.Owner == g && Mathf.Abs(n.Col - d.Col) + Mathf.Abs(n.Row - d.Row) == 1) { options.Add(new KeyValuePair<District, int>(d, g)); break; }
                }
            }
            if (options.Count == 0) return;
            // Neutral districts are easier prey than a rival's.
            var pick = options[Random.Range(0, options.Count)];
            for (int tries = 0; tries < 3 && pick.Key.Owner >= 0; tries++) pick = options[Random.Range(0, options.Count)];
            var target = pick.Key;
            if (target == capturing) return;
            int prev = target.Owner;
            SetOwner(target, pick.Value);
            if (prev == MyGang && MyGang >= 0) ui.Toast($"«{GangName[pick.Value]}» отбили ваш район «{DistrictName[target.Index]}»!", 4f);
        }

        // ---- Per-frame ----

        void Update()
        {
            if (player == null) return;

            // Flag prompt reflects what pressing it will do.
            foreach (var d in Turf)
                d.FlagPlace.Prompt = MyGang < 0 ? "Осмотреть" : d.Owner == MyGang ? "Район банды" : "Захватить";

            if (capturing != null) UpdateCapture();

            // Охранники появляются, когда герой подходит к району, и исчезают, когда он уехал далеко.
            if (Time.time >= nextMembers)
            {
                nextMembers = Time.time + 0.3f;
                foreach (var d in Turf)
                {
                    bool want = WantMembers(d), has = d.Members.Count > 0;
                    if (want && !has) { RebuildMembers(d); break; } // по району за проход: постройка человека не бесплатна
                    if (!want && has) ClearMembers(d);
                }
            }

            if (Time.time >= nextIncome)
            {
                nextIncome = Time.time + IncomeEvery;
                int n = MyGang >= 0 ? CountOf(MyGang) : 0;
                if (n > 0)
                {
                    long pay = Mathf.RoundToInt(n * IncomePerDistrict);
                    Bank.Pay(pay);
                    ui.Toast($"Банда принесла ₽{pay} — на счёт", 2.5f);
                }
            }
            if (Time.time >= nextAi) { nextAi = Time.time + AiEvery; AiTurn(); }
        }

        void UpdateCapture()
        {
            var d = capturing;
            var pp = player.transform.position;
            var flat = new Vector3(pp.x - d.Flag.x, 0f, pp.z - d.Flag.z);
            if (player.Vehicle != null || flat.magnitude > 12f) { StopCapture("Захват сорван — вы отошли от флага."); return; }

            progress += Time.deltaTime;
            ui.SetObjective($"Захват «{DistrictName[d.Index]}»  ·  {Mathf.RoundToInt(progress / duration * 100f)}%  ·  держитесь у флага!");
            ui.SetProgress(progress / duration, ColorOf(MyGang));

            // Defenders run at the hero after a short grace period; a touch ends the capture.
            // They are slower than a running hero, so the capture is won by circling the flag,
            // and two pistol hits knock a defender down for a few seconds.
            if (d.Owner >= 0 && progress > GraceSeconds)
            foreach (var m in d.Members)
            {
                float want = Time.time < m.DownUntil ? 1f : 0f;
                m.Pose = Mathf.MoveTowards(m.Pose, want, 4f * Time.deltaTime);
                SetPose(m, m.Pose);
                if (m.Pose > 0.05f) continue; // lying or getting up
                var to = new Vector3(pp.x - m.Root.position.x, 0f, pp.z - m.Root.position.z);
                float dist = to.magnitude;
                if (dist < 1.3f)
                {
                    long loot = System.Math.Min(Wallet.Money, 200);
                    Wallet.Add(-loot);
                    ui.SetMoney(Wallet.Money);
                    StopCapture($"Вас избили и обчистили! −₽{loot}");
                    return;
                }
                var step = to.normalized * Mathf.Min(DefenderSpeed * Time.deltaTime, dist);
                var np = m.Root.position + step;
                np.y = pp.y;
                m.Root.position = np;
                if (dist > 0.05f) m.Root.rotation = Quaternion.LookRotation(to.normalized, Vector3.up);
                m.Human.Animate(DefenderSpeed, 6f);
            }

            if (progress >= duration) Finish(d);
        }

        void OnDestroy() => Save();
    }
}
