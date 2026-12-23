using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>
    /// Optional native-looking building blocks for app windows: text and buttons are cloned from the game's own
    /// Settings menu (label font, Apply button), stripped of game scripts. Plain uGUI works too.
    /// </summary>
    public static class TabletUi
    {
        private static GameObject? _holder;
        private static TMP_Text? _label;
        private static GameObject? _button;
        private static GameObject? _sliderRow;

        /// <summary>Accent colors used by the game's own panels.</summary>
        public static readonly Color AccentDark = Hex(0x3B4815), AccentText = Hex(0xEDF1D6), TextColor = Hex(0x1D1E24);

        // ------------------------------------------------------------ layout

        /// <summary>A vertical stack that fills the parent's width. Children with <see cref="Height"/> keep their height.</summary>
        public static RectTransform Column(Transform parent, float spacing = 6)
        {
            var rt = NewRect("Column", parent);
            if (parent.GetComponent<LayoutGroup>() == null) Stretch(rt, 0, 0, 0, 0);
            AddColumn(rt.gameObject, spacing);
            return rt;
        }

        /// <summary>A horizontal row (inside a column) of the given height.</summary>
        public static RectTransform Row(Transform parent, float height = 52, float spacing = 10)
        {
            var rt = NewRect("Row", parent);
            Height(rt.gameObject, height);
            var h = rt.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = spacing;
            h.childControlWidth = false; h.childControlHeight = true;
            h.childForceExpandWidth = false; h.childForceExpandHeight = true;
            h.childAlignment = TextAnchor.MiddleLeft;
            return rt;
        }

        /// <summary>Empty vertical space.</summary>
        public static void Space(Transform parent, float height) => Height(NewRect("Space", parent).gameObject, height);

        // ------------------------------------------------------------ widgets

        /// <summary>A text line in the game's font. Lines &gt; 1 reserves height for wrapped text.</summary>
        public static TMP_Text Text(Transform parent, string text, float scale = 1f, bool bold = false, int lines = 1)
        {
            TMP_Text t;
            if (EnsureTemplates()) t = Object.Instantiate(_label!.gameObject, parent).GetComponent<TMP_Text>();
            else { var go = NewRect("Text", parent).gameObject; t = go.AddComponent<TextMeshProUGUI>(); t.fontSize = 26; t.color = TextColor; }
            t.gameObject.name = "Text";
            t.gameObject.SetActive(true);
            t.text = text;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.enableWordWrapping = true;
            t.overflowMode = TextOverflowModes.Overflow;
            t.fontSize *= scale;
            if (bold) t.fontStyle |= FontStyles.Bold;
            Height(t.gameObject, t.fontSize * 1.35f * lines + 4);
            return t;
        }

        /// <summary>A section header bar in the game's dark-green style.</summary>
        public static TMP_Text Header(Transform parent, string text)
        {
            var row = NewRect("Header", parent);
            row.gameObject.AddComponent<Image>().color = AccentDark;
            var t = Text(row, text.ToUpperInvariant(), bold: true);
            Stretch(t.GetComponent<RectTransform>(), 14, 0, 14, 0);
            t.color = AccentText;
            Height(row.gameObject, t.fontSize * 1.6f);
            return t;
        }

        /// <summary>The game's button (Settings "Apply" style) with a label and a click action.</summary>
        public static Button Button(Transform parent, string label, Action onClick, float width = 260)
        {
            GameObject go;
            Transform host = parent;
            if (parent.GetComponent<VerticalLayoutGroup>() != null)
            {
                var row = NewRect("Row " + label, parent);   // keep the button its natural size inside a column
                Height(row.gameObject, 52);
                host = row;
            }
            if (EnsureTemplates()) go = Object.Instantiate(_button!, host);
            else { go = NewRect("Button", host).gameObject; go.AddComponent<Image>(); go.AddComponent<Button>(); Text(go.transform, label); }
            go.name = label;
            go.SetActive(true);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
            rt.pivot = new Vector2(0, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(width, 46);
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.preferredWidth = width; le.minWidth = width;
            var t = go.GetComponentInChildren<TMP_Text>(true);
            if (t != null) t.text = label;
            // The template is the game's Settings "Apply", which greys itself through a CanvasGroup; a clone keeps the
            // state of the moment it was cloned, so reset it (button interactable alone can't override a disabled group).
            foreach (var cg in go.GetComponentsInChildren<CanvasGroup>(true)) { cg.interactable = true; cg.blocksRaycasts = true; cg.alpha = 1f; }
            var b = go.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.onClick.AddListener(onClick);
            b.interactable = true;
            return b;
        }

        /// <summary>
        /// The game's settings slider row: label, slider and number box, kept in sync. Values snap to <paramref name="step"/>;
        /// typing a number works too. <paramref name="onChange"/> runs on every change (not for the initial value).
        /// Change limits later through the returned slider (minValue / maxValue / value).
        /// </summary>
        public static Slider Slider(Transform parent, string label, float min, float max, float value, float step = 1f,
                                    Action<float>? onChange = null, string format = "0")
        {
            if (!EnsureTemplates() || _sliderRow == null) throw new InvalidOperationException("Settings slider template not available yet.");
            var row = Object.Instantiate(_sliderRow, parent);
            row.name = "Slider " + label;
            row.SetActive(true);
            var name = FindDeep(row.transform, "Setting name")?.GetComponent<TMP_Text>();
            if (name != null) name.text = label;
            Height(row, Mathf.Max(48f, _sliderRow.GetComponent<RectTransform>().rect.height));
            var s = FindDeep(row.transform, "Slider")!.GetComponent<Slider>();
            s.onValueChanged = new Slider.SliderEvent();
            s.wholeNumbers = step >= 1f && Mathf.Approximately(step, Mathf.Round(step));
            s.minValue = min; s.maxValue = max;
            var box = FindDeep(row.transform, "InputField (TMP)")?.GetComponent<TMP_InputField>();
            if (box != null)
            {
                box.onValueChanged = new TMP_InputField.OnChangeEvent();
                box.onEndEdit = new TMP_InputField.SubmitEvent();
                box.onSubmit = new TMP_InputField.SubmitEvent();
                box.contentType = s.wholeNumbers ? TMP_InputField.ContentType.IntegerNumber : TMP_InputField.ContentType.DecimalNumber;
            }

            bool initial = true;
            void Set(float v)
            {
                if (step > 0) v = Mathf.Round(v / step) * step;
                v = Mathf.Clamp(v, s.minValue, s.maxValue);
                s.SetValueWithoutNotify(v);
                box?.SetTextWithoutNotify(v.ToString(format, CultureInfo.InvariantCulture));
                if (!initial) onChange?.Invoke(v);
            }
            s.onValueChanged.AddListener((Action<float>)Set);
            box?.onEndEdit.AddListener((Action<string>)(str =>
            {
                var clean = new string((str ?? "").Where(c => char.IsDigit(c) || c == '.' || c == '-').ToArray());
                Set(float.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : s.value);
            }));
            Set(value);
            initial = false;
            return s;
        }

        /// <summary>An image (e.g. a sprite from <see cref="FindSprite"/>) of the given size.</summary>
        public static Image Picture(Transform parent, Sprite? sprite, float width, float height)
        {
            var rt = NewRect("Picture", parent);
            rt.sizeDelta = new Vector2(width, height);
            Height(rt.gameObject, height);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.preserveAspect = true;
            return img;
        }

        // ------------------------------------------------------------ helpers

        public static Color Hex(int rgb, float a = 1f)
            => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);

        public static RectTransform NewRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Fill the parent with the given insets.</summary>
        public static void Stretch(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>Fixed height inside layout groups.</summary>
        public static LayoutElement Height(GameObject go, float h)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.minHeight = h; le.preferredHeight = h; le.flexibleHeight = 0;
            return le;
        }

        /// <summary>A loaded game sprite by asset name (first match among the names), e.g. "UI_Coin".</summary>
        public static Sprite? FindSprite(params string[] names)
        {
            var all = Resources.FindObjectsOfTypeAll<Sprite>();
            foreach (var n in names)
                foreach (var s in all)
                    if (s != null && s.name == n) return s;
            return null;
        }

        public static Transform? FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        internal static void AddColumn(GameObject go, float spacing)
        {
            var v = go.AddComponent<VerticalLayoutGroup>();
            v.spacing = spacing;
            v.childControlWidth = true; v.childControlHeight = true;
            v.childForceExpandWidth = true; v.childForceExpandHeight = false;
            v.childAlignment = TextAnchor.UpperLeft;
        }

        // ------------------------------------------------------------ templates

        private static bool EnsureTemplates()
        {
            if (_label != null && _button != null && _sliderRow != null) return true;
            foreach (var menu in Resources.FindObjectsOfTypeAll<SettingsMenuUI>())
            {
                var pages = menu._settingsCategoryScrollviews;
                if (pages == null || menu._applyButton == null) continue;
                Transform? slider = null;
                for (int i = 0; i < pages.Length && slider == null; i++)
                    if (pages[i] != null) slider = FindDeep(pages[i].transform, "Settings Slider");
                var name = slider != null ? FindDeep(slider, "Setting name")?.GetComponent<TMP_Text>() : null;
                if (name == null || slider == null) continue;

                if (_holder == null)
                {
                    _holder = new GameObject("TabletExt_Templates");
                    _holder.SetActive(false);
                    _holder.hideFlags = HideFlags.HideAndDontSave;
                    Object.DontDestroyOnLoad(_holder);
                }
                var lbl = Object.Instantiate(name.gameObject, _holder.transform);
                lbl.name = "TabletExt Label";
                for (int i = lbl.transform.childCount - 1; i >= 0; i--) Object.DestroyImmediate(lbl.transform.GetChild(i).gameObject);
                Strip(lbl);
                _label = lbl.GetComponent<TMP_Text>();

                var srow = Object.Instantiate(slider.gameObject, _holder.transform);
                srow.name = "TabletExt Slider";
                Strip(srow);
                var blocker = FindDeep(srow.transform, "Setting Blocker");
                if (blocker != null) blocker.gameObject.SetActive(false);
                _sliderRow = srow;

                var btn = Object.Instantiate(menu._applyButton, _holder.transform);
                btn.name = "TabletExt Button";
                Strip(btn);
                btn.SetActive(true);
                _button = btn;
                return true;
            }
            return false;
        }

        /// <summary>Removes game scripts (global namespace) and I2 Localize from a clone, so it doesn't save settings or re-translate.</summary>
        private static void Strip(GameObject root)
        {
            for (int pass = 0; pass < 2; pass++)
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    string ns = mb.GetIl2CppType().Namespace ?? "";
                    if (ns.Length == 0 || ns.StartsWith("I2")) Object.DestroyImmediate(mb);
                }
        }
    }
}
