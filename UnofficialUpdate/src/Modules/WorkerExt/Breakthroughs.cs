using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnofficialUpdate.WorkerExt.NpcTools;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Workers help with an animal's adoption breakthroughs (the game's "breakpoint tasks"), simplified like the rest of
    /// their duties: they walk to the animal with the right gadget in hand, crouch by it for a short session and the task
    /// gets credited through its own counter.
    ///
    /// Game internals (GameAssembly.dll):
    ///   AICtrlOverallState.Breakpoints : List&lt;AIOverallStateBreakpoint&gt; (Task, TaskRevealed, IsFinished) per pet;
    ///   task progress (CurrentValue / ValueNeeded) is saved natively.
    ///   AISBTPerformAction.Acted: CurrentValue += 1, OnValueChange, CurrentValue &gt;= ValueNeeded -&gt; virtual TaskFinished().
    ///   AISBTSpendTimeWithPet.CheckEntities(minutes): += minutes, same finish. SetCurrentValue only stores + OnValueChange,
    ///   so a credit here = SetCurrentValue + TaskFinished() at the target, exactly like the game's own paths.
    ///   Commands: AICtrlCommands.AddCommandProgress(AICommand, amount) clamps at 1.0, syncs, and on crossing 1.0 adds the
    ///   learned stat and fires OnCommandLearned, which AISBTLearnCommand listens to. A good rep in the player's training
    ///   (AddCommandProgressFromCommandPerformed) adds _progressForGoodPerform x perk x stress multipliers.
    ///
    /// Rules: at most <see cref="SessionsPerDay"/> sessions a day for the whole shelter, at most <see cref="MaxMinutesPerPet"/>
    /// in-game minutes per animal a day, same priority as other duties (an idle worker first), several at once; only
    /// adoptions and van unloading take a worker off a session.
    /// Day state is written when it changes (session start/end), not every minute.
    /// </summary>
    internal static class Breakthroughs
    {
        private const int SessionsPerDay = 3;
        private const int MaxMinutesPerPet = 30;
        private const int MinSessionMinutes = 5;
        private const float CheckSeconds = 5f;          // how often a due session looks for a free worker
        private const float NoAnimalSeconds = 60f;      // nobody to help right now: look at the animals again a minute later
        private const float QueueSeconds = 120f;        // let the worker finish what it is doing first
        private const float Reach = 1.6f;               // close enough to a free-roaming animal
        private const float DoorReach = 1.2f;           // close enough to a cage door
        private const float LostDistance = 3.5f;        // a free animal walked off this far: follow it again
        private const float StuckSeconds = 20f;
        private const float GiveUpSeconds = 120f;
        private const int ClosingMarginMinutes = 15;
        private const float RiseSeconds = 0.8f;         // "Human Crouch Out" before walking off (Unload waits the same)

        private enum Kind { Talk, Time, Ball, Laser, Command }
        private enum Phase { Queued, ToPet, AtPet, Rising, Ending }

        /// <summary>Task credit per in-game minute at the animal (count tasks get whole steps once enough has built up).</summary>
        private static float Rate(Kind k) => k switch
        {
            Kind.Talk => 1f / 10f,      // "Talk to pet 3 times": a talk every 10 minutes
            Kind.Ball => 1f / 6f,       // "Play with ball 5 times": a catch every 6 minutes
            Kind.Command => 1f / 3f,    // a good repetition every 3 minutes
            _ => 1f,                    // time tasks: minute for minute
        };

        private static bool Counted(Kind k) => k == Kind.Talk || k == Kind.Ball || k == Kind.Command;

        private sealed class Help : NpcJob
        {
            public PetServiceLocator Pet = null!;
            public int PetId;
            public AIStateBreakpointTask Task = null!;
            public Kind Kind;
            public AICommandInfo? CommandInfo;
            public AICtrlCommands? Commands;
            public AnimalInCage? Cage;
            public Phase Phase;
            public ServiceLocator? Gadget;
            public int PlannedMinutes, DoneMinutes, LastMinute;
            public float Pending;               // credit built up but not yet applied (count tasks)
            public bool Crouched;
            public float StandUntil;            // Rising/Ending: when "Human Crouch Out" has played out
        }

        private static readonly Dictionary<int, Help> Jobs = new();   // by worker Settings.ID
        private static float _nextCheck;

        internal static bool Busy(int workerId) => Jobs.ContainsKey(workerId);

        internal static bool Helping(PetServiceLocator pet)
        {
            foreach (var j in Jobs.Values) if (j.Pet != null && j.Pet.Pointer == pet.Pointer) return true;
            return false;
        }

        internal static void SceneStart()
        {
            Jobs.Clear();
            OverallByPet.Clear();
            WanderByAction.Clear();
            _stateDay = int.MinValue;
            _nextCheck = 0f;
            _gadgetsResolved = false;
        }

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.FinishWorkTime))]
        private static class WorkDayOver
        {
            private static void Prefix()
            {
                foreach (var job in Jobs.Values)
                {
                    try { End(job); } catch (Exception e) { Module.Log.LogError("Breakthroughs end of day: " + e); }
                }
                Jobs.Clear();
            }
        }

        /// <summary>A higher-priority job (van unloading, adoption) needs this worker: the help session ends now.</summary>
        internal static bool Release(int workerId)
        {
            if (!Jobs.TryGetValue(workerId, out var job)) return false;
            Jobs.Remove(workerId);
            End(job);
            if (job.DoneMinutes == 0 && NpcTools.List != null) Refund(NpcTools.List);   // never got to help: doesn't count
            return true;
        }

        // ------------------------------------------------------------ loop

        internal static void Tick(WorkerList list)
        {
            if (Jobs.Count > 0)
            {
                List<int>? done = null;
                foreach (var kv in Jobs)
                {
                    bool over;
                    try { over = Step(list, kv.Value); }
                    catch (Exception e) { Module.Log.LogError("Breakthroughs step: " + e); SafeEnd(kv.Value); over = true; }
                    if (over) (done ??= new List<int>()).Add(kv.Key);
                }
                if (done != null) foreach (var id in done) Jobs.Remove(id);
            }

            if (!Module.HelpBreakthroughs.Value || !list.IsWorkTime) return;
            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + CheckSeconds;

            LoadState(list);
            int now = GameMinute(list);
            if (_used >= SessionsPerDay || _fireAt.Count == 0 || now < _fireAt[0]) return;
            if (now > EndOfWork(list) - ClosingMarginMinutes - MinSessionMinutes) return;   // too late today

            if (TryStart(list))
            {
                _used++;
                _fireAt.RemoveAt(0);
                SaveState();
            }
        }

        // ------------------------------------------------------------ start

        private static bool TryStart(WorkerList list)
        {
            var worker = PickWorker(list);
            if (worker == null) return false;   // nobody on shift: next check

            var pick = PickPet();
            if (pick == null) { _nextCheck = Time.time + NoAnimalSeconds; return false; }
            var (pet, task, kind, planned) = pick.Value;

            var p = Parts(pet);
            var job = new Help
            {
                Pet = pet, Task = task, Kind = kind, PlannedMinutes = planned,
                PetId = p.Info?.PetID ?? -1,
                Cage = p.Info?.CurrentCage,
                CommandInfo = kind == Kind.Command ? task.TryCast<AISBTLearnCommand>()?._commandToLearn : null,
            };
            if (!job.Bind(worker, worker.WorkerServiceLocator)) return false;
            job.Queue();
            job.Phase = Phase.Queued;
            Jobs[worker.Settings.ID] = job;
            return true;
        }

        /// <summary>
        /// Same priority as the game's own duties: a worker with nothing to do (no action, or the "walk to a random spot" filler)
        /// goes first, otherwise any worker on shift, who finishes the task in hand before the session (see Queue).
        /// Only adoptions and unloading the van take a worker off a session (Unload.PickWorker calls Release).
        /// </summary>
        private static Worker? PickWorker(WorkerList list)
        {
            var free = FreeWorkers;
            var any = AnyWorkers;
            free.Clear();
            any.Clear();
            for (int i = 0; i < list.WorkersHired.Count; i++)
            {
                var w = list.WorkersHired[i];
                if (!Available(w) || Focus.IsFocused(w!.Settings.ID)) continue;
                var (ai, decider) = PartsOf(w.WorkerServiceLocator);
                if (decider != null && decider.IsDuringDialog) continue;
                any.Add(w);
                var ac = ai?.ActionController;
                if (ac == null || ac.ActionState == AIActionState.Nothing || IsWander(ac.CurrentAction)) free.Add(w);
            }
            var pool = free.Count > 0 ? free : any;
            var pick = pool.Count == 0 ? null : pool[Rng.Next(pool.Count)];
            free.Clear();
            any.Clear();
            return pick;
        }

        private static readonly List<Worker> AnyWorkers = new();
        private static readonly List<Worker> FreeWorkers = new();

        private static readonly Dictionary<IntPtr, bool> WanderByAction = new();

        /// <summary>The worker's "nothing to do" filler: an action whose sequence walks to a random spot (AIASPMoveToRandomSpotWorker).</summary>
        private static bool IsWander(AIAction? action)
        {
            if (action == null) return true;
            if (!WanderByAction.TryGetValue(action.Pointer, out bool w))
                WanderByAction[action.Pointer] = w = action.GetComponentInChildren<AIASPMoveToRandomSpotWorker>(true) != null;
            return w;
        }

        private static readonly Dictionary<int, AICtrlOverallState?> OverallByPet = new();

        private static readonly List<(PetServiceLocator, AIStateBreakpointTask, Kind, int)> Options = new();

        private static (PetServiceLocator, AIStateBreakpointTask, Kind, int)? PickPet()
        {
            var pets = Pets?.PetsInShelter;
            if (pets == null) return null;
            var options = Options;
            options.Clear();
            for (int i = 0; i < pets.Count; i++)
            {
                var pet = pets[i];
                if (pet == null || Helping(pet) || !Free(pet, out _)) continue;
                int petId = Parts(pet).Info?.PetID ?? -1;
                int left = MaxMinutesPerPet - MinutesUsed(petId);
                if (left < MinSessionMinutes) continue;

                var overall = Overall(pet);
                var bps = overall?.Breakpoints;
                if (bps == null) continue;
                for (int b = 0; b < bps.Count; b++)
                {
                    var bp = bps[b];
                    var task = bp?.Task;
                    if (bp == null || task == null || !bp.TaskRevealed || bp.IsFinished || task.IsFinished) continue;
                    var kind = Classify(task);
                    if (kind == null) continue;
                    int needMinutes = MinutesNeeded(task, kind.Value);
                    int planned = Math.Max(MinSessionMinutes, Math.Min(left, needMinutes));
                    options.Add((pet, task, kind.Value, planned));
                }
            }
            if (options.Count == 0) return null;
            var pick = options[Rng.Next(options.Count)];
            options.Clear();
            return pick;
        }

        private static AICtrlOverallState? Overall(PetServiceLocator pet)
        {
            int id = pet.GetInstanceID();
            if (!OverallByPet.TryGetValue(id, out var o) || o == null)
                OverallByPet[id] = o = pet.GetComponentInChildren<AICtrlOverallState>(true);
            return o;
        }

        /// <summary>Which of the supported tasks this is (by the game's own task check), null for the rest.</summary>
        private static Kind? Classify(AIStateBreakpointTask task)
        {
            var perform = task.TryCast<AISBTPerformAction>();
            if (perform != null)
            {
                var id = perform.actionToCheck;
                string n = id != null ? id.name : "";
                if (n == "Dialog Play Animation") return Kind.Talk;
                if (n == "Catch Ball") return Kind.Ball;
                return null;
            }
            var withPet = task.TryCast<AISBTSpendTimeWithPet>();
            if (withPet != null)
                return withPet._entityToCount != null && withPet._entityToCount.name == "Player" ? Kind.Time : null;
            var during = task.TryCast<AISBTDuringActionForTime>();
            if (during != null)
            {
                var ids = during._actionsToCheck;
                if (ids == null) return null;
                for (int i = 0; i < ids.Count; i++)
                    if (ids[i] != null && ids[i].name.IndexOf("Laser", StringComparison.OrdinalIgnoreCase) >= 0) return Kind.Laser;
                return null;
            }
            var learn = task.TryCast<AISBTLearnCommand>();
            if (learn != null) return learn._commandToLearn != null ? Kind.Command : null;
            return null;
        }

        /// <summary>In-game minutes this task still needs from a worker (commands: a full session).</summary>
        private static int MinutesNeeded(AIStateBreakpointTask task, Kind kind)
        {
            if (kind == Kind.Command) return MaxMinutesPerPet;
            float left = Math.Max(0f, task.ValueNeeded - task.CurrentValue);
            return (int)Math.Ceiling(left / Rate(kind));
        }

        /// <summary>An animal nobody is busy with (not carried, leashed, on a station, adopted, in the park...).</summary>
        private static bool Free(PetServiceLocator pet, out string why)
        {
            why = "";
            var go = pet.gameObject;
            if (go == null || !go.activeInHierarchy) { why = "not active"; return false; }
            var p = Parts(pet);
            var info = p.Info;
            if (info == null) { why = "no info"; return false; }
            if (info.IsPetAdoptedByPlayer) { why = "adopted by player"; return false; }
            if (p.Leash != null && p.Leash.HasOwner) { why = "on a leash"; return false; }
            if (p.Station != null && p.Station.IsOnStation) { why = "on a station"; return false; }
            if (p.Park != null && p.Park._isInPark) { why = "in the park"; return false; }
            if (p.Adoption != null && (p.Adoption.GotAdopted || p.Adoption.Owner != null)) { why = "adopted"; return false; }
            if (p.Hold != null && (p.Hold._holder != null || p.Hold._beingPickedUp)) { why = "being held"; return false; }
            if (Adoptions.Reserved(pet)) { why = "reserved for an adopter"; return false; }
            return true;
        }

        // ------------------------------------------------------------ session

        /// <summary>One step; true when the session is over.</summary>
        private static bool Step(WorkerList list, Help job)
        {
            if (job.NpcGone) { RemoveGadget(job); SaveState(); return true; }
            if (job.Phase == Phase.Ending)
            {
                if (Time.time < job.StandUntil) return false;
                End(job);
                return true;
            }
            if (!Module.HelpBreakthroughs.Value) return Finish(job);
            if (job.Task == null || job.Task.IsFinished) return Finish(job);
            if (job.Pet == null || job.Pet.gameObject == null) return Finish(job);
            if (!Free(job.Pet, out _)) return Finish(job);
            if (job.Phase == Phase.Rising)
            {
                if (Time.time < job.StandUntil) return false;
                job.StandUp();
                job.Phase = Phase.ToPet;
                job.NewPhase();
                return false;
            }

            if (job.Phase == Phase.Queued)
            {
                if (!job.Idle && Time.time - job.PhaseStarted < QueueSeconds) return false;
                job.Pause();
                job.FreeHand();
                job.StandUp();
                if (!GiveGadget(list, job))
                {
                    End(job);
                    Refund(list);
                    return true;
                }
                job.Phase = Phase.ToPet;
                job.NewPhase();
                return false;
            }

            job.DisposeDropped();
            if (job.HoldForDialog(TickSeconds)) { job.LastMinute = GameMinute(list); return false; }

            var petPos = job.Pet.transform.position;
            if (job.Phase == Phase.ToPet)
            {
                bool caged = job.Cage != null && job.Cage.gameObject != null;
                var target = caged ? Unload.Approach(job.Cage!, job.Npc.transform.position) : petPos;
                float reach = caged ? DoorReach : Reach;
                float dist = job.Progress(target, out float idle);
                if (dist <= reach || (dist <= reach * 2.5f && idle > 3f))
                {
                    job.StopMoving();
                    Face(job, petPos);
                    if (!job.Crouched) { PlayAnim(job, "Human Crouch In", false); job.Crouched = true; }
                    job.Phase = Phase.AtPet;
                    job.LastMinute = GameMinute(list);
                    return false;
                }
                if (Time.time - job.PhaseStarted > GiveUpSeconds || idle > StuckSeconds) return Finish(job);
                job.SteerTo(target, reach);
                return false;
            }

            // At the animal. A free-roaming one may wander off: follow it again (no credit meanwhile).
            if (job.Cage == null && Vector3.Distance(job.Npc.transform.position, petPos) > LostDistance)
            {
                // Stand up first (crouch out, then the normal animations), only then walk: else it glides on its knees.
                if (job.Crouched) { PlayAnim(job, "Human Crouch Out"); job.Crouched = false; }
                job.Phase = Phase.Rising;
                job.StandUntil = Time.time + RiseSeconds;
                return false;
            }
            Face(job, petPos);

            int now = GameMinute(list);
            int minutes = now - job.LastMinute;
            if (minutes <= 0) return false;
            if (minutes > 30) minutes = 1;   // time skipped (sleep, reload): count it as one minute
            job.LastMinute = now;
            for (int i = 0; i < minutes && job.DoneMinutes < job.PlannedMinutes; i++)
            {
                job.DoneMinutes++;
                AddMinute(job.PetId);
                job.Pending += Rate(job.Kind);
                if (Counted(job.Kind)) { while (job.Pending >= 1f) { job.Pending -= 1f; Credit(job, 1f); } }
                else { Credit(job, job.Pending); job.Pending = 0f; }
                if (job.Task.IsFinished) break;
            }
            if (job.Task.IsFinished) return Finish(job);
            if (job.DoneMinutes >= job.PlannedMinutes) return Finish(job);
            return false;
        }

        /// <summary>Applies one step of credit through the task's own counter (or the command's learning progress).</summary>
        private static void Credit(Help job, float amount)
        {
            var task = job.Task;
            if (amount <= 0f || task.IsFinished) return;
            if (job.Kind == Kind.Command)
            {
                CreditCommand(job, amount);
                return;
            }
            float need = task.ValueNeeded;
            float value = Math.Min(need, task.CurrentValue + amount);
            task.SetCurrentValue(value);
            if (value >= need) task.TaskFinished();   // what Acted / CheckEntities do at the target
        }

        /// <summary>
        /// A good repetition of the command, sized like the player's training (AddCommandProgressFromCommandPerformed):
        /// _progressForGoodPerform x perk x stress multipliers, then AddCommandProgress (learned stat + OnCommandLearned at 1.0).
        /// </summary>
        private static void CreditCommand(Help job, float reps)
        {
            var info = job.CommandInfo;
            var cmds = job.Commands ??= job.Pet.GetComponentInChildren<AICtrlCommands>(true);
            if (info == null || cmds == null) return;
            var cmd = cmds.GetCommandByGuid(info.Guid);
            if (cmd == null)
            {
                cmd = new AICommand { Guid = info.Guid, Progress = 0f };
                cmds.Commands.Add(cmd);
            }
            float perRep = cmds._progressForGoodPerform;
            try { perRep *= cmds.GetProgressMultiplierFromPerks() * cmds.GetProgressMultiplierFromStress(); } catch { }
            cmds.AddCommandProgress(cmd, perRep * reps);
        }

        private static void Face(NpcJob job, Vector3 point)
        {
            var dir = point - job.Npc.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) job.Npc.transform.rotation = Quaternion.LookRotation(dir);
        }

        /// <summary>
        /// Ends the session the way Unload stands up from a cage: "Human Crouch Out", wait <see cref="RiseSeconds"/>, then the
        /// normal animations (StandUp) and the worker's own AI. True when it ended right away (it wasn't crouching).
        /// </summary>
        private static bool Finish(Help job)
        {
            if (!job.Crouched || job.NpcGone) { End(job); return true; }
            try { job.StopMoving(); } catch { }
            RemoveGadget(job);
            PlayAnim(job, "Human Crouch Out");
            job.Crouched = false;
            job.Phase = Phase.Ending;
            job.StandUntil = Time.time + RiseSeconds;
            SaveState();
            return false;
        }

        /// <summary>Ends now (also when another duty needs the worker or the day is over): crouch out, normal animations, own AI.</summary>
        private static void End(Help job)
        {
            SaveState();   // today's minutes for this animal
            if (job.NpcGone) { RemoveGadget(job); return; }
            try { job.StopMoving(); } catch { }
            RemoveGadget(job);
            if (job.Crouched) { PlayAnim(job, "Human Crouch Out"); job.Crouched = false; }
            if (job.Phase != Phase.Queued) job.StandUp();
            job.Resume();
        }

        private static void SafeEnd(Help job)
        {
            try { End(job); } catch (Exception e) { Module.Log.LogError("Breakthroughs end: " + e.Message); }
        }

        // ------------------------------------------------------------ gadgets

        private static bool _gadgetsResolved;
        private static ItemData? _ball, _laser, _clicker;

        /// <summary>The toy / tool the player uses for this task, if any (ball, laser pointer, the training clicker).</summary>
        private static ItemData? GadgetFor(Kind kind)
        {
            if (!_gadgetsResolved) ResolveGadgets();
            return kind switch { Kind.Ball => _ball, Kind.Laser => _laser, Kind.Command => _clicker, _ => null };
        }

        private static void ResolveGadgets()
        {
            _gadgetsResolved = true;
            try
            {
                var db = Resources.FindObjectsOfTypeAll<ItemDataDatabase>()
                    .Where(d => d.EntryList != null).OrderByDescending(d => d.EntryList.Count).FirstOrDefault();
                if (db == null) return;
                var items = new List<ItemData>();
                foreach (var it in db.EntryList) if (it != null) items.Add(it);
                _ball = Best(items, "Toy Dog Small Ball 1", "Toy Dog Small Ball");
                _laser = Best(items, "Toy Cat Laser", "Laser");
                _clicker = Best(items, "Dog Training Clicker", "Clicker");
            }
            catch (Exception e) { Module.Log.LogWarning("Breakthroughs: finding gadgets failed: " + e.Message); }
        }

        /// <summary>Exact name first, then the shortest name containing one of the words (skips inventory/quest copies).</summary>
        private static ItemData? Best(List<ItemData> items, string exact, params string[] words)
        {
            var hit = items.FirstOrDefault(i => string.Equals(i.name, exact, StringComparison.OrdinalIgnoreCase));
            if (hit != null) return hit;
            return items.Where(i => words.Any(w => i.name.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0)
                                    && i.name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) < 0)
                        .OrderBy(i => i.name.Length).FirstOrDefault();
        }

        /// <summary>Buys (NpcTools.Buy) and hands over the gadget. False when it couldn't be paid for: no session. No gadget: always fine.</summary>
        private static bool GiveGadget(WorkerList list, Help job)
        {
            var data = GadgetFor(job.Kind);
            if (data == null || list._items == null || job.Container == null) return true;
            if (!Buy(list, job, data, out _, reusable: true)) return false;
            try
            {
                var sl = list._items.SpawnItem(data, job.Npc.transform.position + Vector3.up, Quaternion.identity, null, true);
                if (sl == null) return true;
                job.Gadget = sl;
                if (!job.Container.TryAddItemToContainer(sl, false) && job.Hand != null) job.Hand.ServerPlaceItemInHand(sl);
            }
            catch (Exception e) { Module.Log.LogWarning($"Breakthroughs: gadget {data.name} failed: {e.Message}"); }
            return true;
        }

        /// <summary>A session that never started (gadget unaffordable) doesn't use up one of today's three: retry in half an hour.</summary>
        private static void Refund(WorkerList list)
        {
            if (_used > 0) _used--;
            _fireAt.Add(GameMinute(list) + 30);
            _fireAt.Sort();
            SaveState();
        }

        private static void RemoveGadget(Help job)
        {
            var sl = job.Gadget;
            job.Gadget = null;
            if (sl == null || sl.gameObject == null) return;
            try { job.Container?.RemoveFromCurrentSlot(sl); } catch { }
            DestroyItem(sl);
        }

        // ------------------------------------------------------------ helpers

        /// <summary>Game time as minutes: day*1440 + minute of day.</summary>
        private static int GameMinute(WorkerList list)
        {
            var t = list._worldTimeManager;
            return t != null ? t.Days * 1440 + (int)(t.Time * 60f) : 0;
        }

        private static int EndOfWork(WorkerList list)
        {
            var t = list._worldTimeManager;
            var end = list._workEndTime;
            return t != null && end != null ? t.Days * 1440 + end.Hour * 60 + end.Minutes : int.MaxValue;
        }

        // ------------------------------------------------------------ daily state (kept in the save)

        // SaveStore "breakthroughs" = "<day>|<sessions used>|<fire minute>,...|<petId>=<minutes>,..."
        private static int _stateDay = int.MinValue, _used;

        /// <summary>A save was loaded: today's sessions are read again from it.</summary>
        internal static void ReloadSaved() => _stateDay = int.MinValue;
        private static readonly List<int> _fireAt = new();
        private static readonly Dictionary<int, int> _minutes = new();

        private static int MinutesUsed(int petId) => _minutes.TryGetValue(petId, out var m) ? m : 0;
        private static void AddMinute(int petId) => _minutes[petId] = MinutesUsed(petId) + 1;

        private static void LoadState(WorkerList list)
        {
            int day = list._worldTimeManager != null ? list._worldTimeManager.Days : 0;
            if (day == _stateDay) return;
            _stateDay = day;
            _used = 0;
            _fireAt.Clear();
            _minutes.Clear();
            try
            {
                var text = SaveStore.Get("breakthroughs");
                if (text != null)
                {
                    var parts = text.Trim().Split('|');
                    if (parts.Length == 4 && int.TryParse(parts[0], out int savedDay) && savedDay == day)
                    {
                        int.TryParse(parts[1], out _used);
                        foreach (var s in parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries))
                            if (int.TryParse(s, out int m)) _fireAt.Add(m);
                        foreach (var s in parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
                        {
                            var kv = s.Split('=');
                            if (kv.Length == 2 && int.TryParse(kv[0], out int id) && int.TryParse(kv[1], out int min)) _minutes[id] = min;
                        }
                        return;
                    }
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Breakthroughs: reading today's state failed: " + e.Message); }

            // A new day: three moments spread over the rest of the work day.
            int from = GameMinute(list) + 15, to = EndOfWork(list) - ClosingMarginMinutes - MaxMinutesPerPet;
            if (to > from)
                for (int i = 0; i < SessionsPerDay; i++) _fireAt.Add(from + Rng.Next(to - from));
            _fireAt.Sort();
            SaveState();
        }

        private static void SaveState()
        {
            var mins = string.Join(",", _minutes.Select(kv => kv.Key + "=" + kv.Value));
            SaveStore.Set("breakthroughs", $"{_stateDay}|{_used}|{string.Join(",", _fireAt)}|{mins}");
        }

    }
}
