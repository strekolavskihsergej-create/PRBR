using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Hunger and thirst (idea from the FiveM RP boilerplate "needs-system"). Both drain over time, faster while running.
    /// Below 20% the HUD bar turns red; at zero the hero is exhausted: slower, no sprint. Shops sell food and water.
    /// </summary>
    public class NeedsSystem : MonoBehaviour
    {
        public static NeedsSystem Instance;

        const string FoodKey = "br.food", WaterKey = "br.water";
        const float FoodSeconds = 900f;   // a full stomach lasts 15 minutes of walking
        const float WaterSeconds = 600f;  // a full bottle lasts 10 minutes
        const float BaseWalk = 4.5f, BaseRun = 8f;

        public float Food { get; private set; } = 0.8f;
        public float Water { get; private set; } = 0.8f;
        public bool Exhausted => Food <= 0f || Water <= 0f;

        PlayerController player;
        TouchUi ui;
        float nextSave, nextWarn;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public void Init(PlayerController p, TouchUi u)
        {
            Instance = this;
            player = p;
            ui = u;
            Food = PlayerPrefs.GetFloat(FoodKey, 0.8f);
            Water = PlayerPrefs.GetFloat(WaterKey, 0.8f);
            ui.SetNeeds(Food, Water);
        }

        public void Reload()
        {
            Food = PlayerPrefs.GetFloat(FoodKey, 0.8f);
            Water = PlayerPrefs.GetFloat(WaterKey, 0.8f);
            ui.SetNeeds(Food, Water);
        }

        /// <summary>Eating and drinking. Both amounts are fractions of a full bar.</summary>
        public void Consume(float food, float water)
        {
            Food = Mathf.Clamp01(Food + food);
            Water = Mathf.Clamp01(Water + water);
            Save();
            ui.SetNeeds(Food, Water);
        }

        void Save()
        {
            PlayerPrefs.SetFloat(FoodKey, Food);
            PlayerPrefs.SetFloat(WaterKey, Water);
        }

        void Update()
        {
            if (player == null) return;
            // Running burns more; sitting in a car costs the least.
            float effort = player.Vehicle != null ? 0.5f : player.Speed > 6f ? 2f : 1f;
            Food = Mathf.Max(0f, Food - effort * Time.deltaTime / FoodSeconds);
            Water = Mathf.Max(0f, Water - effort * Time.deltaTime / WaterSeconds);
            ui.SetNeeds(Food, Water);

            // Exhaustion only matters on foot.
            float scale = Exhausted ? 0.55f : 1f;
            player.WalkSpeed = BaseWalk * scale;
            player.RunSpeed = Exhausted ? BaseWalk * scale : BaseRun;

            if (Time.time > nextWarn && (Food < 0.2f || Water < 0.2f))
            {
                nextWarn = Time.time + 45f;
                ui.Toast(Exhausted ? "Вы выбились из сил! Купите еду или воду." : Food < Water ? "Вы проголодались." : "Хочется пить.", 3f);
            }
            if (Time.time > nextSave) { nextSave = Time.time + 5f; Save(); }
        }

        void OnApplicationPause(bool paused) { if (paused) Save(); }
        void OnDestroy() => Save();
    }
}
