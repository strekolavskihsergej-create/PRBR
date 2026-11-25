using UnityEngine;

namespace BlackRussia
{
    /// <summary>Здоровье игрока, регенерация, подпись района и возрождение после смерти.</summary>
    public class PlayerCombat : MonoBehaviour
    {
        public static PlayerCombat Instance { get; private set; }

        public CombatTarget target;
        public PlayerCharacter player;
        public CarSeat seat;
        public Hud hud;
        public GangZone[] zones;
        public Vector3 respawnPoint;
        public int deathPenalty = 500;
        public float regenDelay = 6f;
        public int regenPerSecond = 8;

        float lastDamage;

        public CombatTarget Target { get { return target; } }

        void Awake()
        {
            Instance = this;
            if (target != null) target.Damaged += OnDamaged;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnDamaged(CombatTarget damaged, int amount)
        {
            lastDamage = Time.time;
        }

        public void Respawn()
        {
            if (player != null) player.transform.position = respawnPoint;
            if (target != null) target.ResetHealth();

            lastDamage = Time.time;

            if (hud != null)
            {
                hud.AddMoney(-deathPenalty);
                hud.Toast("Вас вырубили · -" + Hud.FormatMoney(deathPenalty));
            }
        }

        void Update()
        {
            if (target == null) return;

            if (!target.IsAlive)
            {
                Respawn();
                return;
            }

            if (Time.time - lastDamage > regenDelay && target.Health < target.maxHealth)
                target.Heal(Mathf.CeilToInt(regenPerSecond * Time.deltaTime));

            if (hud != null)
            {
                hud.SetHealth(target.Health, target.maxHealth);
                hud.SetZone(CurrentZone());
            }
        }

        GangZone CurrentZone()
        {
            if (zones == null || player == null) return null;

            Vector3 p = player.transform.position;
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null) continue;
                Vector3 delta = p - zones[i].transform.position;
                delta.y = 0f;
                if (delta.magnitude <= zones[i].radius) return zones[i];
            }

            return null;
        }
    }
}
