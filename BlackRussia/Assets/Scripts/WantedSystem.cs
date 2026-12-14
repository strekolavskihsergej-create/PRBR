using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// The wanted level (0-3). Crimes raise it, police converge on the hero, staying out of reach for 20 s lowers it,
    /// and a police car holding within 5 m for 2 s arrests the hero (fine, back to the station).
    /// </summary>
    public class WantedSystem : MonoBehaviour
    {
        public static WantedSystem Instance;
        public int Stars { get; private set; }
        public Vector3 PlayerPosition => player.transform.position;

        const int Patrols = 2, MaxPolice = 4;
        PlayerController player;
        TouchUi ui;
        Transform root;
        float calm, bust, lastCrime = -10f, nextEnsure, nextTrim;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public void Init(PlayerController p, TouchUi u)
        {
            Instance = this;
            player = p;
            ui = u;
            root = new GameObject("Police").transform;
            for (int i = 0; i < Patrols; i++) SpawnPolice(RandomNodeAwayFrom(p.transform.position, 60f, 200f));
        }

        public static void Report(Vector3 where, string what, bool needsWitness)
        {
            if (Instance != null) Instance.AddCrime(where, what, needsWitness);
        }

        void AddCrime(Vector3 where, string what, bool needsWitness)
        {
            if (Time.time - lastCrime < 2f) return;
            if (needsWitness && !Witnessed(where)) return;
            lastCrime = Time.time;
            Stars = Mathf.Min(3, Stars + 1);
            calm = 0f;
            ui.SetWanted(Stars);
            ui.Toast($"{what}  Розыск: {Stars}", 3f);
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        static bool Witnessed(Vector3 where)
        {
            foreach (var p in Pedestrian.All) if (Flat(p.transform.position, where) < 22f) return true;
            foreach (var c in PoliceCar.All) if (Flat(c.transform.position, where) < 45f) return true;
            return false;
        }

        void Update()
        {
            if (player == null) return;
            float dt = Time.deltaTime;
            var pp = player.transform.position;

            if (Stars == 0)
            {
                bust = 0f;
                if (Time.time > nextTrim) { nextTrim = Time.time + 1f; TrimPolice(pp); }
                return;
            }

            float nearest = float.MaxValue;
            foreach (var c in PoliceCar.All) nearest = Mathf.Min(nearest, Flat(c.transform.position, pp));

            calm = nearest > 40f ? calm + dt : 0f;
            if (calm > 20f)
            {
                calm = 0f;
                Stars--;
                ui.SetWanted(Stars);
                ui.Toast(Stars == 0 ? "Вы оторвались от полиции." : "Розыск снижен.", 2.5f);
                return;
            }

            bool escaping = player.Vehicle != null && Mathf.Abs(player.Vehicle.ForwardSpeed) > 9f;
            bust = nearest < 5f && !escaping ? bust + dt : Mathf.Max(0f, bust - dt);
            if (bust > 2f) { Bust(); return; }

            if (Time.time > nextEnsure)
            {
                nextEnsure = Time.time + 2f;
                if (PoliceCar.All.Count < Mathf.Min(Stars + 1, MaxPolice)) SpawnPolice(RandomNodeAwayFrom(pp, 70f, 140f));
            }
        }

        /// <summary>The hero's health ran out: the usual arrest and fine.</summary>
        public void Caught()
        {
            if (Stars > 0) Bust();
        }

        void Bust()
        {
            long fine = System.Math.Min(Wallet.Money, 300 + 400 * Stars);
            Wallet.Add(-fine);
            ui.SetMoney(Wallet.Money);
            Stars = 0;
            bust = calm = 0f;
            ui.SetWanted(0);
            player.Arrest(new Vector3(0f, 0.2f, 0f));
            ui.Toast($"Задержан! Штраф ₽{fine}", 3.5f);
        }

        void TrimPolice(Vector3 pp)
        {
            if (PoliceCar.All.Count <= Patrols) return;
            PoliceCar far = null;
            float best = 80f;
            foreach (var c in PoliceCar.All)
            {
                float d = Flat(c.transform.position, pp);
                if (d > best) { best = d; far = c; }
            }
            if (far != null) Destroy(far.gameObject);
        }

        void SpawnPolice(Vector3 node)
        {
            float yaw = Random.Range(0, 4) * 90f;
            var car = VehicleController.Create(node, yaw, Palette.CarWhite, "police");
            car.gameObject.AddComponent<PoliceCar>();
            car.transform.SetParent(root, true);
        }

        /// <summary>A random road crossing between min and max metres from a point (falls back to any crossing).</summary>
        static Vector3 RandomNodeAwayFrom(Vector3 from, float min, float max)
        {
            var list = CityBuilder.Crossings;
            for (int tries = 0; tries < 30; tries++)
            {
                var c = list[Random.Range(0, list.Count)];
                float d = Flat(c, from);
                if (d >= min && d <= max) return c;
            }
            return list[Random.Range(0, list.Count)];
        }
    }
}
