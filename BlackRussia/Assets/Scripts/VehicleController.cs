using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// A car on Unity's WheelColliders: a spring and damper per wheel, tyre friction curves, rear-wheel drive with
    /// torque that fades with speed, front-wheel steering with less lock at speed, and anti-roll bars.
    /// About 1400 kg with a low centre of gravity: the body rolls and dives like a sedan, and the tyres slide past grip.
    /// The body and wheels are Quaternius models (CarModels): the wheel centres and radius come from the same numbers as the mesh.
    /// Input: InputHub while a driver is inside, otherwise AiInput when UseAi.
    /// x = steer (-1..1, positive is right); y = throttle (positive is forward, negative brakes or reverses).
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class VehicleController : MonoBehaviour
    {
        const float Mass = 1400f;
        const float EngineTorque = 1800f;   // N·m, shared by the two rear wheels at full throttle from rest
        const float ReverseTorque = 700f;   // N·m, shared by the rear wheels in reverse
        const float ServiceBrake = 2600f;   // N·m per wheel
        const float EngineBrake = 80f;      // N·m per wheel while coasting
        const float ParkBrake = 6000f;      // N·m per wheel, held when stopped with no input
        const float ReverseMax = 8f;        // m/s
        const float LockAtRest = 32f;       // steering angle in degrees, standing still
        const float LockAtSpeed = 7f;       // degrees, reached at SpeedForLock
        const float SpeedForLock = 18f;     // m/s
        const float AiLockAssist = 2f;      // AI drivers corner at speed with this much extra lock
        const float SuspensionTravel = 0.22f, Spring = 42000f, Damper = 4200f;
        const float AntiRollStiffness = 12000f;
        const float WheelMass = 20f;

        public bool HasDriver;
        public bool Enterable = true;
        /// <summary>When set (and nobody is driving) the car follows AiInput.</summary>
        public bool UseAi;
        public Vector2 AiInput;
        /// <summary>Speed the drive torque tapers to, m/s (26 m/s is about 94 km/h).</summary>
        public float SpeedLimit = 26f;
        public float ForwardSpeed { get; private set; }

        /// <summary>Модели гражданских машин (CarModels); повтор в списке — чаще встречается на улицах.</summary>
        public static readonly string[] CivilianModels = { "sedan", "sedan", "hatchback", "hatchback", "suv", "coupe", "sport", "taxi" };

        public static readonly System.Collections.Generic.List<VehicleController> All = new System.Collections.Generic.List<VehicleController>();

        Rigidbody rb;
        // Order: front-left, front-right, rear-left, rear-right.
        readonly WheelCollider[] wheels = new WheelCollider[4];
        readonly Transform[] steerPivots = new Transform[4];  // sits on the wheel centre, follows suspension and steering
        readonly Transform[] spinNodes = new Transform[4];    // the wheel mesh, rolls inside its pivot
        readonly float[] spin = new float[4];

        public static VehicleController Create(Vector3 position, float yaw, Color paint, string model = null)
        {
            var root = new GameObject("Car");
            // Built unrotated so that the body bounds are in car space; the heading is applied at the end.
            root.transform.position = position + Vector3.up * 0.5f;
            var body = root.AddComponent<Rigidbody>();
            body.mass = Mass;
            body.linearDamping = 0.02f;
            body.angularDamping = 0.4f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var v = root.AddComponent<VehicleController>();
            if (model == "taxi") paint = Palette.CarYellow;
            v.BuildBodyVisual(model ?? "sedan", paint);
            // Поворот надо отдать и самому телу: иначе физика с интерполяцией откатывает машину к нулевому курсу.
            var heading = Quaternion.Euler(0f, yaw, 0f);
            root.transform.rotation = heading;
            body.rotation = heading;
            body.position = root.transform.position;
            Physics.SyncTransforms();
            return v;
        }

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
        }

        void OnEnable() => All.Add(this);
        void OnDisable() => All.Remove(this);

        /// <summary>Body and four wheels from the Quaternius models (CarModels). The wheels and the chassis use the same sizes as the mesh.</summary>
        void BuildBodyVisual(string style, Color paint)
        {
            var model = CarModels.Get(style);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(transform, false);

            var body = new GameObject("Body");
            body.transform.SetParent(vis, false);
            body.AddComponent<MeshFilter>().sharedMesh = model.Body;
            body.AddComponent<MeshRenderer>().sharedMaterials = CarModels.Materials(model.BodyMaterials, paint, model.Livery, false);

            for (int i = 0; i < 4; i++)
            {
                // Pivot on the wheel centre: it follows the suspension and the steering; the wheel mesh rolls inside it.
                var pivot = new GameObject("WheelPivot" + i).transform;
                pivot.SetParent(vis, false);
                pivot.localPosition = model.WheelCentres[i];
                var wheel = new GameObject("Wheel");
                wheel.transform.SetParent(pivot, false);
                wheel.AddComponent<MeshFilter>().sharedMesh = model.Wheels[i];
                wheel.AddComponent<MeshRenderer>().sharedMaterials = CarModels.Materials(model.WheelMaterials, paint, false, true);
                steerPivots[i] = pivot;
                spinNodes[i] = wheel.transform;
            }

            SetupWheels(model.WheelCentres, model.WheelRadius);
            // The body bounds are in car space, where the wheel bottoms sit at -WheelRadius.
            BuildChassis(model.Box.min, model.Box.max, -model.WheelRadius);
        }

        /// <summary>Four WheelColliders at the given centres (car space). Also sets the centre of mass.</summary>
        void SetupWheels(Vector3[] centers, float radius)
        {
            float sumY = 0f;
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("WheelCollider" + i);
                go.transform.SetParent(transform, false);
                go.transform.localPosition = centers[i];
                var w = go.AddComponent<WheelCollider>();
                w.radius = radius;
                w.mass = WheelMass;
                w.suspensionDistance = SuspensionTravel;
                w.suspensionSpring = new JointSpring { spring = Spring, damper = Damper, targetPosition = 0.5f };
                w.forceAppPointDistance = 0f;
                w.forwardFriction = Grip(0.4f, 1.0f, 0.8f, 0.85f);
                w.sidewaysFriction = Grip(0.2f, 1.0f, 0.5f, 0.9f);
                wheels[i] = w;
                sumY += centers[i].y;
            }
            // Centre of mass a little above the axles, as on a real sedan.
            rb.centerOfMass = new Vector3(0f, sumY / 4f + 0.15f, 0f);
        }

        static WheelFrictionCurve Grip(float extremumSlip, float extremumValue, float asymptoteSlip, float asymptoteValue) =>
            new WheelFrictionCurve
            {
                extremumSlip = extremumSlip,
                extremumValue = extremumValue,
                asymptoteSlip = asymptoteSlip,
                asymptoteValue = asymptoteValue,
                stiffness = 1f,
            };

        /// <summary>
        /// Body collider. Its underside sits 0.3 m above the wheel bottoms, so it clears the 0.3 m kerbs
        /// of the sidewalks; with a lower underside the police cars wedged themselves on the kerbs.
        /// </summary>
        void BuildChassis(Vector3 lo, Vector3 hi, float wheelBottom)
        {
            float y0 = wheelBottom + 0.3f;
            var col = gameObject.AddComponent<BoxCollider>();
            col.center = new Vector3((lo.x + hi.x) * 0.5f, (y0 + hi.y) * 0.5f, (lo.z + hi.z) * 0.5f);
            col.size = new Vector3((hi.x - lo.x) * 0.9f, Mathf.Max(0.3f, hi.y - y0), (hi.z - lo.z) * 0.96f);
            col.material = new PhysicsMaterial("Car") { dynamicFriction = 0.05f, staticFriction = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum };
        }

        void FixedUpdate()
        {
            ForwardSpeed = Vector3.Dot(rb.linearVelocity, transform.forward);
            float fwd = ForwardSpeed;
            float speed = Mathf.Abs(fwd);

            float throttle = 0f, steer = 0f;
            if (HasDriver) { var input = InputHub.Move; throttle = input.y; steer = input.x; }
            else if (UseAi) { throttle = AiInput.y; steer = AiInput.x; }
            if (Mathf.Abs(throttle) > 0.05f) rb.WakeUp();

            // Steering: full lock when crawling, less at speed so the car does not spin out on a straight.
            float maxAngle = Mathf.Lerp(LockAtRest, LockAtSpeed, Mathf.Clamp01(speed / SpeedForLock));
            if (UseAi && !HasDriver) maxAngle *= AiLockAssist;
            float angle = Mathf.Clamp(steer, -1f, 1f) * maxAngle;
            wheels[0].steerAngle = angle;
            wheels[1].steerAngle = angle;

            // Drive and brakes. Drive falls off as the car nears SpeedLimit.
            float drive = 0f, brake = 0f;
            if (throttle > 0.05f)
            {
                if (fwd < -0.5f) brake = ServiceBrake * throttle; // reversing: brake first
                else drive = EngineTorque * throttle * Mathf.Clamp01(1f - fwd * fwd / (SpeedLimit * SpeedLimit));
            }
            else if (throttle < -0.05f)
            {
                if (fwd > 0.5f) brake = ServiceBrake * -throttle;
                else if (fwd > -ReverseMax) drive = -ReverseTorque * -throttle;
            }
            else
            {
                brake = speed < 0.5f ? ParkBrake : EngineBrake;
            }

            wheels[0].motorTorque = 0f;
            wheels[1].motorTorque = 0f;
            wheels[2].motorTorque = drive * 0.5f;
            wheels[3].motorTorque = drive * 0.5f;
            for (int i = 0; i < 4; i++) wheels[i].brakeTorque = brake;

            AntiRoll(wheels[0], wheels[1]);
            AntiRoll(wheels[2], wheels[3]);
        }

        /// <summary>Anti-roll bar: when one side of an axle is pressed down harder, push it back up and the other side down.</summary>
        void AntiRoll(WheelCollider a, WheelCollider b)
        {
            bool ga = a.GetGroundHit(out var ha);
            bool gb = b.GetGroundHit(out var hb);
            if (!ga || !gb) return;
            float force = (Travel(a, ha) - Travel(b, hb)) * AntiRollStiffness;
            rb.AddForceAtPosition(transform.up * -force, a.transform.position);
            rb.AddForceAtPosition(transform.up * force, b.transform.position);
        }

        /// <summary>How far the spring is compressed: 0 is fully extended, larger is more compressed.</summary>
        static float Travel(WheelCollider w, WheelHit hit) =>
            (-w.transform.InverseTransformPoint(hit.point).y - w.radius) / w.suspensionDistance;

        void Update()
        {
            // Wheels follow the physics: suspension travel moves them, steering turns the front pair, and rolling spins the mesh.
            for (int i = 0; i < 4; i++)
            {
                wheels[i].GetWorldPose(out var p, out _);
                steerPivots[i].position = p;
                steerPivots[i].localRotation = Quaternion.Euler(0f, wheels[i].steerAngle, 0f);
                spin[i] += wheels[i].rpm * 6f * Time.deltaTime;
                spinNodes[i].localRotation = Quaternion.Euler(spin[i], 0f, 0f);
            }
        }
    }
}
