using UnityEngine;

namespace BlackRussia
{
    /// <summary>NPC-машина: едет по маршруту кольца и тормозит перед препятствием.</summary>
    public class TrafficCar : MonoBehaviour
    {
        public Vector3[] route;
        public int index;
        public float cruiseSpeed = 8.5f;
        public float acceleration = 5f;
        public float turnRate = 80f;
        public float reachDistance = 3.5f;
        public float lookAhead = 7f;
        public float laneHeight = 0.62f;

        public float Speed { get; private set; }

        Rigidbody rb;
        float yaw;

        void Awake()
        {
            rb = GetComponent<Rigidbody>();
            yaw = transform.eulerAngles.y;
        }

        void FixedUpdate()
        {
            if (route == null || route.Length == 0) return;

            float dt = Time.fixedDeltaTime;
            Vector3 pos = transform.position;
            Vector3 target = route[index % route.Length];
            Vector3 toTarget = target - pos;
            toTarget.y = 0f;

            if (toTarget.magnitude <= reachDistance)
            {
                index = (index + 1) % route.Length;
                target = route[index];
                toTarget = target - pos;
                toTarget.y = 0f;
            }

            if (toTarget.sqrMagnitude < 0.01f) return;

            Vector3 dir = toTarget.normalized;
            float targetYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            yaw = Mathf.MoveTowardsAngle(yaw, targetYaw, turnRate * dt);

            Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            float want = cruiseSpeed;
            RaycastHit hit;
            Vector3 origin = pos + Vector3.up * 0.6f + forward * 2.4f;
            if (Physics.Raycast(origin, forward, out hit, lookAhead, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.transform.root != transform) want = 0f;
            }

            Speed = Mathf.MoveTowards(Speed, want, acceleration * dt);

            Vector3 next = pos + forward * Speed * dt;
            next.y = laneHeight;
            rb.MovePosition(next);
            rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));
        }
    }
}
