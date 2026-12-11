using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BlackRussia
{
    /// <summary>Screen-space UI: floating joystick (left), look pad (right) and the HUD texts. uGUI, never OnGUI.</summary>
    public class TouchUi : MonoBehaviour
    {
        public Text MoneyText;
        public Text ObjectiveText;
        public Text ToastText;
        GameObject actionButton, wantedRoot, dialog, yesBtn, noBtn;
        Text dlgWho, dlgBody, yesTxt, noTxt;
        System.Action yesCb, noCb;
        Image[] wantedStars;
        Text actionLabel;
        float toastUntil;
        static Sprite circle;

        public static TouchUi Create()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<InputSystemUIInputModule>();
            }

            var canvasGo = new GameObject("UI");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();
            var ui = canvasGo.AddComponent<TouchUi>();

            var root = (RectTransform)canvasGo.transform;
            Zone(root, "MovePad", 0f, 0.5f).gameObject.AddComponent<VirtualJoystick>();
            Zone(root, "LookPad", 0.5f, 1f).gameObject.AddComponent<LookPad>();

            ui.MoneyText = Label(root, "Money", new Vector2(0, 1), new Vector2(24, -24), 44, TextAnchor.UpperLeft, Palette.Hex("#FFFFFF"));
            ui.ObjectiveText = Label(root, "Objective", new Vector2(0.5f, 1), new Vector2(0, -24), 36, TextAnchor.UpperCenter, Palette.Hex("#FFFFFF"));
            ui.ToastText = Label(root, "Toast", new Vector2(0.5f, 0.62f), Vector2.zero, 64, TextAnchor.MiddleCenter, Palette.Jacket);
            ui.ToastText.text = "";
            ui.MakeActionButton(root);
            ui.MakeWanted(root);
            ui.MakeDialog(root);
            return ui;
        }

        public bool DialogOpen => dialog != null && dialog.activeSelf;

        void MakeDialog(RectTransform root)
        {
            dialog = new GameObject("Dialog", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)dialog.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 40f);
            rt.sizeDelta = new Vector2(1400f, 380f);
            dialog.GetComponent<Image>().color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.93f);
            dlgWho = Label(rt, "Who", new Vector2(0f, 1f), new Vector2(40f, -24f), 44, TextAnchor.UpperLeft, Palette.Jacket);
            dlgBody = Label(rt, "Body", new Vector2(0f, 1f), new Vector2(40f, -92f), 38, TextAnchor.UpperLeft, Color.white);
            ((RectTransform)dlgBody.transform).sizeDelta = new Vector2(1320f, 170f);
            yesBtn = MakeDialogButton(rt, "Yes", new Vector2(-40f, 30f), Palette.Jacket, out yesTxt, true);
            noBtn = MakeDialogButton(rt, "No", new Vector2(-380f, 30f), Palette.Sidewalk, out noTxt, false);
            dialog.SetActive(false);
        }

        GameObject MakeDialogButton(RectTransform parent, string name, Vector2 pos, Color color, out Text label, bool yes)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(320f, 100f);
            go.GetComponent<Image>().color = color;
            go.GetComponent<Button>().onClick.AddListener(() => Answer(yes));
            label = Label(rt, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, 40, TextAnchor.MiddleCenter, Palette.Shadow);
            return go;
        }

        /// <summary>Opens the conversation panel. A null <paramref name="no"/> hides the second button.</summary>
        public void ShowDialog(string who, string text, string yes, string no, System.Action onYes, System.Action onNo)
        {
            dlgWho.text = who;
            dlgBody.text = text;
            yesTxt.text = yes;
            noBtn.SetActive(no != null);
            if (no != null) noTxt.text = no;
            yesCb = onYes; noCb = onNo;
            dialog.SetActive(true);
            dialog.transform.SetAsLastSibling();
        }

        void Answer(bool yes)
        {
            var cb = yes ? yesCb : noCb;
            dialog.SetActive(false);
            cb?.Invoke();
        }

        void MakeWanted(RectTransform root)
        {
            wantedRoot = new GameObject("Wanted", typeof(RectTransform));
            var rt = (RectTransform)wantedRoot.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(24f, -96f);
            rt.sizeDelta = new Vector2(400f, 60f);
            var label = Label(rt, "WantedLabel", new Vector2(0f, 0.5f), Vector2.zero, 34, TextAnchor.MiddleLeft, Color.white);
            label.text = "Розыск";
            wantedStars = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("Star" + i, typeof(RectTransform), typeof(Image));
                var s = (RectTransform)go.transform;
                s.SetParent(rt, false);
                s.anchorMin = s.anchorMax = s.pivot = new Vector2(0f, 0.5f);
                s.anchoredPosition = new Vector2(170f + i * 52f, 0f);
                s.sizeDelta = new Vector2(30f, 30f);
                s.localRotation = Quaternion.Euler(0f, 0f, 45f);
                wantedStars[i] = go.GetComponent<Image>();
                wantedStars[i].raycastTarget = false;
            }
            wantedRoot.SetActive(false);
        }

        /// <summary>Shows 0-3 filled diamonds; hides the whole indicator at zero.</summary>
        public void SetWanted(int level)
        {
            wantedRoot.SetActive(level > 0);
            for (int i = 0; i < wantedStars.Length; i++)
                wantedStars[i].color = i < level ? Palette.Accent : new Color(1f, 1f, 1f, 0.25f);
        }

        void MakeActionButton(RectTransform root)
        {
            actionButton = new GameObject("Action", typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)actionButton.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-70f, 90f);
            rt.sizeDelta = new Vector2(300f, 140f);
            var img = actionButton.GetComponent<Image>();
            img.color = new Color(Palette.Jacket.r, Palette.Jacket.g, Palette.Jacket.b, 0.9f);
            actionButton.GetComponent<Button>().onClick.AddListener(() => InputHub.ActionRequested = true);
            actionLabel = Label(rt, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, 52, TextAnchor.MiddleCenter, Palette.Shadow);
            actionButton.SetActive(false);
        }

        /// <summary>Shows the contextual action button with this label, or hides it when null.</summary>
        public void SetAction(string label)
        {
            bool show = label != null;
            if (actionButton.activeSelf != show) actionButton.SetActive(show);
            if (show && actionLabel.text != label) actionLabel.text = label;
        }

        public void SetMoney(long money) => MoneyText.text = "₽ " + money.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));
        public void SetObjective(string text) => ObjectiveText.text = text;
        public void Toast(string text, float seconds = 2.2f) { ToastText.text = text; toastUntil = Time.time + seconds; }

        void Update()
        {
            if (ToastText.text.Length > 0 && Time.time > toastUntil) ToastText.text = "";
            if (DialogOpen)
            {
                var kb = Keyboard.current;
                if (kb != null)
                {
                    if (kb.enterKey.wasPressedThisFrame) Answer(true);
                    else if (kb.escapeKey.wasPressedThisFrame && noBtn.activeSelf) Answer(false);
                }
            }
        }

        static RectTransform Zone(RectTransform parent, string name, float xMin, float xMax)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = new Vector2(xMin, 0f);
            rt.anchorMax = new Vector2(xMax, 0.85f);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            var img = go.GetComponent<Image>();
            img.color = new Color(0, 0, 0, 0); // invisible but catches touches
            return rt;
        }

        static Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(1200, size * 1.6f);
            var t = go.GetComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.raycastTarget = false;
            var sh = go.GetComponent<Shadow>();
            sh.effectColor = Palette.Shadow;
            sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        public static Sprite Circle()
        {
            if (circle != null) return circle;
            const int n = 128;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    tex.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01((1f - d) * 16f)));
                }
            tex.Apply();
            circle = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            return circle;
        }
    }

    /// <summary>Floating joystick: appears where the thumb lands on the left half of the screen.</summary>
    public class VirtualJoystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        RectTransform baseRt, knobRt;
        RectTransform area;
        const float Radius = 110f;

        void Awake()
        {
            area = (RectTransform)transform;
            baseRt = MakeDisc("JoyBase", 260, new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.35f));
            knobRt = MakeDisc("JoyKnob", 120, new Color(Palette.Jacket.r, Palette.Jacket.g, Palette.Jacket.b, 0.85f));
            knobRt.SetParent(baseRt, false);
            baseRt.gameObject.SetActive(false);
        }

        RectTransform MakeDisc(string name, float size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(transform, false);
            rt.sizeDelta = new Vector2(size, size);
            var img = go.GetComponent<Image>();
            img.sprite = TouchUi.Circle();
            img.color = color;
            img.raycastTarget = false;
            return rt;
        }

        public void OnPointerDown(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(area, e.position, e.pressEventCamera, out var p);
            baseRt.anchoredPosition = p;
            knobRt.anchoredPosition = Vector2.zero;
            baseRt.gameObject.SetActive(true);
            OnDrag(e);
        }

        public void OnDrag(PointerEventData e)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(baseRt, e.position, e.pressEventCamera, out var p);
            var v = Vector2.ClampMagnitude(p, Radius);
            knobRt.anchoredPosition = v;
            InputHub.Joystick = v / Radius;
        }

        public void OnPointerUp(PointerEventData e)
        {
            InputHub.Joystick = Vector2.zero;
            baseRt.gameObject.SetActive(false);
        }
    }

    /// <summary>Dragging anywhere on the right half turns the camera.</summary>
    public class LookPad : MonoBehaviour, IDragHandler, IPointerDownHandler
    {
        public void OnPointerDown(PointerEventData e) { }
        public void OnDrag(PointerEventData e) => InputHub.AddLook(e.delta);
    }
}
