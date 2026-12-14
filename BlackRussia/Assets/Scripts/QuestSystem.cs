using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// NPC quests: one active at a time, a list of checkpoints, an optional timer, an optional "must be in a car" rule.
    /// Finished quests are remembered between sessions.
    /// </summary>
    public class QuestSystem : MonoBehaviour
    {
        public static QuestSystem Instance;
        public static bool Busy => Instance != null && Instance.active != null;

        class Quest
        {
            public string Id, Title, Giver, Offer, Thanks;
            public Vector3[] Points;
            public float Radius, TimeLimit;
            public int Reward;
            public bool NeedsCar;
        }

        const string DoneKey = "br.quests";
        readonly List<Quest> quests = new List<Quest>();
        readonly HashSet<string> done = new HashSet<string>();
        Quest active;
        int step;
        float timeLeft;
        PlayerController player;
        TouchUi ui;
        Transform marker;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public bool IsAvailable(string id) => active == null && !done.Contains(id);

        public void Init(PlayerController p, TouchUi u)
        {
            Instance = this;
            player = p;
            ui = u;
            QuestNpc.Watcher = p.transform;

            foreach (var id in PlayerPrefs.GetString(DoneKey, "").Split(',')) if (id.Length > 0) done.Add(id);

            var misha = new Vector3(8.6f, 0.3f, 8.6f);
            var alisa = new Vector3(-175.3f, 0.3f, 49.3f);
            var serega = new Vector3(49.3f, 0.3f, -91.3f);

            quests.Add(new Quest
            {
                Id = "parcel", Title = "Посылка для Алисы", Giver = "Дядя Миша",
                Offer = "Здорово, курьер! Отнеси этот свёрток Алисе — она ждёт на самой западной окраине города, в районе Дач.",
                Thanks = "Алиса звонила — всё получила. Ты настоящий профи!",
                Points = new[] { alisa }, Radius = 3.5f, Reward = 600,
            });
            quests.Add(new Quest
            {
                Id = "rush", Title = "Срочный заказ", Giver = "Алиса",
                Offer = "Срочный заказ! Нужно довезти коробку на юго-восточный край города, в Промзону, пока клиент не передумал.",
                Thanks = "Клиент доволен, а значит и я. Спасибо!",
                Points = new[] { new Vector3(168f, 0f, -168f) }, Radius = 9f, Reward = 1800, TimeLimit = 90f, NeedsCar = true,
            });
            quests.Add(new Quest
            {
                Id = "race", Title = "Гонка на скорость", Giver = "Серёга",
                Offer = "Хочешь проверить себя за рулём? Проедь четыре контрольные точки по кругу — быстро и без аварий.",
                Thanks = "Неплохо едешь! Заходи ещё.",
                Points = new[] { new Vector3(42f, 0f, -42f), new Vector3(42f, 0f, 42f), new Vector3(-42f, 0f, 42f), new Vector3(-42f, 0f, -42f) },
                Radius = 9f, Reward = 2000, TimeLimit = 70f, NeedsCar = true,
            });

            QuestNpc.Create("Дядя Миша", "parcel", misha, 200f, Palette.Brick, Palette.NpcHair[3], "male-d");
            QuestNpc.Create("Алиса", "rush", alisa, 90f, Palette.CarGreen, Palette.NpcHair[1], "female-b");
            QuestNpc.Create("Серёга", "race", serega, 0f, Palette.CarYellow, Palette.NpcHair[0], "male-f");

            var m = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m.name = "QuestMarker";
            Destroy(m.GetComponent<Collider>());
            m.GetComponent<Renderer>().sharedMaterial = Palette.Mat(Palette.CarYellow, 1.6f);
            m.transform.localScale = new Vector3(1.6f, 9f, 1.6f);
            marker = m.transform;
            marker.gameObject.SetActive(false);
        }

        /// <summary>Re-reads the finished quests after a cloud load.</summary>
        public void Reload()
        {
            done.Clear();
            foreach (var id in PlayerPrefs.GetString(DoneKey, "").Split(',')) if (id.Length > 0) done.Add(id);
        }

        Quest Find(string id) => quests.Find(q => q.Id == id);

        public void Talk(QuestNpc npc)
        {
            var q = Find(npc.QuestId);
            if (active == q)
            {
                ui.ShowDialog(npc.Title, "Ну как, справляешься? Могу снять с тебя это задание.", "Продолжить", "Отказаться от задания", null, Cancel);
            }
            else if (active != null)
            {
                ui.ShowDialog(npc.Title, "Ты уже занят — сначала закончи своё дело.", "Понял", null, null, null);
            }
            else if (done.Contains(q.Id))
            {
                ui.ShowDialog(npc.Title, q.Thanks, "Пока", null, null, null);
            }
            else
            {
                string terms = $"Награда: ₽{q.Reward}";
                if (q.TimeLimit > 0f) terms += $"   Время: {q.TimeLimit:0} с";
                if (q.NeedsCar) terms += "   Нужна машина";
                ui.ShowDialog(npc.Title, q.Offer + "\n" + terms, "Взять", "Не сейчас", () => Begin(q), null);
            }
        }

        void Begin(Quest q)
        {
            active = q;
            step = 0;
            timeLeft = q.TimeLimit;
            ui.Toast("Задание: " + q.Title, 2.5f);
        }

        void Cancel()
        {
            Stop();
            ui.Toast("Задание отменено.", 2f);
        }

        void Stop()
        {
            active = null;
            marker.gameObject.SetActive(false);
            ui.SetObjective("");
        }

        void Update()
        {
            if (active == null) return;

            if (active.TimeLimit > 0f)
            {
                timeLeft -= Time.deltaTime;
                if (timeLeft <= 0f)
                {
                    Stop();
                    ui.Toast("Время вышло. Задание провалено.", 3f);
                    return;
                }
            }

            var wp = active.Points[step];
            marker.gameObject.SetActive(true);
            marker.position = new Vector3(wp.x, 4.5f + Mathf.Sin(Time.time * 2f) * 0.3f, wp.z);
            marker.rotation = Quaternion.Euler(0f, Time.time * 60f, 0f);

            var pp = player.transform.position;
            float dist = Mathf.Sqrt((pp.x - wp.x) * (pp.x - wp.x) + (pp.z - wp.z) * (pp.z - wp.z));
            bool inCar = player.Vehicle != null;

            string line = $"{active.Title}  ·  {Mathf.RoundToInt(dist)} м";
            if (active.Points.Length > 1) line += $"  ·  {step + 1}/{active.Points.Length}";
            if (active.TimeLimit > 0f) line += $"  ·  {Mathf.CeilToInt(timeLeft)} с";
            if (active.NeedsCar && !inCar) line += "  ·  нужна машина";
            ui.SetObjective(line);

            if (dist < active.Radius && (!active.NeedsCar || inCar))
            {
                step++;
                if (step >= active.Points.Length) Complete();
                else ui.Toast("Контрольная точка!", 1.2f);
            }
        }

        void Complete()
        {
            var q = active;
            Stop();
            done.Add(q.Id);
            PlayerPrefs.SetString(DoneKey, string.Join(",", done));
            Wallet.Add(q.Reward);
            ui.SetMoney(Wallet.Money);
            ui.Toast($"Задание выполнено!  +₽{q.Reward}", 3.5f);
        }
    }
}
