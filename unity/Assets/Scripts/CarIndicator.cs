using UnityEngine;
using UnityEngine.UI;

namespace BlackRussia
{
    /// <summary>Маркер машины на экране: пешком показывает направление и расстояние до неё.</summary>
    public class CarIndicator : MonoBehaviour
    {
        public RectTransform root;
        public RectTransform arrow;
        public Text label;
        public PlayerCharacter player;
        public CarController car;
        public CarSeat seat;
        public float showDistance = 7f;

        Canvas canvas;

        void Awake()
        {
            canvas = GetComponentInParent<Canvas>();
        }

        void Update()
        {
            Camera cam = Camera.main;
            bool show = cam != null && car != null && player != null && seat != null
                        && !seat.Occupied && player.gameObject.activeSelf;

            if (!show)
            {
                Hide();
                return;
            }

            Vector3 delta = car.transform.position - player.transform.position;
            delta.y = 0f;
            float distance = delta.magnitude;

            if (distance < showDistance)
            {
                Hide();
                return;
            }

            if (root != null && !root.gameObject.activeSelf) root.gameObject.SetActive(true);

            Vector3 local = cam.transform.InverseTransformPoint(car.transform.position + Vector3.up);
            local.y = 0f;
            float angle = Mathf.Atan2(local.x, local.z);

            float scale = canvas != null ? Mathf.Max(0.01f, canvas.scaleFactor) : 1f;
            float radius = Mathf.Min(Screen.width, Screen.height) * 0.38f / scale;

            if (arrow != null)
                arrow.anchoredPosition = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
            if (label != null)
                label.text = Mathf.RoundToInt(distance) + " м";
        }

        void Hide()
        {
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }
    }
}
