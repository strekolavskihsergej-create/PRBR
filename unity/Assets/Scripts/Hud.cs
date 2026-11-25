using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace BlackRussia
{
    /// <summary>HUD: деньги, FPS, скорость, всплывающие сообщения и кнопка действия.</summary>
    public class Hud : MonoBehaviour
    {
        public Text moneyText;
        public Text fpsText;
        public Text speedText;
        public Text toastText;
        public GameObject actionButton;
        public Text actionLabel;

        public CarController car;
        public int money = 15000;

        /// <summary>Кто сейчас владеет кнопкой действия (машина или точка работы).</summary>
        public object interactOwner;

        float fpsTimer;
        int fpsFrames;
        int shownFps;
        float toastTimer;

        void Start()
        {
            if (fpsText != null) fpsText.text = "— FPS";
            if (toastText != null) toastText.enabled = false;
        }

        void Update()
        {
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.25f)
            {
                shownFps = Mathf.RoundToInt(fpsFrames / fpsTimer);
                fpsFrames = 0;
                fpsTimer = 0f;
                if (fpsText != null) fpsText.text = shownFps + " FPS";
            }

            if (moneyText != null) moneyText.text = FormatMoney(money);

            if (speedText != null)
            {
                bool driving = car != null && car.hasDriver;
                speedText.enabled = driving;
                if (driving) speedText.text = Mathf.RoundToInt(car.SpeedKmh) + " км/ч" + (car.Reversing ? "  ·  R" : "");
            }

            UpdateToast();
        }

        void UpdateToast()
        {
            if (toastText == null) return;

            if (toastTimer <= 0f)
            {
                if (toastText.enabled) toastText.enabled = false;
                return;
            }

            toastTimer -= Time.unscaledDeltaTime;
            toastText.enabled = true;
            Color c = toastText.color;
            c.a = Mathf.Clamp01(toastTimer);
            toastText.color = c;
        }

        public void Toast(string text)
        {
            if (toastText == null) return;
            toastText.text = text;
            toastTimer = 2f;
            Color c = toastText.color;
            c.a = 1f;
            toastText.color = c;
            toastText.enabled = true;
        }

        public void AddMoney(int delta)
        {
            money = Mathf.Max(0, money + delta);
            Toast((delta >= 0 ? "+" : "") + FormatMoney(Mathf.Abs(delta)));
        }

        /// <summary>Показывает кнопку действия. Владелец фиксируется, чтобы машина и работа не перебивали друг друга.</summary>
        public void SetInteract(object owner, bool available, string label)
        {
            if (!available)
            {
                if (interactOwner != owner) return;
                interactOwner = null;
                if (actionButton != null) actionButton.SetActive(false);
                return;
            }

            if (interactOwner != null && interactOwner != owner) return;
            interactOwner = owner;

            if (actionButton != null && !actionButton.activeSelf) actionButton.SetActive(true);
            if (actionLabel != null && actionLabel.text != label) actionLabel.text = label;
        }

        static readonly StringBuilder sb = new StringBuilder(16);

        public static string FormatMoney(int value)
        {
            string digits = Mathf.Abs(value).ToString();
            sb.Length = 0;
            if (value < 0) sb.Append('-');

            int len = digits.Length;
            for (int i = 0; i < len; i++)
            {
                if (i > 0 && (len - i) % 3 == 0) sb.Append(' ');
                sb.Append(digits[i]);
            }

            sb.Append(" ₽");
            return sb.ToString();
        }
    }
}
