using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.NativeModUI
{
    /// <summary>Helpers for cloning and re-purposing the game's own UI objects.</summary>
    internal static class UiUtil
    {
        /// <summary>
        /// Removes every game-side script (global namespace: SettingsWindow, SettingsTab, *Setting, hover helpers...)
        /// and, unless kept, I2 Localize (it would overwrite our labels). Keeps UnityEngine.UI / TMPro / DOTween visuals.
        /// Always strip clones while they sit under an INACTIVE parent so the game scripts never Awake.
        /// </summary>
        public static void StripGameScripts(GameObject root, bool keepLocalize)
        {
            var removed = new HashSet<string>();
            for (int pass = 0; pass < 2; pass++)   // a component may be required by one listed after it
            {
                foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    var t = mb.GetIl2CppType();
                    string ns = t.Namespace ?? "";
                    if (ns.Length == 0 || (!keepLocalize && ns.StartsWith("I2")))
                    {
                        removed.Add(t.Name);
                        Object.DestroyImmediate(mb);
                    }
                }
            }
            if (removed.Count > 0)
                Module.Log.LogDebug($"Stripped from clone '{root.name}': {string.Join(", ", removed)}");
        }

        public static Transform? FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }

        public static void SetFirstText(GameObject go, string text)
        {
            var t = go.GetComponentInChildren<TMP_Text>(true);
            if (t != null) t.text = text;
        }

        public static void CopyRect(RectTransform from, RectTransform to)
        {
            to.anchorMin = from.anchorMin;
            to.anchorMax = from.anchorMax;
            to.pivot = from.pivot;
            to.anchoredPosition = from.anchoredPosition;
            to.sizeDelta = from.sizeDelta;
        }

        /// <summary>Right edge (in parent anchor space) of a point-anchored rect.</summary>
        public static float RightEdge(RectTransform r) => r.anchoredPosition.x + (1f - r.pivot.x) * r.sizeDelta.x;

        /// <summary>Activated copy of a (stripped) row template with its "Setting name" label set.</summary>
        public static Transform NewRow(Transform template, string label)
        {
            var row = Object.Instantiate(template.gameObject, template.parent).transform;
            row.name = "ModRow " + label;
            var name = FindDeep(row, "Setting name")?.GetComponent<TMP_Text>();
            if (name != null) name.text = label;
            var blocker = FindDeep(row, "Setting Blocker");
            if (blocker != null) blocker.gameObject.SetActive(false);
            row.gameObject.SetActive(true);
            return row;
        }

        public static Color Hex(int rgb, float a = 1f)
            => new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
    }
}
