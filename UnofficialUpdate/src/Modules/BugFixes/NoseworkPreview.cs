using System;
using HarmonyLib;
using UnityEngine;

namespace UnofficialUpdate.BugFixes
{
    /// <summary>
    /// Shows a dog's nosework level / experience while the player looks at it with a nosework tool in hand,
    /// instead of only during a training session.
    ///
    /// Game internals (GameAssembly disassembly + sharedassets1 "Noseworking Bar" prefab):
    ///   NoseworkingUIManager.Show(isSearching, cond) = CreateWindow + RequestFillBar(0, cond) (fill + UpdateExperience)
    ///   + NoseworkingBarUI.InitializeBar: _toggle on; isSearching ? sniff decor / search text / mouse hint off
    ///   : route decor / setup text / mouse hint on; _experienceToggle on. Hide() turns it all off.
    ///   Prefab: Toggle/{Experience toggle/{Link, Frame BG, Background/{level, exp, time texts, EXP bar}},
    ///   Background (session progress bar, parent of _fillBar), Decor}. Mouse toggle = "click to finish setup" hint.
    ///   The preview is the same window in searching mode with the session parts (Background, Decor, Link) hidden.
    ///   NoseworkingTool.InteractWithPet gets the condition via petSL.TryGetServiceLocatorComponent&lt;AIConditionNoseworking&gt;.
    ///   InteractableSelector.ItemToInteract = the focused object; _playerHand._itemInHand = held item's ServiceLocator.
    /// </summary>
    [HarmonyPatch]
    public class NoseworkPreview : MonoBehaviour
    {
        public NoseworkPreview(IntPtr ptr) : base(ptr) { }

        private const float TickInterval = 0.15f;
        private const float RefreshInterval = 0.5f;

        private static NoseworkPreview? _instance;
        private static bool _ourCall;       // Show/Hide/RequestFillBar issued by us, not by the game
        private static bool _gameShowing;   // a real training session owns the bar

        private static InteractableSelector? _selector;
        private float _nextTick, _nextRefresh;

        private NoseworkingUIManager? _ui;
        private AIConditionNoseworking? _cond;
        private GameObject?[] _hidden = Array.Empty<GameObject?>();

        private void Awake() => _instance = this;

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now < _nextTick) return;
            _nextTick = now + TickInterval;
            try { Tick(now); }
            catch (Exception ex)
            {
                Module.Log.LogError($"Nosework preview failed: {ex}");
                Forget(hide: true);
            }
        }

        // lookups are redone only when the held item / focused object changes (pointer compare is free)
        private IntPtr _itemPtr, _targetPtr;
        private NoseworkingTool? _tool;
        private AIConditionNoseworking? _targetCond;
        private float _shownExp = float.NaN;

        private void Tick(float now)
        {
            var sel = LocalSelector();
            if (sel == null) { Forget(hide: true); return; }

            var hand = sel._playerHand;
            var item = hand != null ? hand._itemInHand : null;
            var itemPtr = item != null ? item.Pointer : IntPtr.Zero;
            if (itemPtr != _itemPtr)
            {
                _itemPtr = itemPtr;
                _tool = item != null && item.TryGetServiceLocatorComponent<NoseworkingTool>(out var t, true, true) ? t : null;
                _targetPtr = IntPtr.Zero;   // re-resolve the target for the new item
            }
            var tool = _tool;
            if (tool == null) { Forget(hide: true); return; }

            var target = sel.ItemToInteract;
            var targetPtr = target != null ? target.Pointer : IntPtr.Zero;
            if (targetPtr != _targetPtr)
            {
                _targetPtr = targetPtr;
                _targetCond = null;
                // same path as NoseworkingTool.InteractWithPet: pet -> its AI service locator -> the condition
                if (target != null && target.TryGetServiceLocatorComponent<AICtrlServiceLocator>(out var ai, true, true) && ai != null
                    && ai.TryGetServiceLocatorComponent<AIConditionNoseworking>(out var c, true, true))
                    _targetCond = c;
            }
            var cond = _targetCond;
            if (cond == null) { Forget(hide: true); return; }

            var ui = tool._noseworkingUIManager;
            if (ui == null) { Forget(hide: true); return; }
            if (_gameShowing)
            {
                var bar = ui._barUI;
                if (bar == null || bar._toggle == null || !bar._toggle.activeSelf) _gameShowing = false;   // missed a Hide
            }
            if (_gameShowing || tool.IsPlacingNodes || tool.IsPetSearching) { Forget(hide: true); return; }

            if (_ui == null || _cond == null || _ui.Pointer != ui.Pointer || _cond.Pointer != cond.Pointer)
            {
                Forget(hide: true);
                Show(ui, cond);
                _shownExp = cond.GetExperience();
                _nextRefresh = now + RefreshInterval;
            }
            else if (now >= _nextRefresh)
            {
                _nextRefresh = now + RefreshInterval;
                float exp = cond.GetExperience();
                if (exp == _shownExp) return;   // nothing new to draw
                _shownExp = exp;
                _ourCall = true;
                try { ui.RequestFillBar(0f, cond); }   // e.g. another player's session finished meanwhile
                finally { _ourCall = false; }
            }
        }

        /// <summary>
        /// The local player's selector, captured when the game starts it (InteractableSelector.CustomStart).
        /// No FindObjectsOfType polling and no per-frame hooks: both caused visible hitches.
        /// </summary>
        private static InteractableSelector? LocalSelector()
        {
            if (_selector == null) _selector = null;   // Unity null: destroyed with its scene
            return _selector;
        }

        [HarmonyPostfix, HarmonyPatch(typeof(InteractableSelector), nameof(InteractableSelector.CustomStart))]
        private static void SelectorStart_Postfix(InteractableSelector __instance)
        {
            if (__instance.isLocalPlayer || __instance.isOwned) _selector = __instance;
        }

        private void Show(NoseworkingUIManager ui, AIConditionNoseworking cond)
        {
            _ourCall = true;
            try { ui.Show(true, cond); }
            finally { _ourCall = false; }
            _ui = ui;
            _cond = cond;

            // keep only the experience panel: hide the session progress bar, its icon and the line linking them
            var bar = ui._barUI;
            if (bar == null) return;
            var progress = bar._fillBar != null ? bar._fillBar.transform.parent : null;
            var link = bar._experienceToggle != null ? bar._experienceToggle.transform.Find("Link") : null;
            _hidden = new[]
            {
                progress != null ? progress.gameObject : null,
                bar._decor != null ? bar._decor.gameObject : null,
                link != null ? link.gameObject : null,
                bar._mouseInfoToggle,
            };
            foreach (var go in _hidden) if (go != null) go.SetActive(false);
        }

        /// <summary>Restores the bar layout; with <paramref name="hide"/> also closes our preview.</summary>
        private void Forget(bool hide)
        {
            if (_ui == null && _hidden.Length == 0) return;
            for (int i = 0; i < _hidden.Length - 1; i++)   // the mouse hint is the game's to toggle (InitializeBar)
                if (_hidden[i] != null) _hidden[i]!.SetActive(true);
            _hidden = Array.Empty<GameObject?>();
            var ui = _ui;
            _ui = null;
            _cond = null;
            if (hide && ui != null)
            {
                _ourCall = true;
                try { ui.Hide(); }
                catch (Exception ex) { Module.Log.LogDebug($"Hide failed: {ex.Message}"); }
                finally { _ourCall = false; }
            }
        }

        // ---- the game's own sessions take over the bar ----

        [HarmonyPrefix, HarmonyPatch(typeof(NoseworkingUIManager), nameof(NoseworkingUIManager.Show))]
        private static void Show_Prefix()
        {
            if (_ourCall) return;
            _gameShowing = true;
            _instance?.Forget(hide: false);   // restore the layout before InitializeBar shows it
        }

        [HarmonyPrefix, HarmonyPatch(typeof(NoseworkingUIManager), nameof(NoseworkingUIManager.Hide))]
        private static void Hide_Prefix()
        {
            if (_ourCall) return;
            _gameShowing = false;
            _instance?.Forget(hide: false);
        }
    }
}
