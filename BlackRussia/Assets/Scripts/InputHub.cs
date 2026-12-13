using UnityEngine;
using UnityEngine.InputSystem;

namespace BlackRussia
{
    /// <summary>One place for player input: the on-screen joystick/look pad on phones, keyboard and mouse in the Editor.</summary>
    public static class InputHub
    {
        public static Vector2 Joystick;
        static Vector2 look;

        public static Vector2 Move
        {
            get
            {
                var v = Joystick;
                var kb = Keyboard.current;
                if (kb != null)
                {
                    v.x += (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                    v.y += (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                }
                return Vector2.ClampMagnitude(v, 1f);
            }
        }

        public static bool ActionRequested;

        /// <summary>True once per press of the on-screen action button or the E key.</summary>
        public static bool TakeAction()
        {
            var kb = Keyboard.current;
            bool key = kb != null && kb.eKey.wasPressedThisFrame;
            bool tap = ActionRequested;
            ActionRequested = false;
            return key || tap;
        }

        public static bool FireRequested;

        /// <summary>True once per press of the FIRE button or the F key.</summary>
        public static bool TakeFire()
        {
            var kb = Keyboard.current;
            bool key = kb != null && kb.fKey.wasPressedThisFrame;
            bool tap = FireRequested;
            FireRequested = false;
            return key || tap;
        }

        public static void AddLook(Vector2 delta) => look += delta;

        /// <summary>Look movement accumulated since the last call (pixels); includes the mouse while the right button is held.</summary>
        public static Vector2 TakeLook()
        {
            var m = Mouse.current;
            if (m != null && m.rightButton.isPressed) look += m.delta.ReadValue();
            var d = look;
            look = Vector2.zero;
            return d;
        }
    }
}
