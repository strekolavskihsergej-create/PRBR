using UnityEngine;

namespace BlackRussia
{
    public enum JobKind { None = 0, Courier = 1, Taxi = 2, Trucker = 3 }

    /// <summary>
    /// Jobs picked at the job centre (idea from the FiveM RP boilerplate: taxi, trucker, courier jobs plus a paycheck).
    /// Courier: parcels on foot or by car. Taxi: pick up a passenger and take them across town before the fare timer runs out.
    /// Trucker: load cargo at the depot and haul it to a far crossing. Every 5 finished orders raise the rank (pay x1.2 per rank).
    /// While employed a salary lands in the bank account every two minutes.
    /// </summary>
    public class JobSystem : MonoBehaviour
    {
        public static JobSystem Instance;
        public Transform Player;
        public TouchUi Ui;

        /// <summary>The trucker depot: a sidewalk corner in the south-west of the city.</summary>
        public static readonly Vector3 Depot = new Vector3(-76f, 0.3f, -76f);

        const string JobKey = "br.job", DoneKey = "br.jobdone.";
        const float PaycheckEvery = 120f;

        enum Phase { ToPickup, ToDropoff }
        public JobKind Current { get; private set; }
        Phase phase;
        Vector3 pickup, dropoff;
        int reward;
        float fareTime, nextPay;
        bool fareClockOn;
        Transform marker;
        Humanoid passenger;
        PlayerController pc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public static int Done(JobKind k) => PlayerPrefs.GetInt(DoneKey + (int)k, 0);
        public static int Rank(JobKind k) => Mathf.Min(5, 1 + Done(k) / 5);
        static float PayScale(JobKind k) => 1f + 0.2f * (Rank(k) - 1);

        public static string Name(JobKind k)
        {
            switch (k)
            {
                case JobKind.Courier: return "Курьер";
                case JobKind.Taxi: return "Таксист";
                case JobKind.Trucker: return "Дальнобойщик";
                default: return "Безработный";
            }
        }

        void Start()
        {
            Instance = this;
            pc = Player.GetComponent<PlayerController>();
            Ui.SetMoney(Wallet.Money);
            marker = MakeMarker();
            Current = (JobKind)PlayerPrefs.GetInt(JobKey, (int)JobKind.Courier);
            nextPay = Time.time + PaycheckEvery;
            NextJob();
        }

        /// <summary>Re-reads the saved job after a cloud load.</summary>
        public void Reload()
        {
            Current = (JobKind)PlayerPrefs.GetInt(JobKey, (int)JobKind.Courier);
            nextPay = Time.time + PaycheckEvery;
            NextJob();
        }

        public void SetJob(JobKind k)
        {
            if (k == Current) { Ui.Toast("Вы уже работаете: " + Name(k), 2f); return; }
            Current = k;
            PlayerPrefs.SetInt(JobKey, (int)k);
            nextPay = Time.time + PaycheckEvery;
            ClearPassenger();
            NextJob();
            Ui.Toast(k == JobKind.None ? "Вы уволились." : "Вы устроились: " + Name(k), 2.5f);
        }

        Transform MakeMarker()
        {
            // A cube stretched into a glowing pillar.
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "JobMarker";
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(Palette.Accent, 1.6f);
            go.transform.localScale = new Vector3(1.6f, 9f, 1.6f);
            return go.transform;
        }

        static Vector3 RandomCorner(System.Func<Vector3, bool> ok)
        {
            var pts = CityBuilder.Crossings;
            for (int tries = 0; tries < 60; tries++)
            {
                var c = pts[Random.Range(0, pts.Count)];
                // Stand on a sidewalk corner, not in the middle of the junction.
                var p = c + new Vector3(Random.value < 0.5f ? -8f : 8f, 0f, Random.value < 0.5f ? -8f : 8f);
                if (ok(p)) return p;
            }
            return pts[Random.Range(0, pts.Count)];
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        void NextJob()
        {
            ClearPassenger();
            phase = Phase.ToPickup;
            fareClockOn = false;
            var from = Player.position;
            switch (Current)
            {
                case JobKind.Courier:
                    pickup = RandomCorner(p => Flat(p, from) > 70f);
                    dropoff = RandomCorner(p => Flat(p, pickup) > 120f);
                    reward = Mathf.RoundToInt(Random.Range(300f, 800f) / 50f) * 50;
                    break;
                case JobKind.Taxi:
                    pickup = RandomCorner(p => Flat(p, from) > 50f && Flat(p, from) < 170f);
                    dropoff = RandomCorner(p => Flat(p, pickup) > 110f);
                    reward = FareFor(pickup, dropoff);
                    SpawnPassenger(pickup);
                    break;
                case JobKind.Trucker:
                    pickup = Depot;
                    dropoff = RandomCorner(p => Flat(p, Depot) > 170f);
                    reward = Mathf.RoundToInt((500f + Flat(Depot, dropoff) * 3f) / 50f) * 50;
                    break;
            }
        }

        static int FareFor(Vector3 a, Vector3 b) => Mathf.RoundToInt((120f + Flat(a, b) * 2.2f) / 10f) * 10;

        void SpawnPassenger(Vector3 at)
        {
            var go = new GameObject("Passenger");
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            passenger = Humanoid.Build(go.transform, Palette.NpcCloth[Random.Range(0, Palette.NpcCloth.Length)], Palette.NpcPants[0],
                Palette.NpcHair[0], Palette.Skin, Humanoid.CitizenModels[Random.Range(0, Humanoid.CitizenModels.Length)]);
            passenger.Animate(0f, 1f);
        }

        void ClearPassenger()
        {
            if (passenger == null) return;
            var root = passenger.Root != null ? passenger.Root.parent : null;
            if (root != null) Destroy(root.gameObject);
            passenger = null;
        }

        void Update()
        {
            // Paycheck: the salary goes to the bank while employed.
            if (Current != JobKind.None && Time.time >= nextPay)
            {
                nextPay = Time.time + PaycheckEvery;
                long salary = Mathf.RoundToInt(60f * Rank(Current));
                Bank.Pay(salary);
                Ui.Toast($"Зарплата ₽{salary} — на счёт в банке", 2.5f);
            }

            // An NPC quest takes over the objective line and the marker.
            bool taken = QuestSystem.Busy || GangSystem.Busy;
            bool hidden = taken || Current == JobKind.None;
            if (marker.gameObject.activeSelf == hidden) marker.gameObject.SetActive(!hidden);
            if (Current == JobKind.None)
            {
                if (!taken) Ui.SetObjective("");
                return;
            }
            if (taken) return;

            bool inCar = pc != null && pc.Vehicle != null;
            bool needsCar = Current != JobKind.Courier;
            var target = phase == Phase.ToPickup ? pickup : dropoff;
            float dist = Flat(Player.position, target);

            marker.position = new Vector3(target.x, 4.5f + Mathf.Sin(Time.time * 2f) * 0.3f, target.z);
            marker.rotation = Quaternion.Euler(0f, Time.time * 60f, 0f);

            string verb;
            switch (Current)
            {
                case JobKind.Taxi: verb = phase == Phase.ToPickup ? "заберите пассажира" : "довезите пассажира"; break;
                case JobKind.Trucker: verb = phase == Phase.ToPickup ? "возьмите груз на складе" : "доставьте груз"; break;
                default: verb = phase == Phase.ToPickup ? "заберите посылку" : "доставьте посылку"; break;
            }
            string line = $"{Name(Current)} ★{Rank(Current)}: {verb}  ·  {Mathf.RoundToInt(dist)} м  ·  ₽{Mathf.RoundToInt(reward * PayScale(Current))}";
            if (fareClockOn) line += $"  ·  {Mathf.Max(0, Mathf.CeilToInt(fareTime))} с";
            if (needsCar && !inCar) line += "  ·  нужна машина";
            Ui.SetObjective(line);

            if (fareClockOn) fareTime -= Time.deltaTime;

            float reach = needsCar ? 7f : 4f;
            if (dist > reach || (needsCar && !inCar)) return;

            if (phase == Phase.ToPickup)
            {
                phase = Phase.ToDropoff;
                if (Current == JobKind.Taxi)
                {
                    ClearPassenger();
                    fareTime = Flat(pickup, dropoff) / 9f + 25f;
                    fareClockOn = true;
                    Ui.Toast("Пассажир сел. Поехали!");
                }
                else Ui.Toast(Current == JobKind.Trucker ? "Груз погружен!" : "Посылка у вас!");
            }
            else Finish();
        }

        void Finish()
        {
            float pay = reward * PayScale(Current);
            string note = "";
            if (Current == JobKind.Taxi)
            {
                if (fareTime >= 0f) { pay *= 1.4f; note = "  (чаевые!)"; }
                else { pay *= 0.5f; note = "  (опоздали)"; }
                SpawnPassenger(dropoff);
                var gone = passenger;
                passenger = null;
                if (gone != null && gone.Root != null) Destroy(gone.Root.parent.gameObject, 4f);
            }
            long paid = Mathf.RoundToInt(pay / 10f) * 10;
            Wallet.Add(paid);
            Ui.SetMoney(Wallet.Money);
            int before = Rank(Current);
            PlayerPrefs.SetInt(DoneKey + (int)Current, Done(Current) + 1);
            Ui.Toast($"+₽{paid}{note}" + (Rank(Current) > before ? $"   Ранг {Rank(Current)}!" : ""), 3f);
            NextJob();
        }

        /// <summary>The job centre menu.</summary>
        public void ShowJobMenu()
        {
            string body = $"Сейчас: {Name(Current)}" + (Current != JobKind.None ? $" (ранг {Rank(Current)}, заказов: {Done(Current)})" : "") +
                "\nКурьер — пешком или на машине. Такси и дальнобойщик — нужна машина. Каждые 5 заказов повышают ранг.";
            Ui.ShowMenu("Центр занятости", body, new[] { "Курьер", "Таксист", "Дальнобойщик", "Уволиться", "Закрыть" }, i =>
            {
                if (i == 4) { Ui.CloseMenu(); return; }
                SetJob(i == 0 ? JobKind.Courier : i == 1 ? JobKind.Taxi : i == 2 ? JobKind.Trucker : JobKind.None);
                Ui.CloseMenu();
            });
        }
    }
}
