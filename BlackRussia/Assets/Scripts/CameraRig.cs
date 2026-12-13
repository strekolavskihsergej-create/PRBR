using Unity.Cinemachine;
using UnityEngine;

namespace BlackRussia
{
    /// <summary>The thing the Cinemachine camera follows: sits at the player's shoulder and turns with the look input.</summary>
    public class CameraRig : MonoBehaviour
    {
        public Transform Player;
        public float Yaw = 20f;
        public float Pitch = 18f;
        const float Sensitivity = 0.18f;
        public CinemachineThirdPersonFollow Body;
        VehicleController car;

        public void Drive(VehicleController v) { car = v; Player = v.transform; Body.CameraDistance = 9.5f; }
        public void Walk(Transform hero) { car = null; Player = hero; Body.CameraDistance = 6.5f; }

        public static CameraRig Create(Transform player)
        {
            var rig = new GameObject("CameraRig").AddComponent<CameraRig>();
            rig.Player = player;

            var cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            if (cam.GetComponent<CinemachineBrain>() == null) cam.gameObject.AddComponent<CinemachineBrain>();
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 400f;
            cam.fieldOfView = 60f;

            var vcam = new GameObject("CM Third Person").AddComponent<CinemachineCamera>();
            vcam.Follow = rig.transform;
            // Объектив берёт камера Cinemachine, а не Camera: без этого дальняя плоскость остаётся 5000 м.
            var lens = vcam.Lens;
            lens.FarClipPlane = 300f;
            lens.NearClipPlane = 0.3f;
            vcam.Lens = lens;
            var body = vcam.gameObject.AddComponent<CinemachineThirdPersonFollow>();
            body.CameraDistance = 6.5f;
            body.ShoulderOffset = new Vector3(0.5f, 0f, 0f);
            body.VerticalArmLength = 0.2f;
            body.Damping = new Vector3(0.1f, 0.25f, 0.2f);
            rig.Body = body;
            vcam.gameObject.AddComponent<CinemachineRotateWithFollowTarget>();
            return rig;
        }

        void LateUpdate()
        {
            if (Player == null) return;
            var look = InputHub.TakeLook();
            Yaw += look.x * Sensitivity;
            Pitch = Mathf.Clamp(Pitch - look.y * Sensitivity, -5f, 55f);
            // Behind the wheel the camera swings round to follow the car's nose unless the player is looking around.
            if (car != null && look.sqrMagnitude < 0.01f && car.ForwardSpeed > 2f)
                Yaw = Mathf.MoveTowardsAngle(Yaw, car.transform.eulerAngles.y, 70f * Time.deltaTime);
            transform.position = Player.position + Vector3.up * (car != null ? 1.2f : 1.5f);
            transform.rotation = Quaternion.Euler(Pitch, Yaw, 0f);
        }
    }
}
