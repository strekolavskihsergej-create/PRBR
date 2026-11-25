using UnityEngine;
using UnityEngine.EventSystems;

namespace BlackRussia
{
    /// <summary>Экранный джойстик: тянем палец — получаем Normalized Vector2 (-1..1).</summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        public RectTransform area;
        public RectTransform knob;
        public float radius = 110f;

        public Vector2 Value { get; private set; }

        void Awake()
        {
            if (area == null) area = transform as RectTransform;
            Value = Vector2.zero;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            OnDrag(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (area == null) return;
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(area, eventData.position, eventData.pressEventCamera, out local))
                return;

            Vector2 v = Vector2.ClampMagnitude(local / radius, 1f);
            Value = v;
            if (knob != null) knob.anchoredPosition = v * radius;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            Value = Vector2.zero;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
        }
    }
}
