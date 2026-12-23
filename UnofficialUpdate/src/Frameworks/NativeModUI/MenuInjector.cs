using System;
using System.Collections.Generic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.NativeModUI
{
    /// <summary>
    /// Injects the "Mods" tab into every SettingsMenuUI (main menu and in-game each have one).
    ///
    /// Game internals (from GameAssembly disassembly, see CLAUDE.md):
    ///   SettingsMenuUI._settingsCategoryButtons (Button[]) / _settingsCategoryScrollviews (GameObject[]) are parallel.
    ///   Start() => OpenSettingsPanel(0). OpenSettingsPanel(i) asks to discard changes of the current SettingsWindow,
    ///   then ActivatePanel(i): all tab buttons interactable, all pages off, buttons[i].interactable=false (= selected look),
    ///   pages[i] on, _settingsWindow = pages[i].GetComponentInChildren&lt;SettingsWindow&gt;(),
    ///   _applyButton/_resetToDefaultButton active only if that window exists. Close/Back/BeforeClosing null-check it.
    ///   => a page without SettingsWindow is a supported state; the game hides its Apply/Reset there and we show our own.
    /// </summary>
    [HarmonyPatch]
    internal static class MenuInjector
    {
        private const string TabLabel = "Mods";
        private const string PageName = "Mods Settings Scroll View";
        private static readonly List<ModsTab> Tabs = new();

        [HarmonyPrefix, HarmonyPatch(typeof(SettingsMenuUI), "Start")]
        private static void Start_Prefix(SettingsMenuUI __instance)
        {
            try { Inject(__instance); }
            catch (Exception ex) { Module.Log.LogError($"Mods tab injection failed (settings menu still works): {ex}"); }
        }

        [HarmonyPostfix, HarmonyPatch(typeof(SettingsMenuUI), "ActivatePanel")]
        private static void ActivatePanel_Postfix(SettingsMenuUI __instance, int __0) => ForMenu(__instance, t => t.OnPanelActivated(__0));

        [HarmonyPostfix, HarmonyPatch(typeof(SettingsMenuUI), "OnEnable")]
        private static void OnEnable_Postfix(SettingsMenuUI __instance) => ForMenu(__instance, t => t.Revert());

        private static void ForMenu(SettingsMenuUI menu, Action<ModsTab> act)
        {
            Tabs.RemoveAll(t => !t.Alive);
            foreach (var t in Tabs)
            {
                if (t.Menu.Pointer != menu.Pointer) continue;
                try { act(t); }
                catch (Exception ex) { Module.Log.LogError($"Mods tab: {ex}"); }
            }
        }

        private static void Inject(SettingsMenuUI menu)
        {
            if (ModSettings.Pages.Count == 0) return;   // nobody registered: leave the menu untouched
            if (NatUiBridge.Forwarded) return;           // the standalone NativeModUI shows the plugin's settings in its Mods tab
            var buttons = menu._settingsCategoryButtons;
            var pages = menu._settingsCategoryScrollviews;
            if (buttons == null || pages == null || buttons.Length == 0 || buttons.Length != pages.Length)
            {
                Module.Log.LogWarning("Settings menu layout not as expected - Mods tab not added.");
                return;
            }
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] != null && pages[i].name == PageName) return;   // another instance already injected

            GameObject? srcPage = null;
            for (int i = 0; i < pages.Length && srcPage == null; i++)
                if (pages[i] != null
                    && UiUtil.FindDeep(pages[i].transform, "Settings Toggle") != null
                    && UiUtil.FindDeep(pages[i].transform, "Settings Slider") != null
                    && UiUtil.FindDeep(pages[i].transform, "Settings Dropdown") != null)
                    srcPage = pages[i];
            var srcButton = buttons[buttons.Length - 1];
            var (applySrc, resetSrc) = FindBottomButtons(menu, pages);
            if (srcPage == null || srcButton == null || applySrc == null || resetSrc == null)
            {
                Module.Log.LogWarning("Settings templates not found - Mods tab not added.");
                return;
            }

            // Clone under an inactive holder: the game scripts we strip never get Awake/OnEnable.
            var holder = new GameObject("NativeModUI_CloneHolder");
            holder.SetActive(false);
            try
            {
                int index = buttons.Length;

                // ---- tab button ----
                var btnGO = Object.Instantiate(srcButton.gameObject, holder.transform);
                btnGO.name = TabLabel;
                UiUtil.StripGameScripts(btnGO, keepLocalize: false);
                UiUtil.SetFirstText(btnGO, TabLabel);
                var tabButton = btnGO.GetComponent<Button>();
                tabButton.onClick = new Button.ButtonClickedEvent();
                tabButton.onClick.AddListener((Action)(() => menu.OpenSettingsPanel(index)));
                tabButton.interactable = true;

                // ---- page: keep only the three row templates (inactive) ----
                var pageGO = Object.Instantiate(srcPage, holder.transform);
                pageGO.name = PageName;
                UiUtil.StripGameScripts(pageGO, keepLocalize: false);
                var t = new Templates
                {
                    Toggle = UiUtil.FindDeep(pageGO.transform, "Settings Toggle")!,
                    Slider = UiUtil.FindDeep(pageGO.transform, "Settings Slider")!,
                    Dropdown = UiUtil.FindDeep(pageGO.transform, "Settings Dropdown")!,
                    ApplyButton = applySrc,
                };
                var panel = t.Toggle.parent;
                for (int i = panel.childCount - 1; i >= 0; i--)
                {
                    var ch = panel.GetChild(i);
                    if (ch != t.Toggle && ch != t.Slider && ch != t.Dropdown) Object.DestroyImmediate(ch.gameObject);
                }
                foreach (var tpl in new[] { t.Toggle, t.Slider, t.Dropdown }) tpl.gameObject.SetActive(false);

                var tab = new ModsTab(menu, index, pageGO, panel, t);

                // ---- bottom bar: our Apply / Reset at the game's positions (the game hides its own on our page) ----
                tab.ApplyButton = CloneBottomButton(applySrc, holder.transform, "Mods Apply");
                tab.ResetButton = CloneBottomButton(resetSrc, holder.transform, "Mods Reset");
                tab.ApplyButton.GetComponent<Button>().onClick.AddListener((Action)tab.Apply);
                tab.ResetButton.GetComponent<Button>().onClick.AddListener((Action)tab.ResetToDefaults);

                // ---- move into the real menu and register in both arrays ----
                btnGO.transform.SetParent(srcButton.transform.parent, false);
                btnGO.transform.SetSiblingIndex(srcButton.transform.GetSiblingIndex() + 1);
                pageGO.SetActive(false);
                pageGO.transform.SetParent(srcPage.transform.parent, false);
                pageGO.transform.SetSiblingIndex(srcPage.transform.GetSiblingIndex() + 1);

                var newButtons = new Il2CppReferenceArray<Button>(index + 1);
                var newPages = new Il2CppReferenceArray<GameObject>(index + 1);
                for (int i = 0; i < index; i++) { newButtons[i] = buttons[i]; newPages[i] = pages[i]; }
                newButtons[index] = tabButton;
                newPages[index] = pageGO;
                menu._settingsCategoryButtons = newButtons;
                menu._settingsCategoryScrollviews = newPages;

                Tabs.Add(tab);
                Module.Log.LogInfo($"Mods tab added to settings menu '{menu.name}' (tab #{index}, {ModSettings.Pages.Count} mod(s)).");
            }
            finally
            {
                Object.Destroy(holder);
            }
        }

        /// <summary>
        /// The real Apply / Reset buttons. NOTE: SettingsMenuUI._applyButton / _resetToDefaultButton are SWAPPED in the game's
        /// prefab (_applyButton is the object named "Reset"); vanilla only toggles both together, so it never shows.
        /// SettingsWindow._apply / _reset are wired correctly (vanilla Apply works), so prefer those.
        /// </summary>
        private static (GameObject? apply, GameObject? reset) FindBottomButtons(SettingsMenuUI menu, Il2CppReferenceArray<GameObject> pages)
        {
            for (int i = 0; i < pages.Length; i++)
            {
                var w = pages[i] != null ? pages[i].GetComponentInChildren<SettingsWindow>(true) : null;
                if (w != null && w._apply != null && w._reset != null)
                {
                    Module.Log.LogDebug($"Bottom buttons from SettingsWindow: apply='{w._apply.name}', reset='{w._reset.name}' (menu fields: apply='{menu._applyButton?.name}', reset='{menu._resetToDefaultButton?.name}')");
                    return (w._apply.gameObject, w._reset.gameObject);
                }
            }
            // fallback: the menu fields, un-swapped by name
            GameObject? a = menu._applyButton, r = menu._resetToDefaultButton;
            if (a != null && r != null && a.name.Contains("Reset") && r.name.Contains("Apply")) (a, r) = (r, a);
            Module.Log.LogDebug($"Bottom buttons from menu fields: apply='{a?.name}', reset='{r?.name}'");
            return (a, r);
        }

        private static GameObject CloneBottomButton(GameObject src, Transform holder, string name)
        {
            var go = Object.Instantiate(src, holder);
            go.name = name;
            UiUtil.StripGameScripts(go, keepLocalize: true);   // keep I2 so "Apply"/"Reset" follow the game language
            go.GetComponent<Button>().onClick = new Button.ButtonClickedEvent();
            go.transform.SetParent(src.transform.parent, false);
            go.transform.SetSiblingIndex(src.transform.GetSiblingIndex() + 1);
            go.SetActive(false);
            return go;
        }
    }

    /// <summary>The Mods page inside one SettingsMenuUI instance.</summary>
    internal sealed class ModsTab
    {
        public readonly SettingsMenuUI Menu;
        public readonly int Index;
        public GameObject? ApplyButton, ResetButton;

        private readonly GameObject _page;
        private readonly Transform _panel;
        private readonly Templates _t;
        private readonly List<Row> _rows = new();
        private int _renderedVersion = -1;

        public ModsTab(SettingsMenuUI menu, int index, GameObject page, Transform panel, Templates t)
        {
            Menu = menu; Index = index; _page = page; _panel = panel; _t = t;
        }

        public bool Alive => Menu != null && _page != null;

        public void OnPanelActivated(int index)
        {
            bool ours = index == Index;
            if (ApplyButton != null) ApplyButton.SetActive(ours);
            if (ResetButton != null) ResetButton.SetActive(ours);
            if (ours && _renderedVersion != ModSettings.Version) Render();
            Revert();   // entering or leaving: unapplied edits are discarded, like the game's own pages
        }

        private void Render()
        {
            foreach (var r in _rows) r.ShowNote(null);
            _rows.Clear();
            for (int i = _panel.childCount - 1; i >= 0; i--)
            {
                var ch = _panel.GetChild(i);
                if (ch != _t.Toggle && ch != _t.Slider && ch != _t.Dropdown) Object.Destroy(ch.gameObject);
            }

            var holder = new GameObject("NativeModUI_RowHolder");
            holder.SetActive(false);
            try
            {
                foreach (var mod in ModSettings.Pages)
                {
                    Add(new HeaderDef(mod.Title), holder.transform, mod.Id);
                    foreach (var def in mod.Rows) Add(def, holder.transform, mod.Id);
                }
            }
            finally { Object.Destroy(holder); }
            _renderedVersion = ModSettings.Version;
        }

        private void Add(RowDef def, Transform holder, string modId)
        {
            try
            {
                var row = Row.Create(def, _t, holder, UpdateDirty);
                if (row != null) { row.Def = def; _rows.Add(row); }
            }
            catch (Exception ex) { Module.Log.LogError($"[{modId}] row '{def.Label}' could not be built: {ex}"); }
        }

        public void Revert()
        {
            foreach (var r in _rows) { r.Load(); r.ShowNote(null); }
            UpdateDirty();
        }

        public void ResetToDefaults()
        {
            foreach (var r in _rows) r.LoadDefault();
            UpdateDirty();
        }

        public void Apply()
        {
            var errors = new Dictionary<Row, string>();
            foreach (var r in _rows)
            {
                try
                {
                    var err = r.Commit();
                    if (err != null) errors[r] = err;
                }
                catch (Exception ex)
                {
                    Module.Log.LogError($"Applying a mod setting failed: {ex}");
                    errors[r] = "error - see log";
                }
            }
            Revert();
            foreach (var kv in errors) { kv.Key.ShowNote(kv.Value, error: true); Module.Log.LogWarning($"Mods tab: '{kv.Key.Def?.Label}' not applied: {kv.Value}"); }
        }

        private void UpdateDirty()
        {
            bool dirty = false;
            foreach (var r in _rows)
            {
                try { if (r.Dirty) { dirty = true; break; } }
                catch { /* a broken getter must not break the page */ }
            }
            if (ApplyButton != null) ApplyButton.GetComponent<Button>().interactable = dirty;
            UpdateEnabled();
        }

        /// <summary>Applies EnabledWhen conditions from the toggles' current (draft) values.</summary>
        private void UpdateEnabled()
        {
            foreach (var r in _rows)
            {
                var src = r.Def?.EnableSource;
                if (src == null) continue;
                try
                {
                    bool? draft = null;
                    foreach (var c in _rows)
                        if (c.Def != null && ReferenceEquals(c.Def.Source, src)) { draft = c.BoolDraft; break; }
                    r.SetEnabled((draft ?? src.Value) == r.Def!.EnableValue);
                }
                catch { /* a broken getter must not break the page */ }
            }
        }
    }
}
