using UnityEngine;

namespace BlackRussia
{
    /// <summary>Собирает тач и клавиатуру в одно состояние ввода для игрока и машины.</summary>
    public class InputHub : MonoBehaviour
    {
        public static InputHub I { get; private set; }

        public VirtualJoystick joystick;
        public HoldButton brakeButton;
        public HoldButton gasButton;
        public TapButton actionButton;

        // Бой.
        public HoldButton fireButton;
        public TapButton aimButton;
        public TapButton reloadButton;
        public TapButton[] weaponButtons;

        public Vector2 Move { get; private set; }
        public bool Brake { get; private set; }
        public bool Gas { get; private set; }

        bool actionQueued;

        void Awake() { I = this; }
        void OnDestroy() { if (I == this) I = null; }

        void Update()
        {
            Vector2 move = joystick != null ? joystick.Value : Vector2.zero;
            bool brake = brakeButton != null && brakeButton.Held;
            bool gas = gasButton != null && gasButton.Held;

            if (actionButton != null && actionButton.Pressed)
            {
                actionButton.Pressed = false;
                actionQueued = true;
            }

            // Клавиатура — для проверки в редакторе.
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) move.y = 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) move.y = -1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) move.x = -1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) move.x = 1f;
            if (Input.GetKey(KeyCode.Space)) brake = true;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) gas = true;

            // Бой с клавиатуры — для проверки в редакторе.
            if (aimButton != null && Input.GetKeyDown(KeyCode.Q)) aimButton.Pressed = true;
            if (reloadButton != null && Input.GetKeyDown(KeyCode.R)) reloadButton.Pressed = true;
            if (weaponButtons != null)
            {
                for (int i = 0; i < weaponButtons.Length; i++)
                {
                    if (weaponButtons[i] != null && Input.GetKeyDown(KeyCode.Alpha1 + i)) weaponButtons[i].Pressed = true;
                }
            }
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.F)) actionQueued = true;

            Move = Vector2.ClampMagnitude(move, 1f);
            Brake = brake;
            Gas = gas;
        }

        public bool ConsumeAction()
        {
            if (!actionQueued) return false;
            actionQueued = false;
            return true;
        }
    }
}
