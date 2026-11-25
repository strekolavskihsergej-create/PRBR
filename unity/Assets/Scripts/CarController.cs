using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Аркадная машина на Rigidbody: разгон, торможение, задний ход после удержания
    /// тормоза (не более ~27% от максимума) и заезд на бордюр через step-up.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class CarController : MonoBehaviour
    {
        public float maxSpeedKmh = 62f;
        public float reverseSpeedKmh = 17f;      // ~27% от максимума
        public float acceleration = 8.5f;
        public float brakePower = 16f;
        public float reverseAcceleration = 5f;
        public float coastDrag = 2.2f;
        public float steerRate = 95f;
        public float grip = 7f;
        public float rideHeight = 0.62f;
        public float maxStepHeight = 0.28f;
        public float reverseHoldTime = 0.15f;

        /// <summary>Событие подъёма на ступеньку — для тряски камеры.</summary>
        public static event System.Action<float> StepUpEvent;

        public bool hasDriver;
        public Transform cameraTarget;
        public Transform[] wheelPivots;
        public float wheelRadius = 0.36f;

        const int GroundMask = 1; // слой Default: дорога, тротуары, дома

        Rigidbody rb;
        float brakeHold;
        float roll;
        bool reversing;
        bool grounded;

        public float SpeedKmh { get; private set; }
        public bool Reversing => reversing;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            rb.centerOfMass = new Vector3(0f, -0.2f, 0f);

            var col = GetComponent<Collider>();
            if (col != null)
            {
                // Аркадная модель сама решает, как гасить скорость, поэтому трение о землю
                // выключено: иначе физика съедает заданную скорость и машина не едет.
                var slick = new PhysicsMaterial("CarNoFriction")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounciness = 0f,
                    bounceCombine = PhysicsMaterialCombine.Minimum
                };
                col.sharedMaterial = slick;

                // Кузов стоит на земле колёсами: низ коллайдера — на rideHeight ниже центра.
                var box = col as BoxCollider;
                if (box != null)
                    box.center = new Vector3(box.center.x, -rideHeight + box.size.y * 0.5f, box.center.z);
            }
        }

        void FixedUpdate()
        {
            float dt = Time.fixedDeltaTime;

            grounded = Physics.Raycast(rb.position + Vector3.up * 0.1f, Vector3.down, 0.95f, GroundMask, QueryTriggerInteraction.Ignore);

            Vector3 fwd = transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 right = Vector3.Cross(Vector3.up, fwd);

            Vector3 vel = rb.linearVelocity;
            Vector3 flat = new Vector3(vel.x, 0f, vel.z);
            float fSpeed = Vector3.Dot(flat, fwd);
            float lSpeed = Vector3.Dot(flat, right);

            float gas = 0f;
            float steer = 0f;
            bool braking = false;

            if (hasDriver && InputHub.I != null)
            {
                Vector2 mv = InputHub.I.Move;
                gas = Mathf.Max(Mathf.Clamp01(mv.y), InputHub.I.Gas ? 1f : 0f);
                braking = InputHub.I.Brake || mv.y < -0.2f;
                steer = mv.x;
            }

            // Задний ход: держим тормоз, машина почти встала, прошло reverseHoldTime.
            if (braking && fSpeed < 1f) brakeHold += dt;
            else brakeHold = 0f;

            reversing = braking && fSpeed < 1.2f && brakeHold >= reverseHoldTime;

            float maxF = maxSpeedKmh / 3.6f;
            float maxR = reverseSpeedKmh / 3.6f;

            float newF;
            if (reversing)
                newF = Mathf.MoveTowards(fSpeed, -maxR, reverseAcceleration * dt);
            else if (braking)
                newF = Mathf.MoveTowards(fSpeed, 0f, brakePower * dt);
            else if (gas > 0.01f)
                newF = Mathf.MoveTowards(fSpeed, maxF * gas, acceleration * dt);
            else
                newF = Mathf.MoveTowards(fSpeed, 0f, coastDrag * dt);

            newF = Mathf.Clamp(newF, -maxR, maxF);

            // Поворот: зависит от скорости, при заднем ходе руль инвертируется.
            float speedAbs = Mathf.Abs(newF);
            float steerFactor = Mathf.Clamp01(speedAbs / 4f) * (1f - 0.35f * Mathf.Clamp01(speedAbs / maxF));
            if (grounded && Mathf.Abs(steer) > 0.01f)
            {
                float dir = newF < -0.1f ? -1f : 1f;
                rb.MoveRotation(rb.rotation * Quaternion.Euler(0f, steer * steerRate * steerFactor * dir * dt, 0f));
            }

            // Боковое скольжение гасим, в воздухе тяга не работает.
            lSpeed *= Mathf.Clamp01(1f - grip * dt);
            if (!grounded) newF = fSpeed;

            Vector3 newFlat = fwd * newF + right * lSpeed;
            rb.linearVelocity = new Vector3(newFlat.x, vel.y, newFlat.z);

            Vector3 v = rb.linearVelocity;
            SpeedKmh = new Vector2(v.x, v.z).magnitude * 3.6f;

            StepUp(fwd, newF);
        }

        /// <summary>Подъём на низкое препятствие (бордюр, поребрик) через step-up.</summary>
        void StepUp(Vector3 fwd, float fSpeed)
        {
            if (Mathf.Abs(fSpeed) < 0.4f) return;

            Vector3 dir = fSpeed >= 0f ? fwd : -fwd;

            // Уровень, на котором машина стоит сейчас.
            float groundY = rb.position.y - rideHeight + 0.02f;
            RaycastHit groundHit;
            if (Physics.Raycast(rb.position + Vector3.up * 0.1f, Vector3.down, out groundHit, 1.2f, GroundMask, QueryTriggerInteraction.Ignore))
                groundY = groundHit.point.y;

            // Луч идёт от переднего бампера у самой земли: из центра машины он не достаёт
            // до бордюра, потому что кузов выступает на два метра вперёд.
            float front = 2f;
            var box = GetComponent<Collider>() as BoxCollider;
            if (box != null) front = box.size.z * 0.5f;

            Vector3 origin = new Vector3(rb.position.x, groundY + 0.12f, rb.position.z) + dir * Mathf.Max(0.2f, front - 0.15f);
            RaycastHit hit;
            if (!Physics.Raycast(origin, dir, out hit, 0.9f, GroundMask, QueryTriggerInteraction.Ignore)) return;
            if (hit.normal.y > 0.75f) return; // это не ступенька, а склон

            Vector3 probe = new Vector3(hit.point.x, 0f, hit.point.z) + dir * 0.55f + Vector3.up * (maxStepHeight + 0.55f);
            RaycastHit top;
            if (!Physics.Raycast(probe, Vector3.down, out top, maxStepHeight + 1.1f, GroundMask, QueryTriggerInteraction.Ignore)) return;

            // Считаем от реальной высоты кузова: иначе на одном и том же бордюре
            // step-up срабатывал бы каждый кадр и машина взлетала.
            float baseY = Mathf.Max(groundY, rb.position.y - rideHeight);
            float rise = top.point.y - baseY;
            if (rise < 0.03f || rise > maxStepHeight) return; // стена или слишком высоко — не лезем

            rb.position = new Vector3(rb.position.x, rb.position.y + rise + 0.01f, rb.position.z);
            if (StepUpEvent != null) StepUpEvent(rise);

            Vector3 v = rb.linearVelocity;
            if (v.y < 0f) rb.linearVelocity = new Vector3(v.x, 0f, v.z);
        }

        void Update()
        {
            if (wheelPivots == null || wheelPivots.Length == 0) return;
            float ms = SpeedKmh / 3.6f;
            roll += ms / Mathf.Max(0.05f, wheelRadius) * Mathf.Rad2Deg * Time.deltaTime;
            if (roll > 360f) roll -= 360f;
            if (roll < -360f) roll += 360f;

            for (int i = 0; i < wheelPivots.Length; i++)
            {
                if (wheelPivots[i] == null) continue;
                wheelPivots[i].localRotation = Quaternion.Euler(roll, 0f, 0f);
            }
        }
    }
}
