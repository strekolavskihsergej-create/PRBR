using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Shooting and health. The hero carries a pistol; FIRE shoots at the nearest target inside a cone in front of the camera
    /// (auto-aim, for phones). A wall or a car between the muzzle and the target blocks the shot.
    /// Civilians: the first hit scares them (a shooting in the street), the second kills them (murder, and their pockets).
    /// Police cars: three hits wreck them. While the hero is wanted, police cars within 30 m shoot back.
    /// Gang defenders (while the hero holds a flag): two hits knock one down for a few seconds.
    /// Health reaching zero means the usual arrest and fine.
    /// </summary>
    public class Combat : MonoBehaviour
    {
        public static Combat Instance;
        public const float MaxHealth = 100f;
        const float FireCooldown = 0.35f, AimCone = 22f, Range = 45f, RegenDelay = 6f, RegenPerSecond = 12f;
        const float PoliceRange = 30f, PoliceCooldown = 1.4f, PoliceDamage = 7f, TracerSeconds = 0.08f;
        const int StartAmmo = 24;
        const float AimSeconds = 1.5f;   // the arms stay up this long after a shot

        public int Ammo { get; private set; } = StartAmmo;
        public float Health { get; private set; } = MaxHealth;

        PlayerController player;
        TouchUi ui;
        Transform gun;
        LineRenderer tracer;
        float nextFire, lastHit, tracerUntil, aimUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => Instance = null;

        public void Init(PlayerController p, TouchUi u)
        {
            Instance = this;
            player = p;
            ui = u;
            BuildPistol();
            BuildTracer();
            ui.SetFire(Ammo);
        }

        /// <summary>Shop: a box of rounds.</summary>
        public void AddAmmo(int n)
        {
            Ammo += n;
            ui.SetFire(Ammo);
        }

        // Кисть тела Quaternius: пальцы смотрят вдоль -Z кости, большой палец — вдоль +Y, ладонь — к +X.
        // Висит: ствол вперёд (+Y кости), рукоять вдоль пальцев. В прицеле: ствол вдоль пальцев (-Z), мушка вверх (+Y).
        static readonly Vector3 RestPos = new Vector3(0.02f, 0f, 0f), AimPos = new Vector3(0.02f, 0.07f, -0.07f);
        static readonly Quaternion RestRot = Quaternion.LookRotation(new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f));
        static readonly Quaternion AimRot = Quaternion.Euler(0f, 180f, 0f);

        void BuildPistol()
        {
            // In the right hand: hanging, the barrel points forward; raised, the arms hold it out (see Update).
            gun = new GameObject("Pistol").transform;
            gun.SetParent(player.RightHand, false);
            player.Body.RightHandBusy = true;   // правая кисть держит пистолет: пальцы не разжимаем
            gun.localPosition = RestPos;
            gun.localRotation = RestRot;
            var steel = new Color(0.10f, 0.10f, 0.11f);
            Block(gun, "Slide", new Vector3(0f, 0.025f, 0.1f), new Vector3(0.034f, 0.042f, 0.21f), steel);
            Block(gun, "Barrel", new Vector3(0f, 0.018f, 0.225f), new Vector3(0.016f, 0.016f, 0.05f), new Color(0.05f, 0.05f, 0.06f));
            Block(gun, "Frame", new Vector3(0f, -0.005f, 0.085f), new Vector3(0.03f, 0.022f, 0.15f), new Color(0.16f, 0.16f, 0.17f));
            var grip = new GameObject("Grip").transform;
            grip.SetParent(gun, false);
            grip.localPosition = new Vector3(0f, -0.045f, 0.015f);
            grip.localRotation = Quaternion.Euler(14f, 0f, 0f);
            Block(grip, "GripBody", Vector3.zero, new Vector3(0.032f, 0.105f, 0.045f), new Color(0.08f, 0.07f, 0.07f));
        }

        static void Block(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
            c.name = name;
            Destroy(c.GetComponent<Collider>());
            c.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color);
            c.transform.SetParent(parent, false);
            c.transform.localPosition = pos;
            c.transform.localScale = scale;
        }

        void BuildTracer()
        {
            var go = new GameObject("Tracer");
            tracer = go.AddComponent<LineRenderer>();
            tracer.positionCount = 2;
            tracer.startWidth = tracer.endWidth = 0.04f;
            tracer.sharedMaterial = Palette.Mat(Palette.Light, 2f);
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.receiveShadows = false;
            tracer.enabled = false;
        }

        Vector3 Muzzle() => gun.TransformPoint(0f, 0.02f, 0.24f);

        void ShowTracer(Vector3 a, Vector3 b)
        {
            tracer.SetPosition(0, a);
            tracer.SetPosition(1, b);
            tracer.enabled = true;
            tracerUntil = Time.time + TracerSeconds;
        }

        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        void Update()
        {
            if (player == null) return;

            if (Health < MaxHealth && Time.time - lastHit > RegenDelay)
                Health = Mathf.Min(MaxHealth, Health + RegenPerSecond * Time.deltaTime);
            ui.SetHealth(Health / MaxHealth);
            if (tracer.enabled && Time.time > tracerUntil) tracer.enabled = false;

            bool menuOpen = ui.DialogOpen || ui.MenuOpen;
            if (InputHub.TakeFire() && !menuOpen && Time.time >= nextFire) Fire();
            PoliceFire();

            // Arms come up for a moment after a shot; the pistol turns with them.
            player.Body.SetAim(Time.time < aimUntil);
            if (gun != null)
            {
                float a = player.Body.AimAmount;
                gun.localRotation = Quaternion.Slerp(RestRot, AimRot, a);
                gun.localPosition = Vector3.Lerp(RestPos, AimPos, a);
            }
        }

        void Fire()
        {
            if (player.Vehicle != null) { ui.Toast("Из машины не стреляем. Выйдите.", 2f); return; }
            if (Ammo <= 0) { ui.Toast("Патроны кончились. Купите в магазине.", 2.5f); return; }
            var cam = Camera.main;
            if (cam == null) return;

            nextFire = Time.time + FireCooldown;
            aimUntil = Time.time + AimSeconds;
            player.Body.Shoot();
            Ammo--;
            ui.SetFire(Ammo);

            Vector3 muzzle = Muzzle();
            Vector3 fwd = cam.transform.forward;
            if (FindTarget(muzzle, fwd, out var ped, out var car, out var gm, out var point))
            {
                var target = ped != null ? ped.transform : car != null ? car.transform : gm.Root;
                if (IsClear(muzzle, point, target))
                {
                    ShowTracer(muzzle, point);
                    if (ped != null) HitPedestrian(ped);
                    else if (car != null) HitPolice(car);
                    else { GangSystem.Instance.Hit(gm); ui.Toast("Попадание", 1f); }
                    return;
                }
            }
            ShowTracer(muzzle, muzzle + fwd * Range);
        }

        /// <summary>The nearest target inside the aim cone in front of the camera.</summary>
        bool FindTarget(Vector3 from, Vector3 fwd, out Pedestrian ped, out PoliceCar car, out GangSystem.Member gm, out Vector3 point)
        {
            ped = null; car = null; gm = null; point = Vector3.zero;
            float best = AimCone;
            foreach (var p in Pedestrian.All)
            {
                if (p.IsDown) continue;
                var c = p.transform.position + Vector3.up * 1.1f;
                var d = c - from;
                if (d.magnitude > Range) continue;
                float ang = Vector3.Angle(fwd, d);
                if (ang < best) { best = ang; ped = p; car = null; gm = null; point = c; }
            }
            foreach (var pc in PoliceCar.All)
            {
                var c = pc.transform.position + Vector3.up * 0.9f;
                var d = c - from;
                if (d.magnitude > Range) continue;
                float ang = Vector3.Angle(fwd, d);
                if (ang < best) { best = ang; car = pc; ped = null; gm = null; point = c; }
            }
            // The defenders of a district being captured fight back, so the pistol can answer them.
            if (GangSystem.Instance != null)
                foreach (var m in GangSystem.Instance.Defenders())
                {
                    var c = m.Root.position + Vector3.up * 1.1f;
                    var d = c - from;
                    if (d.magnitude > Range) continue;
                    float ang = Vector3.Angle(fwd, d);
                    if (ang < best) { best = ang; gm = m; ped = null; car = null; point = c; }
                }
            return ped != null || car != null || gm != null;
        }

        /// <summary>No wall or car stands between the two points (the target's own collider does not count).</summary>
        static bool IsClear(Vector3 from, Vector3 to, Transform target)
        {
            var d = to - from;
            float dist = d.magnitude;
            if (dist < 0.01f) return true;
            if (!Physics.Raycast(from, d / dist, out var hit, dist - 0.2f, ~0, QueryTriggerInteraction.Ignore)) return true;
            return hit.collider.transform.IsChildOf(target);
        }

        void HitPedestrian(Pedestrian p)
        {
            p.Hp--;
            bool killed = p.Hp <= 0;
            p.Shot(killed);
            if (killed)
            {
                long loot = Random.Range(5, 16) * 10;
                Wallet.Add(loot);
                ui.SetMoney(Wallet.Money);
                WantedSystem.Report(p.transform.position, "Убийство!", true);
                ui.Toast($"Убит. Добыча ₽{loot}", 2.5f);
            }
            else
            {
                WantedSystem.Report(p.transform.position, "Стрельба на улице!", true);
                ui.Toast("Попадание", 1f);
            }
        }

        void HitPolice(PoliceCar car)
        {
            WantedSystem.Report(car.transform.position, "Нападение на полицию!", false);
            ui.Toast(car.TakeHit() ? "Полицейская машина уничтожена!" : "Попадание по полицейской машине", 2f);
        }

        /// <summary>Police cars hunting the hero shoot back when they are close enough and have a clear line.</summary>
        void PoliceFire()
        {
            var wanted = WantedSystem.Instance;
            if (wanted == null || wanted.Stars == 0) return;
            var target = player.transform.position + Vector3.up * 1f;
            foreach (var pc in PoliceCar.All)
            {
                if (Time.time < pc.NextShot) continue;
                if (Flat(pc.transform.position, player.transform.position) > PoliceRange) continue;
                pc.NextShot = Time.time + PoliceCooldown + Random.Range(0f, 0.5f);

                var from = pc.transform.position + Vector3.up * 1.3f;
                var d = target - from;
                float dist = d.magnitude;
                if (dist < 0.01f) continue;
                bool any = Physics.Raycast(from, d / dist, out var hit, dist + 0.5f, ~0, QueryTriggerInteraction.Ignore);
                ShowTracer(from, any ? hit.point : target);
                if (any && hit.collider.transform.IsChildOf(player.transform)) Damage(PoliceDamage);
            }
        }

        void Damage(float amount)
        {
            Health = Mathf.Max(0f, Health - amount);
            lastHit = Time.time;
            if (Health > 0f) return;
            // Out of health: the police take the hero in, exactly as with a car stop (fine, back to the station).
            Health = MaxHealth;
            WantedSystem.Instance?.Caught();
        }
    }
}
