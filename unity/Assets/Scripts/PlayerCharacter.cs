using UnityEngine;

namespace BlackRussia
{
    /// <summary>Пешеход: ходьба относительно камеры, гравитация, поворот по движению.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerCharacter : MonoBehaviour
    {
        public float walkSpeed = 4.6f;
        public float acceleration = 18f;
        public float turnSpeed = 14f;
        public float gravity = -22f;
        public bool controlEnabled = true;

        CharacterController cc;
        float verticalSpeed;
        Vector3 horizontal;

        void Awake()
        {
            cc = GetComponent<CharacterController>();
        }

        void Update()
        {
            float dt = Time.deltaTime;

            Vector3 desired = Vector3.zero;
            if (controlEnabled && InputHub.I != null)
            {
                Vector2 mv = InputHub.I.Move;
                Transform cam = Camera.main != null ? Camera.main.transform : null;
                Vector3 fwd = cam != null ? cam.forward : Vector3.forward;
                Vector3 right = cam != null ? cam.right : Vector3.right;
                fwd.y = 0f; right.y = 0f;
                fwd.Normalize(); right.Normalize();

                desired = fwd * mv.y + right * mv.x;
                if (desired.sqrMagnitude > 1f) desired.Normalize();
                desired *= walkSpeed;
            }

            horizontal = Vector3.MoveTowards(horizontal, desired, acceleration * dt);

            if (cc.isGrounded)
            {
                if (verticalSpeed < 0f) verticalSpeed = -2f;
            }
            else
            {
                verticalSpeed += gravity * dt;
            }

            cc.Move((horizontal + Vector3.up * verticalSpeed) * dt);

            Vector3 flatDir = new Vector3(horizontal.x, 0f, horizontal.z);
            if (flatDir.sqrMagnitude > 0.05f)
            {
                Quaternion look = Quaternion.LookRotation(flatDir.normalized, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, look, turnSpeed * dt);
            }
        }
    }
}
