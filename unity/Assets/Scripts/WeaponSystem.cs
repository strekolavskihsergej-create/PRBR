using UnityEngine;

namespace BlackRussia
{
    [System.Serializable]
    public class WeaponDef
    {
        public string name = "Оружие";
        public bool melee;
        public int damage = 20;
        public float shotsPerSecond = 4f;
        public float range = 60f;
        public float spread = 1f;
        public int pellets = 1;
        public int magSize = 12;
        public int reserveMax = 120;
        public bool automatic;
    }

    /// <summary>Оружие игрока: кулаки, пистолет, ПП, дробовик. Стрельба хитсканом, рукопашная конусом.</summary>
    public class WeaponSystem : MonoBehaviour
    {
        public WeaponDef[] weapons;
        public Transform muzzle;
        public ThirdPersonCamera cameraRig;
        public PlayerCharacter player;
        public CarSeat seat;
        public Hud hud;

        public int Current { get; private set; }
        public bool Aiming { get; private set; }
        public int AmmoInMag { get { return mag != null ? mag[Current] : 0; } }
        public int ReserveAmmo { get { return reserve != null ? reserve[Current] : 0; } }
        public WeaponDef CurrentWeapon { get { return weapons != null && weapons.Length > 0 ? weapons[Current] : null; } }

        int[] mag;
        int[] reserve;
        float nextShot;
        float reloadUntil;
        int reloadWeapon = -1;
        bool fireLatch;

        LineRenderer tracer;
        float tracerTimer;
        Light muzzleLight;
        AudioSource source;
        AudioClip shotClip;
        AudioClip punchClip;
        AudioClip reloadClip;

        void Awake()
        {
            // Unity сериализует null-массив как пустой, поэтому проверяем и длину.
            if (weapons == null || weapons.Length == 0) weapons = DefaultWeapons();

            mag = new int[weapons.Length];
            reserve = new int[weapons.Length];
            for (int i = 0; i < weapons.Length; i++)
            {
                mag[i] = weapons[i].magSize;
                reserve[i] = weapons[i].reserveMax;
            }

            BuildTracer();
            BuildAudio();

            if (muzzle != null)
            {
                var lightGo = new GameObject("MuzzleFlash");
                lightGo.transform.SetParent(muzzle, false);
                muzzleLight = lightGo.AddComponent<Light>();
                muzzleLight.type = LightType.Point;
                muzzleLight.range = 8f;
                muzzleLight.intensity = 2.5f;
                muzzleLight.color = new Color(1f, 0.85f, 0.5f);
                muzzleLight.enabled = false;
            }
        }

        public static WeaponDef[] DefaultWeapons()
        {
            return new[]
            {
                new WeaponDef { name = "Кулаки", melee = true, damage = 18, shotsPerSecond = 2.4f, range = 2f },
                new WeaponDef { name = "Пистолет", damage = 26, shotsPerSecond = 4f, range = 60f, spread = 1.2f, magSize = 12, reserveMax = 120, automatic = false },
                new WeaponDef { name = "ПП", damage = 14, shotsPerSecond = 11f, range = 45f, spread = 3f, magSize = 30, reserveMax = 240, automatic = true },
                new WeaponDef { name = "Дробовик", damage = 9, shotsPerSecond = 1.1f, range = 25f, spread = 6f, pellets = 8, magSize = 6, reserveMax = 48, automatic = false }
            };
        }

        void Update()
        {
            bool inCar = seat != null && seat.Occupied;

            if (hud != null && hud.combatRoot != null && hud.combatRoot.activeSelf == inCar)
                hud.combatRoot.SetActive(!inCar);

            if (cameraRig != null) cameraRig.SetAim(Aiming && !inCar);
            if (inCar) return;

            HandleInput();
            UpdateReload();
            UpdateTracer();
            UpdateHud();
        }

        void HandleInput()
        {
            InputHub hub = InputHub.I;
            if (hub == null) return;

            if (hub.aimButton != null && hub.aimButton.Pressed)
            {
                hub.aimButton.Pressed = false;
                Aiming = !Aiming;
            }

            if (hub.reloadButton != null && hub.reloadButton.Pressed)
            {
                hub.reloadButton.Pressed = false;
                Reload();
            }

            if (hub.weaponButtons != null)
            {
                int count = Mathf.Min(hub.weaponButtons.Length, weapons.Length);
                for (int i = 0; i < count; i++)
                {
                    TapButton button = hub.weaponButtons[i];
                    if (button == null || !button.Pressed) continue;
                    button.Pressed = false;
                    Select(i);
                }
            }

            if (weapons == null || weapons.Length == 0) return;

            bool held = hub.fireButton != null && hub.fireButton.Held;
            bool automatic = weapons[Current].automatic;
            if (held && (automatic || !fireLatch)) TryFire();
            fireLatch = held;
        }

        public void Select(int index)
        {
            if (weapons == null || index < 0 || index >= weapons.Length) return;
            Current = index;
            Aiming = false;
            reloadWeapon = -1;
        }

        public void Cycle()
        {
            if (weapons == null || weapons.Length == 0) return;
            Select((Current + 1) % weapons.Length);
        }

        public bool TryFire()
        {
            if (seat != null && seat.Occupied) return false;
            if (weapons == null || weapons.Length == 0) return false;
            if (Time.time < nextShot || reloadWeapon == Current) return false;

            WeaponDef weapon = weapons[Current];
            nextShot = Time.time + 1f / Mathf.Max(0.1f, weapon.shotsPerSecond);

            if (weapon.melee)
            {
                Melee(weapon);
                return true;
            }

            if (mag[Current] <= 0)
            {
                Reload();
                return false;
            }

            mag[Current]--;
            Shoot(weapon);
            return true;
        }

        public void Reload()
        {
            if (weapons == null || weapons.Length == 0) return;
            if (weapons[Current].melee) return;
            if (mag[Current] >= weapons[Current].magSize || reserve[Current] <= 0) return;

            reloadWeapon = Current;
            reloadUntil = Time.time + 1.1f;
        }

        void UpdateReload()
        {
            if (reloadWeapon < 0 || Time.time < reloadUntil) return;

            int i = reloadWeapon;
            reloadWeapon = -1;

            int need = weapons[i].magSize - mag[i];
            int take = Mathf.Min(need, reserve[i]);
            mag[i] += take;
            reserve[i] -= take;
            Play(reloadClip, 0.35f, 1f);
        }

        void Shoot(WeaponDef weapon)
        {
            Camera cam = Camera.main;
            Vector3 origin = cam != null ? cam.transform.position : transform.position + Vector3.up * 1.4f;
            Vector3 forward = cam != null ? cam.transform.forward : transform.forward;
            float spread = Aiming ? weapon.spread * 0.45f : weapon.spread;

            // Игрок (слой 7) в себя не попадает.
            const int mask = ~(1 << 7);
            int pellets = Mathf.Max(1, weapon.pellets);

            for (int i = 0; i < pellets; i++)
            {
                Vector3 dir = Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f) * forward;
                Vector3 end = origin + dir * weapon.range;

                RaycastHit hit;
                if (Physics.Raycast(origin, dir, out hit, weapon.range, mask, QueryTriggerInteraction.Ignore))
                {
                    end = hit.point;
                    CombatTarget target = hit.collider.GetComponentInParent<CombatTarget>();
                    if (target != null) target.ApplyDamage(weapon.damage, hit.point, dir);
                }

                ShowTracer(end);
            }

            Play(shotClip, 0.55f, Random.Range(0.94f, 1.06f));
            if (muzzleLight != null) muzzleLight.enabled = true;
        }

        void Melee(WeaponDef weapon)
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward.Normalize();

            Collider[] hits = Physics.OverlapSphere(transform.position + forward * 1.1f, 1.5f, ~(1 << 7), QueryTriggerInteraction.Ignore);
            bool hitAny = false;

            for (int i = 0; i < hits.Length; i++)
            {
                CombatTarget target = hits[i].GetComponentInParent<CombatTarget>();
                if (target == null || !target.IsAlive) continue;
                if (target.transform.root == transform.root) continue;

                Vector3 to = target.transform.position - transform.position;
                to.y = 0f;
                if (to.magnitude > weapon.range) continue;
                if (Vector3.Angle(forward, to) > 75f) continue;

                target.ApplyDamage(weapon.damage, target.transform.position, forward);
                hitAny = true;
            }

            Play(punchClip, hitAny ? 0.6f : 0.28f, Random.Range(0.9f, 1.1f));
        }

        void UpdateHud()
        {
            if (hud == null || weapons == null || weapons.Length == 0) return;

            Current = Mathf.Clamp(Current, 0, weapons.Length - 1);
            WeaponDef weapon = weapons[Current];
            hud.SetAmmo(weapon.name, mag[Current], reserve[Current], weapon.melee);
            if (hud.crosshair != null)
            {
                bool show = !weapon.melee;
                if (hud.crosshair.activeSelf != show) hud.crosshair.SetActive(show);
            }

            if (hud.combatRoot != null)
            {
                for (int i = 0; i < hud.weaponLabels.Length && i < weapons.Length; i++)
                {
                    if (hud.weaponLabels[i] == null) continue;
                    hud.weaponLabels[i].color = i == Current ? new Color(1f, 0.9f, 0.4f) : new Color(0.85f, 0.85f, 0.9f, 0.75f);
                }
            }
        }

        void UpdateTracer()
        {
            if (tracerTimer <= 0f)
            {
                if (tracer != null && tracer.enabled) tracer.enabled = false;
                if (muzzleLight != null && muzzleLight.enabled) muzzleLight.enabled = false;
                return;
            }

            tracerTimer -= Time.deltaTime;
        }

        void ShowTracer(Vector3 end)
        {
            if (tracer == null) return;
            tracer.SetPosition(0, muzzle != null ? muzzle.position : transform.position + Vector3.up * 1.4f);
            tracer.SetPosition(1, end);
            tracer.enabled = true;
            tracerTimer = 0.05f;
        }

        void Play(AudioClip clip, float volume, float pitch)
        {
            if (source == null || clip == null) return;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume);
        }

        void BuildTracer()
        {
            var go = new GameObject("Tracer");
            go.transform.SetParent(transform, false);
            tracer = go.AddComponent<LineRenderer>();
            tracer.material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            tracer.material.SetColor("_BaseColor", new Color(1f, 0.92f, 0.55f));
            tracer.startWidth = 0.035f;
            tracer.endWidth = 0.015f;
            tracer.startColor = new Color(1f, 0.95f, 0.6f, 0.85f);
            tracer.endColor = new Color(1f, 0.85f, 0.4f, 0.2f);
            tracer.positionCount = 2;
            tracer.useWorldSpace = true;
            tracer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tracer.receiveShadows = false;
            tracer.enabled = false;
        }

        void BuildAudio()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;

            shotClip = MakeNoise("Shot", 0.16f, 0.55f);
            punchClip = MakeNoise("Punch", 0.12f, 0.3f);
            reloadClip = MakeNoise("Reload", 0.1f, 0.18f);
        }

        static AudioClip MakeNoise(string name, float seconds, float body)
        {
            const int rate = 22050;
            int length = Mathf.Max(16, Mathf.RoundToInt(rate * seconds));
            var data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                float envelope = Mathf.Exp(-12f * t);
                float noise = Random.Range(-1f, 1f);
                float tone = Mathf.Sin(2f * Mathf.PI * 120f * t) * body;
                data[i] = Mathf.Clamp((noise * 0.6f + tone) * envelope, -1f, 1f);
            }

            var clip = AudioClip.Create(name, length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
