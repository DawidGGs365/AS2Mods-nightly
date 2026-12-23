using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// The chat window has a fixed 4 choice buttons in both lists (UIDialogInfoChoiceList / UIDialogTextChoiceList
    /// ._items); LoadDialogs/LoadText silently drop anything past that. When a chat needs more, the last button is
    /// cloned (its Button → ChoiceButton listener is remapped to the clone) and the list's events are re-subscribed.
    /// </summary>
    internal static class ChatSlots
    {
        [HarmonyPatch(typeof(UIDialogInfoChoiceList), nameof(UIDialogInfoChoiceList.LoadDialogs))]
        private static class InfoList
        {
            private static void Prefix(UIDialogInfoChoiceList __instance, Il2CppSystem.Collections.Generic.List<DialogInfo> dialogs)
            {
                try
                {
                    var items = __instance._items;
                    if (dialogs == null || items == null || items.Count == 0 || items.Count >= dialogs.Count) return;
                    bool live = __instance.isActiveAndEnabled;   // OnEnable subscribes all items itself otherwise
                    if (live) __instance.UnsubscribeEvents();
                    while (items.Count < dialogs.Count)
                        items.Add(Clone(items[items.Count - 1].gameObject).GetComponent<UIDialogInfoChoiceListItem>());
                    if (live) __instance.SubscribeEvents();
                }
                catch (System.Exception e) { Module.Log.LogError("Chat slots: " + e); }
            }
        }

        [HarmonyPatch(typeof(UIDialogTextChoiceList), nameof(UIDialogTextChoiceList.LoadText))]
        private static class TextList
        {
            private static void Prefix(UIDialogTextChoiceList __instance, DialogText dialogText)
            {
                try
                {
                    var items = __instance._items;
                    var next = dialogText?.NextTexts;
                    if (next == null || items == null || items.Count == 0 || items.Count >= next.Count) return;
                    bool live = __instance.isActiveAndEnabled;
                    if (live) __instance.UnsubscribeEvents();
                    while (items.Count < next.Count)
                        items.Add(Clone(items[items.Count - 1].gameObject).GetComponent<UIDialogTextChoiceListItem>());
                    if (live) __instance.SubscribeEvents();
                }
                catch (System.Exception e) { Module.Log.LogError("Chat slots: " + e); }
            }
        }

        private static GameObject Clone(GameObject last)
        {
            var go = Object.Instantiate(last, last.transform.parent);
            go.name = last.name + " +";
            go.transform.SetSiblingIndex(last.transform.GetSiblingIndex() + 1);
            go.SetActive(false);
            return go;
        }
    }
}
