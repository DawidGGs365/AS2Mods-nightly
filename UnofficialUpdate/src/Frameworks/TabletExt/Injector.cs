using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using I2.Loc;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.TabletExt
{
    /// <summary>
    /// Tablet internals (GameAssembly disassembly + level1 scene, "Tablet UI/Tablet screen"):
    ///   App bar "Menu": VerticalLayoutGroup + ContentSizeFitter, 75x75 buttons, persistent onClick = TabletUI.OpenXWindow().
    ///   App button = Button (lower icon layer = its own Image) + child "Image" (upper icon layer) + Animator + UITooltipTrigger.
    ///   TabletUI.OpenWindow(template, buttonAnimator, cached): OpenedWindow?.DeleteWindow; ResetAppButtons (iterates
    ///     _allAppButtonAnimators); if previous window type == template type -> return (toggle off); title = template.WindowName;
    ///     WindowManager.CreateWindow (Instantiate under the main canvas + SetActive).
    ///   LeaderboardTabletUI ("Statistics Tablet Window") is an ITabletApplicationWindow without logic: every app window is a
    ///   clone of it ("Tablet Window/Background/Leaderboard" removed). Because all clones share that type, switching between
    ///   two of them would trip the "same type = toggle off" check; the OpenWindow prefix closes the other window first.
    ///   (Realistic Bank uses the same technique; both mods cooperate: scroll is applied once, the prefix is name-based.)
    /// </summary>
    [HarmonyPatch(typeof(TabletUI))]
    internal static class Injector
    {
        private const string NamePrefix = "TabletExt App|";
        private const string TermPrefix = "TabletExt/";

        private sealed class Slot
        {
            public GameObject Template = null!;
            public GameObject Button = null!;
            public Animator? Animator;
        }

        private static TabletUI? _tablet;
        private static readonly Dictionary<string, Slot> Slots = new();

        internal static string IdFromName(string name)
        {
            name = name.Replace("(Clone)", "").Trim();
            return name.StartsWith(NamePrefix, StringComparison.Ordinal) ? name.Substring(NamePrefix.Length) : "";
        }

        // ================================================================ patches

        [HarmonyPostfix, HarmonyPatch(nameof(TabletUI.CustomAwake))]
        private static void CustomAwake_Postfix(TabletUI __instance)
        {
            if (TabBridge.Active) return;   // the standalone TabletExt runs the tablet and hosts the plugin's apps
            _tablet = __instance;
            Slots.Clear();
            try
            {
                var menu = FindMenu(__instance, out _);
                if (menu == null) { Module.Log.LogWarning("Tablet app bar not found - TabletExt inactive on this tablet."); return; }
                if (Module.ScrollAppBar.Value) MakeScrollable(menu);
                foreach (var app in TabletApps.All) Add(__instance, app);
            }
            catch (Exception ex) { Module.Log.LogError($"Tablet injection failed (tablet still works): {ex}"); }
        }

        [HarmonyPrefix, HarmonyPatch(nameof(TabletUI.OpenWindow))]
        private static void OpenWindow_Prefix(TabletUI __instance, ITabletApplicationWindow window)
        {
            if (TabBridge.Active) return;   // the standalone's own prefix does this
            try
            {
                var cur = __instance.OpenedWindow;
                if (cur == null || window == null) return;
                var a = cur.TryCast<Component>();
                var b = window.TryCast<Component>();
                if (a == null || b == null) return;
                // Different windows of the same IL2CPP type (all Statistics clones): close the old one so the new one opens.
                if (a.GetIl2CppType().FullName == b.GetIl2CppType().FullName &&
                    a.gameObject.name.Replace("(Clone)", "").Trim() != b.gameObject.name.Replace("(Clone)", "").Trim())
                    __instance.CloseOpenedWindow(true);
            }
            catch (Exception ex) { Module.Log.LogError($"OpenWindow prefix: {ex.Message}"); }
        }

        // ================================================================ app button + window template

        private static RectTransform? FindMenu(TabletUI tablet, out Button? statsButton)
        {
            statsButton = null;
            foreach (var b in tablet.GetComponentsInChildren<Button>(true))
                if (b.name == "Statistics" && b.GetComponent<Animator>() != null) { statsButton = b; break; }
            return statsButton?.transform.parent.GetComponent<RectTransform>();
        }

        internal static void AddToLiveTablet(TabletApp app)
        {
            if (_tablet == null) return;
            try { Add(_tablet, app); }
            catch (Exception ex) { Module.Log.LogError($"Adding app '{app.Id}' failed: {ex}"); }
        }

        private static void Add(TabletUI tablet, TabletApp app)
        {
            if (Slots.ContainsKey(app.Id)) return;
            var statsWindow = tablet._statisticsUI;
            var menu = FindMenu(tablet, out var statsButton);
            if (statsWindow == null || menu == null || statsButton == null) { Module.Log.LogWarning($"Tablet templates missing - app '{app.Id}' not added."); return; }

            // window template: inactive clone next to the game's templates
            var srcWin = statsWindow.gameObject;
            var win = Object.Instantiate(srcWin, srcWin.transform.parent);
            win.SetActive(false);
            win.name = NamePrefix + app.Id;
            var leaderboard = TabletUi.FindDeep(win.transform, "Leaderboard");
            if (leaderboard != null) Object.DestroyImmediate(leaderboard.gameObject);
            win.GetComponent<LeaderboardTabletUI>()._WindowName_k__BackingField = TermPrefix + app.Id;
            win.AddComponent<AppWindow>();

            // app button: clone of Statistics, last in the bar
            var btnGO = Object.Instantiate(statsButton.gameObject, menu);
            btnGO.name = "TabletExt " + app.Id;
            btnGO.transform.SetAsLastSibling();
            var btn = btnGO.GetComponent<Button>();
            btn.onClick = new Button.ButtonClickedEvent();
            btn.onClick.AddListener((Action)(() => Open(app)));
            var slot = new Slot { Template = win, Button = btnGO, Animator = btnGO.GetComponent<Animator>() };
            Slots[app.Id] = slot;

            var anims = tablet._allAppButtonAnimators;
            if (anims != null && slot.Animator != null)
            {
                var grown = new Il2CppReferenceArray<Animator>(anims.Length + 1);
                for (int i = 0; i < anims.Length; i++) grown[i] = anims[i];
                grown[anims.Length] = slot.Animator;
                tablet._allAppButtonAnimators = grown;
            }

            Refresh(app);
            btnGO.SetActive(app.IsVisible);
            Module.Log.LogDebug($"Tablet app '{app.Title}' ({app.Id}) added.");
        }

        /// <summary>Applies title / tooltip / icon to the app button.</summary>
        internal static void Refresh(TabletApp app)
        {
            if (!Slots.TryGetValue(app.Id, out var slot) || slot.Button == null) return;
            I2Terms.Set(TermPrefix + app.Id, app.Title);   // window title (LeaderboardTabletUI.WindowName is an I2 term)
            var tip = slot.Button.GetComponent<UITooltipTrigger>();
            if (tip != null)
                tip._tooltipContent = new UITooltipContent { UseI2 = false, Title = app.Title, Description = app.TooltipText, TitleI2 = "", DescriptionI2 = "" };
            var icon = slot.Button.transform.Find("Image")?.GetComponent<Image>();
            if (icon != null)
            {
                if (app.IconSprite != null) { icon.sprite = app.IconSprite; icon.preserveAspect = true; }
                icon.color = app.IconTintColor;
            }
        }

        /// <summary>Shows or hides the app button (the bar's layout skips inactive buttons).</summary>
        internal static void ApplyVisible(TabletApp app)
        {
            if (Slots.TryGetValue(app.Id, out var slot) && slot.Button != null && slot.Button.activeSelf != app.IsVisible)
                slot.Button.SetActive(app.IsVisible);
        }

        // ================================================================ open / close

        internal static void Open(TabletApp app)
        {
            if (_tablet == null || !Slots.TryGetValue(app.Id, out var slot) || slot.Template == null)
            { Module.Log.LogWarning($"Can't open '{app.Id}': no in-game tablet."); return; }
            if (!app.IsVisible) return;
            foreach (var a in TabletApps.Apps) Refresh(a);   // titles / tooltips follow a language change (order doesn't matter)
            var lb = slot.Template.GetComponent<LeaderboardTabletUI>();
            _tablet.OpenWindow(new ITabletApplicationWindow(lb.Pointer), slot.Animator, false);
        }

        internal static void Close(TabletApp app)
        {
            if (_tablet == null || !app.IsOpen) return;
            var cur = _tablet.OpenedWindow?.TryCast<Component>();
            if (cur != null && IdFromName(cur.gameObject.name) == app.Id) _tablet.CloseOpenedWindow(true);
        }

        // ================================================================ background

        internal static void ApplyBackground(TabletApp app)
        {
            if (app.LiveWindow != null) ApplyBackground(app, app.LiveWindow);
        }

        internal static void ApplyBackground(TabletApp app, GameObject window)
        {
            var bg = TabletUi.FindDeep(window.transform, "Background")?.GetComponent<Image>();
            if (bg == null) return;
            bg.enabled = app.ShowBackground;
            if (app.BackgroundTint is { } c) bg.color = c;
        }

        // ================================================================ scrollable app bar

        /// <summary>Wraps the app bar in a masked mouse-wheel ScrollRect (no-op if another mod already did).</summary>
        private static void MakeScrollable(RectTransform menu)
        {
            var parent = menu.parent.GetComponent<RectTransform>();
            if (parent.GetComponent<ScrollRect>() != null) return;   // already scrollable (e.g. Realistic Bank)
            Canvas.ForceUpdateCanvases();
            LayoutRebuilder.ForceRebuildLayoutImmediate(menu);

            var vp = TabletUi.NewRect("TabletExt App Bar Viewport", parent);
            vp.SetSiblingIndex(menu.GetSiblingIndex());
            float left = menu.anchoredPosition.x - menu.pivot.x * menu.sizeDelta.x;   // menu anchors are (0,0)
            float bottom = menu.anchoredPosition.y - menu.pivot.y * menu.rect.height;
            float topInset = 0f;
            var topBar = parent.Find("Top bar")?.GetComponent<RectTransform>();
            if (topBar != null) topInset = Mathf.Max(0f, topBar.rect.height);
            vp.anchorMin = new Vector2(0, 0);
            vp.anchorMax = new Vector2(0, 1);
            vp.pivot = new Vector2(0, 0);
            vp.offsetMin = new Vector2(left, bottom);
            vp.offsetMax = new Vector2(left + menu.rect.width, -topInset);

            var bg = menu.GetComponent<Image>();
            var vpImg = vp.gameObject.AddComponent<Image>();
            if (bg != null)
            {
                vpImg.sprite = bg.sprite; vpImg.type = bg.type; vpImg.color = bg.color;
                vpImg.pixelsPerUnitMultiplier = bg.pixelsPerUnitMultiplier;
                bg.enabled = false;
            }
            else vpImg.color = new Color(0, 0, 0, 0);
            vpImg.raycastTarget = true;
            vp.gameObject.AddComponent<RectMask2D>();

            menu.SetParent(vp, false);
            menu.anchorMin = new Vector2(0, 1);
            menu.anchorMax = new Vector2(0, 1);
            menu.pivot = new Vector2(0, 1);
            menu.anchoredPosition = Vector2.zero;

            var sr = vp.gameObject.AddComponent<ScrollRect>();
            sr.content = menu;
            sr.viewport = vp;
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            sr.scrollSensitivity = 30f;
            sr.inertia = false;
            // The game hides the bar by switching off "Menu" (photo mode); the viewport's background has to go with it.
            menu.gameObject.AddComponent<AppBarSync>().Background = vpImg;
            vpImg.enabled = menu.gameObject.activeSelf;
            Module.Log.LogDebug($"Tablet app bar scrollable: viewport {vp.rect.height:0} px, content {menu.rect.height:0} px.");
        }
    }

}
