using UnityEngine;

namespace BlackRussia
{
    /// <summary>Переключение день/ночь: солнце, туман, фон и фары машины.</summary>
    public class DayNight : MonoBehaviour
    {
        public Light sun;
        public Camera worldCamera;
        public Light[] headlights;
        public TapButton toggleButton;

        public bool night;

        static readonly Color DaySun = new Color(1f, 0.97f, 0.9f);
        static readonly Color NightSun = new Color(0.45f, 0.55f, 0.9f);
        static readonly Color DaySky = new Color(0.62f, 0.68f, 0.76f);
        static readonly Color NightSky = new Color(0.05f, 0.07f, 0.13f);

        void Awake()
        {
            if (sun == null) sun = RenderSettings.sun;
            if (worldCamera == null && Camera.main != null) worldCamera = Camera.main;
        }

        void Start()
        {
            Apply(false);
        }

        void Update()
        {
            if (toggleButton == null || !toggleButton.Pressed) return;
            toggleButton.Pressed = false;
            Apply(!night);
        }

        public void Apply(bool isNight)
        {
            night = isNight;

            if (sun != null)
            {
                sun.intensity = isNight ? 0.12f : 1.25f;
                sun.color = isNight ? NightSun : DaySun;
            }

            RenderSettings.ambientLight = (isNight ? new Color(0.24f, 0.28f, 0.40f) : new Color(0.55f, 0.58f, 0.63f)).linear;
            RenderSettings.fogColor = (isNight ? NightSky * 1.6f : DaySky).linear;

            if (worldCamera == null) worldCamera = Camera.main;
            if (worldCamera != null) worldCamera.backgroundColor = (isNight ? NightSky : DaySky).linear;

            if (headlights != null)
            {
                for (int i = 0; i < headlights.Length; i++)
                {
                    if (headlights[i] != null) headlights[i].enabled = isNight;
                }
            }
        }
    }
}
