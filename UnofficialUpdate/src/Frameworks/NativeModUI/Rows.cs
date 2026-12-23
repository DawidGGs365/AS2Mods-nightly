using System;
using System.Globalization;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.NativeModUI
{
    /// <summary>The game's row templates (already stripped of game scripts) plus the Apply button used for button rows.</summary>
    internal sealed class Templates
    {
        public Transform Toggle = null!, Slider = null!, Dropdown = null!;
        public GameObject ApplyButton = null!;
    }

    /// <summary>Runtime UI for one row. Draft semantics: UI edits stay local until <see cref="Commit"/>.</summary>
    internal abstract class Row
    {
        protected readonly Action Changed;
        protected TMP_Text? LabelText;
        protected string Label = "";
        protected GameObject? Root;
        public RowDef? Def;

        /// <summary>Current (draft) value of a toggle row, null for other rows.</summary>
        public virtual bool? BoolDraft => null;

        /// <summary>Greys the row out and blocks input when disabled.</summary>
        public void SetEnabled(bool on)
        {
            if (Root == null) return;
            var cg = Root.GetComponent<CanvasGroup>();
            if (cg == null) cg = Root.AddComponent<CanvasGroup>();
            cg.interactable = on;
            cg.blocksRaycasts = on;
            cg.alpha = on ? 1f : 0.45f;
        }
        protected Row(Action changed) { Changed = changed; }

        public virtual void Load() { }            // UI <- saved value
        public virtual void LoadDefault() { }     // UI <- default value (draft)
        public virtual bool Dirty => false;
        public virtual string? Commit() => null;  // saved <- UI; returns error text or null

        /// <summary>The row's label now: the live label (<see cref="ModPage.Label"/>) if the row has one.</summary>
        private string CurrentLabel
        {
            get
            {
                var fn = Def?.LabelFn;
                if (fn == null) return Label;
                try { return fn() ?? Label; }
                catch { return Label; }
            }
        }

        public void ShowNote(string? note, bool error = false)
        {
            if (LabelText == null) return;
            var label = CurrentLabel;
            LabelText.text = note == null ? label
                : error ? $"{label}  <size=70%><color=#BC1513>({note})</color></size>"
                        : $"{label}  <size=70%>({note})</size>";
        }

        protected void InitLabel(Transform row, string label)
        {
            Label = label;
            Root = row.gameObject;
            LabelText = UiUtil.FindDeep(row, "Setting name")?.GetComponent<TMP_Text>();
        }

        public static Row? Create(RowDef def, Templates t, Transform holder, Action changed) => def switch
        {
            HeaderDef d => new HeaderRow(d, t, changed),
            ToggleDef d => new ToggleRow(d, t, changed),
            SliderDef d => new SliderRow(d, t, changed),
            DropdownDef d => new DropdownRow(d, t, changed),
            TextDef d => new TextRow(d, t, changed),
            ButtonDef d => new ButtonRow(d, t, holder, changed),
            _ => null,
        };
    }

    internal sealed class HeaderRow : Row
    {
        // Same olive/cream pair the game uses for its "Title tag" labels.
        private static readonly Color Bg = UiUtil.Hex(0x3B4815), Fg = UiUtil.Hex(0xEDF1D6);

        public HeaderRow(HeaderDef d, Templates t, Action changed) : base(changed)
        {
            var row = UiUtil.NewRow(t.Toggle, d.Text);
            row.name = "ModHeader " + d.Text;
            var toggle = row.GetComponentInChildren<Toggle>(true);
            if (toggle != null) toggle.gameObject.SetActive(false);
            var bg = UiUtil.FindDeep(row, "Background")?.GetComponent<Image>();
            if (bg != null) bg.color = Bg;
            InitLabel(row, d.Text);
            if (LabelText != null)
            {
                LabelText.color = Fg;
                LabelText.fontStyle = FontStyles.Bold | FontStyles.UpperCase;
            }
        }
    }

    internal sealed class ToggleRow : Row
    {
        private readonly ToggleDef _d;
        private readonly Toggle _toggle;

        public ToggleRow(ToggleDef d, Templates t, Action changed) : base(changed)
        {
            _d = d;
            var row = UiUtil.NewRow(t.Toggle, d.Label);
            InitLabel(row, d.Label);
            _toggle = row.GetComponentInChildren<Toggle>(true);
            _toggle.onValueChanged = new Toggle.ToggleEvent();
            _toggle.onValueChanged.AddListener((Action<bool>)(_ => Changed()));
        }

        public override void Load() => _toggle.SetIsOnWithoutNotify(_d.Get());
        public override void LoadDefault() => _toggle.SetIsOnWithoutNotify(_d.Default);
        public override bool Dirty => _toggle.isOn != _d.Get();
        public override bool? BoolDraft => _toggle.isOn;
        public override string? Commit() { if (Dirty) _d.Set(_toggle.isOn); return null; }
    }

    internal sealed class SliderRow : Row
    {
        private readonly SliderDef _d;
        private readonly Slider _slider;
        private readonly TMP_InputField? _box;
        private float _draft;

        public SliderRow(SliderDef d, Templates t, Action changed) : base(changed)
        {
            _d = d;
            var row = UiUtil.NewRow(t.Slider, d.Label);
            InitLabel(row, d.Label);
            _slider = UiUtil.FindDeep(row, "Slider")!.GetComponent<Slider>();
            _slider.onValueChanged = new Slider.SliderEvent();
            _slider.minValue = d.Min;
            _slider.maxValue = d.Max;
            _slider.wholeNumbers = d.Whole;
            _slider.onValueChanged.AddListener((Action<float>)(v => SetDraft(v, fromSlider: true)));

            _box = UiUtil.FindDeep(row, "InputField (TMP)")?.GetComponent<TMP_InputField>();
            if (_box != null)
            {
                _box.onValueChanged = new TMP_InputField.OnChangeEvent();
                _box.onEndEdit = new TMP_InputField.SubmitEvent();
                _box.onSubmit = new TMP_InputField.SubmitEvent();
                _box.contentType = TMP_InputField.ContentType.Standard;
                _box.onEndEdit.AddListener((Action<string>)(s =>
                {
                    if (TryParse(s, out float v)) SetDraft(v, fromSlider: false);
                    else Show();
                }));
            }
        }

        private float Snap(float v)
        {
            v = Mathf.Clamp(v, _d.Min, _d.Max);
            if (_d.Step > 0f) v = Mathf.Clamp(_d.Min + Mathf.Round((v - _d.Min) / _d.Step) * _d.Step, _d.Min, _d.Max);
            return v;
        }

        private void SetDraft(float v, bool fromSlider)
        {
            _draft = Snap(v);
            Show();
            Changed();
        }

        private void Show()
        {
            _slider.SetValueWithoutNotify(_draft);
            if (_box != null) _box.SetTextWithoutNotify(_draft.ToString(_d.Format, CultureInfo.InvariantCulture));
        }

        private static bool TryParse(string s, out float v)
        {
            var clean = new string((s ?? "").Where(c => char.IsDigit(c) || c is '.' or ',' or '-').ToArray()).Replace(',', '.');
            return float.TryParse(clean, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        public override void Load() { _draft = Snap(_d.Get()); Show(); }
        public override void LoadDefault() { _draft = Snap(_d.Default); Show(); }
        public override bool Dirty => Mathf.Abs(_draft - _d.Get()) > 1e-5f;
        public override string? Commit() { if (Dirty) _d.Set(_draft); return null; }
    }

    internal sealed class DropdownRow : Row
    {
        private readonly DropdownDef _d;
        private readonly TMP_Dropdown _dd;

        public DropdownRow(DropdownDef d, Templates t, Action changed) : base(changed)
        {
            _d = d;
            var row = UiUtil.NewRow(t.Dropdown, d.Label);
            InitLabel(row, d.Label);
            _dd = row.GetComponentInChildren<TMP_Dropdown>(true);
            _dd.onValueChanged = new TMP_Dropdown.DropdownEvent();
            _dd.ClearOptions();
            foreach (var o in d.Options) _dd.options.Add(new TMP_Dropdown.OptionData(o));
            _dd.RefreshShownValue();
            _dd.onValueChanged.AddListener((Action<int>)(_ => Changed()));
        }

        private int Clamp(int i) => Math.Clamp(i, 0, _d.Options.Length - 1);
        public override void Load() => _dd.SetValueWithoutNotify(Clamp(_d.Get()));
        public override void LoadDefault() => _dd.SetValueWithoutNotify(Clamp(_d.Default));
        public override bool Dirty => _dd.value != Clamp(_d.Get());
        public override string? Commit() { if (Dirty) _d.Set(_dd.value); return null; }
    }

    internal sealed class TextRow : Row
    {
        private readonly TextDef _d;
        private readonly TMP_InputField _input;

        public TextRow(TextDef d, Templates t, Action changed) : base(changed)
        {
            _d = d;
            var row = UiUtil.NewRow(t.Slider, d.Label);
            InitLabel(row, d.Label);
            var slider = UiUtil.FindDeep(row, "Slider");
            _input = UiUtil.FindDeep(row, "InputField (TMP)")!.GetComponent<TMP_InputField>();
            if (slider != null)
            {
                // the text box takes over the slider's space
                UiUtil.CopyRect(slider.GetComponent<RectTransform>(), _input.GetComponent<RectTransform>());
                slider.gameObject.SetActive(false);
            }
            _input.onValueChanged = new TMP_InputField.OnChangeEvent();
            _input.onEndEdit = new TMP_InputField.SubmitEvent();
            _input.onSubmit = new TMP_InputField.SubmitEvent();
            _input.contentType = TMP_InputField.ContentType.Standard;
            _input.characterValidation = TMP_InputField.CharacterValidation.None;
            _input.lineType = TMP_InputField.LineType.SingleLine;
            _input.characterLimit = d.MaxLength;
            if (_input.textComponent != null) _input.textComponent.alignment = TextAlignmentOptions.MidlineLeft;
            _input.onValueChanged.AddListener((Action<string>)(_ => { ShowNote(null); Changed(); }));
        }

        private string Value => (_input.text ?? "").Trim();
        public override void Load() => _input.SetTextWithoutNotify(_d.Get() ?? "");
        public override void LoadDefault() => _input.SetTextWithoutNotify(_d.Default ?? "");
        public override bool Dirty => Value != (_d.Get() ?? "");

        public override string? Commit()
        {
            if (!Dirty) return null;
            string? err = _d.Validate?.Invoke(Value);
            if (err != null) return err;
            _d.Set(Value);
            return null;
        }
    }

    internal sealed class ButtonRow : Row
    {
        public ButtonRow(ButtonDef d, Templates t, Transform holder, Action changed) : base(changed)
        {
            var row = UiUtil.NewRow(t.Toggle, d.Label);
            InitLabel(row, d.Label);
            var toggle = row.GetComponentInChildren<Toggle>(true);

            // Clone the game's Apply button (under the inactive holder, then strip) and put it where the toggle was.
            var go = Object.Instantiate(t.ApplyButton, holder);
            go.name = "ModButton " + d.Label;
            UiUtil.StripGameScripts(go, keepLocalize: false);
            UiUtil.SetFirstText(go, d.ButtonText);
            go.transform.SetParent(row, false);

            var rt = go.GetComponent<RectTransform>();
            var tr = toggle.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(tr.anchorMin.x, 0.5f);
            rt.anchorMax = new Vector2(tr.anchorMax.x, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(UiUtil.RightEdge(tr), 0f);
            rt.sizeDelta = new Vector2(Mathf.Min(rt.sizeDelta.x, 170f), Mathf.Min(rt.sizeDelta.y, 46f));
            toggle.gameObject.SetActive(false);
            go.SetActive(true);

            var b = go.GetComponent<Button>();
            b.onClick = new Button.ButtonClickedEvent();
            b.interactable = true;
            b.onClick.AddListener((Action)(() =>
            {
                try { ShowNote(d.OnClick()); }
                catch (Exception ex)
                {
                    Module.Log.LogError($"Button '{d.Label}' failed: {ex}");
                    ShowNote("error - see log", error: true);
                }
            }));
        }
    }
}
