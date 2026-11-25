using UnityEngine;

namespace BlackRussia
{
    /// <summary>Базовые настройки производительности под мобильный билд.</summary>
    public class PerformanceSetup : MonoBehaviour
    {
        public int targetFps = 60;
        public float shadowDistance = 45f;

        void Awake()
        {
            Application.targetFrameRate = targetFps;
            QualitySettings.vSyncCount = 0;
            QualitySettings.shadowDistance = shadowDistance;
            QualitySettings.shadowCascades = 1;
        }
    }
}
