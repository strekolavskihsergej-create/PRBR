using UnityEngine;

namespace BlackRussia
{
    public interface IDamageable
    {
        void ApplyDamage(int amount, Vector3 point, Vector3 direction);
        bool IsAlive { get; }
    }

    /// <summary>Здоровье сущности: игрок, бандит. Всё, во что можно стрелять.</summary>
    public class CombatTarget : MonoBehaviour, IDamageable
    {
        public int maxHealth = 100;

        public int Health { get; private set; }
        public bool IsAlive { get { return Health > 0; } }

        public event System.Action<CombatTarget, int> Damaged;
        public event System.Action<CombatTarget> Died;

        void Awake()
        {
            Health = maxHealth;
        }

        public void ApplyDamage(int amount, Vector3 point, Vector3 direction)
        {
            if (Health <= 0) return;

            Health = Mathf.Max(0, Health - Mathf.Max(1, amount));
            if (Damaged != null) Damaged(this, amount);
            if (Health == 0 && Died != null) Died(this);
        }

        public void Heal(int amount)
        {
            Health = Mathf.Clamp(Health + amount, 0, maxHealth);
        }

        public void ResetHealth()
        {
            Health = maxHealth;
        }
    }
}
