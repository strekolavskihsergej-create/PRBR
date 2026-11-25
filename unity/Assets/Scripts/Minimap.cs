using UnityEngine;
using UnityEngine.UI;

namespace BlackRussia
{
    /// <summary>Радар: кольцо дороги, игрок в центре, машина и точки работы вокруг.</summary>
    public class Minimap : MonoBehaviour
    {
        public Transform player;
        public CarController car;

        public RectTransform[] roadLines;
        public Vector2[] roadCenters;
        public Vector2[] roadSizes;

        public RectTransform carMarker;
        public RectTransform[] jobMarkers;
        public Vector3[] jobPositions;

        public float pixelsPerMeter = 1f;

        void Update()
        {
            if (player == null) return;

            Vector3 p = player.transform.position;
            Vector2 origin = new Vector2(p.x, p.z);

            if (roadLines != null && roadCenters != null && roadSizes != null)
            {
                int count = Mathf.Min(roadLines.Length, Mathf.Min(roadCenters.Length, roadSizes.Length));
                for (int i = 0; i < count; i++)
                {
                    RectTransform line = roadLines[i];
                    if (line == null) continue;
                    line.anchoredPosition = (roadCenters[i] - origin) * pixelsPerMeter;
                    line.sizeDelta = roadSizes[i] * pixelsPerMeter;
                }
            }

            if (carMarker != null && car != null)
            {
                Vector3 c = car.transform.position;
                carMarker.anchoredPosition = (new Vector2(c.x, c.z) - origin) * pixelsPerMeter;
                carMarker.localRotation = Quaternion.Euler(0f, 0f, -car.transform.eulerAngles.y);
            }

            if (jobMarkers != null && jobPositions != null)
            {
                int count = Mathf.Min(jobMarkers.Length, jobPositions.Length);
                for (int i = 0; i < count; i++)
                {
                    if (jobMarkers[i] == null) continue;
                    Vector3 j = jobPositions[i];
                    jobMarkers[i].anchoredPosition = (new Vector2(j.x, j.z) - origin) * pixelsPerMeter;
                }
            }
        }
    }
}
