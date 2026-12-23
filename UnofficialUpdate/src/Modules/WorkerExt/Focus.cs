using System;
using System.Collections.Generic;
using HarmonyLib;
using I2.Loc;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// "Focus on one task" in a hired worker's chat → "Sure, which one?" → the worker's assigned works,
    /// "Go back to your usual work" (while focused) and "Nevermind". While focused, every other assigned work
    /// of that worker gets priority -1 (= zero utility in AIUCHumanAction.GetBaseUtility), so the AI only picks
    /// the chosen work. The task in progress still finishes (boosted utility while in use).
    /// Focus lasts until "Go back to your usual work", the end of the work day, or loading a save.
    ///
    /// The line is a clone of a vanilla "Assign work - X" DialogInfo with extra DialogTexts as second-stage
    /// answers (DialogText.NextTexts, type Choice), added to a private copy of WorkerList._workerPrefab, so every
    /// spawned worker gets it through normal init (DialogDecider.Start, CreateIDs, talker animation).
    /// The chat has only 4 choice buttons; <see cref="ChatSlots"/> adds more when needed.
    /// </summary>
    internal static class Focus
    {
        private const string Prefix = "WorkerExt Focus|";
        private const string MenuKey = "menu";
        private const string WalkStopKey = "walkstop";          // "Leave the dog here" while the worker is on a walk (Walks.cs)
        private const string WalkStopTerm = "WorkerExt/WalkStop";
        private const string StopKey = "stop";
        private const string NevermindKey = "nevermind";
        private const string MenuTerm = "WorkerExt/FocusMenu";
        private const string AskTerm = "WorkerExt/FocusAsk";
        private const string TermPrefix = "WorkerExt/Focus-";
        private const string StopTerm = "WorkerExt/FocusStop";

        /// <summary>Worker Settings.ID → focused AINPCWorkInfo.ID.</summary>
        private static readonly Dictionary<int, int> Focused = new();
        private static readonly Dictionary<int, AICtrlNPCWork?> CtrlByDecider = new();   // by instance ID

        internal static bool IsFocused(int workerId) => Module.FocusEnabled.Value && Focused.ContainsKey(workerId);

        private static GameObject? _template;
        private static IntPtr _templateSource;

        // ---------- prefab ----------

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.CustomAwake))]
        private static class WorkerListAwake
        {
            private static void Postfix(WorkerList __instance)
            {
                Focused.Clear();
                SyncPriorityPatch();
                CtrlByDecider.Clear();
                KeyByObject.Clear();   // new scene: drop entries of destroyed objects
                try
                {
                    var prefab = __instance._workerPrefab;
                    if (prefab == null) return;
                    if (_template != null && prefab.Pointer == _template.Pointer) return;
                    if (_template == null || _templateSource != prefab.Pointer)
                    {
                        _template = BuildTemplate(prefab);
                        _templateSource = prefab.Pointer;
                    }
                    if (_template != null) __instance._workerPrefab = _template;
                }
                catch (Exception e) { Module.Log.LogError("Focus: preparing the worker prefab failed: " + e); }
            }
        }

        private static GameObject? BuildTemplate(GameObject prefab)
        {
            var holder = new GameObject("WorkerExt Templates");
            holder.SetActive(false);
            holder.hideFlags = HideFlags.HideAndDontSave;
            Object.DontDestroyOnLoad(holder);

            var copy = Object.Instantiate(prefab, holder.transform);
            copy.name = prefab.name;

            var assign = new List<(DialogInfo info, AINPCWorkInfo work)>();
            foreach (var ev in copy.GetComponentsInChildren<DialogEventWorkerWorkAssignment>(true))
            {
                var info = InfoOf(ev.transform);
                if (info != null && ev._work != null && ev._assign) assign.Add((info, ev._work));
            }
            if (assign.Count == 0)
            {
                Module.Log.LogWarning("Focus: no work assignment dialogs found in the worker prefab; focus lines disabled.");
                Object.Destroy(holder);
                return null;
            }

            // Stage 1: one "Focus on a task" line (a clone of a vanilla "Assign work" DialogInfo).
            // DialogInfo.Initialize: StartText = GetChild(0)'s DialogText, TextList = GetComponentsInChildren,
            // and CreateIDs numbers every text in TextList, so extra texts only have to be children of the info.
            var category = assign[0].info.transform.parent;
            var menu = Object.Instantiate(assign[0].info.gameObject, category);
            menu.name = Prefix + MenuKey;
            foreach (var ev in menu.GetComponentsInChildren<DialogEventWorkerWorkAssignment>(true))
                Object.DestroyImmediate(ev);
            var rootGo = menu.transform.GetChild(0).gameObject;
            var root = rootGo.GetComponent<DialogText>();
            if (root == null) { Object.Destroy(holder); return null; }

            // Stage 2: one answer per work, "Go back to your usual work" and "Nevermind" (texts cloned from the root
            // before it gets its NextTexts, so they end the chat after the worker's reply).
            string? nevermindChoice = null, nevermindResponse = null;
            foreach (var t in copy.GetComponentsInChildren<DialogText>(true))
            {
                string term = t.ChoiceText.mTerm ?? "";
                if (term.EndsWith("Nevermind Choice", StringComparison.Ordinal)) { nevermindChoice = term; nevermindResponse = t.ResponseText.mTerm; break; }
            }

            var terms = new List<(string term, string english, AssignLine? work)>();
            var answers = new List<DialogText>();
            foreach (var (info, work) in assign)
            {
                string term = TermPrefix + work.ID;
                var text = info.GetComponentInChildren<DialogText>(true);
                terms.Add((term, "{0}", new AssignLine(text != null ? text.ChoiceText.mTerm : null, WorkLabel(info, work))));
                answers.Add(AddAnswer(rootGo, menu.transform, work.ID.ToString(), term, null));
            }
            terms.Add((StopTerm, "Go back to your usual work", null));
            answers.Add(AddAnswer(rootGo, menu.transform, StopKey, StopTerm, null));
            if (nevermindChoice != null)
                answers.Add(AddAnswer(rootGo, menu.transform, NevermindKey, nevermindChoice, nevermindResponse));

            terms.Add((MenuTerm, "Focus on one task", null));
            terms.Add((AskTerm, "Sure, which one?", null));
            SetTerms(root, MenuTerm, AskTerm);
            root.NextTextChoiceType = DialogTextChoiceType.Choice;
            var next = new Il2CppSystem.Collections.Generic.List<DialogText>();
            foreach (var a in answers) next.Add(a);
            root.NextTexts = next;

            // One plain line (no second stage) to call off a dog walk in progress: shown only while walking.
            var walkStop = Object.Instantiate(assign[0].info.gameObject, category);
            walkStop.name = Prefix + WalkStopKey;
            foreach (var ev in walkStop.GetComponentsInChildren<DialogEventWorkerWorkAssignment>(true))
                Object.DestroyImmediate(ev);
            var walkStopText = walkStop.transform.GetChild(0).GetComponent<DialogText>();
            if (walkStopText != null)
            {
                walkStopText.gameObject.name = Prefix + WalkStopKey;   // TextFinished identifies the line by its text object
                SetTerms(walkStopText, WalkStopTerm, null);              // reply stays the game's "Alright."
            }
            terms.Add((WalkStopTerm, "Leave the dog here, please", null));

            Terms.Register(terms);
            Module.Log.LogInfo($"Focus: added the focus line ({assign.Count} works) to '{prefab.name}' chat.");
            return copy;
        }

        private static DialogText AddAnswer(GameObject source, Transform parent, string key, string choiceTerm, string? responseTerm)
        {
            var go = Object.Instantiate(source, parent);
            go.name = Prefix + key;
            var text = go.GetComponent<DialogText>();
            SetTerms(text, choiceTerm, responseTerm);
            text.NextTextChoiceType = DialogTextChoiceType.Simple;
            text.NextTexts = new Il2CppSystem.Collections.Generic.List<DialogText>();
            return text;
        }

        private static void SetTerms(DialogText text, string choiceTerm, string? responseTerm)
        {
            var c = text.ChoiceText;
            c.mTerm = choiceTerm;
            text.ChoiceText = c;
            if (responseTerm == null) return;
            var r = text.ResponseText;
            r.mTerm = responseTerm;
            text.ResponseText = r;
        }

        /// <summary>A vanilla "Assign work - X" line: its I2 term (to read X in every language) and X in the current one.</summary>
        private sealed class AssignLine
        {
            public readonly string? Term;
            public readonly string Fallback;
            public AssignLine(string? term, string fallback) { Term = term; Fallback = fallback; }
        }

        /// <summary>"Feeding the animals" from "Assign work - Feeding the animals" (the game's own text, any language).</summary>
        private static string LabelOf(string? line, string fallback)
        {
            if (string.IsNullOrEmpty(line)) return fallback;
            int i = line!.IndexOf(" - ", StringComparison.Ordinal);
            return i >= 0 ? line.Substring(i + 3) : line;
        }

        /// <summary>"Feeding the animals" from the vanilla "Assign work - Feeding the animals" line.</summary>
        private static string WorkLabel(DialogInfo assignInfo, AINPCWorkInfo work)
        {
            try
            {
                var text = assignInfo.GetComponentInChildren<DialogText>(true);
                string? s = text != null ? LocalizationManager.GetTranslation(text.ChoiceText.mTerm) : null;
                if (!string.IsNullOrEmpty(s))
                {
                    int i = s!.IndexOf(" - ", StringComparison.Ordinal);
                    return i >= 0 ? s.Substring(i + 3) : s;
                }
                string? n = LocalizationManager.GetTranslation(work.WorkName);
                if (!string.IsNullOrEmpty(n)) return n!;
            }
            catch (Exception) { }
            return work.name;
        }

        private static DialogInfo? InfoOf(Transform t)
        {
            for (var p = t; p != null; p = p.parent)
            {
                var info = p.GetComponent<DialogInfo>();
                if (info != null) return info;
            }
            return null;
        }

        // ---------- dialog ----------

        private static AICtrlNPCWork? CtrlOf(DialogDecider? decider)
        {
            if (decider == null) return null;
            if (CtrlByDecider.TryGetValue(decider.GetInstanceID(), out var c) && c != null) return c;
            c = null;
            for (var t = decider.transform; t != null && c == null; t = t.parent)
                c = t.GetComponentInChildren<AICtrlNPCWork>(true);
            CtrlByDecider[decider.GetInstanceID()] = c;
            return c;
        }

        /// <summary>
        /// Whether the "Focus on one task" line shows for this worker; also fills its second-stage answers
        /// (assigned works except the current focus, "Go back..." while focused, "Nevermind").
        /// </summary>
        private static bool Visible(DialogInfo info, string key)
        {
            if (key == WalkStopKey)
            {
                var ws = CtrlOf(info._decider)?.WorkerInfo?.Settings;
                return ws != null && Walks.IsWalking(ws.ID);
            }
            if (key != MenuKey || !Module.FocusEnabled.Value) return false;
            var settings = CtrlOf(info._decider)?.WorkerInfo?.Settings;
            if (settings?.Works == null) return false;
            bool focused = Focused.TryGetValue(settings.ID, out int current);

            var assigned = new HashSet<int>();
            foreach (var w in settings.Works)
                if (w?.Info != null) assigned.Add(w.Info.ID);
            if (!focused && assigned.Count < 2) return false; // focusing the only work would change nothing

            var root = info.transform.childCount > 0 ? info.transform.GetChild(0).GetComponent<DialogText>() : null;
            if (root == null) return false;
            var next = root.NextTexts ?? new Il2CppSystem.Collections.Generic.List<DialogText>();
            next.Clear();
            DialogText? stop = null, nevermind = null;
            foreach (var t in info.GetComponentsInChildren<DialogText>(true))
            {
                var k = KeyOf(t);
                if (k == null) continue;
                if (k == StopKey) stop = t;
                else if (k == NevermindKey) nevermind = t;
                else if (int.TryParse(k, out int id) && assigned.Contains(id) && !(focused && id == current)) next.Add(t);
            }
            if (focused && stop != null) next.Add(stop);
            if (nevermind != null) next.Add(nevermind);
            root.NextTexts = next;
            return next.Count > 0;
        }

        // DialogInfo.RequirementsMet / IsPossible run for every dialog line of every NPC whenever choices are built.
        // Reading gameObject.name copies a native string each time, so the answer is cached per object
        // (object names don't change; ours are named once when the template is built).
        private static readonly Dictionary<int, string?> KeyByObject = new();   // by instance ID: never reused in a session

        private static string? KeyOf(Component c)
        {
            int id = c.GetInstanceID();
            if (KeyByObject.TryGetValue(id, out var key)) return key;
            string n = c.gameObject.name;
            key = n.StartsWith(Prefix, StringComparison.Ordinal) ? n.Substring(Prefix.Length) : null;
            KeyByObject[id] = key;
            return key;
        }

        [HarmonyPatch(typeof(DialogInfo), nameof(DialogInfo.RequirementsMet))]
        private static class InfoRequirementsMet
        {
            private static void Postfix(DialogInfo __instance, ref bool __result)
            {
                var key = KeyOf(__instance);
                if (key != null) __result = Visible(__instance, key);
            }
        }

        // IsPossible = the "constant" requirements, which the game checks when the dialogs are set up (worker spawn),
        // not every time the chat opens. Answering it with the live state hid lines for good (the walk-stop line was
        // never shown: nobody walks at spawn time). Our lines are always possible; RequirementsMet decides each time.
        [HarmonyPatch(typeof(DialogInfo), nameof(DialogInfo.IsPossible))]
        private static class InfoIsPossible
        {
            private static void Postfix(DialogInfo __instance, ref bool __result)
            {
                if (KeyOf(__instance) != null) __result = true;
            }
        }

        [HarmonyPatch(typeof(DialogText), nameof(DialogText.TextFinished))]
        private static class TextFinished
        {
            private static void Postfix(DialogText __instance)
            {
                try
                {
                    var key = KeyOf(__instance);   // only our second-stage answers carry a key
                    if (key == null || key == MenuKey || key == NevermindKey) return;
                    var info = InfoOf(__instance.transform);
                    if (info == null) return;
                    var settings = CtrlOf(info._decider)?.WorkerInfo?.Settings;
                    if (settings == null) return;

                    if (key == WalkStopKey)
                    {
                        Walks.CancelByPlayer(settings.ID);
                    }
                    else if (key == StopKey)
                    {
                        Focused.Remove(settings.ID);
                        SyncPriorityPatch();
                        Module.Log.LogInfo($"Focus: worker {settings.ID} back to usual work.");
                    }
                    else if (int.TryParse(key, out int workId))
                    {
                        Focused[settings.ID] = workId;
                        SyncPriorityPatch();
                        Module.Log.LogInfo($"Focus: worker {settings.ID} focuses on work {workId}.");
                    }
                }
                catch (Exception e) { Module.Log.LogError("Focus: " + e); }
            }
        }

        // ---------- AI ----------

        // GetHighestPriorityOfWork runs for every worker x every work on each AI decision. A patched IL2CPP method costs
        // a managed round trip with wrapper allocations on every call, so the hook is only installed while at least one
        // worker is focused and removed again when nobody is.
        private static Harmony? _priorityHarmony;
        private static bool _priorityPatched;

        private static void SyncPriorityPatch()
        {
            bool want = Focused.Count > 0;
            if (want == _priorityPatched) return;
            try
            {
                _priorityHarmony ??= new Harmony(Module.Id + ".focus");
                if (want)
                    _priorityHarmony.Patch(AccessTools.Method(typeof(AICtrlNPCWork), nameof(AICtrlNPCWork.GetHighestPriorityOfWork)),
                        postfix: new HarmonyMethod(AccessTools.Method(typeof(Priority), "Postfix")));
                else
                    _priorityHarmony.UnpatchSelf();
                _priorityPatched = want;
            }
            catch (Exception e) { Module.Log.LogError("Focus: switching the priority hook failed: " + e); }
        }

        private static class Priority
        {
            private static void Postfix(AICtrlNPCWork __instance, AINPCWorkInfo workBaseInfo, ref int __result)
            {
                if (Focused.Count == 0 || __result < 0 || workBaseInfo == null) return;
                var settings = __instance.WorkerInfo?.Settings;
                if (settings == null || !Focused.TryGetValue(settings.ID, out int workId)) return;
                if (!Module.FocusEnabled.Value) return;
                if (workBaseInfo.ID != workId) __result = -1;
            }
        }

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.FinishWorkTime))]
        private static class EndOfDay
        {
            private static void Postfix()
            {
                if (Focused.Count > 0) Module.Log.LogInfo("Focus: work day over, all workers back to usual work.");
                Focused.Clear();
                SyncPriorityPatch();
            }
        }

        // ---------- terms ----------

        private static class Terms
        {
            /// <summary>Our lines in every language: our translation (Strings.cs) with the game's own work name of that language.</summary>
            internal static void Register(List<(string term, string english, AssignLine? work)> terms)
            {
                try
                {
                    if (LocalizationManager.Sources == null || LocalizationManager.Sources.Count == 0) LocalizationManager.UpdateSources();
                    var sources = LocalizationManager.Sources;
                    if (sources == null || sources.Count == 0) { Module.Log.LogWarning("Focus: no I2 language source; lines will show as terms."); return; }
                    var src = sources[0];
                    foreach (var (term, english, work) in terms)
                    {
                        if (work == null) { Loc.FillTerm(src, term, english); continue; }
                        var assignTerm = work.Term != null ? src.GetTermData(work.Term) : null;
                        Loc.FillTerm(src, term, english, i =>
                        {
                            var langs = assignTerm?.Languages;
                            return LabelOf(langs != null && i < langs.Length ? langs[i] : null, work.Fallback);
                        });
                    }
                    src.UpdateDictionary(true);
                }
                catch (Exception e) { Module.Log.LogError("Focus: adding I2 terms failed: " + e); }
            }
        }
    }
}
