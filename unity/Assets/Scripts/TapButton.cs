using UnityEngine;
using UnityEngine.EventSystems;

namespace BlackRussia
{
    /// <summary>Кнопка одного нажатия (сесть в машину / выйти).</summary>
    public class TapButton : MonoBehaviour, IPointerClickHandler
    {
        public bool Pressed;

        public void OnPointerClick(PointerEventData eventData) { Pressed = true; }
    }
}
