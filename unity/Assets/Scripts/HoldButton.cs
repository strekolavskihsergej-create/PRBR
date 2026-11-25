using UnityEngine;
using UnityEngine.EventSystems;

namespace BlackRussia
{
    /// <summary>Кнопка, которая считается нажатой, пока палец на ней (газ / тормоз).</summary>
    public class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        public bool Held { get; private set; }

        public void OnPointerDown(PointerEventData eventData) { Held = true; }
        public void OnPointerUp(PointerEventData eventData) { Held = false; }

        void OnDisable() { Held = false; }
    }
}
