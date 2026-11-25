using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>Боец банды: патрулирует район, бьёт чужих и игрока.</summary>
    public class GangMember : MonoBehaviour
    {
        public static readonly List<GangMember> All = new List<GangMember>();

        public int gang;
        public GangZone zone;
        public CombatTarget health;
        public bool armed;
        public float speed = 2.5f;
        public float sightRange = 16f;
        public float meleeRange = 1.9f;
        public float shotRange = 14f;
        public int meleeDamage = 7;
        public int shotDamage = 5;
        public float attackEvery = 0.9f;

        CharacterController cc;
        CombatTarget enemy;
        float nextAttack;
        float nextWander;
        Vector3 home;
        Vector3 wander;
        bool provoked;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            if (health == null) health = GetComponent<CombatTarget>();

            home = transform.position;
            wander = home;

            if (health != null)
            {
                health.Damaged += OnDamaged;
                health.Died += OnDied;
            }

            All.Add(this);
            if (zone != null) zone.Register(this);
        }

        void OnDestroy()
        {
            All.Remove(this);
        }

        void OnDamaged(CombatTarget target, int amount)
        {
            provoked = true;
        }

        void Update()
        {
            if (health == null || !health.IsAlive) return;

            enemy = FindEnemy();

            if (enemy != null) Engage(enemy);
            else Patrol();
        }

        CombatTarget FindEnemy()
        {
            CombatTarget best = null;
            float bestDistance = sightRange;

            PlayerCombat pc = PlayerCombat.Instance;
            if ((provoked || InsideTurf()) && pc != null && pc.Target != null && pc.Target.IsAlive)
            {
                float d = Vector3.Distance(transform.position, pc.transform.position);
                if (d < bestDistance)
                {
                    best = pc.Target;
                    bestDistance = d;
                }
            }

            for (int i = 0; i < All.Count; i++)
            {
                GangMember other = All[i];
                if (other == this || other.gang == gang) continue;
                if (other.health == null || !other.health.IsAlive) continue;

                float d = Vector3.Distance(transform.position, other.transform.position);
                if (d < bestDistance)
                {
                    best = other.health;
                    bestDistance = d;
                }
            }

            return best;
        }

        bool InsideTurf()
        {
            PlayerCombat pc = PlayerCombat.Instance;
            if (pc == null || zone == null) return false;

            Vector3 delta = pc.transform.position - zone.transform.position;
            delta.y = 0f;
            return delta.magnitude <= zone.radius + 1f;
        }

        void Engage(CombatTarget target)
        {
            Vector3 delta = target.transform.position - transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;
            Vector3 dir = distance > 0.01f ? delta / distance : transform.forward;

            Face(dir);

            float preferred = armed ? shotRange * 0.8f : meleeRange;

            if (distance > preferred)
            {
                cc.SimpleMove(dir * speed);
                return;
            }

            if (Time.time < nextAttack) return;
            nextAttack = Time.time + attackEvery;

            if (armed && distance <= shotRange && distance > meleeRange)
            {
                ShootAt(target);
                return;
            }

            target.ApplyDamage(meleeDamage, target.transform.position, dir);
        }

        void ShootAt(CombatTarget target)
        {
            Vector3 from = transform.position + Vector3.up * 1.3f;
            Vector3 to = target.transform.position + Vector3.up * 1.1f;
            Vector3 dir = (to - from).normalized;

            // Старт за пределами своего CharacterController, иначе луч бьёт в себя.
            Vector3 origin = from + dir * 0.7f;

            RaycastHit hit;
            if (!Physics.Raycast(origin, dir, out hit, shotRange + 2f, ~0, QueryTriggerInteraction.Ignore)) return;

            CombatTarget victim = hit.collider.GetComponentInParent<CombatTarget>();
            if (victim == null || victim == health) return;

            victim.ApplyDamage(shotDamage, hit.point, dir);
        }

        void Patrol()
        {
            if (Time.time > nextWander)
            {
                nextWander = Time.time + Random.Range(4f, 8f);
                float radius = zone != null ? zone.radius * 0.7f : 4f;
                Vector2 offset = Random.insideUnitCircle * radius;
                wander = home + new Vector3(offset.x, 0f, offset.y);
            }

            Vector3 delta = wander - transform.position;
            delta.y = 0f;

            if (delta.magnitude < 0.8f)
            {
                cc.SimpleMove(Vector3.zero);
                return;
            }

            Vector3 dir = delta.normalized;
            Face(dir);
            cc.SimpleMove(dir * speed * 0.5f);
        }

        void Face(Vector3 dir)
        {
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 6f * Time.deltaTime);
        }

        void OnDied(CombatTarget target)
        {
            if (cc != null) cc.enabled = false;

            CapsuleCollider capsule = GetComponent<CapsuleCollider>();
            if (capsule != null) capsule.enabled = false;

            transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 90f);
            transform.position += Vector3.up * 0.15f;

            if (zone != null) zone.OnMemberKilled(this);
            enabled = false;
            Destroy(gameObject, 10f);
        }
    }
}
