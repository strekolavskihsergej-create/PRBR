using UnityEngine;

namespace BlackRussia
{
    /// <summary>Walks and runs the hero relative to the camera, gets in and out of cars, talks to passers-by.</summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        public CameraRig Rig;
        public TouchUi Ui;
        public VehicleController Vehicle;
        public float WalkSpeed = 4.5f;
        public float RunSpeed = 8f;
        public float Speed { get; private set; }
        public Transform VisualRoot => visual;
        public Humanoid Body => human;
        public Transform RightHand => human.RightHand;

        CharacterController cc;
        Humanoid human;
        Transform visual;
        float vertical;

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
            human = Humanoid.Build(transform, Palette.Jacket, Palette.Shadow, Palette.Shadow, Palette.Skin, "worker");
            visual = human.Root;
        }

        void HandleInteraction()
        {
            VehicleController nearCar = null;
            Pedestrian nearPed = null;
            QuestNpc nearQuest = null;
            Place nearPlace = null;
            if (Vehicle == null)
            {
                float best = 4.5f;
                foreach (var v in VehicleController.All)
                {
                    if (!v.Enterable) continue;
                    float d = Vector3.Distance(v.transform.position, transform.position);
                    if (d < best) { best = d; nearCar = v; }
                }
                if (nearCar == null)
                {
                    best = 2.6f;
                    foreach (var p in Pedestrian.All)
                    {
                        float d = Vector3.Distance(p.transform.position, transform.position);
                        if (d < best) { best = d; nearPed = p; }
                    }
                }
            }

            if (Vehicle == null && nearCar == null)
            {
                float bestQ = 3.2f;
                foreach (var q in QuestNpc.All)
                {
                    float d = Vector3.Distance(q.transform.position, transform.position);
                    if (d < bestQ) { bestQ = d; nearQuest = q; }
                }
            }

            if (Vehicle == null && nearCar == null)
            {
                float bestP = float.MaxValue;
                foreach (var pl in Place.All)
                {
                    float d = Vector3.Distance(pl.transform.position, transform.position);
                    if (d < pl.Reach && d < bestP) { bestP = d; nearPlace = pl; }
                }
            }

            // Walking away from the counter closes its menu.
            if (Ui != null && Ui.MenuOpen && !Ui.MenuPinned && (nearPlace == null || Vehicle != null)) Ui.CloseMenu();

            bool dialog = Ui != null && Ui.DialogOpen;
            bool pressed = InputHub.TakeAction() && !dialog;
            if (Ui != null)
                Ui.SetAction(dialog ? null : Vehicle != null ? "Выйти" : nearCar != null ? "Сесть" : nearPlace != null ? nearPlace.Prompt : (nearQuest != null || nearPed != null) ? "Поговорить" : null);
            if (pressed)
            {
                if (Vehicle != null) Exit();
                else if (nearCar != null) Enter(nearCar);
                else if (nearPlace != null) nearPlace.Use?.Invoke();
                else if (nearQuest != null) QuestSystem.Instance?.Talk(nearQuest);
                else if (nearPed != null && Ui != null) Ui.Toast(nearPed.Talk(transform), 3f);
            }
            if (Vehicle != null) { transform.position = Vehicle.transform.position; Speed = 0f; }
        }

        void Enter(VehicleController v)
        {
            Vehicle = v;
            v.HasDriver = true;
            WantedSystem.Report(v.transform.position, "Угон! Вас заметили.", true);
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

        /// <summary>Police take the hero to the station: out of any car, back to the start crossing.</summary>
        public void Arrest(Vector3 spot)
        {
            if (Vehicle != null) Exit();
            cc.enabled = false;
            transform.position = spot;
            cc.enabled = true;
            vertical = 0f;
            Speed = 0f;
        }

        void Update()
        {
            HandleInteraction();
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
            human.Animate(Speed, RunSpeed);
        }
    }
}
