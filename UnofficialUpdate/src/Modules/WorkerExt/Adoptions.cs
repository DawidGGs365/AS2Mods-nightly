using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnofficialUpdate.WorkerExt.NpcTools;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Workers handle adoptions for animals that already have an adopter waiting in the tablet's adopter list, doing what
    /// the player does. Two independent parts:
    ///
    /// Invitations (no worker involved): an adopter interested in one specific dog/puppy/cat/kitten
    /// (AdopterSettings.PrioritizedPet) gets an "as soon as possible" visit, like the schedule panel's ASAP button
    /// (now .. now + <see cref="VisitHours"/>), through AdopterList.SetAdopterVisitSchedule. Invited adopters are
    /// remembered by ID (and name) in the save (<see cref="SaveStore"/>), so loading it keeps them. Workers keep doing their normal
    /// work while invited adopters are on their way. Up to one open invitation per regular worker on shift.
    ///
    /// Visits (one worker per adopter, several at once): as soon as an invited adopter is in the shelter, a free worker
    /// takes it on as its next task (the task in hand is finished first) and continues from wherever the adopter's own
    /// AI is, which is also how a visit resumes after a reload or when its worker went home:
    ///   WaitForGreet     → walk over and greet (WaitForGreet.GotGreeted, what GreetAdopterNPC does for the player);
    ///   FollowGreeter    → lead the adopter to the animal's cages (it follows its Greeter);
    ///   ObservePets      → stay with the adopter while it looks around;
    ///   ReadyToChoosePet → agree to its choice (AICtrlAdopterExperience.AdoptedPet, picked by the game with
    ///                      AdoptMostWantedPet; ReadyToChoosePet.MadeChoice = the player's "yes");
    ///   WaitForPet       → leash the chosen animal and hand it over like HandlePetToAdopterNPC
    ///                      (TransferLeash + ManageConditions: rewards, adopter leaves with the animal).
    /// The summary window is replaced by one side notification. When the player steps in (greets the adopter, cancels the
    /// visit) or the adopter picks an animal a worker can't bring (rodent), it's left to the player.
    /// </summary>
    internal static class Adoptions
    {
        private const float CheckSeconds = 20f;        // new invitations, at most one per check
        private const int VisitHours = 3;              // the ASAP visit window
        private const float MinHoursLeft = 3f;         // of the work day, to invite someone (random arrival + the visit)
        private const float QueueSeconds = 120f;       // longest wait for the worker's task in hand to end
        private const float InviteTimeoutSeconds = 900f;   // invited adopter never showed up
        private const float GreetDistance = 2f;
        private const float LeadReach = 3f;            // at the animal's cage
        private const float FollowGap = 6f;            // wait for the adopter when it falls this far behind
        private const float LeadSeconds = 240f;
        private const float ObserveSeconds = 900f;
        private const float PetReach = 1.8f, PetNear = 4f;
        private const float HandOverDistance = 2f;
        private const float GiveUpSeconds = 120f, StuckSeconds = 15f;
        private const int MaxRepaths = 3;
        private const float PruneAfterSeconds = 60f;   // after the scene starts, before stale invitations are dropped

        private enum Phase { Queued, Greet, Lead, Observe, Choose, ToPet, HandOver }

        private sealed class Job : NpcJob
        {
            public Phase Phase, Next;                  // Next: the phase after the worker's task in hand (Queued)
            public Adopter Adopter = null!;
            public PetServiceLocator? Pet;             // the animal it chose
            public int Repaths;                        // fresh routes asked for in this phase after getting stuck
        }

        private sealed class Invite
        {
            public int Id;
            public string Name = "";
            public float Since = Time.time;            // real time (reset on load)
            public bool Confirmed;                     // VisitScheduled seen on
        }

        private const float ScheduleGraceSeconds = 10f;
        private const float RetrySeconds = 300f;
        private static readonly Dictionary<int, float> Cooldown = new();   // adopter ID → no new invitation before (real time)

        private static readonly Dictionary<int, Job> Jobs = new();        // by adopter ID
        private static readonly Dictionary<int, Invite> Invited = new();  // by adopter ID
        private static readonly Dictionary<int, string> Handled = new();  // adopter ID → name: handed over, no summary window
        private static float _nextCheck, _sceneStart;
        private static bool _loaded;
        internal static bool Busy(int workerId)
        {
            foreach (var j in Jobs.Values) if (j.Worker?.Settings?.ID == workerId) return true;
            return false;
        }

        /// <summary>A worker handling an adopter can't be talked to (the player would interrupt the visit).</summary>
        [HarmonyPatch(typeof(DialogDecider), nameof(DialogDecider.CanStartDialog))]
        private static class NoChatDuringAdoption
        {
            private static void Postfix(DialogDecider __instance, ref bool __result)
            {
                if (!__result || Jobs.Count == 0) return;
                foreach (var j in Jobs.Values)
                    if (j.Decider != null && j.Decider.Pointer == __instance.Pointer) { __result = false; return; }
            }
        }

        /// <summary>An animal an invited adopter comes for, or one being handed over: not taken out for a walk meanwhile.</summary>
        internal static bool Reserved(PetServiceLocator pet) => ReservedBy(pet) != int.MinValue;

        private static int ReservedBy(PetServiceLocator pet)
        {
            foreach (var j in Jobs.Values) if (j.Pet != null && j.Pet.Pointer == pet.Pointer) return j.Adopter.ID;
            var list = NpcTools.Adopters?.Adopters;
            if (list != null && Invited.Count > 0)
                for (int i = 0; i < list.Count; i++)
                {
                    var a = list[i];
                    var p = a?.Settings?.PrioritizedPet;
                    if (p != null && p.Pointer == pet.Pointer && Invited.ContainsKey(a!.ID)) return a.ID;
                }
            return int.MinValue;
        }

        internal static void SceneStart()
        {
            Jobs.Clear();
            Invited.Clear();
            Handled.Clear();
            Blocked.Clear();
            Cooldown.Clear();
            Departed.Clear();
            _button = null;
            _loaded = false;
            PartsBySL.Clear();
            _nextCheck = 0f;
            _sceneStart = Time.time;
        }

        private static string Who(Adopter? a) => a == null ? "?" : $"{a.Settings?.PersonalInfo?.Name ?? "?"}#{a.ID}";
        private static string PetName(PetServiceLocator? p) => p == null || p.gameObject == null ? "-" : $"{Parts(p).Info?.Name ?? "?"} ({Parts(p).Info?.PetType})";

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.FinishWorkTime))]
        private static class WorkDayOver
        {
            private static void Prefix()
            {
                // Workers go home; adopters still here are left to the player, invitations are kept (they may still come).
                foreach (var job in Jobs.Values)
                {
                    try { Release(job); }
                    catch (Exception e) { Module.Log.LogError("Adoptions end of day: " + e); }
                }
                Jobs.Clear();
            }
        }

        // ------------------------------------------------------------ loop

        internal static void Tick(WorkerList list)
        {
            if (!_loaded) { LoadState(); _loaded = true; }
            var adopters = NpcTools.Adopters;
            if (adopters?.Adopters == null) return;

            // Running visits.
            if (Jobs.Count > 0)
            {
                List<int>? done = null;
                foreach (var kv in Jobs)
                {
                    bool over;
                    try { over = Step(list, kv.Value); }
                    catch (Exception e) { Module.Log.LogError("Adoptions step: " + e); Drop(kv.Value); over = true; }
                    if (over) (done ??= new List<int>()).Add(kv.Key);
                }
                if (done != null) foreach (var id in done) Jobs.Remove(id);
            }

            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + CheckSeconds;
            if (!Module.AdoptionsEnabled.Value) return;

            if (Jobs.Count == 0) PartsBySL.Clear();   // looked up again when needed
            CleanDeparted();
            Watch(list, adopters);
            if (list.IsWorkTime) TryInvite(list, adopters);
        }

        /// <summary>Invited adopters: forget the gone ones, start a visit for each one that is in the shelter now.</summary>
        private static void Watch(WorkerList list, AdopterList adopters)
        {
            bool changed = false;
            if (Handled.Count > 0 && Time.time - _sceneStart >= PruneAfterSeconds)
                foreach (var id in new List<int>(Handled.Keys))
                    if (Find(adopters, new Invite { Id = id, Name = Handled[id] }) == null) { Handled.Remove(id); changed = true; }
            if (Invited.Count == 0) { if (changed) SaveState(); return; }
            foreach (var inv in new List<Invite>(Invited.Values))
            {
                var a = Find(adopters, inv);
                if (a == null)
                {
                    // The list loads with the save; wait a little before treating a missing adopter as gone.
                    if (Time.time - _sceneStart < PruneAfterSeconds) continue;
                    Invited.Remove(inv.Id); changed = true;
                    continue;
                }
                if (Jobs.ContainsKey(a.ID)) continue;
                var sl = a.AdopterServiceLocator;
                if (sl == null)
                {
                    if (!a.VisitScheduled)
                    {
                        if (Time.time - inv.Since < ScheduleGraceSeconds) continue;   // the schedule may not have synced yet
                        if (!inv.Confirmed) Cooldown[a.ID] = Time.time + RetrySeconds;
                        Invited.Remove(a.ID); changed = true;
                    }
                    else if (!inv.Confirmed) inv.Confirmed = true;
                    else if (Time.time - inv.Since > InviteTimeoutSeconds) { Invited.Remove(a.ID); changed = true; }
                    continue;
                }
                var start = ResumePhase(a, out bool over);
                if (start == null)
                {
                    if (over) { Invited.Remove(a.ID); changed = true; }   // the player's now, or leaving
                    continue;   // else still walking in
                }
                if (!list.IsWorkTime || !Module.AdoptionsEnabled.Value) continue;
                var w = Unload.PickWorker(list);
                if (w == null) continue;   // all busy: next check
                var job = new Job { Adopter = a, Next = start.Value };
                if (!job.Bind(w, w.WorkerServiceLocator)) continue;
                if (start.Value >= Phase.Choose) job.Pet = P(a)?.Exp?.AdoptedPet?.TryCast<PetServiceLocator>();
                job.Queue();
                SetPhase(job, Phase.Queued);
                Jobs[a.ID] = job;
            }
            if (changed) SaveState();
        }

        /// <summary>
        /// Where a worker picks up this adopter's visit, from its AI conditions. null: nothing to do now; over = the
        /// player is showing it around or the visit is over, else it is still arriving.
        /// </summary>
        private static Phase? ResumePhase(Adopter a, out bool over)
        {
            over = false;
            var p = P(a);
            if (p == null) return null;
            if (Active(p.Leave)) { over = true; return null; }
            if (Active(p.WaitPet)) return Phase.ToPet;
            if (Active(p.Ready)) return Phase.Choose;
            if (Active(p.Follow) || Active(p.Observe))
            {
                // Greeted by the player: theirs. A greeter that is a worker (or none after a reload) is ours.
                var g = p.Follow?.Greeter;
                if (g != null && g.gameObject != null && g.TryCast<PlayerServiceLocator>() != null) { over = true; return null; }
                return Active(p.Follow) ? Phase.Lead : Phase.Observe;
            }
            if (Active(p.Greet)) return Phase.Greet;
            return null;
        }

        private static void TryInvite(WorkerList list, AdopterList adopters)
        {
            if (HoursLeft(list) < MinHoursLeft) return;
            int workers = 0;
            for (int i = 0; i < list.WorkersHired.Count; i++)
            {
                var s = list.WorkersHired[i]?.Settings;
                if (s != null && !s.Volunteer && list.WorkersHired[i].WorkerServiceLocator != null) workers++;
            }
            if (workers == 0 || Invited.Count >= workers) return;   // one open invitation per worker

            var time = list._worldTimeManager;
            if (time == null) return;
            // The tablet's own ASAP rules (UIAdopterScheduleVisitPanel.LoadAllChoices): only between MinHour and MaxHour.
            var rules = VisitRules(null, out _);
            int hour = (int)time.Time;
            if (hour < rules.min || hour > rules.max) return;
            var ok = Picks;
            ok.Clear();
            for (int i = 0; i < adopters.Adopters.Count; i++)
            {
                var a = adopters.Adopters[i];
                var pet = Candidate(adopters, a);
                if (pet != null) ok.Add((a, pet));
            }
            if (ok.Count == 0) return;

            var (adopter, wanted) = ok[Rng.Next(ok.Count)];
            ok.Clear();
            rules = VisitRules(wanted, out var button);
            var start = time.GetTimestampOfCurrentTime();
            // The ASAP choice exactly as the tablet makes it: now .. now + the settings' Length (3 h; 20 h once the extended
            // scheduling is unlocked). The adopter turns up at a random time inside it, like for the player.
            var range = new TimeRange { StartTime = new Timestamp(start), EndTime = new Timestamp(start).AddHours(rules.hours) };
            // A network command (CmdSetAdopterVisitSchedule): VisitScheduled turns on once the synced list updates,
            // usually a frame later. Checked in Watch after a grace period.
            adopters.SetAdopterVisitSchedule(adopter, range, false);
            // The tablet button also counts it (UIAdopterScheduleVisitButton.ScheduledVisit: _scheduledVisitStat).
            try { if (button != null && button._stats != null && button._scheduledVisitStat != null) button._stats.AddStat(button._scheduledVisitStat, null); }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: visit stat failed: " + e.Message); }
            Invited[adopter.ID] = new Invite { Id = adopter.ID, Name = adopter.Settings?.PersonalInfo?.Name ?? "" };
            SaveState();
        }

        private static readonly List<(Adopter a, PetServiceLocator pet)> Picks = new();

        private static UIAdopterScheduleVisitButton? _button;
        private static bool _rulesWarned;

        /// <summary>
        /// The tablet's visit rules: UIAdopterScheduleVisitButton builds them in its constructor (8:00-15:00, Length 3 h;
        /// extended: Length 20 h). Extended like its UseExtendedSettings (which reads the adopter loaded on the open tablet
        /// card, so it can't be called with the tablet closed): the tutorial animal, or every padlock in
        /// _extendedSettingsLocks open. The constructor's values as the fallback when the button can't be found.
        /// </summary>
        private static (int min, int max, int hours) VisitRules(PetServiceLocator? pet, out UIAdopterScheduleVisitButton? button)
        {
            button = null;
            try
            {
                if (_button == null)
                    foreach (var b in Resources.FindObjectsOfTypeAll<UIAdopterScheduleVisitButton>()) { if (b != null && b._choiceSettings != null) { _button = b; break; } }
                button = _button;
                if (button != null)
                {
                    bool extended = false;
                    var info = pet != null ? Parts(pet).Info : null;
                    if (info != null && info._tutorialPet) extended = true;
                    else
                    {
                        var locks = button._extendedSettingsLocks;
                        if (locks != null)
                        {
                            extended = true;
                            for (int i = 0; i < locks.Count; i++) if (locks[i] == null || locks[i].Locked) { extended = false; break; }
                        }
                    }
                    var set = extended && button._extendedChoiceSettings != null ? button._extendedChoiceSettings : button._choiceSettings;
                    if (set != null && set.Length != null)
                        return (set.MinHour, set.MaxHour, Math.Max(1, set.Length.Hour + set.Length.Day * 24));
                }
            }
            catch (Exception e)
            {
                _button = null;   // looked up again next time
                if (!_rulesWarned) { _rulesWarned = true; Module.Log.LogWarning("Adoptions: reading the visit rules failed, using 8:00-15:00, 3 h: " + e.Message); }
            }
            return (8, 15, VisitHours);
        }

        private static float HoursLeft(WorkerList list)
        {
            var end = list._workEndTime;
            var t = list._worldTimeManager;
            if (end == null || t == null) return 0f;
            return end.Hour + end.Minutes / 60f - t.Time;
        }

        /// <summary>The animal this adopter came for, if a worker can arrange the adoption; else null.</summary>
        private static PetServiceLocator? Candidate(AdopterList list, Adopter? a)
        {
            var s = a?.Settings;
            if (a == null || s == null || !a.IsVisible || a.Rejected || a.OpenDay || s.Undecided) return null;
            if (a.VisitScheduled || a.AdopterServiceLocator != null) return null;
            if (Invited.ContainsKey(a.ID) || Jobs.ContainsKey(a.ID)) return null;
            if (Cooldown.TryGetValue(a.ID, out float until) && Time.time < until) return null;
            var pet = s.PrioritizedPet;
            if (pet == null || pet.gameObject == null) return null;
            var info = Parts(pet).Info;
            if (info == null || info.PetType == PetType.Rodent || info.PetType == PetType.None) return null;   // needs a carrier
            if (Blocked.TryGetValue(info.PetID, out var bn) && (bn == "" || bn == (info.Name ?? ""))) return null;   // the player cancelled a visit for it
            if (list.GetAdopterForPetWithScheduledVisit(pet) != null) return null;
            return Walks.Eligible(pet, out _, true) ? pet : null;
        }

        private static Adopter? Find(AdopterList list, Invite inv)
        {
            for (int i = 0; i < list.Adopters.Count; i++)
            {
                var a = list.Adopters[i];
                if (a != null && a.ID == inv.Id && (inv.Name == "" || a.Settings?.PersonalInfo?.Name == inv.Name)) return a;
            }
            return null;
        }

        // ------------------------------------------------------------ one visit step

        private static void SetPhase(Job job, Phase phase)
        {
            job.Phase = phase;
            job.Repaths = 0;
            job.NewPhase();
        }

        /// <summary>The parts of an adopter in the shelter a visit uses, looked up once per adopter.</summary>
        private sealed class AdopterParts
        {
            public AIConditionWaitForGreet? Greet;
            public AIConditionFollowGreeter? Follow;
            public AIConditionObservePets? Observe;
            public AIConditionReadyToChoosePet? Ready;
            public AIConditionWaitForPet? WaitPet;
            public AIConditionLeaveShelter? Leave;
            public AICtrlAdopterExperience? Exp;
            public DialogDecider? Dialog;
            public HandlePetToAdopterNPC? Handler;
        }

        private static readonly Dictionary<int, AdopterParts> PartsBySL = new();   // by the service locator's instance ID

        private static AdopterParts? P(Adopter a)
        {
            var sl = a.AdopterServiceLocator;
            if (sl == null) return null;
            int key = sl.GetInstanceID();
            if (!PartsBySL.TryGetValue(key, out var p))
            {
                var go = sl.gameObject;
                PartsBySL[key] = p = new AdopterParts
                {
                    Greet = go.GetComponentInChildren<AIConditionWaitForGreet>(true),
                    Follow = go.GetComponentInChildren<AIConditionFollowGreeter>(true),
                    Observe = go.GetComponentInChildren<AIConditionObservePets>(true),
                    Ready = go.GetComponentInChildren<AIConditionReadyToChoosePet>(true),
                    WaitPet = go.GetComponentInChildren<AIConditionWaitForPet>(true),
                    Leave = go.GetComponentInChildren<AIConditionLeaveShelter>(true),
                    Exp = go.GetComponentInChildren<AICtrlAdopterExperience>(true),
                    Dialog = go.GetComponentInChildren<DialogDecider>(true),
                    Handler = go.GetComponentInChildren<HandlePetToAdopterNPC>(true),
                };
            }
            return p;
        }

        private static bool Active(AICondition? c) => c != null && c.ConditionActive;

        /// <summary>True when this visit's job is over.</summary>
        private static bool Step(WorkerList list, Job job)
        {
            var a = job.Adopter;
            var adopters = NpcTools.Adopters;
            if (adopters?.Adopters == null || !adopters.Adopters.Contains(a)) { Drop(job, true); return true; }
            if (job.NpcGone) { Drop(job); return true; }   // worker left: another one takes over
            var sl = a.AdopterServiceLocator;
            var p = P(a);
            if (sl == null || p == null) { Drop(job, true); return true; }   // the adopter left the shelter
            if (!Module.AdoptionsEnabled.Value) { Drop(job, true); return true; }
            // The player started a conversation with the adopter (its DialogDecider): the player takes the visit over.
            if (p.Dialog != null && p.Dialog.IsDuringDialog) { Drop(job, true); return true; }

            KeepVisitOpen(job);

            if (job.Phase == Phase.Queued)
            {
                if (!job.Idle && Time.time - job.PhaseStarted < QueueSeconds) return false;
                if (job.Hand != null && !IsEmptyHand(job.Hand, job.Hand._itemInHand)) job.Dropped = job.Hand._itemInHand;
                job.StandUp();
                SetPhase(job, job.Next);
                return false;
            }

            job.DisposeDropped();
            if (job.HoldForDialog(TickSeconds)) return false;
            var adopterPos = sl.transform.position;

            switch (job.Phase)
            {
                case Phase.Greet:
                {
                    var greet = p.Greet;
                    if (!Active(greet)) return Rethink(job);
                    if (!Walk(job, adopterPos, GreetDistance, out bool stuck)) return stuck && Fail(job, "couldn't reach the adopter");
                    job.StopMoving();
                    greet!.GotGreeted(job.Npc);
                    SetPhase(job, Phase.Lead);
                    return false;
                }

                case Phase.Lead:
                {
                    if (Active(p.Observe) || Active(p.Ready)) return Rethink(job);
                    var follow = p.Follow;
                    if (!Active(follow)) { if (Time.time - job.PhaseStarted > 5f) return Rethink(job); return false; }
                    var g = follow!.Greeter;
                    if (g != null && g.gameObject != null && g.TryCast<PlayerServiceLocator>() != null) { Drop(job, true); return true; }   // the player leads it
                    // After a reload (greeter not saved) or a worker change: this worker is the one to follow now.
                    if (g == null || g.gameObject == null || g.Pointer != job.Npc.Pointer) follow.Greeter = job.Npc;
                    var wanted = a.Settings?.PrioritizedPet;
                    if (wanted == null || wanted.gameObject == null) return Fail(job, "the animal is gone");
                    if (Time.time - job.PhaseStarted > LeadSeconds) return Fail(job, "the adopter never got to the cages");
                    if (Vector3.Distance(job.Npc.transform.position, adopterPos) > FollowGap)
                    {
                        // Slow down for the adopter, like the player would.
                        job.StopMoving();
                        job.Target = Vector3.positiveInfinity;
                        job.LastProgress = Time.time;
                        job.PhaseStarted += TickSeconds;
                        return false;
                    }
                    if (Walk(job, wanted.transform.position, LeadReach, out bool stuck)) { job.StopMoving(); return false; }   // there: the adopter catches up
                    return stuck && Fail(job, "couldn't lead the adopter to the cages");
                }

                case Phase.Observe:
                {
                    if (Active(p.Ready) || !Active(p.Observe)) return Rethink(job);
                    if (Time.time - job.PhaseStarted > ObserveSeconds) return Fail(job, "the adopter took too long to decide");
                    // Stay near the adopter while it looks around.
                    if (Vector3.Distance(job.Npc.transform.position, adopterPos) > 4f) job.SteerTo(adopterPos, 2.5f);
                    else job.StopMoving();
                    return false;
                }

                case Phase.Choose:
                {
                    var ready = p.Ready;
                    if (!Active(ready)) return Rethink(job);
                    if (!Walk(job, adopterPos, GreetDistance, out bool stuck)) return stuck && Fail(job, "couldn't reach the adopter");
                    job.StopMoving();
                    var chosen = p.Exp?.AdoptedPet?.TryCast<PetServiceLocator>();
                    if (chosen == null) { Drop(job, true); return true; }   // didn't want any animal / out of time: the game sends it home
                    int other = ReservedBy(chosen);
                    if (other != int.MinValue && other != a.ID) return Fail(job, $"it chose {PetName(chosen)}, promised to adopter #{other}");
                    if (!Walks.Eligible(chosen, out string why, true, a.AdopterServiceLocator)) return Fail(job, $"it chose {PetName(chosen)}, which a worker can't bring ({why})");
                    ready!.MadeChoice();   // the player's "yes" (ChoosePetWithAdopterNPC / DialogEventAgreeToGiveAdopterPet)
                    job.Pet = chosen;
                    SetPhase(job, Phase.ToPet);
                    return false;
                }

                case Phase.ToPet:
                {
                    if (job.Pet == null) job.Pet = p.Exp?.AdoptedPet?.TryCast<PetServiceLocator>();
                    var pet = job.Pet;
                    if (pet == null || pet.gameObject == null) return Fail(job, "the chosen animal is gone");
                    if (!Active(p.WaitPet) && Time.time - job.PhaseStarted > 5f) return Rethink(job);
                    float dist = Vector3.Distance(job.Npc.transform.position, pet.transform.position);
                    bool there = Walk(job, pet.transform.position, PetReach, out bool stuckPet) || (dist <= PetNear && Time.time - job.LastProgress > 3f);
                    if (there)
                    {
                        var pl = Parts(pet).Leash;
                        if (pl != null && pl.HasOwner) return Fail(job, $"{PetName(pet)} is already on someone's leash");
                        if (!LeashOn(list, job, pet)) return Fail(job, "couldn't put the leash on (or couldn't pay for it)");
                        SetPhase(job, Phase.HandOver);
                        return false;
                    }
                    return stuckPet && Fail(job, "couldn't reach the animal");
                }

                case Phase.HandOver:
                {
                    var handler = p.Handler;
                    if (handler == null) return Fail(job, "the adopter can't take the leash");
                    if (job.Leash == null || job.Leash.gameObject == null) return Fail(job, "lost the leash");
                    if (!Walk(job, adopterPos, HandOverDistance, out bool stuck)) return stuck && Fail(job, "couldn't bring the animal to the adopter");
                    job.StopMoving();
                    HandOver(job, handler);
                    job.Resume();
                    Invited.Remove(a.ID);
                    SaveState();
                    return true;
                }
            }
            return false;
        }

        private const int ExtendWhenMinutesLeft = 20;

        /// <summary>
        /// The visit window can close while the worker is still busy with the adopter (it arrives at a random time inside
        /// it; greeting adds an hour). Like the game does on greeting: AdopterList.ExtendAdopterVisitSchedule, one hour
        /// whenever fewer than <see cref="ExtendWhenMinutesLeft"/> game minutes are left.
        /// </summary>
        private static void KeepVisitOpen(Job job)
        {
            try
            {
                var a = job.Adopter;
                var end = a.VisitTime?.EndTime;
                var t = NpcTools.List?._worldTimeManager;
                var list = NpcTools.Adopters;
                if (end == null || t == null || list == null || !a.VisitScheduled) return;
                var now = t.GetTimestampOfCurrentTime();
                int byClock = ((end.Day - now.Day) * 24 + end.Hour - now.Hour) * 60 + end.Minutes - now.Minutes;
                if (byClock >= ExtendWhenMinutesLeft) return;
                list.ExtendAdopterVisitSchedule(a, 1);
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: extending the visit failed: " + e.Message); }
        }

        /// <summary>The adopter's AI moved on (or back): continue from its state, or stop when it isn't ours any more.</summary>
        private static bool Rethink(Job job)
        {
            var next = ResumePhase(job.Adopter, out bool over);
            if (next == null) { Drop(job, over); return true; }   // over: the player's now or leaving; else an unexpected state
            if (next.Value == job.Phase) return false;
            if (next.Value >= Phase.Choose && job.Pet == null) job.Pet = P(job.Adopter)?.Exp?.AdoptedPet?.TryCast<PetServiceLocator>();
            SetPhase(job, next.Value);
            return false;
        }

        /// <summary>Walks toward target; true once within reach. stuck: gave up (too long or no progress).</summary>
        private static bool Walk(Job job, Vector3 target, float reach, out bool stuck)
        {
            stuck = false;
            float dist = job.Progress(target, out float idle);
            if (dist <= reach || (dist <= reach * 2f && idle > 3f)) return true;
            if (idle > StuckSeconds && job.Repaths < MaxRepaths && Time.time - job.PhaseStarted <= GiveUpSeconds * 2f)
            {
                // Blocked (a doorway, the adopter right behind, other people): stop, then ask for a fresh route.
                job.Repaths++;
                job.StopMoving();
                job.Target = Vector3.positiveInfinity;
                job.LastProgress = Time.time;
                job.BestDistance = float.MaxValue;
                return false;
            }
            if (Time.time - job.PhaseStarted > GiveUpSeconds * 2f || idle > StuckSeconds)
            {
                stuck = true;
                return false;
            }
            job.SteerTo(target, reach);
            return false;
        }

        // ------------------------------------------------------------ more time to look (the player's dialog option)

        /// <summary>
        /// Observation over (AIConditionObservePets.ObservingTimeEnded scores the animals; too few points = "didn't want any
        /// animal", the adopter leaves). The player can give an undecided adopter more time once; a worker does the same:
        /// ObservePets.ActivateExtendedTime (what DialogEventExtendedObserveTime.Asked does, before any result exists).
        /// </summary>
        [HarmonyPatch(typeof(AIConditionObservePets), "ObservingTimeEnded")]
        private static class MoreTime
        {
            private static bool Prefix(AIConditionObservePets __instance)
            {
                try
                {
                    foreach (var job in Jobs.Values)
                    {
                        var p = P(job.Adopter);
                        if (p?.Observe == null || p.Observe.Pointer != __instance.Pointer) continue;
                        var exp = p.Exp;
                        if (__instance.ExtendedTimeUsed || exp == null || exp.TemporaryPoints >= exp.MinPointsForAdoption) return true;
                        __instance.ActivateExtendedTime();   // undecided: more time to look
                        return false;
                    }
                }
                catch (Exception e) { Module.Log.LogWarning("Adoptions: extra observation time failed: " + e.Message); }
                return true;
            }
        }

        // ------------------------------------------------------------ animals left marked "adopted" by an adopter who went home

        private static readonly List<(PetServiceLocator pet, IntPtr adopterSL, int adopterId)> Departed = new();

        /// <summary>
        /// AdoptPet marks the animal adopted with the adopter as owner; when that adopter goes home without it the mark can
        /// stay, and nobody else can adopt the animal. Once the adopter is gone and the animal is still here: AdoptionCancelled.
        /// </summary>
        private static void CleanDeparted()
        {
            if (Departed.Count == 0) return;
            var adopters = NpcTools.Adopters?.Adopters;
            for (int i = Departed.Count - 1; i >= 0; i--)
            {
                var (pet, sl, id) = Departed[i];
                if (pet == null || pet.gameObject == null) { Departed.RemoveAt(i); continue; }
                bool stillHere = false;
                if (adopters != null)
                    for (int k = 0; k < adopters.Count; k++)
                        if (adopters[k] != null && adopters[k].ID == id && adopters[k].AdopterServiceLocator != null) stillHere = true;
                if (stillHere) continue;
                Departed.RemoveAt(i);
                var st = Parts(pet).Adoption;
                if (st == null || !st.GotAdopted) continue;
                var owner = st.Owner;
                if (owner != null && owner.gameObject != null && owner.Pointer != sl) continue;   // someone else's now
                if (!pet.gameObject.activeInHierarchy) continue;   // gone with someone
                try { st.AdoptionCancelled(); }
                catch (Exception e) { Module.Log.LogWarning("Adoptions: clearing the adopted mark failed: " + e.Message); }
            }
        }

        // ------------------------------------------------------------ the player cancelled a visit: hands off that animal

        private static readonly Dictionary<int, string> Blocked = new();   // PetID → name: no worker invitations for it

        /// <summary>
        /// The player pressed "Cancel visit" on an adopter in the tablet (UIAdopterScheduleVisitButton.CancelVisit, which
        /// also covers a visit already in progress): workers stop handling that adopter and never invite anyone for that
        /// animal again, until the player schedules a visit for it themselves.
        /// </summary>
        [HarmonyPatch(typeof(UIAdopterScheduleVisitButton), "CancelVisit")]
        private static class PlayerCancelled
        {
            private static void Prefix(UIAdopterScheduleVisitButton __instance)
            {
                try
                {
                    var a = __instance._loadedAdopter;
                    if (a == null) return;
                    var pet = a.Settings?.PrioritizedPet;
                    var info = pet != null && pet.gameObject != null ? Parts(pet).Info : null;
                    if (info != null) Blocked[info.PetID] = info.Name ?? "";
                    if (Jobs.TryGetValue(a.ID, out var job)) { Drop(job, true); Jobs.Remove(a.ID); }
                    Invited.Remove(a.ID);
                    SaveState();
                }
                catch (Exception e) { Module.Log.LogWarning("Adoptions: noting the cancelled visit failed: " + e.Message); }
            }
        }

        /// <summary>The player scheduled a visit for the animal themselves (UIAdopterScheduleVisitButton.ScheduledVisit): workers may again.</summary>
        [HarmonyPatch(typeof(UIAdopterScheduleVisitButton), "ScheduledVisit")]
        private static class PlayerScheduled
        {
            private static void Postfix(UIAdopterScheduleVisitButton __instance)
            {
                try
                {
                    var pet = __instance._loadedAdopter?.Settings?.PrioritizedPet;
                    var info = pet != null && pet.gameObject != null ? Parts(pet).Info : null;
                    if (info != null && Blocked.Remove(info.PetID)) SaveState();
                }
                catch (Exception e) { Module.Log.LogWarning("Adoptions: noting the scheduled visit failed: " + e.Message); }
            }
        }

        // ------------------------------------------------------------ hand-over

        /// <summary>
        /// HandlePetToAdopterNPC.ServerPerform without the player interaction around it: TransferLeash (leash out of
        /// the worker's hands into the adopter's, animal leashed to the adopter, "pet given" stat) and ManageConditions
        /// (animal adopted, AIConditionLeaveShelter.SetVisitSuccessful = rewards + the adopter leaves).
        /// </summary>
        private static void HandOver(Job job, HandlePetToAdopterNPC handler)
        {
            var leashSL = job.Leash!;
            var pet = job.Pet!;
            // The leash leaves our hands for good: no longer ours to delete.
            job.Leash = null;
            Forget(leashSL);
            try
            {
                job.Container?.RemoveFromCurrentSlot(leashSL);
                var inHand = job.Hand?._itemInHand;
                if (job.Hand != null && inHand != null && inHand.Pointer == leashSL.Pointer) job.Hand.ServerEmptyHand();
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: freeing the leash: " + e.Message); }

            if (!handler._initialized) handler.Initialize();
            Handled[job.Adopter.ID] = job.Adopter.Settings?.PersonalInfo?.Name ?? "";
            handler.TransferLeash(leashSL);
            handler.ManageConditions();
            Notify(job.Adopter, pet);
        }

        // ------------------------------------------------------------ the result: a notification instead of the summary

        /// <summary>The adoption summary window (AdopterList.OnAdoptionProcessFinished) is skipped for worker adoptions.</summary>
        [HarmonyPatch(typeof(UIAdoptionSummary), "LoadSummary")]
        private static class NoSummary
        {
            private static bool Prefix(Adopter adopter)
            {
                if (adopter == null || !Handled.Remove(adopter.ID)) return true;
                SaveState();
                return false;
            }
        }

        private static NotificationsSystem? _notifications;
        private static int _termId;

        /// <summary>
        /// "{type} {name} has been adopted by {adopter}": money and reputation as AIAdopterRewardPlayer.TryRewardPlayer pays
        /// them for the successful result: (int)CurrencyGain and (int)((ReputationGain + PerkReputationGain) * Multiplier).
        /// </summary>
        private static void Notify(Adopter adopter, PetServiceLocator pet)
        {
            try
            {
                int money = 0, rep = 0;
                var results = adopter.AdoptionResult?.PetResults;
                if (results != null)
                    for (int i = 0; i < results.Count; i++)
                    {
                        var r = results[i];
                        if (r == null || !r.Success) continue;
                        money += (int)r.CurrencyGain;
                        rep += (int)((r.ReputationGain + r.PerkReputationGain) * r.Multiplier);
                    }
                var info = Parts(pet).Info;
                string type = info == null ? Loc.T("Animal") : info.PetType switch
                {
                    PetType.Dog => Loc.T("Dog"),
                    PetType.Puppy => Loc.T("Puppy"),
                    PetType.Cat => Loc.T("Cat"),
                    PetType.Kitten => Loc.T("Kitten"),
                    _ => Loc.T("Animal"),
                };
                string text = Loc.T("{0} {1} has been successfully adopted by {2}.\nMoney earned: {3}, reputation earned: {4}",
                    type, info?.Name ?? "", adopter.Settings?.PersonalInfo?.Name ?? "", "$" + money, rep);

                if (_notifications == null) _notifications = Object.FindObjectOfType<NotificationsSystem>();
                if (_notifications == null || !SetTerm("WorkerExt/adopted" + (++_termId % 16), text, out string term)) return;
                // Information, not Success: the "Notification Success" prefab keeps a fixed height and its text spans the whole
                // box, so a long line runs out of it; the "Notification" prefab sizes itself to the wrapped text.
                _notifications.SendNotificationLocal(term, NotificationType.Information, HandlerType.Side, null, NotificationIndicator.None);
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: notification failed: " + e.Message); }
        }

        /// <summary>The text as an I2 term (same in every language column; it is already translated).</summary>
        private static bool SetTerm(string term, string text, out string name)
        {
            name = term;
            if (I2.Loc.LocalizationManager.Sources == null || I2.Loc.LocalizationManager.Sources.Count == 0) I2.Loc.LocalizationManager.UpdateSources();
            var sources = I2.Loc.LocalizationManager.Sources;
            if (sources == null || sources.Count == 0) return false;
            var src = sources[0];
            bool added = src.GetTermData(term) == null;
            var td = added ? src.AddTerm(term, I2.Loc.eTermType.Text, false) : src.GetTermData(term);
            int langs = Math.Max(1, src.mLanguages?.Count ?? 1);
            if (td.Languages == null || td.Languages.Length < langs) td.Languages = new string[langs];
            for (int i = 0; i < td.Languages.Length; i++) td.Languages[i] = text;
            if (added) src.UpdateDictionary(true);
            return true;
        }

        // ------------------------------------------------------------ giving up

        private static bool Fail(Job job, string why)
        {
            Module.Log.LogWarning($"Adoptions: {Name(job.Worker)} gave up on {Who(job.Adopter)}'s adoption at {job.Phase}: {why}. Left to the player.");
            Drop(job, true);
            return true;
        }

        /// <summary>
        /// The worker goes back to work (a leashed animal is let go where it is). forget: the adopter is the player's from
        /// now on; else the invitation stays and another free worker picks the visit up where it is.
        /// </summary>
        private static void Drop(Job job, bool forget = false)
        {
            var asl = job.Adopter.AdopterServiceLocator;
            if (forget && asl != null)
            {
                var wanted = job.Adopter.Settings?.PrioritizedPet;
                if (wanted != null) Departed.Add((wanted, asl.Pointer, job.Adopter.ID));
                var chosen = job.Pet ?? P(job.Adopter)?.Exp?.AdoptedPet?.TryCast<PetServiceLocator>();
                if (chosen != null && (wanted == null || chosen.Pointer != wanted.Pointer)) Departed.Add((chosen, asl.Pointer, job.Adopter.ID));
            }
            Release(job);
            if (forget && Invited.Remove(job.Adopter.ID)) SaveState();
        }

        private static void Release(Job job)
        {
            // An adopter still following this worker follows the player from now on (the adoption is theirs now).
            try
            {
                var follow = P(job.Adopter)?.Follow;
                var g = follow?.Greeter;
                if (follow != null && follow.ConditionActive && g != null && g.Pointer == job.Npc.Pointer)
                {
                    var player = Object.FindObjectOfType<PlayerServiceLocator>();
                    if (player != null) follow.Greeter = player;
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: handing the adopter to the player failed: " + e.Message); }
            if (job.Leash != null) LeashOff(job, job.Pet);
            job.Resume();
        }

        // ------------------------------------------------------------ kept across reloads

        // Kept in the save (SaveStore "adoptions"), one line each: "invited|<id>|<name>", "handled|<id>|<name>" or "blocked|<id>|<name>".
        // Matched by ID and name, so a different adopter that got the same ID isn't taken for ours.

        /// <summary>A save was loaded: invitations are read again from it.</summary>
        internal static void ReloadSaved()
        {
            Invited.Clear();
            Handled.Clear();
            Blocked.Clear();
            _loaded = false;
        }

        private static void LoadState()
        {
            try
            {
                var text = SaveStore.Get("adoptions");
                if (text == null) return;
                foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = line.TrimEnd('\r').Split('|');
                    if (p.Length < 3 || !int.TryParse(p[1], out int id)) continue;
                    string name = string.Join("|", p, 2, p.Length - 2);
                    if (p[0] == "invited") Invited[id] = new Invite { Id = id, Name = name, Confirmed = true };
                    else if (p[0] == "handled") Handled[id] = name;
                    else if (p[0] == "blocked") Blocked[id] = name;
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: reading the saved invitations failed: " + e.Message); }
        }

        private static void SaveState()
        {
            try
            {
                var lines = new List<string>();
                foreach (var i in Invited.Values) lines.Add($"invited|{i.Id}|{i.Name}");
                foreach (var kv in Handled) lines.Add($"handled|{kv.Key}|{kv.Value}");
                foreach (var kv in Blocked) lines.Add($"blocked|{kv.Key}|{kv.Value}");
                SaveStore.Set("adoptions", string.Join("\n", lines));
            }
            catch (Exception e) { Module.Log.LogWarning("Adoptions: saving the invitations failed: " + e.Message); }
        }
    }
}
