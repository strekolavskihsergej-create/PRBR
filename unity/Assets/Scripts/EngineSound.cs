using UnityEngine;

namespace BlackRussia
{
    /// <summary>Звук двигателя: петля генерируется в рантайме, высота тона растёт со скоростью.</summary>
    public class EngineSound : MonoBehaviour
    {
        public CarController car;
        public float idlePitch = 0.75f;
        public float maxPitch = 2.1f;
        public float idleVolume = 0.22f;
        public float maxVolume = 0.55f;

        AudioSource source;
        float pitch;
        float volume;

        public AudioSource Source { get { return source; } }

        void Awake()
        {
            if (car == null) car = GetComponent<CarController>();

            // Свой источник звука: на машине есть ещё визг тормозов.
            source = gameObject.AddComponent<AudioSource>();

            source.clip = BuildClip();
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            source.pitch = idlePitch;
            source.Play();

            pitch = idlePitch;
            volume = 0f;
        }

        void Update()
        {
            float maxSpeed = car != null && car.maxSpeedKmh > 1f ? car.maxSpeedKmh : 60f;
            float speed = car != null ? Mathf.Abs(car.SpeedKmh) : 0f;
            float ratio = Mathf.Clamp01(speed / maxSpeed);
            bool driving = car != null && car.hasDriver;

            float targetPitch = driving ? Mathf.Lerp(idlePitch, maxPitch, ratio) : idlePitch;
            float targetVolume = driving ? Mathf.Lerp(idleVolume, maxVolume, ratio) : idleVolume * 0.55f;

            pitch = Mathf.Lerp(pitch, targetPitch, 6f * Time.deltaTime);
            volume = Mathf.Lerp(volume, targetVolume, 5f * Time.deltaTime);

            if (source != null)
            {
                source.pitch = pitch;
                source.volume = volume;
            }
        }

        /// <summary>Секунда низкого тона с гармониками; частоты кратны 1 Гц, поэтому петля без щелчка.</summary>
        AudioClip BuildClip()
        {
            const int rate = 22050;
            var data = new float[rate];

            for (int i = 0; i < rate; i++)
            {
                float t = (float)i / rate;
                float v = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.55f
                        + Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.26f
                        + Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.13f
                        + Mathf.Sin(2f * Mathf.PI * 220f * t) * 0.06f;
                data[i] = Mathf.Clamp(v * 0.6f, -1f, 1f);
            }

            var clip = AudioClip.Create("EngineLoop", rate, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
