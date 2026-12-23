using System;
using System.Collections.Generic;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Game internals (GameAssembly disassembly):
    ///   WorkerSettings.SkillList.Skills : List&lt;WorkerSkill&gt;; WorkerSkill.Level (0..WorkerSkill.MaxLevel = 100) is the
    ///   trained part (saved in WorkerSkillSaveData.Level), LocationsBonusLevel is recomputed by the game from locations.
    ///   Workers window: UIWorkerSkillList.LoadWorkerSettings(settings) fills one UIWorkerSkillBar per skill via
    ///   UIWorkerSkillBar.LoadSkill(skill). The same list shows hire candidates; only settings that belong to a Worker in
    ///   WorkerList.WorkersHired get a Train button.
    /// Training = pay, then raise WorkerSkill.Level; the bars are reloaded so the new level shows at once.
    /// </summary>
    internal static class Training
    {
        private sealed class BarInfo
        {
            public WorkerSettings Settings = null!;
            public WorkerSkill Skill = null!;
            public UIWorkerSkillList List = null!;
            public Button? Button;
            public TMP_Text? Label;
            public bool Hover;
        }

        private static readonly Dictionary<IntPtr, BarInfo> Bars = new();
        private static UIWorkerSkillList? _loadingList;
        private static WorkerSettings? _loadingSettings;
        private static bool _loadingHired;

        private static CurrencyManager? _currency;
        private static ReputationManager? _reputation;
        private static WorkerList? _workers;

        private static T? Find<T>(ref T? cache) where T : Object
            => cache != null ? cache : (cache = Object.FindObjectOfType<T>());

        // ------------------------------------------------------------ rules

        internal static int Stars => Find(ref _reputation)?.GetStar() ?? 0;

        /// <summary>Most points one training can give: 2 at 0 stars, up to 5 at 10 stars; one less from level 70 on.</summary>
        internal static int MaxGain(WorkerSkill skill)
        {
            int max = 2 + Stars / 3;
            if (skill.Level >= 70) max--;
            return Math.Clamp(max, 1, WorkerSkill.MaxLevel - skill.Level);
        }

        private static readonly System.Random Rng = new();

        /// <summary>
        /// Daily wage = the average skill level in whole levels (WorkerSkillList.GetAmountOfLevels() / skill count), so $0-100.
        /// The game's own generator pays half of that (WorkerSettingsCreator.GenerateWorkerSettings: Ceil(average * 0.5));
        /// set for new workers to hire, after every training and for every worker loaded from a save. Volunteers stay unpaid.
        /// </summary>
        internal static void SetWage(WorkerSettings? s)
        {
            if (s == null || s.Volunteer) return;
            var list = s.SkillList;
            int count = list?.Skills?.Count ?? 0;
            if (count == 0) return;
            s.Wage = list!.GetAmountOfLevels() / count;
        }

        /// <summary>New workers to hire (the hire list): wage from their skills too.</summary>
        [HarmonyPatch(typeof(WorkerSettingsCreator), nameof(WorkerSettingsCreator.GenerateWorkerSettings))]
        private static class WageOnHire
        {
            private static void Postfix(WorkerSettings __result)
            {
                try { SetWage(__result); }
                catch (Exception e) { Module.Log.LogWarning("Wage from skills: " + e.Message); }
            }
        }

        /// <summary>Workers from the save (hired and for hire): wage from their skills, also for wages raised by older versions.</summary>
        [HarmonyPatch(typeof(WorkerSettingsCreator), nameof(WorkerSettingsCreator.GetWorkerSettingsFromSave))]
        private static class WageOnLoad
        {
            private static void Postfix(WorkerSettings __result)
            {
                try { SetWage(__result); }
                catch (Exception e) { Module.Log.LogWarning("Wage from skills: " + e.Message); }
            }
        }

        /// <summary>Cheapest/most expensive training: $6 for a skill at level 0, rising evenly to $18 at level 100 (hard cap).</summary>
        private const int MinPrice = 6, MaxPrice = 18;

        internal static int Price(WorkerSettings worker, WorkerSkill skill)
            => Math.Clamp((int)Math.Round(MinPrice + (MaxPrice - MinPrice) * skill.Level / 100f), MinPrice, MaxPrice);

        private static bool IsHired(WorkerSettings settings)
        {
            var hired = Find(ref _workers)?.WorkersHired;
            if (hired == null) return false;
            for (int i = 0; i < hired.Count; i++)
                if (hired[i]?.Settings != null && hired[i].Settings.Pointer == settings.Pointer) return true;
            return false;
        }

        // ------------------------------------------------------------ patches

        [HarmonyPatch(typeof(UIWorkerSkillList), nameof(UIWorkerSkillList.LoadWorkerSettings))]
        private static class ListPatch
        {
            private static void Prefix(UIWorkerSkillList __instance, WorkerSettings workerSettings)
            {
                _loadingList = __instance;
                _loadingSettings = workerSettings;
                try { _loadingHired = workerSettings != null && IsHired(workerSettings); }
                catch { _loadingHired = false; }
            }

            private static void Finalizer() { _loadingList = null; _loadingSettings = null; }
        }

        [HarmonyPatch(typeof(UIWorkerSkillBar), nameof(UIWorkerSkillBar.LoadSkill))]
        private static class BarPatch
        {
            private static void Postfix(UIWorkerSkillBar __instance, WorkerSkill skill)
            {
                try { OnBarLoaded(__instance, skill); }
                catch (Exception ex) { Module.Log.LogError($"Train button: {ex}"); }
            }
        }

        private static void OnBarLoaded(UIWorkerSkillBar bar, WorkerSkill skill)
        {
            if (!Bars.TryGetValue(bar.Pointer, out var info))
                Bars[bar.Pointer] = info = new BarInfo();
            bool show = Module.Enabled.Value && _loadingHired && _loadingSettings != null && _loadingList != null && skill != null;
            if (show)
            {
                info.Settings = _loadingSettings!;
                info.Skill = skill!;
                info.List = _loadingList!;
                if (info.Button == null) CreateButton(bar, info);
            }
            if (info.Button == null) return;
            if (!show && info.Hover) SetHover(bar.Pointer, false);
            info.Button.gameObject.SetActive(show);
            if (show) UpdateButton(info);
        }

        // ------------------------------------------------------------ button

        // Compact "+" that fits the ~55 px gap right of each skill row (the rows sit in a 2x2 grid). On hover it widens
        // into "+8  $650" and draws above the neighbouring column (own sorting canvas), like a tooltip.
        private const float SmallWidth = 32f, WideWidth = 136f, ButtonHeight = 30f, Gap = 6f;

        private static void CreateButton(UIWorkerSkillBar bar, BarInfo info)
        {
            var go = new GameObject("WorkerExt Train");
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(bar.transform, false);
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(Gap, 0f);
            rt.sizeDelta = new Vector2(SmallWidth, ButtonHeight);
            go.AddComponent<LayoutElement>().ignoreLayout = true;

            var img = go.AddComponent<Image>();
            var sprite = FindSprite("UI Button 1");
            if (sprite != null) { img.sprite = sprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 2.5f; }
            img.color = new Color(0.862f, 0.953f, 0.51f);   // #DCF382, the game's green button tint

            var btn = go.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener((Action)(() => Train(bar.Pointer)));

            var textGO = new GameObject("Text");
            var trt = textGO.AddComponent<RectTransform>();
            trt.SetParent(rt, false);
            trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(4, 0); trt.offsetMax = new Vector2(-4, 0);
            var t = textGO.AddComponent<TextMeshProUGUI>();
            var src = bar._levelText;
            if (src != null) { t.font = src.font; t.fontSharedMaterial = src.fontSharedMaterial; }
            t.fontSize = 20;
            t.color = new Color(0.114f, 0.118f, 0.141f);    // #1D1E24
            t.alignment = TextAlignmentOptions.Center;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;

            var et = go.AddComponent<EventTrigger>();
            AddTrigger(et, EventTriggerType.PointerEnter, () => SetHover(bar.Pointer, true));
            AddTrigger(et, EventTriggerType.PointerExit, () => SetHover(bar.Pointer, false));

            info.Button = btn;
            info.Label = t;
        }

        private static void AddTrigger(EventTrigger et, EventTriggerType type, Action act)
        {
            var e = new EventTrigger.Entry { eventID = type };
            e.callback.AddListener((Action<BaseEventData>)(_ => act()));
            et.triggers.Add(e);
        }

        private static void SetHover(IntPtr barPtr, bool on)
        {
            if (!Bars.TryGetValue(barPtr, out var info) || info.Button == null) return;
            info.Hover = on;
            var go = info.Button.gameObject;
            // Draw above the next grid column while expanded; a sorting canvas needs its own raycaster to stay clickable.
            var canvas = go.GetComponent<Canvas>();
            if (on && canvas == null)
            {
                canvas = go.AddComponent<Canvas>();
                go.AddComponent<GraphicRaycaster>();
            }
            if (canvas != null) { canvas.overrideSorting = on; canvas.sortingOrder = on ? 100 : 0; }
            UpdateButton(info);
        }

        private static string GainText(int max) => max <= 1 ? "+1" : $"+1-{max}";

        private static void UpdateButton(BarInfo info)
        {
            if (info.Button == null || info.Label == null) return;
            var rt = info.Button.GetComponent<RectTransform>();
            var skill = info.Skill;
            bool max = skill.Level >= WorkerSkill.MaxLevel;
            int price = max ? 0 : Price(info.Settings, skill);
            int gainMax = max ? 0 : MaxGain(skill);
            var money = Find(ref _currency);
            bool affordable = money == null || money.Currency >= price;

            bool wide = info.Hover;
            rt.sizeDelta = new Vector2(wide ? WideWidth : SmallWidth, ButtonHeight);
            info.Label.fontSize = wide ? 18 : 22;
            if (max) info.Label.text = wide ? Loc.T("Max level") : "-";
            else if (!wide) info.Label.text = "+";
            else info.Label.text = affordable ? $"{GainText(gainMax)}  ${price:N0}" : $"{GainText(gainMax)}  <color=#BC1513>${price:N0}</color>";
            // stay hoverable when unaffordable (to see the price), but never trainable
            info.Button.interactable = !max && affordable;
        }

        private static void Train(IntPtr barPtr)
        {
            try
            {
                if (!Bars.TryGetValue(barPtr, out var info) || info.Skill == null) return;
                var skill = info.Skill;
                if (skill.Level >= WorkerSkill.MaxLevel) return;
                var money = Find(ref _currency);
                if (money == null) { Module.Log.LogWarning("Training: no CurrencyManager."); return; }
                int price = Price(info.Settings, skill);
                if (money.Currency < price) { UpdateButton(info); return; }

                int gain = Rng.Next(1, MaxGain(skill) + 1);
                if (price > 0) money.ChangeCurrencyByAmount(-price, true);
                skill.Level += gain;

                // A better-trained worker asks for more: the wage follows the skills like the game's own (saved by the game).
                SetWage(info.Settings);

                Refresh(info);
            }
            catch (Exception ex) { Module.Log.LogError($"Training failed: {ex}"); }
        }

        /// <summary>
        /// Redraw the whole worker panel, not just the skill bars: the wage label is a separate module
        /// (UIWorkerBasicInfo, reads WorkerSettings.Wage), and the "total wages" counter (UIWorkersTotalWages)
        /// only updates on WorkerList.OnWorkersHiredListUpdated.
        /// </summary>
        // PERF: this used to reload the whole UIWorker panel (all modules) and FindObjectsOfType<UIWorkersTotalWages>()
        // (a full scene scan) on every training click. Now only the two modules that change are redrawn, and the
        // total-wages labels are looked up once per Workers window (inside it, not the whole scene).
        private static readonly Dictionary<IntPtr, UIWorkerBasicInfo?> WageLabelByList = new();
        private static UIWorkersTotalWages[]? _totals;
        private static IntPtr _totalsRoot;

        private static void Refresh(BarInfo info)
        {
            var list = info.List;
            if (!WageLabelByList.TryGetValue(list.Pointer, out var basic) || basic == null)
            {
                basic = null;
                for (var t = list.transform; t != null && basic == null; t = t.parent)
                {
                    var panel = t.GetComponent<UIWorker>();
                    if (panel != null) basic = panel.GetComponentInChildren<UIWorkerBasicInfo>(true);
                }
                WageLabelByList[list.Pointer] = basic;
            }
            list.LoadWorkerSettings(info.Settings);          // skill bars (new level, new prices)
            basic?.LoadWorkerSettings(info.Settings);        // wage label

            var root = list.transform.root;
            if (_totals == null || _totalsRoot != root.Pointer)
            {
                _totals = root.GetComponentsInChildren<UIWorkersTotalWages>(true);
                _totalsRoot = root.Pointer;
            }
            foreach (var total in _totals)
                if (total != null)
                    try { total.UpdateValue(null!); } catch (Exception ex) { Module.Log.LogDebug($"Total wages refresh: {ex.Message}"); }
        }

        // Searching every loaded sprite is expensive on IL2CPP; it ran once per skill bar (4 per worker panel).
        // Searched at most once per session: a missing sprite used to trigger a full scan on every bar redraw.
        private static Sprite? _buttonSprite;
        private static bool _spriteSearched;

        private static Sprite? FindSprite(string name)
        {
            if (_buttonSprite != null) return _buttonSprite;
            if (_spriteSearched) return null;
            _spriteSearched = true;
            foreach (var s in Resources.FindObjectsOfTypeAll<Sprite>())
                if (s != null && s.name == name) return _buttonSprite = s;
            Module.Log.LogWarning($"Train button: sprite '{name}' not found; using a plain button.");
            return null;
        }
    }
}
