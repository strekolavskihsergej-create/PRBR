using UnityEngine;

namespace BlackRussia
{
    /// <summary>Шаги пешехода: короткий щелчок каждые пару метров.</summary>
    public class Footsteps : MonoBehaviour
    {
        public PlayerCharacter player;
        public float stepLength = 2.2f;
        public float volume = 0.2f;

        AudioSource source;
        Vector3 last;
        float walked;

        void Awake()
        {
            last = transform.position;

            source = gameObject.AddComponent<AudioSource>();
            source.clip = BuildClip();
            source.loop = false;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = volume;
        }

        void Update()
        {
            if (source == null) return;

            Vector3 now = transform.position;
            Vector3 delta = now - last;
            delta.y = 0f;
            last = now;

            if (player != null && !player.controlEnabled) return;

            walked += delta.magnitude;
            if (walked < stepLength) return;

            walked = 0f;
            source.pitch = Random.Range(0.9f, 1.15f);
            source.PlayOneShot(source.clip, volume);
        }

        AudioClip BuildClip()
        {
            const int rate = 22050;
            const int length = 2205; // 0.1 с
            var data = new float[length];

            for (int i = 0; i < length; i++)
            {
                float t = (float)i / length;
                float envelope = Mathf.Exp(-18f * t);
                float noise = Random.Range(-1f, 1f) * 0.35f + Mathf.Sin(2f * Mathf.PI * 160f * t) * 0.4f;
                data[i] = Mathf.Clamp(noise * envelope, -1f, 1f);
            }

            var clip = AudioClip.Create("Step", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
