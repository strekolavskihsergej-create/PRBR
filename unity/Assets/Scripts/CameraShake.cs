using UnityEngine;

namespace BlackRussia
{
    /// <summary>Короткая тряска камеры на подъёме по бордюру.</summary>
    [DefaultExecutionOrder(200)]
    public class CameraShake : MonoBehaviour
    {
        public float magnitude = 0.09f;
        public float duration = 0.22f;

        float left;

        void OnEnable() { CarController.StepUpEvent += OnStepUp; }
        void OnDisable() { CarController.StepUpEvent -= OnStepUp; }

        void OnStepUp(float rise) { left = duration; }

        void LateUpdate()
        {
            if (left <= 0f) return;

            left -= Time.deltaTime;
            float k = Mathf.Clamp01(left / Mathf.Max(0.01f, duration));
            Vector3 offset = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), 0f) * (magnitude * k);
            transform.position += offset;
        }
    }
}
