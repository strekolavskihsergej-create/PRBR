using UnityEngine;

namespace BlackRussia
{
    /// <summary>Камера от третьего лица со сглаживанием и защитой от прохода через стены.</summary>
    public class ThirdPersonCamera : MonoBehaviour
    {
        public Transform target;
        public float distance = 5.5f;
        public float height = 2.4f;
        public float lookHeight = 1.3f;
        public float smooth = 7f;
        public LayerMask collisionMask = 1;

        public float aimDistance = 3.2f;
        public float aimHeight = 1.9f;
        public float aimFov = 46f;
        public float normalFov = 55f;

        Vector3 currentVelocity;
        bool aiming;
        float normalDistance;
        float normalHeight;
        Camera camComp;

        void Awake()
        {
            normalDistance = distance;
            normalHeight = height;
            camComp = GetComponent<Camera>();
            if (camComp != null) normalFov = camComp.fieldOfView;
        }

        public void SetAim(bool on)
        {
            aiming = on;
        }

        public void Attach(Transform newTarget, float dist, float h)
        {
            target = newTarget;
            distance = dist;
            height = h;
            normalDistance = dist;
            normalHeight = h;
            currentVelocity = Vector3.zero;

            if (newTarget == null) return;

            Vector3 back = newTarget.rotation * Vector3.back;
            back.y = 0f;
            if (back.sqrMagnitude < 0.001f) back = Vector3.back;
            back.Normalize();

            transform.position = newTarget.position + back * dist + Vector3.up * h;
            Vector3 look = newTarget.position + Vector3.up * lookHeight;
            if ((look - transform.position).sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.LookRotation(look - transform.position);
        }

        void LateUpdate()
        {
            if (target == null) return;

            Vector3 back = target.rotation * Vector3.back;
            back.y = 0f;
            if (back.sqrMagnitude < 0.001f) back = Vector3.back;
            back.Normalize();

            float useDistance = aiming ? Mathf.Min(distance, aimDistance) : distance;
            float useHeight = aiming ? aimHeight : height;

            if (camComp != null) camComp.fieldOfView = Mathf.Lerp(camComp.fieldOfView, aiming ? aimFov : normalFov, 8f * Time.deltaTime);

            Vector3 pivot = target.position + Vector3.up * lookHeight;
            Vector3 desired = target.position + back * useDistance + Vector3.up * useHeight;

            Vector3 dir = desired - pivot;
            float len = dir.magnitude;
            if (len > 0.01f)
            {
                RaycastHit hit;
                if (Physics.SphereCast(pivot, 0.35f, dir / len, out hit, len, collisionMask, QueryTriggerInteraction.Ignore))
                    desired = pivot + dir / len * Mathf.Max(1.5f, hit.distance - 0.25f);
            }

            transform.position = Vector3.SmoothDamp(transform.position, desired, ref currentVelocity, 1f / Mathf.Max(0.01f, smooth));

            Vector3 lookDir = pivot - transform.position;
            if (lookDir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), 10f * Time.deltaTime);
        }
    }
}
