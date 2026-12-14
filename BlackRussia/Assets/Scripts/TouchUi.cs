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
        GameObject actionButton, wantedRoot, dialog, yesBtn, noBtn, menu;
        Text dlgWho, dlgBody, yesTxt, noTxt, menuWho, menuBody;
        GameObject[] menuBtns;
        Text[] menuTxt;
        System.Action<int> menuCb;
        Image[] needFill;
        GameObject form;
        Text formTitle, formHint, formMsg, formOkText;
        InputField formUser, formPass;
        System.Action<string, string> formCb;
        public RectTransform Root { get; private set; }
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
            ui.Root = root;
            Zone(root, "MovePad", 0f, 0.5f).gameObject.AddComponent<VirtualJoystick>();
            Zone(root, "LookPad", 0.5f, 1f).gameObject.AddComponent<LookPad>();

            ui.MoneyText = Label(root, "Money", new Vector2(0, 1), new Vector2(24, -24), 44, TextAnchor.UpperLeft, Palette.Hex("#FFFFFF"));
            ui.ObjectiveText = Label(root, "Objective", new Vector2(0.5f, 1), new Vector2(0, -24), 36, TextAnchor.UpperCenter, Palette.Hex("#FFFFFF"));
            ui.ToastText = Label(root, "Toast", new Vector2(0.5f, 0.62f), Vector2.zero, 64, TextAnchor.MiddleCenter, Palette.Jacket);
            ui.ToastText.text = "";
            ui.MakeProgress(root);
            ui.MakeActionButton(root);
            ui.MakeFireButton(root);
            ui.MakeWanted(root);
            ui.MakeDialog(root);
            ui.MakeMenu(root);
            ui.MakeNeeds(root);
            ui.MakeForm(root);
            return ui;
        }

        public bool DialogOpen => (dialog != null && dialog.activeSelf) || (menu != null && menu.activeSelf) || (form != null && form.activeSelf);
        public bool MenuOpen => menu != null && menu.activeSelf;
        /// <summary>The heading of the open menu; lets a system tell its own menu from another one before it rewrites the text.</summary>
        public string MenuTitle => menuWho != null ? menuWho.text : "";

        // ---- Progress bar under the objective (territory capture) ----

        GameObject progressRoot;
        RectTransform progressFill;

        void MakeProgress(RectTransform root)
        {
            progressRoot = new GameObject("Progress", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)progressRoot.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -84f);
            rt.sizeDelta = new Vector2(760f, 34f);
            var back = progressRoot.GetComponent<Image>();
            back.color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.8f);
            back.raycastTarget = false;
            var fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            progressFill = (RectTransform)fill.transform;
            progressFill.SetParent(rt, false);
            progressFill.anchorMin = Vector2.zero;
            progressFill.anchorMax = new Vector2(0f, 1f);
            progressFill.offsetMin = new Vector2(4f, 4f);
            progressFill.offsetMax = new Vector2(-4f, -4f);
            var img = fill.GetComponent<Image>();
            img.color = Palette.Accent;
            img.raycastTarget = false;
            progressRoot.SetActive(false);
        }

        /// <summary>Shows the bar filled to <paramref name="v"/> (0..1) in this colour; a negative value hides it.</summary>
        public void SetProgress(float v, Color color)
        {
            if (progressRoot == null) return;
            if (v < 0f) { if (progressRoot.activeSelf) progressRoot.SetActive(false); return; }
            if (!progressRoot.activeSelf) progressRoot.SetActive(true);
            // Width by anchor, not Image.fillAmount: a plain colour Image has no sprite and ignores the fill.
            progressFill.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);
            progressFill.GetComponent<Image>().color = color;
        }

        public void HideProgress() => SetProgress(-1f, Color.white);

        const int MenuMax = 5;

        void MakeMenu(RectTransform root)
        {
            menu = new GameObject("Menu", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)menu.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 40f);
            rt.sizeDelta = new Vector2(1500f, 460f);
            menu.GetComponent<Image>().color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.95f);
            menuWho = Label(rt, "Who", new Vector2(0f, 1f), new Vector2(40f, -24f), 44, TextAnchor.UpperLeft, Palette.Jacket);
            menuBody = Label(rt, "Body", new Vector2(0f, 1f), new Vector2(40f, -92f), 36, TextAnchor.UpperLeft, Color.white);
            ((RectTransform)menuBody.transform).sizeDelta = new Vector2(1420f, 170f);
            menuBtns = new GameObject[MenuMax];
            menuTxt = new Text[MenuMax];
            for (int i = 0; i < MenuMax; i++)
            {
                int idx = i;
                var go = new GameObject("Opt" + i, typeof(RectTransform), typeof(Image), typeof(Button));
                var b = (RectTransform)go.transform;
                b.SetParent(rt, false);
                b.anchorMin = b.anchorMax = b.pivot = new Vector2(0f, 0f);
                go.GetComponent<Image>().color = Palette.Jacket;
                go.GetComponent<Button>().onClick.AddListener(() => PickMenu(idx));
                menuTxt[i] = Label(b, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, 34, TextAnchor.MiddleCenter, Palette.Shadow);
                menuTxt[i].horizontalOverflow = HorizontalWrapMode.Wrap;
                ((RectTransform)menuTxt[i].transform).sizeDelta = new Vector2(250f, 110f);
                menuBtns[i] = go;
            }
            menu.SetActive(false);
        }

        /// <summary>True for a menu opened from a corner button: it must not close when the hero stands away from any service point.</summary>
        public bool MenuPinned { get; private set; }

        /// <summary>
        /// Opens a list of choices (job centre, ATM, shop, gang). The last option is normally "Закрыть".
        /// A menu belongs to a service point and closes when the hero walks away from it, unless it is <paramref name="pinned"/>
        /// (the profile menu is opened from a button and has no point to stand at).
        /// </summary>
        public void ShowMenu(string who, string text, string[] options, System.Action<int> onPick, bool pinned = false)
        {
            MenuPinned = pinned;
            menuWho.text = who;
            SetMenuText(text);
            menuCb = onPick;
            int n = Mathf.Min(options.Length, MenuMax);
            float w = (1500f - 80f - (n - 1) * 20f) / n;
            for (int i = 0; i < MenuMax; i++)
            {
                menuBtns[i].SetActive(i < n);
                if (i >= n) continue;
                var rt = (RectTransform)menuBtns[i].transform;
                rt.sizeDelta = new Vector2(w, 130f);
                rt.anchoredPosition = new Vector2(40f + i * (w + 20f), 30f);
                menuTxt[i].text = options[i];
                ((RectTransform)menuTxt[i].transform).sizeDelta = new Vector2(w - 20f, 120f);
            }
            menu.SetActive(true);
            menu.transform.SetAsLastSibling();
        }

        public void SetMenuText(string text)
        {
            // A long text (the cloud status with its reason) gets a smaller font and a taller box, so it is never cut off.
            bool longText = text.Length > 120 || text.Split('\n').Length > 3;
            menuBody.text = text;
            menuBody.fontSize = longText ? 28 : 36;
            menuBody.verticalOverflow = VerticalWrapMode.Overflow;
            ((RectTransform)menuBody.transform).sizeDelta = new Vector2(1420f, longText ? 305f : 170f);
            // The box grows upwards (it is pinned to the bottom edge), so the option buttons stay where they are.
            ((RectTransform)menu.transform).sizeDelta = new Vector2(1500f, longText ? 560f : 460f);
        }
        public void CloseMenu() { if (menu != null) menu.SetActive(false); }

        void PickMenu(int i)
        {
            // The callback decides whether the menu stays open (ATM) or closes itself with CloseMenu().
            menuCb?.Invoke(i);
        }

        // ---- Account form: a username and a password field ----

        void MakeForm(RectTransform root)
        {
            form = new GameObject("Form", typeof(RectTransform), typeof(Image));
            var rt = (RectTransform)form.transform;
            rt.SetParent(root, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -40f);
            rt.sizeDelta = new Vector2(1400f, 640f);
            form.GetComponent<Image>().color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.97f);
            formTitle = Label(rt, "Title", new Vector2(0f, 1f), new Vector2(40f, -24f), 46, TextAnchor.UpperLeft, Palette.Jacket);
            formHint = Label(rt, "Hint", new Vector2(0f, 1f), new Vector2(40f, -90f), 30, TextAnchor.UpperLeft, Color.white);
            ((RectTransform)formHint.transform).sizeDelta = new Vector2(1320f, 100f);
            formUser = MakeInput(rt, "User", "Имя", new Vector2(40f, -200f), false);
            formPass = MakeInput(rt, "Pass", "Пароль", new Vector2(40f, -300f), true);
            formMsg = Label(rt, "Msg", new Vector2(0f, 1f), new Vector2(40f, -400f), 30, TextAnchor.UpperLeft, Palette.Accent);
            ((RectTransform)formMsg.transform).sizeDelta = new Vector2(1320f, 90f);
            var ok = MakeButton(rt, "Ok", "OK", new Vector2(1f, 0f), new Vector2(-40f, 30f), new Vector2(360f, 110f), Palette.Jacket, Palette.Shadow, 40);
            formOkText = ok.GetComponentInChildren<Text>();
            ok.onClick.AddListener(() => formCb?.Invoke(formUser.text, formPass.text));
            var cancel = MakeButton(rt, "Cancel", "Отмена", new Vector2(1f, 0f), new Vector2(-440f, 30f), new Vector2(360f, 110f), Palette.Sidewalk, Palette.Shadow, 40);
            cancel.onClick.AddListener(CloseForm);
            form.SetActive(false);
        }

        static InputField MakeInput(RectTransform parent, string name, string placeholder, Vector2 pos, bool password)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(InputField));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(1320f, 80f);
            go.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.12f);
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var text = new GameObject("Text", typeof(RectTransform), typeof(Text));
            var tr = (RectTransform)text.transform;
            tr.SetParent(rt, false);
            tr.anchorMin = Vector2.zero; tr.anchorMax = Vector2.one;
            tr.offsetMin = new Vector2(20f, 6f); tr.offsetMax = new Vector2(-20f, -6f);
            var t = text.GetComponent<Text>();
            t.font = font; t.fontSize = 38; t.alignment = TextAnchor.MiddleLeft; t.color = Color.white; t.supportRichText = false;

            var ph = new GameObject("Placeholder", typeof(RectTransform), typeof(Text));
            var pr = (RectTransform)ph.transform;
            pr.SetParent(rt, false);
            pr.anchorMin = Vector2.zero; pr.anchorMax = Vector2.one;
            pr.offsetMin = new Vector2(20f, 6f); pr.offsetMax = new Vector2(-20f, -6f);
            var p = ph.GetComponent<Text>();
            p.font = font; p.fontSize = 38; p.alignment = TextAnchor.MiddleLeft; p.fontStyle = FontStyle.Italic;
            p.color = new Color(1f, 1f, 1f, 0.4f); p.text = placeholder;

            var input = go.GetComponent<InputField>();
            input.textComponent = t;
            input.placeholder = p;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.lineType = InputField.LineType.SingleLine;
            input.characterLimit = 40;
            return input;
        }

        /// <summary>Opens the username/password form. The callback gets what the player typed; the form stays open until CloseForm.</summary>
        public void ShowForm(string title, string hint, string okLabel, System.Action<string, string> onSubmit)
        {
            formTitle.text = title;
            formHint.text = hint;
            formOkText.text = okLabel;
            formMsg.text = "";
            formUser.text = "";
            formPass.text = "";
            formCb = onSubmit;
            form.SetActive(true);
            form.transform.SetAsLastSibling();
        }

        public void FormMessage(string text) { if (formMsg != null) formMsg.text = text; }
        public void CloseForm() { if (form != null) form.SetActive(false); }

        void MakeNeeds(RectTransform root)
        {
            needFill = new Image[3];
            string[] names = { "Сытость", "Жажда", "Здоровье" };
            Color[] cols = { Palette.Brick, Palette.CarBlue, Palette.CarGreen };
            for (int i = 0; i < 3; i++)
            {
                float y = -176f - i * 44f;
                var l = Label(root, "NeedLabel" + i, new Vector2(0f, 1f), new Vector2(24f, y), 28, TextAnchor.MiddleLeft, Color.white);
                l.text = names[i];
                ((RectTransform)l.transform).sizeDelta = new Vector2(170f, 40f);
                var back = new GameObject("NeedBack" + i, typeof(RectTransform), typeof(Image));
                var br = (RectTransform)back.transform;
                br.SetParent(root, false);
                br.anchorMin = br.anchorMax = br.pivot = new Vector2(0f, 1f);
                br.anchoredPosition = new Vector2(200f, y - 6f);
                br.sizeDelta = new Vector2(220f, 26f);
                back.GetComponent<Image>().color = new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.6f);
                back.GetComponent<Image>().raycastTarget = false;
                var fill = new GameObject("NeedFill" + i, typeof(RectTransform), typeof(Image));
                var fr = (RectTransform)fill.transform;
                fr.SetParent(br, false);
                fr.anchorMin = new Vector2(0f, 0f);
                fr.anchorMax = new Vector2(1f, 1f);
                fr.pivot = new Vector2(0f, 0.5f);
                fr.offsetMin = new Vector2(3f, 3f);
                fr.offsetMax = new Vector2(-3f, -3f);
                needFill[i] = fill.GetComponent<Image>();
                needFill[i].color = cols[i];
                needFill[i].raycastTarget = false;
            }
        }

        /// <summary>Bar length by anchor: a plain colour Image has no sprite, and Image.fillAmount is ignored without one.</summary>
        static void SetBar(Image bar, float v) => bar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(v), 1f);

        /// <summary>Hunger and thirst, each 0..1 (1 = full).</summary>
        public void SetNeeds(float food, float water)
        {
            if (needFill == null) return;
            SetBar(needFill[0], food);
            SetBar(needFill[1], water);
            needFill[0].color = food < 0.2f ? Palette.Accent : Palette.Brick;
            needFill[1].color = water < 0.2f ? Palette.Accent : Palette.CarBlue;
        }

        Text fireLabel;

        void MakeFireButton(RectTransform root)
        {
            var b = MakeButton(root, "Fire", "Огонь", new Vector2(1f, 0f), new Vector2(-400f, 90f), new Vector2(280f, 140f), Palette.Accent, Color.white, 44);
            b.onClick.AddListener(() => InputHub.FireRequested = true);
            fireLabel = b.GetComponentInChildren<Text>();
        }

        public void SetFire(int ammo) { if (fireLabel != null) fireLabel.text = "Огонь · " + ammo; }

        /// <summary>Health 0..1 on the third bar; it turns red when low.</summary>
        public void SetHealth(float v)
        {
            if (needFill == null || needFill.Length < 3) return;
            SetBar(needFill[2], v);
            needFill[2].color = v < 0.25f ? Palette.Accent : Palette.CarGreen;
        }

        /// <summary>A small always-visible button (map, ...) in the top-right corner.</summary>
        public Button AddCornerButton(string label, int slot, System.Action onClick)
        {
            var b = MakeButton(Root, "Corner" + label, label, new Vector2(1f, 1f), new Vector2(-24f - slot * 230f, -24f), new Vector2(210f, 90f), new Color(Palette.Shadow.r, Palette.Shadow.g, Palette.Shadow.b, 0.8f), Color.white, 36);
            b.onClick.AddListener(() => onClick());
            return b;
        }

        public static Button MakeButton(RectTransform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color fill, Color text, int fontSize)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            go.GetComponent<Image>().color = fill;
            var t = Label(rt, "Label", new Vector2(0.5f, 0.5f), Vector2.zero, fontSize, TextAnchor.MiddleCenter, text);
            ((RectTransform)t.transform).sizeDelta = size;
            t.text = label;
            return go.GetComponent<Button>();
        }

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
            if (MenuOpen)
            {
                var kb = Keyboard.current;
                if (kb != null && kb.escapeKey.wasPressedThisFrame) { CloseMenu(); }
            }
            else if (dialog != null && dialog.activeSelf)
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

        public static Text Label(RectTransform parent, string name, Vector2 anchor, Vector2 pos, int size, TextAnchor align, Color color)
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
