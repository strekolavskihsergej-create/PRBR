using UnityEngine;

namespace BlackRussia
{
    /// <summary>Визг тормозов на скорости.</summary>
    public class BrakeSqueal : MonoBehaviour
    {
        public CarController car;
        public float minSpeed = 15f;
        public float maxVolume = 0.22f;

        AudioSource source;
        float level;

        void Awake()
        {
            if (car == null) car = GetComponent<CarController>();

            source = gameObject.AddComponent<AudioSource>();
            source.clip = BuildClip();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.Play();
        }

        void Update()
        {
            if (source == null) return;

            bool braking = car != null && car.hasDriver && InputHub.I != null && InputHub.I.Brake && car.SpeedKmh > minSpeed;
            level = Mathf.MoveTowards(level, braking ? maxVolume : 0f, Time.deltaTime * 1.5f);

            source.volume = level;
            source.pitch = 0.9f + Mathf.Clamp01(car != null ? car.SpeedKmh / 60f : 0f) * 0.45f;
        }

        AudioClip BuildClip()
        {
            const int rate = 22050;
            const int length = rate / 2; // 0.5 с
            var data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                // Скрип: высокий тон с дрожью и небольшим шипением.
                float tone = Mathf.Sin(2f * Mathf.PI * 1450f * t) * 0.35f
                           + Mathf.Sin(2f * Mathf.PI * 2200f * t) * 0.18f;
                float wobble = 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 6f * t);
                float hiss = Random.Range(-1f, 1f) * 0.08f;
                data[i] = Mathf.Clamp((tone * wobble + hiss) * 0.4f, -1f, 1f);
            }

            var clip = AudioClip.Create("BrakeSqueal", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
