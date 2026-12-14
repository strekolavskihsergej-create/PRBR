using System.Collections.Generic;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Police AI on top of an arcade car. It drives the road grid node to node (crossings are 42 m apart on a 9×9 lattice):
    /// patrolling at random while the hero is clean, steering for the crossing nearest the hero when wanted,
    /// and going straight at them once there is a clear line of sight.
    /// </summary>
    [RequireComponent(typeof(VehicleController))]
    public class PoliceCar : MonoBehaviour
    {
        public static readonly List<PoliceCar> All = new List<PoliceCar>();

        const int Nodes = CityBuilder.Nodes;
        VehicleController car;
        Rigidbody body;
        int nx, nz, dx, dz;      // следующий перекрёсток и пункт назначения
        int px, pz;              // перекрёсток, с которого мы едем: вместе со следующим он задаёт ось дороги
        float stuck, reverseUntil, lastStuckAt;
        int stuckEvents;
        Renderer lightA, lightB;
        Material blueOn, blueOff, redOn, redOff;

        static int Idx(float v) => Mathf.Clamp(Mathf.RoundToInt(v / CityBuilder.Cell) + Nodes / 2, 0, Nodes - 1);
        static float Coord(int i) => (i - Nodes / 2) * CityBuilder.Cell;
        static Vector3 Node(int ix, int iz) => new Vector3(Coord(ix), 0f, Coord(iz));
        static float Flat(Vector3 a, Vector3 b) { a.y = b.y = 0f; return Vector3.Distance(a, b); }

        void Awake()
        {
            car = GetComponent<VehicleController>();
            body = GetComponent<Rigidbody>();
            car.UseAi = true;
            car.Enterable = false;
            BuildExtras();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Next time this car may shoot at the hero.</summary>
        public float NextShot;
        int hp = 3;

        /// <summary>A bullet hit the car. Returns true once it is wrecked (and removed).</summary>
        public bool TakeHit()
        {
            hp--;
            if (hp > 0) return false;
            Destroy(gameObject);
            return true;
        }

        void Start()
        {
            nx = dx = Idx(transform.position.x);
            nz = dz = Idx(transform.position.z);
            PickNext();
        }

        void BuildExtras()
        {
            var vis = transform.Find("Visual");
            // Синяя полоса уже в процедурном кузове (CarBodyBuilder); мигалки ставим на крышу этого кузова.
            float roofY = CarBodyBuilder.Get("police").Box.max.y + 0.08f;
            lightA = Block(vis, "SirenBlue", new Vector3(-0.35f, roofY, -0.15f), new Vector3(0.5f, 0.16f, 0.4f), Palette.PoliceBlue).GetComponent<Renderer>();
            lightB = Block(vis, "SirenRed", new Vector3(0.35f, roofY, -0.15f), new Vector3(0.5f, 0.16f, 0.4f), Palette.Accent).GetComponent<Renderer>();
            blueOn = Palette.Mat(Palette.PoliceBlue, 2.2f);
            redOn = Palette.Mat(Palette.Accent, 2.2f);
            blueOff = Palette.Mat(Dim(Palette.PoliceBlue));
            redOff = Palette.Mat(Dim(Palette.Accent));
        }

        static Color Dim(Color c) => new Color(c.r * 0.4f, c.g * 0.4f, c.b * 0.4f, 1f);

        static Transform Block(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            return go.transform;
        }

        /// <summary>Move our target one crossing closer to the destination (the hero's crossing when chasing, a random one on patrol).</summary>
        void PickNext()
        {
            px = nx; pz = nz;
            var wanted = WantedSystem.Instance;
            if (wanted != null && wanted.Stars > 0)
            {
                var pp = wanted.PlayerPosition;
                dx = Idx(pp.x); dz = Idx(pp.z);
            }
            else if (nx == dx && nz == dz)
            {
                dx = Random.Range(0, Nodes); dz = Random.Range(0, Nodes);
            }
            int sx = Mathf.Clamp(dx - nx, -1, 1), sz = Mathf.Clamp(dz - nz, -1, 1);
            if (sx == 0 && sz == 0) return;
            bool moveX = sx != 0 && (sz == 0 || Mathf.Abs(dx - nx) >= Mathf.Abs(dz - nz));
            if (moveX) nx += sx; else nz += sz;
        }

        /// <summary>
        /// Куда ехать по дороге: точка на оси отрезка (прежний перекрёсток → следующий) чуть впереди машины.
        /// Так патруль держится дороги, а не срезает углы по тротуарам, парковым кварталам и деревьям.
        /// </summary>
        Vector3 RoadTarget(Vector3 pos, out Vector3 along)
        {
            var a = Node(px, pz); var b = Node(nx, nz);
            var ab = b - a; float len = ab.magnitude;
            if (len < 0.1f) { along = transform.forward; return b; }
            along = ab / len;
            float t = Mathf.Clamp(Vector3.Dot(pos - a, along), 0f, len);
            return a + along * Mathf.Min(t + 14f, len);
        }

        void PutOnRoad()
        {
            RoadTarget(transform.position, out var along);
            var a = Node(px, pz);
            float t = Mathf.Max(0f, Vector3.Dot(transform.position - a, along));
            var p = a + along * t; p.y = 0.45f;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.position = p;
            body.rotation = Quaternion.LookRotation(along, Vector3.up);
            transform.SetPositionAndRotation(p, body.rotation);
            stuckEvents = 0;
        }

        static bool ClearView(Vector3 a, Vector3 b)
        {
            a.y = b.y = 1.8f; // roof height, above our own collider
            if (!Physics.Linecast(a, b, out var hit, ~0, QueryTriggerInteraction.Ignore)) return true;
            var c = hit.collider;
            return c.GetComponentInParent<VehicleController>() != null || c.GetComponentInParent<PlayerController>() != null || c.GetComponentInParent<Pedestrian>() != null;
        }

        void Update()
        {
            var wanted = WantedSystem.Instance;
            if (wanted == null) return;
            bool chase = wanted.Stars > 0;
            var pos = transform.position;
            var pp = wanted.PlayerPosition;

            Vector3 target;
            bool direct = false;
            if (chase && Flat(pos, pp) < 35f && ClearView(pos, pp)) { direct = true; target = pp; }
            else
            {
                if (Flat(pos, Node(nx, nz)) < 8f) PickNext();
                target = RoadTarget(pos, out _);
            }

            var to = target - pos; to.y = 0f;
            float dist = to.magnitude;
            float ang = Vector3.SignedAngle(transform.forward, to, Vector3.up);
            float steer = Mathf.Clamp(ang / 25f, -1f, 1f);

            float limit = chase ? 17f : 10f;
            if (Mathf.Abs(ang) > 50f && dist < 25f) limit = 6f;
            if (direct && dist < 10f) limit = 8f;
            car.SpeedLimit = limit;

            float fwd = car.ForwardSpeed;
            float throttle = fwd > limit * 1.1f ? -0.4f : 1f;

            if (Time.time < reverseUntil) { car.AiInput = new Vector2(-steer, -1f); }
            else
            {
                // Wedged against a wall or a parked car: back out for a moment.
                if (throttle > 0.5f && Mathf.Abs(fwd) < 1f) stuck += Time.deltaTime; else stuck = 0f;
                if (stuck > 1.5f)
                {
                    reverseUntil = Time.time + 1.2f; stuck = 0f;
                    if (Time.time - lastStuckAt > 12f) stuckEvents = 0;
                    lastStuckAt = Time.time;
                    // Дал задний ход, но снова упёрся (дерево, фонарь, угол дома): ставим машину обратно на ось дороги, пока герой не смотрит.
                    if (++stuckEvents >= 2 && Flat(pos, pp) > 30f) { PutOnRoad(); return; }
                }
                car.AiInput = new Vector2(steer, throttle);
            }
            Flash(chase);
        }

        void Flash(bool on)
        {
            if (!on) { lightA.sharedMaterial = blueOff; lightB.sharedMaterial = redOff; return; }
            bool phase = Mathf.Repeat(Time.time * 3f, 1f) < 0.5f;
            lightA.sharedMaterial = phase ? blueOn : blueOff;
            lightB.sharedMaterial = phase ? redOff : redOn;
        }

        void OnCollisionEnter(Collision c)
        {
            // Ramming a patrol car is a crime; getting rammed during a chase is just the chase.
            if (WantedSystem.Instance == null || WantedSystem.Instance.Stars > 0) return;
            var other = c.collider.GetComponentInParent<VehicleController>();
            if (other != null && other.HasDriver && c.relativeVelocity.magnitude > 6f)
                WantedSystem.Report(transform.position, "Таран полиции!", false);
        }
    }
}
