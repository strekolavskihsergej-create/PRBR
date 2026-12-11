using UnityEngine;

namespace BlackRussia
{
    /// <summary>Walks and runs the hero relative to the camera. The body is built from low-poly primitives in palette colours.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public CameraRig Rig;
        public TouchUi Ui;
        public VehicleController Vehicle;
        public float WalkSpeed = 4.5f;
        public float RunSpeed = 8f;
        public float Speed { get; private set; }

        CharacterController cc;
        Transform visual, legL, legR, armL, armR, body;
        float vertical;
        float phase;

        public static PlayerController Create(Vector3 position)
        {
            var go = new GameObject("Player");
            go.transform.position = position;
            var cc = go.AddComponent<CharacterController>();
            cc.height = 1.8f; cc.radius = 0.35f; cc.center = new Vector3(0, 0.9f, 0);
            return go.AddComponent<PlayerController>();
        }

        void Awake()
        {
            cc = GetComponent<CharacterController>();
            BuildBody();
        }

        void BuildBody()
        {
            visual = new GameObject("Visual").transform;
            visual.SetParent(transform, false);
            body = Part(PrimitiveType.Cube, "Torso", new Vector3(0, 1.1f, 0), new Vector3(0.62f, 0.7f, 0.36f), Palette.Jacket);
            body.localRotation = Quaternion.Euler(0, 0, 0);
            var head = Part(PrimitiveType.Cube, "Head", new Vector3(0, 1.67f, 0), new Vector3(0.38f, 0.38f, 0.38f), Palette.Skin);
            head.localRotation = Quaternion.Euler(0, 45f, 0);
            Part(PrimitiveType.Cube, "Hair", new Vector3(0, 1.88f, -0.02f), new Vector3(0.42f, 0.14f, 0.42f), Palette.Shadow).localRotation = Quaternion.Euler(0, 45f, 0);
            legL = Part(PrimitiveType.Cube, "LegL", new Vector3(-0.16f, 0.4f, 0), new Vector3(0.22f, 0.8f, 0.24f), Palette.Shadow);
            legR = Part(PrimitiveType.Cube, "LegR", new Vector3(0.16f, 0.4f, 0), new Vector3(0.22f, 0.8f, 0.24f), Palette.Shadow);
            armL = Part(PrimitiveType.Cube, "ArmL", new Vector3(-0.42f, 1.15f, 0), new Vector3(0.16f, 0.62f, 0.2f), Palette.Jacket);
            armR = Part(PrimitiveType.Cube, "ArmR", new Vector3(0.42f, 1.15f, 0), new Vector3(0.16f, 0.62f, 0.2f), Palette.Jacket);
        }

        Transform Part(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.GetComponent<Renderer>().sharedMaterial = Palette.Mat(color);
            go.transform.SetParent(visual, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            return go.transform;
        }

        void HandleVehicle()
        {
            VehicleController near = null;
            if (Vehicle == null)
            {
                float best = 4.5f;
                foreach (var v in VehicleController.All)
                {
                    float d = Vector3.Distance(v.transform.position, transform.position);
                    if (d < best) { best = d; near = v; }
                }
            }

            bool pressed = InputHub.TakeAction();
            if (Ui != null) Ui.SetAction(Vehicle != null ? "Выйти" : near != null ? "Сесть" : null);
            if (pressed)
            {
                if (Vehicle != null) Exit();
                else if (near != null) Enter(near);
            }
            if (Vehicle != null) { transform.position = Vehicle.transform.position; Speed = 0f; }
        }

        void Enter(VehicleController v)
        {
            Vehicle = v;
            v.HasDriver = true;
            cc.enabled = false;
            visual.gameObject.SetActive(false);
            if (Rig != null) Rig.Drive(v);
        }

        void Exit()
        {
            var v = Vehicle;
            Vehicle = null;
            v.HasDriver = false;
            var spot = v.transform.position - v.transform.right * 2.4f;
            spot.y = 0.2f;
            transform.position = spot;
            cc.enabled = true;
            visual.gameObject.SetActive(true);
            visual.rotation = Quaternion.Euler(0f, v.transform.eulerAngles.y, 0f);
            vertical = 0f;
            if (Rig != null) Rig.Walk(transform);
        }

        void Update()
        {
            HandleVehicle();
            if (Vehicle != null) return;
            var input = InputHub.Move;
            var yaw = Rig != null ? Rig.Yaw : 0f;
            var fwd = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
            var right = Quaternion.Euler(0, yaw, 0) * Vector3.right;
            var dir = fwd * input.y + right * input.x;

            float target = input.magnitude > 0.85f ? RunSpeed : WalkSpeed;
            Speed = Mathf.MoveTowards(Speed, dir.sqrMagnitude > 0.001f ? target * Mathf.Clamp01(input.magnitude * 1.2f) : 0f, 30f * Time.deltaTime);

            vertical = cc.isGrounded ? -1f : vertical - 20f * Time.deltaTime;
            var move = dir.normalized * Speed + Vector3.up * vertical;
            cc.Move(move * Time.deltaTime);

            if (dir.sqrMagnitude > 0.001f)
            {
                var want = Quaternion.LookRotation(dir, Vector3.up);
                visual.rotation = Quaternion.RotateTowards(visual.rotation, want, 720f * Time.deltaTime);
            }
            Animate();
        }

        void Animate()
        {
            float t = Time.time;
            if (Speed > 0.2f)
            {
                phase += Time.deltaTime * Speed * 1.9f;
                float swing = Mathf.Sin(phase) * Mathf.Clamp(Speed / RunSpeed, 0.35f, 1f) * 42f;
                legL.localRotation = Quaternion.Euler(swing, 0, 0);
                legR.localRotation = Quaternion.Euler(-swing, 0, 0);
                armL.localRotation = Quaternion.Euler(-swing, 0, 0);
                armR.localRotation = Quaternion.Euler(swing, 0, 0);
                body.localPosition = new Vector3(0, 1.1f + Mathf.Abs(Mathf.Sin(phase)) * 0.04f, 0);
            }
            else
            {
                // Idle: the body breathes so the hero never reads as a statue.
                legL.localRotation = legR.localRotation = armL.localRotation = armR.localRotation = Quaternion.identity;
                body.localPosition = new Vector3(0, 1.1f + Mathf.Sin(t * 3.8f) * 0.012f, 0);
            }
        }
    }
}
