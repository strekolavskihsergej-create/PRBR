using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Arcade car: a Rigidbody held up by four ray-cast springs, driven by direct forces.
    /// Throttle/steer come from InputHub while a driver is inside; otherwise the car just parks.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        const float SpringRest = 1.5f, Spring = 15000f, Damper = 2200f;
        const float EngineForce = 9500f, BrakeForce = 16000f, MaxSpeed = 26f, ReverseMax = 8f;
        const float SteerRate = 1.7f, Grip = 9f;
        static readonly Vector3[] Corners =
        {
            new Vector3(-0.85f, 0.8f, 1.35f), new Vector3(0.85f, 0.8f, 1.35f),
            new Vector3(-0.85f, 0.8f, -1.35f), new Vector3(0.85f, 0.8f, -1.35f),
        };

        public bool HasDriver;
        public bool Enterable = true;
        /// <summary>When set (and nobody is driving) the car follows AiInput: x = steer, y = throttle.</summary>
        public bool UseAi;
        public Vector2 AiInput;
        public float SpeedLimit = MaxSpeed;
        public float ForwardSpeed { get; private set; }
        Rigidbody rb;
        Transform[] wheels;
        Transform[] frontPivots;
        float spin, steerVisual;

        /// <summary>Модели Kenney Car Kit (CC0) для гражданских машин.</summary>
        public static readonly string[] CivilianModels = { "sedan", "sedan-sports", "hatchback-sports", "suv", "suv-luxury", "van", "taxi", "delivery" };

        const float ModelScale = 1.4f;
        float wheelRadius = 0.35f;

        public static VehicleController Create(Vector3 position, float yaw, Color paint, string model = null)
        {
            var root = new GameObject("Car");
            root.transform.SetPositionAndRotation(position + Vector3.up * 0.5f, Quaternion.Euler(0, yaw, 0));
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1200f;
            rb.centerOfMass = new Vector3(0, -0.25f, 0);
            rb.linearDamping = 0.05f;
            rb.angularDamping = 1.5f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.35f, 0);
            col.size = new Vector3(1.9f, 0.8f, 4.1f);
            var mat = new PhysicsMaterial("Car") { dynamicFriction = 0.05f, staticFriction = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum };
            col.material = mat;
            var v = root.AddComponent<VehicleController>();
            if (model == null || !v.BuildModelVisual(model)) v.BuildVisual(paint);
            return v;
        }

        /// <summary>Готовая модель вместо кубиков: кузов и четыре колеса. false, если модели нет.</summary>
        bool BuildModelVisual(string model)
        {
            var prefab = Resources.Load<GameObject>("Kenney/Cars/" + model);
            if (prefab == null) return false;

            var vis = new GameObject("Visual").transform;
            vis.SetParent(transform, false);
            var m = Instantiate(prefab, vis);
            m.name = "Model";
            m.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            m.transform.localScale = Vector3.one * ModelScale;
            foreach (var c in m.GetComponentsInChildren<Collider>()) Destroy(c);

            wheels = new Transform[4];
            frontPivots = new Transform[2];
            string[] names = { "wheel-front-left", "wheel-front-right", "wheel-back-left", "wheel-back-right" };
            for (int i = 0; i < 4; i++)
            {
                var w = m.transform.Find(names[i]);
                if (w == null) { Destroy(vis.gameObject); return false; }
                // Опора для поворота руля стоит в центре колеса, само колесо крутится внутри неё.
                var pivot = new GameObject("WheelPivot" + i).transform;
                pivot.SetParent(m.transform, false);
                pivot.localPosition = w.localPosition;
                w.SetParent(pivot, false);
                w.localPosition = Vector3.zero;
                wheels[i] = w;
                if (i < 2) frontPivots[i] = pivot;
            }
            wheelRadius = 0.3f * ModelScale;
            return true;
        }

        public static readonly System.Collections.Generic.List<VehicleController> All = new System.Collections.Generic.List<VehicleController>();
        static readonly RaycastHit[] hits = new RaycastHit[8];

        void Awake() { rb = GetComponent<Rigidbody>(); }
        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Distance to the nearest ground below, skipping the car's own collider (the ray starts inside it); -1 if none.</summary>
        float GroundDistance(Vector3 origin)
        {
            int n = Physics.RaycastNonAlloc(origin, -transform.up, hits, SpringRest, ~0, QueryTriggerInteraction.Ignore);
            float best = -1f;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].rigidbody == rb) continue;
                if (best < 0f || hits[i].distance < best) best = hits[i].distance;
            }
            return best;
        }

        void BuildVisual(Color paint)
        {
            var vis = new GameObject("Visual").transform;
            vis.SetParent(transform, false);
            Part(vis, "Body", new Vector3(0, 0.25f, 0), new Vector3(1.85f, 0.7f, 4.1f), paint);
            Part(vis, "Cabin", new Vector3(0, 0.88f, -0.15f), new Vector3(1.6f, 0.62f, 2.1f), paint);
            Part(vis, "Windows", new Vector3(0, 0.9f, -0.15f), new Vector3(1.64f, 0.42f, 1.9f), Palette.Glass);
            Part(vis, "Hood", new Vector3(0, 0.62f, 1.35f), new Vector3(1.7f, 0.1f, 1.3f), paint);
            Part(vis, "LightL", new Vector3(-0.62f, 0.38f, 2.06f), new Vector3(0.38f, 0.2f, 0.06f), Palette.Light);
            Part(vis, "LightR", new Vector3(0.62f, 0.38f, 2.06f), new Vector3(0.38f, 0.2f, 0.06f), Palette.Light);
            Part(vis, "TailL", new Vector3(-0.62f, 0.38f, -2.06f), new Vector3(0.38f, 0.2f, 0.06f), Palette.Accent);
            Part(vis, "TailR", new Vector3(0.62f, 0.38f, -2.06f), new Vector3(0.38f, 0.2f, 0.06f), Palette.Accent);

            wheels = new Transform[4];
            frontPivots = new Transform[2];
            for (int i = 0; i < 4; i++)
            {
                float x = (i % 2 == 0 ? -1f : 1f) * 0.98f;
                float z = i < 2 ? 1.35f : -1.35f;
                var pivot = new GameObject("WheelPivot" + i).transform;
                pivot.SetParent(vis, false);
                pivot.localPosition = new Vector3(x, -0.15f, z);
                var w = Part(pivot, "Wheel", Vector3.zero, new Vector3(0.28f, 0.7f, 0.7f), Palette.Tyre);
                wheels[i] = w;
                if (i < 2) frontPivots[i] = pivot;
            }
        }

        static Transform Part(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color, color == Palette.Light ? 0.6f : 0f);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            return go.transform;
        }

        void FixedUpdate()
        {
            // Suspension: four springs along the car's own "up".
            int grounded = 0;
            foreach (var c in Corners)
            {
                var origin = transform.TransformPoint(c);
                float dist = GroundDistance(origin);
                if (dist < 0f) continue;
                grounded++;
                float compression = SpringRest - dist;
                float vel = Vector3.Dot(rb.GetPointVelocity(origin), transform.up);
                float force = Mathf.Max(0f, compression * Spring - vel * Damper);
                rb.AddForceAtPosition(transform.up * force, origin);
            }

            ForwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
            if (grounded < 2) return;

            float throttle = 0f, steer = 0f;
            if (HasDriver)
            {
                var input = InputHub.Move;
                throttle = input.y;
                steer = input.x;
            }
            else if (UseAi)
            {
                throttle = AiInput.y;
                steer = AiInput.x;
            }

            // Engine / brake
            if (throttle > 0.05f)
            {
                float push = ForwardSpeed < -0.5f ? BrakeForce : EngineForce * Mathf.Clamp01(1f - ForwardSpeed / SpeedLimit);
                rb.AddForce(transform.forward * push * throttle);
            }
            else if (throttle < -0.05f)
            {
                if (ForwardSpeed > 0.5f) rb.AddForce(-transform.forward * BrakeForce * -throttle);
                else if (ForwardSpeed > -ReverseMax) rb.AddForce(transform.forward * EngineForce * 0.6f * throttle);
            }
            else
            {
                // Coast to a stop
                rb.AddForce(-transform.forward * ForwardSpeed * 350f);
            }

            // Steering: yaw rate grows with speed and flips when reversing.
            float grip = Mathf.Clamp01(Mathf.Abs(ForwardSpeed) / 5f);
            float yawTarget = steer * SteerRate * grip * Mathf.Sign(ForwardSpeed == 0f ? 1f : ForwardSpeed);
            var av = rb.angularVelocity;
            av.y = Mathf.Lerp(av.y, yawTarget, 8f * Time.fixedDeltaTime);
            rb.angularVelocity = av;

            // Side grip so the car follows its nose instead of sliding like on ice.
            float lateral = Vector3.Dot(rb.linearVelocity, transform.right);
            rb.AddForce(-transform.right * lateral * rb.mass * Grip);
        }

        void Update()
        {
            // Wheels roll with the car; the front pair turns with the steering.
            spin += ForwardSpeed * Time.deltaTime / wheelRadius * Mathf.Rad2Deg;
            float steer = HasDriver ? InputHub.Move.x : UseAi ? AiInput.x : 0f;
            steerVisual = Mathf.Lerp(steerVisual, steer * 28f, 10f * Time.deltaTime);
            for (int i = 0; i < 4; i++) wheels[i].localRotation = Quaternion.Euler(spin, 0, 0);
            for (int i = 0; i < 2; i++) frontPivots[i].localRotation = Quaternion.Euler(0, steerVisual, 0);
        }
    }
}
