using System;
using System.Collections.Generic;
using System.Globalization;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnofficialUpdate.WorkerExt.NpcTools;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Regular (paid) workers sometimes take an animal (dog, puppy, cat, kitten: any the game lets on a leash) out for a walk during the work day, driven directly with the
    /// game's own functions (no swapping the worker for a volunteer NPC):
    ///   1. Once per work day each regular worker rolls <see cref="DailyChance"/>; on success the walk is scheduled at a
    ///      random hour of the rest of the work day (rolls and hours are kept in the save, see <see cref="SaveStore"/>).
    ///   2. The worker's AI is paused and it walks to a free dog, leashes it (NpcTools.LeashOn, like
    ///      HandlePetToWorkerToTakeOut does for volunteers) and leads it to the shelter exit (WorkerList.GetSpawnPoint).
    ///   3. There the game's bookkeeping takes over: Settings.PetTakenOutID + WorkerList.SetWorkerAsAwaitingReturn
    ///      (worker, length, _takenForAWalkCause) stores the dog as "out on a walk"; the worker NPC is unspawned.
    ///   4. Return (WorkerList.CheckPetReturn, taken over for regular workers): instead of the volunteer return NPC the
    ///      normal worker is spawned at the gate with the dog, leashes it, walks it to the dog return place
    ///      (DogCagesReturnPlace, like AIASPVolunteerWalkReturnedPet), unleashes it and carries on working.
    ///      After hours the dog is just put back at the return place.
    /// Nothing is saved mid-walk: PetTakenOutID is only set at the exit and cleared as soon as the dog is back in the
    /// shelter. If the takeover is ever skipped, the vanilla return NPC of a regular worker is cleaned up (its leash
    /// deleted) and swapped back to the normal worker in place.
    /// </summary>
    internal static class Walks
    {
        private const double DailyChance = 0.05;
        private const float ReachDistance = 1.8f;      // close enough to clip the leash on
        private const float NearDistance = 4f;         // stopped this close (kennel fence/door): leash anyway
        private const float ExitDistance = 2.5f;
        private const float GiveUpSeconds = 90f;
        private const float StuckSeconds = 15f;
        private const float RollSeconds = 5f;          // how often the roster is checked for rolls and due walks
        private const float EligibleSeconds = 2f;      // how often the chosen dog is re-checked on the way to it
        private const int ClosingMarginMinutes = 15, MinWalkMinutes = 30;

        private enum Phase { ToDog, ToExit, Arrive, ToCages }

        private sealed class Walk : NpcJob
        {
            public PetServiceLocator Pet = null!;
            public Phase Phase;
            public Timestamp? Length;       // walk length, cut so the worker is back before the work day ends
            public float NextEligible;
            public bool Returning => Phase == Phase.Arrive || Phase == Phase.ToCages;
            public bool GoingOut => !Returning;
        }

        private static readonly Dictionary<int, Walk> Active = new();              // by worker Settings.ID
        private static readonly Dictionary<int, float> Scheduled = new();          // worker ID → game hour (day*24 + hour)
        private static readonly HashSet<int> RolledToday = new();
        private static float _nextRoll;
        private static DogCagesReturnPlace? _dogPlace;
        private static CatCagesReturnPlace? _catPlace;

        internal static bool Busy(int workerId) => Active.ContainsKey(workerId);

        internal static void SceneStart()
        {
            Active.Clear();
            Scheduled.Clear();
            RolledToday.Clear();
            _rolledDay = int.MinValue;
            _nextRoll = 0f;
            Returns.Clear();
            PendingSwaps.Clear();
            _dogPlace = null;
            _catPlace = null;
        }

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.FinishWorkTime))]
        private static class WorkDayOver
        {
            private static void Prefix()
            {
                RolledToday.Clear();
                Scheduled.Clear();
                // A worker still fetching/leading a dog has its AI paused: hand it back so the game can send it home.
                foreach (var walk in Active.Values)
                {
                    try { Abort(walk); } catch (Exception e) { Module.Log.LogError("Walks end of day: " + e); }
                }
                Active.Clear();
            }
        }

        // ------------------------------------------------------------ loop

        internal static void Tick(WorkerList list)
        {
            RunSwaps(list);

            if (Active.Count > 0)
            {
                List<int>? done = null;
                foreach (var kv in Active)
                {
                    bool over;
                    try { over = Step(list, kv.Value); }
                    catch (Exception e) { Module.Log.LogError("Walks step: " + e); Abort(kv.Value); over = true; }
                    if (over) (done ??= new List<int>()).Add(kv.Key);
                }
                if (done != null) foreach (var id in done) Active.Remove(id);
            }

            if (Time.time < _nextRoll) return;
            _nextRoll = Time.time + RollSeconds;
            WatchReturns(list);
            if (!Module.WalksEnabled.Value || !list.IsWorkTime) return;

            LoadRolled(list);
            float now = GameHour(list);
            bool changed = false;
            for (int i = 0; i < list.WorkersHired.Count; i++)
            {
                var w = list.WorkersHired[i];
                var s = w?.Settings;
                if (s == null || s.Volunteer) continue;

                if (RolledToday.Add(s.ID))
                {
                    changed = true;
                    if (Rng.NextDouble() < DailyChance && WalkHour(list, now) is float at) Scheduled[s.ID] = at;
                    continue;
                }

                if (!Scheduled.TryGetValue(s.ID, out var due) || now < due) continue;
                if (Active.ContainsKey(s.ID) || Unload.Busy(s.ID) || Adoptions.Busy(s.ID) || Breakthroughs.Busy(s.ID)) continue;   // still busy: try again next check
                var npc = w!.WorkerServiceLocator;
                if (npc == null || IsReturnNpc(npc) || s.AwaitingReturn || s.PetTakenOutID > 0) continue;
                Scheduled.Remove(s.ID);
                changed = true;
                Start(list, w);
            }
            if (changed) SaveRolled();
        }

        /// <summary>Game time as one number: day*24 + hour of day.</summary>
        private static float GameHour(WorkerList list)
        {
            var t = list._worldTimeManager;
            return t != null ? t.Days * 24f + t.Time : 0f;
        }

        /// <summary>A random moment in the rest of the work day that still leaves room for a walk; null if none.</summary>
        private static float? WalkHour(WorkerList list, float now)
        {
            var end = list._workEndTime;
            var t = list._worldTimeManager;
            if (end == null || t == null) return null;
            float endHour = t.Days * 24f + end.Hour + end.Minutes / 60f;
            float from = now + 0.25f;
            float to = endHour - (ClosingMarginMinutes + MinWalkMinutes) / 60f - 0.5f;   // 0.5 h to fetch the dog
            if (to <= from) return null;
            return from + (float)Rng.NextDouble() * (to - from);
        }

        // ------------------------------------------------------------ chat ("Leave the dog here, please", Focus.cs)

        internal static bool IsWalking(int workerId) => Active.TryGetValue(workerId, out var w) && w.GoingOut;

        internal static void CancelByPlayer(int workerId)
        {
            if (!Active.TryGetValue(workerId, out var walk) || !walk.GoingOut) return;
            Active.Remove(workerId);
            Abort(walk);
        }

        // ------------------------------------------------------------ one roll per worker per day, across reloads

        // Stored in the save (SaveStore "walks") as "<day>:<id>,<id>@<hour>,..." (the game's day counter, the
        // worker IDs that already rolled that day and the hour of a walk still to come).
        private static int _rolledDay = int.MinValue;

        /// <summary>A save was loaded: today's rolls are read again from it (<see cref="SaveStore"/> "walks").</summary>
        internal static void ReloadSaved() => _rolledDay = int.MinValue;

        private static void LoadRolled(WorkerList list)
        {
            int day = list._worldTimeManager != null ? list._worldTimeManager.Days : 0;
            if (day == _rolledDay) return;
            _rolledDay = day;
            RolledToday.Clear();
            Scheduled.Clear();
            try
            {
                var text = SaveStore.Get("walks");
                if (text == null) return;
                var parts = text.Trim().Split(':');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int savedDay) || savedDay != day) return;
                foreach (var entry in parts[1].Split(','))
                {
                    var bits = entry.Split('@');
                    if (!int.TryParse(bits[0], out int id)) continue;
                    RolledToday.Add(id);
                    if (bits.Length == 2 && float.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float at))
                        Scheduled[id] = at;
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Walks: reading today's rolls failed: " + e.Message); }
        }

        private static void SaveRolled()
        {
            try
            {
                var entries = new List<string>();
                foreach (var id in RolledToday)
                    entries.Add(Scheduled.TryGetValue(id, out var at) ? id + "@" + at.ToString("0.00", CultureInfo.InvariantCulture) : id.ToString());
                SaveStore.Set("walks", _rolledDay + ":" + string.Join(",", entries));
            }
            catch (Exception e) { Module.Log.LogWarning("Walks: saving today's rolls failed: " + e.Message); }
        }

        // ------------------------------------------------------------ walk out

        private static void Start(WorkerList list, Worker w)
        {
            var length = LengthBeforeClosing(list);
            if (length == null) return;
            var pet = PickPet();
            if (pet == null) return;
            var walk = new Walk { Pet = pet, Length = length };
            if (!walk.Bind(w, w.WorkerServiceLocator)) return;
            walk.Pause();
            walk.Phase = Phase.ToDog;
            Active[w.Settings.ID] = walk;
        }

        /// <summary>
        /// The game's walk length (WorkerList._walkLength), shortened so the worker is back
        /// <see cref="ClosingMarginMinutes"/> before the work day ends; null when less than <see cref="MinWalkMinutes"/> fit.
        /// </summary>
        private static Timestamp? LengthBeforeClosing(WorkerList list)
        {
            var full = list._walkLength;
            var end = list._workEndTime;
            var time = list._worldTimeManager;
            if (full == null || end == null || time == null) return full;
            int now = (int)(time.Time * 60f);
            int left = end.Hour * 60 + end.Minutes - now - ClosingMarginMinutes;
            int fullMinutes = full.Day * 24 * 60 + full.Hour * 60 + full.Minutes;
            int minutes = Math.Min(fullMinutes, left);
            if (minutes < MinWalkMinutes) return null;
            return new Timestamp(minutes / 60, minutes % 60, 0);
        }

        private static void SetPhase(Walk walk, Phase phase)
        {
            walk.Phase = phase;
            walk.NewPhase();
        }

        /// <summary>One step; true when the walk is over here (gone out, back, aborted, or the NPC disappeared).</summary>
        private static bool Step(WorkerList list, Walk walk)
        {
            if (walk.NpcGone)
            {
                LeashOff(walk, walk.Pet);
                if (walk.Returning) PlaceAtReturn(walk.Pet);
                return true;
            }
            if (!Module.WalksEnabled.Value && walk.GoingOut) { Abort(walk); return true; }

            if (walk.Phase == Phase.Arrive)
            {
                // Freshly spawned at the gate: give the NPC and the dog a moment to initialise, then leash up.
                if (Time.time - walk.PhaseStarted < 1f) return false;
                if (!walk.Bind(walk.Worker, walk.Npc)) { Abort(walk); return true; }
                walk.Pause();
                if (!LeashOn(list, walk, walk.Pet, pay: false)) { Abort(walk); return true; }   // the walk's leash, bought on the way out
                SetPhase(walk, Phase.ToCages);
                return false;
            }

            walk.DisposeDropped();
            if (walk.HoldForDialog(TickSeconds)) return false;

            Vector3 target;
            float reach;
            switch (walk.Phase)
            {
                case Phase.ToDog:
                    if (Time.time >= walk.NextEligible)
                    {
                        walk.NextEligible = Time.time + EligibleSeconds;
                        if (!Eligible(walk.Pet, out _)) { Abort(walk); return true; }
                    }
                    target = walk.Pet.transform.position;
                    reach = ReachDistance;
                    break;
                case Phase.ToCages:
                    var place = walk.Pet != null && walk.Pet.gameObject != null ? ReturnPlace(walk.Pet) : null;
                    if (place == null) { Abort(walk); return true; }
                    target = place.position;
                    reach = ExitDistance;
                    break;
                default:
                    var exit = list.GetSpawnPoint();
                    if (walk.Pet == null || walk.Pet.gameObject == null || exit == null) { Abort(walk); return true; }
                    target = exit.position;
                    reach = ExitDistance;
                    break;
            }

            float dist = walk.Progress(target, out float idle);
            if (walk.Phase == Phase.ToDog)
            {
                if (dist <= reach || (dist <= NearDistance && idle > 3f))
                {
                    if (walk.Pet == null || !LeashOn(list, walk, walk.Pet, keep: true)) { Abort(walk); return true; }
                    SetPhase(walk, Phase.ToExit);
                    return false;
                }
            }
            else if (dist <= reach || (dist <= NearDistance * 2f && idle > 5f))
            {
                if (walk.Phase == Phase.ToCages) FinishReturn(walk);
                else GoOut(list, walk);
                return true;
            }

            if (Time.time - walk.PhaseStarted > GiveUpSeconds || idle > StuckSeconds) { Abort(walk); return true; }
            walk.SteerTo(target, reach);
            return false;
        }

        private static void GoOut(WorkerList list, Walk walk)
        {
            var info = Parts(walk.Pet).Info;
            if (info == null) { Abort(walk); return; }
            walk.Worker.Settings.PetTakenOutID = info.PetID;
            // Free the dog from the leash first: SetWorkerAsAwaitingReturn saves and destroys it.
            LeashOff(walk, walk.Pet);
            list.SetWorkerAsAwaitingReturn(walk.Worker, walk.Length ?? list._walkLength, list._takenForAWalkCause);
            if (walk.Ai != null) list.UnspawnWorker(walk.Ai);
        }

        /// <summary>Walk cancelled: dog off the leash, leash gone, worker back to its usual work.</summary>
        private static void Abort(Walk walk)
        {
            LeashOff(walk, walk.Pet);
            if (walk.Returning) PlaceAtReturn(walk.Pet);   // never leave a returned dog at the gate
            walk.Resume();
        }

        // ------------------------------------------------------------ coming back

        /// <summary>Where returned animals are brought (the places AIASPVolunteerWalkReturnedPet uses).</summary>
        private static Transform? ReturnPlace(PetServiceLocator pet)
        {
            var info = Parts(pet).Info;
            if (info != null && !IsDog(info.PetType))
            {
                if (_catPlace == null) _catPlace = Object.FindObjectOfType<CatCagesReturnPlace>();
                return _catPlace != null ? _catPlace.transform : null;
            }
            if (_dogPlace == null) _dogPlace = Object.FindObjectOfType<DogCagesReturnPlace>();
            return _dogPlace != null ? _dogPlace.transform : null;
        }

        private static void PlaceAtReturn(PetServiceLocator pet)
        {
            try
            {
                if (pet == null || pet.gameObject == null) return;
                var place = ReturnPlace(pet);
                if (place != null) Teleport(pet, place.position);
            }
            catch (Exception e) { Module.Log.LogWarning("Walks: placing the dog failed: " + e.Message); }
        }

        private static void FinishReturn(Walk walk)
        {
            LeashOff(walk, walk.Pet);
            PlaceAtReturn(walk.Pet);
            walk.Resume();
        }

        /// <summary>
        /// The walk is over (PetSentOutManager fired the return for _takenForAWalkCause). For a regular worker the game
        /// would spawn the volunteer return NPC; instead the dog comes back with the normal worker (see class summary).
        /// </summary>
        [HarmonyPatch(typeof(WorkerList), "CheckPetReturn")]
        private static class ReturnTakeover
        {
            private static bool Prefix(WorkerList __instance, PetSaveInfo pet, PetSentOutCause cause)
            {
                try
                {
                    var list = __instance;
                    if (pet?.PetStaticInfo == null || cause == null || list._takenForAWalkCause == null) return true;
                    if (cause.Pointer != list._takenForAWalkCause.Pointer) return true;
                    var w = list.GetWorkerWithTakenPet(pet.PetStaticInfo.PetID);
                    var s = w?.Settings;
                    if (s == null || s.Volunteer) return true;
                    var pets = Pets;
                    var gate = list.GetSpawnPoint();
                    if (pets == null || gate == null) return true;

                    bool escort = list.IsWorkTime && list._workerPrefab != null && list._leash != null;
                    var petSL = pets.SpawnPet(pet, gate.position);
                    if (petSL == null) return true;
                    pets.AddPetToList(petSL);
                    // The dog is back in the shelter: the worker is a normal worker again from here on (save-safe).
                    s.PetTakenOutID = -1;
                    s.AwaitingReturn = false;

                    var npc = escort ? w!.WorkerServiceLocator : null;
                    if (escort && npc == null) npc = list.SpawnWorker(w!, gate.position, list._workerPrefab, false);
                    if (npc == null) { PlaceAtReturn(petSL); return false; }   // after hours: the dog is just put back
                    if (Active.TryGetValue(s.ID, out var old)) Abort(old);

                    var walk = new Walk { Worker = w!, Npc = npc, Pet = petSL, Phase = Phase.Arrive };
                    walk.NewPhase();
                    Active[s.ID] = walk;
                    return false;
                }
                catch (Exception e)
                {
                    Module.Log.LogError("Walks return: " + e);
                    return true;
                }
            }
        }

        // ------------------------------------------------------------ fallback: vanilla return NPC of a regular worker

        /// <summary>Vanilla return NPC (by instance ID) → the leashes the game attached its dog with.</summary>
        private static readonly Dictionary<int, (Worker worker, List<ServiceLocator> leashes)> Returns = new();
        private static readonly Dictionary<int, (Worker worker, float at)> PendingSwaps = new();
        private const float SwapDelay = 2f;

        private static void WatchReturns(WorkerList list)
        {
            for (int i = 0; i < list.WorkersHired.Count; i++)
            {
                var w = list.WorkersHired[i];
                var npc = w?.WorkerServiceLocator;
                if (npc == null || w!.Settings == null || w.Settings.Volunteer || !IsReturnNpc(npc)) continue;
                int id = npc.GetInstanceID();
                if (!Returns.ContainsKey(id)) Returns[id] = (w, new List<ServiceLocator>());
            }
        }

        /// <summary>Records the leash the return NPC got (WorkerList.DelayedLeashInject): only that one is deleted later.</summary>
        [HarmonyPatch(typeof(AICtrlLeash), nameof(AICtrlLeash.SetOwnerAndLeash))]
        private static class ReturnLeashPatch
        {
            private static void Postfix(ServiceLocator owner, ServiceLocator leashSL)
            {
                if (Returns.Count == 0 || owner == null || leashSL == null) return;
                foreach (var kv in Returns)
                {
                    var npc = kv.Value.worker.WorkerServiceLocator;
                    if (npc == null || npc.GetInstanceID() != kv.Key || !owner.transform.IsChildOf(npc.transform)) continue;
                    foreach (var l in kv.Value.leashes) if (l != null && l.Pointer == leashSL.Pointer) return;
                    kv.Value.leashes.Add(leashSL);
                    return;
                }
            }
        }

        /// <summary>The dog is handed back: the regular worker goes straight back to work where it stands.</summary>
        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.WorkerReturnedWithPet))]
        private static class ReturnedPatch
        {
            private static void Postfix(Worker worker)
            {
                if (worker?.Settings == null || worker.Settings.Volunteer || worker.WorkerServiceLocator == null) return;
                PendingSwaps[worker.Settings.ID] = (worker, Time.time + SwapDelay);
            }
        }

        private static void RunSwaps(WorkerList list)
        {
            if (PendingSwaps.Count == 0) return;
            List<int>? due = null;
            foreach (var kv in PendingSwaps) if (Time.time >= kv.Value.at) (due ??= new List<int>()).Add(kv.Key);
            if (due == null) return;
            foreach (var id in due)
            {
                var (w, _) = PendingSwaps[id];
                PendingSwaps.Remove(id);
                var npc = w.WorkerServiceLocator;
                if (npc == null || !IsReturnNpc(npc)) continue;
                var ai = npc.GetComponentInChildren<AICore>(true);
                if (ai == null) continue;
                var pos = npc.transform.position;
                CleanUpReturn(npc);
                if (!list.IsWorkTime || list._workerPrefab == null) continue;   // day over: it leaves normally
                list.UnspawnWorker(ai);
                list.SpawnWorker(w, pos, list._workerPrefab, false);
            }
        }

        /// <summary>Deletes the return NPC's leash unless the player is holding it.</summary>
        private static void CleanUpReturn(ServiceLocator npc)
        {
            if (!Returns.TryGetValue(npc.GetInstanceID(), out var watch)) return;
            Returns.Remove(npc.GetInstanceID());
            foreach (var sl in watch.leashes)
            {
                if (sl == null || sl.gameObject == null) continue;
                var holder = sl.GetComponentInChildren<HoldInfo>(true)?._holder;
                if (holder != null && !holder.transform.IsChildOf(npc.transform)) continue;
                try { sl.GetComponentInChildren<Leash>(true)?.RemoveAllPets(); } catch { }
                DestroyItem(sl);
            }
        }

        // ------------------------------------------------------------ which dogs

        private static PetServiceLocator? PickPet()
        {
            var pets = Pets?.PetsInShelter;
            if (pets == null) return null;
            var taken = Taken;
            var ok = Picks;
            taken.Clear();
            ok.Clear();
            foreach (var w in Active.Values) if (w.Pet != null) taken.Add(w.Pet.GetInstanceID());
            for (int i = 0; i < pets.Count; i++)
            {
                var p = pets[i];
                if (p != null && !taken.Contains(p.GetInstanceID()) && Eligible(p, out _)) ok.Add(p);
            }
            var pick = ok.Count == 0 ? null : ok[Rng.Next(ok.Count)];
            ok.Clear();
            return pick;
        }

        private static readonly HashSet<int> Taken = new();
        private static readonly List<PetServiceLocator> Picks = new();

        /// <summary>
        /// An animal nobody else is busy with. Like the player's TakeAnimalOnLeash check there is no species rule: any
        /// animal with a leash controller (AICtrlLeash) can go; plus park/adoption/hold guards.
        /// </summary>
        /// <param name="forAdoption">For an adoption (Adoptions): an adopter visiting now choosing it is no reason to skip it.</param>
        /// <param name="adopter">The adopter it is being adopted by: AdoptPet already marks the animal adopted with that owner.</param>
        internal static bool Eligible(PetServiceLocator pet, out string why, bool forAdoption = false, ServiceLocator? adopter = null)
        {
            why = "";
            var go = pet.gameObject;
            if (go == null || !go.activeInHierarchy) { why = "not active"; return false; }

            var p = Parts(pet);
            var info = p.Info;
            if (info == null) { why = "no info"; return false; }
            if (info.PetType == PetType.Rodent || info.PetType == PetType.None) { why = "rodent"; return false; }   // leashability is decided below, like the game does
            if (info.IsInIsolationCage) { why = "isolation"; return false; }
            if (info.IsPetAdoptedByPlayer) { why = "adopted by player"; return false; }

            if (p.Leash == null) { why = "can't be leashed"; return false; }
            if (p.Leash.HasOwner) { why = "already on a leash"; return false; }
            if (p.Station != null && p.Station.IsOnStation) { why = "on a station"; return false; }
            if (p.Park != null && p.Park._isInPark) { why = "in the park"; return false; }
            if (p.Adoption != null && (p.Adoption.GotAdopted || p.Adoption.Owner != null))
            {
                var owner = p.Adoption.Owner;
                bool ours = adopter != null && owner != null && owner.Pointer == adopter.Pointer;
                if (!ours)
                {
                    why = "adopted";
                    return false;
                }
            }
            if (p.Hold != null && (p.Hold._holder != null || p.Hold._beingPickedUp)) { why = "being held"; return false; }
            var problem = p.Problems?.CurrentProblem;
            if (problem != null && problem.TryCast<PPPCannotWalkOnLeash>() != null) { why = "won't walk on a leash"; return false; }

            if (forAdoption) return true;
            if (ChosenByVisitingAdopter(pet)) { why = "an adopter is deciding on it"; return false; }
            if (Adoptions.Reserved(pet)) { why = "a worker invited an adopter for it"; return false; }
            if (Adopters?.GetAdopterForPetWithScheduledVisit(pet) != null) { why = "an adopter has a visit scheduled for it"; return false; }
            return true;
        }

        private static bool ChosenByVisitingAdopter(PetServiceLocator pet)
        {
            var adopters = Adopters?.Adopters;
            if (adopters == null) return false;
            for (int i = 0; i < adopters.Count; i++)
            {
                var a = adopters[i];
                if (a == null || a.AdopterServiceLocator == null) continue;   // only adopters that are here now
                var results = a.AdoptionResult?.PetResults;
                if (results == null) continue;
                for (int j = 0; j < results.Count; j++)
                    if (results[j]?.Pet != null && results[j].Pet.Pointer == pet.Pointer) return true;
            }
            return false;
        }
    }
}
