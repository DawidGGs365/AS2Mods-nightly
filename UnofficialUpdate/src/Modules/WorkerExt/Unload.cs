using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;
using static UnofficialUpdate.WorkerExt.NpcTools;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// Workers unload rescued animals from the vans in the garage and put each one in a free cage of the right kind,
    /// the job the player otherwise does by hand (TakeInPetFromVanAction, carry, drop in a cage):
    ///   1. A worker on shift (not busy with another job, not focused on one task, not chatting) walks to the back of
    ///      the van (TakeInPetFromVanAction._spawnPoint).
    ///   2. Like the player there: van doors open (VanDoors.Open, as OpenVanDoorsAction), the cage door in the van
    ///      opens (VanCageDoors.Open), the animal is taken out as the game does (TakingInPetManager.TryToTakeInPet +
    ///      Van.RemovePetFromVan) and picked up into the worker's hand (NpcTools.PickUp, the server half of the player's pickup). If the hand
    ///      won't take it, the animal is put straight into its cage (logged with the reason).
    ///   3. At the cage it is set down, assigned to the cage (AnimalInCage.AssignPet: cage info + the pet's
    ///      CurrentCage, which is what the player's drop-and-confirm does) and placed inside.
    ///      Cages: bought big cages (not isolation) whose CageObject.IsPetAllowedInHere(type, breed), holding nobody,
    ///      also not a pet that's away on a walk; a random one of those.
    /// Once the animal is out of the van it always ends up in a cage, even if the worker gets stuck or the day ends.
    /// </summary>
    internal static class Unload
    {
        private const float CheckSeconds = 15f;
        private const float QueueSeconds = 45f;   // longest wait for the current task to end
        private const float VanRefreshSeconds = 30f;
        private const float GiveUpSeconds = 180f;     // the garage can be a long walk away
        private const float StuckSeconds = 15f;
        private const float VanDistance = 2.5f;
        private const float CageDistance = 4f;        // the cage wall stops the worker; close is enough

        private enum Phase { Queued, ToVan, AtVan, ToCage, IntoCage, PutDown }

        private sealed class Job : NpcJob
        {
            public Phase Phase;
            public Van Van = null!;
            public PetSaveInfo? VanPet;          // the animal while still in the van
            public PetServiceLocator? Pet;       // the animal once it's out
            public bool Carried;
            public int Stage;                    // AtVan: 0 doors, 1 cage door, 2 animal out, 3 into the hands, 4 van doors closed
            public float NextAt;
            public bool OpenedVanDoors;          // we opened the van doors, so we close them again
            public VanCageDoors? CageDoors;
            public Vector3 Door;                 // the cage door the worker walked to
            public AnimalInCage? Cage;
        }

        private static Job? _job;               // one at a time
        private static float _nextCheck, _nextVanRefresh;
        private static readonly List<Van> Vans = new();
        private static readonly List<AnimalInCage> CageList = new();
        private static float _nextCageRefresh;

        /// <summary>All cages, re-scanned with the vans' interval (new cages can be built) instead of on every pick.</summary>
        private static List<AnimalInCage> Cages()
        {
            if (Time.time >= _nextCageRefresh || CageList.Count == 0)
            {
                _nextCageRefresh = Time.time + VanRefreshSeconds;
                CageList.Clear();
                foreach (var c in Object.FindObjectsOfType<AnimalInCage>()) CageList.Add(c);
            }
            return CageList;
        }
        private static TakingInPetManager? _takingIn;

        private static TakingInPetManager? TakingIn => _takingIn != null ? _takingIn : (_takingIn = Object.FindObjectOfType<TakingInPetManager>());

        internal static bool Busy(int workerId) => _job != null && _job.Worker?.Settings?.ID == workerId;

        internal static void SceneStart()
        {
            _job = null;
            Vans.Clear();
            CageList.Clear();
            _takingIn = null;
            _nextCheck = _nextVanRefresh = 0f;
        }

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.FinishWorkTime))]
        private static class WorkDayOver
        {
            private static void Prefix()
            {
                if (_job == null) return;
                try { Finish(_job, true); } catch (Exception e) { Module.Log.LogError("Unload end of day: " + e); }
                _job = null;
            }
        }

        internal static void Tick(WorkerList list)
        {
            if (_job != null)
            {
                bool over;
                try { over = Step(_job); }
                catch (Exception e) { Module.Log.LogError("Unload step: " + e); Finish(_job, true); over = true; }
                if (over) _job = null;
                return;
            }

            if (Time.time < _nextCheck) return;
            _nextCheck = Time.time + CheckSeconds;
            if (!Module.UnloadEnabled.Value || !list.IsWorkTime) return;

            if (Time.time >= _nextVanRefresh || Vans.Count == 0)
            {
                _nextVanRefresh = Time.time + VanRefreshSeconds;
                Vans.Clear();
                foreach (var v in Object.FindObjectsOfType<Van>()) Vans.Add(v);
            }

            foreach (var van in Vans)
            {
                if (van == null || !van.IsPetInside()) continue;
                var info = van.PetInsideVan;
                if (info?.PetStaticInfo == null) continue;
                var doors = van.Doors;
                if (doors != null && doors.IsLocked()) continue;   // out on a rescue / not usable now

                var cage = PickCage(info);
                if (cage == null) continue;   // no free cage fits it: left for the player

                var worker = PickWorker(list);
                if (worker == null) return;
                var job = new Job { Van = van, VanPet = info, Cage = cage, Phase = Phase.Queued };
                if (!job.Bind(worker, worker.WorkerServiceLocator)) return;
                job.Queue();
                _job = job;
                return;
            }
        }

        private static readonly List<Worker> Ok = new(), Idle = new();

        internal static Worker? PickWorker(WorkerList list)
        {
            var ok = Ok;
            ok.Clear();
            for (int i = 0; i < list.WorkersHired.Count; i++)
            {
                var w = list.WorkersHired[i];
                if (!Available(w) || Focus.IsFocused(w!.Settings.ID)) continue;
                var decider = PartsOf(w.WorkerServiceLocator).Dialog;
                if (decider != null && decider.IsDuringDialog) continue;
                ok.Add(w);
            }
            if (ok.Count == 0)
            {
                // Helping with breakthroughs is the lowest duty: a worker doing that is taken off it.
                for (int i = 0; i < list.WorkersHired.Count; i++)
                {
                    var w = list.WorkersHired[i];
                    var s = w?.Settings;
                    if (s == null || !Breakthroughs.Busy(s.ID) || Focus.IsFocused(s.ID)) continue;
                    if (Breakthroughs.Release(s.ID) && Available(w)) return w;
                }
                return null;
            }
            // Someone with nothing to do right now goes first.
            var idle = Idle;
            idle.Clear();
            foreach (var w in ok)
            {
                var ac = PartsOf(w.WorkerServiceLocator).Ai?.ActionController;
                if (ac == null || ac.ActionState == AIActionState.Nothing) idle.Add(w);
            }
            var pool = idle.Count > 0 ? idle : ok;
            var pick = pool[Rng.Next(pool.Count)];
            ok.Clear();
            idle.Clear();
            return pick;
        }

        // ------------------------------------------------------------ cages

        private static PetBreed? BreedOf(PetSaveInfo info)
        {
            try { return Pets?.PetBreeds?.GetEntryOrDefault(info.PetStaticInfo.PetBreedGuid, false); }
            catch { return null; }
        }

        /// <summary>
        /// A bought cage with room: a big (dog/cat) cage that is empty, or a rodent cage with fewer animals than it holds
        /// (AnimalInCage.MaxPets). Which animals may go where is the game's own check (IsPetAllowedInHere/CanPutPetIn).
        /// </summary>
        private static bool FreeCage(AnimalInCage cage)
        {
            if (cage == null || cage.TryCast<AnimalInIsolationCage>() != null) return false;
            if (cage.PetIsAway) return false;
            var obj = cage._cage;
            var ci = obj != null ? obj.CageInfo : null;
            if (ci == null || !ci.Bought || ci.IsDoor) return false;
            if (obj!.CageType == CageType.BigCage) return cage.NumberOfPetsIn() == 0 && ci.AnimalID < 0;
            return cage.NumberOfPetsIn() < Math.Max(1, cage.MaxPets);
        }

        private static bool IsRodentCage(AnimalInCage? cage) => cage?._cage != null && cage._cage.CageType != CageType.BigCage;

        private static readonly Dictionary<int, LittlePetCagePutter?> Putters = new();

        /// <summary>A rodent cage's own put-in logic (the player's PutPetInsideCageAction uses it); null for big cages.</summary>
        private static LittlePetCagePutter? PutterOf(AnimalInCage cage)
        {
            if (!IsRodentCage(cage)) return null;
            var id = cage.GetInstanceID();
            if (!Putters.TryGetValue(id, out var p) || p == null)
            {
                var root = cage._cage != null ? cage._cage.transform : cage.transform;
                Putters[id] = p = root.GetComponentInChildren<LittlePetCagePutter>(true) ?? cage.GetComponentInChildren<LittlePetCagePutter>(true);
            }
            return p;
        }

        /// <summary>
        /// May this (spawned) animal go in this cage: the game's checks, as for the player. Rodent cages also need the right
        /// decorations, bowls and breed mix (LittlePetCagePutter.AbleToPutPetInside, which includes AnimalInCage.CanPutPetIn).
        /// </summary>
        private static bool Allows(AnimalInCage cage, PetServiceLocator pet)
        {
            if (!FreeCage(cage)) return false;
            var putter = PutterOf(cage);
            return putter != null ? putter.AbleToPutPetInside(pet) : cage.CanPutPetIn(pet);
        }

        /// <summary>A random free cage this animal (still in the van) is allowed in.</summary>
        private static AnimalInCage? PickCage(PetSaveInfo info)
        {
            var breed = BreedOf(info);
            if (breed == null) return null;
            var ok = new List<AnimalInCage>();
            foreach (var cage in Cages())
                if (cage != null && FreeCage(cage) && cage._cage.IsPetAllowedInHere(breed.PetType, breed)
                    && (PutterOf(cage)?.CanPutBreedIn(breed) ?? true)) ok.Add(cage);
            return ok.Count == 0 ? null : ok[Rng.Next(ok.Count)];
        }

        /// <summary>A random free cage for an animal that is already out (the game's own CanPutPetIn check).</summary>
        private static AnimalInCage? PickCage(PetServiceLocator pet)
        {
            var ok = new List<AnimalInCage>();
            foreach (var cage in Cages())
                if (cage != null && Allows(cage, pet)) ok.Add(cage);
            return ok.Count == 0 ? null : ok[Rng.Next(ok.Count)];
        }

        /// <summary>
        /// A point inside the cage: the cage's own position. It is the cage's centre (its Location Checker sits there);
        /// renderer bounds are useless here because the cages are statically batched (each renderer reports the
        /// whole batch, tens of metres wide).
        /// </summary>
        private static Vector3 Inside(AnimalInCage cage)
        {
            var root = cage._cage != null ? cage._cage.transform : cage.transform;
            var checker = root.Find("Location Checker");
            var p = checker != null ? checker.position : root.position;
            // Rodent cages are raised enclosures: their own floor (the checker), not the room's.
            if (IsRodentCage(cage)) return checker != null ? checker.position : root.position + Vector3.up * 0.1f;
            return new Vector3(p.x, root.position.y + 0.1f, p.z);
        }

        /// <summary>
        /// Where the worker walks to: the cage's door (CageObject.Doors; workers walk through those when cleaning).
        /// The middle of the cage itself isn't necessarily on the walkable graph.
        /// </summary>
        internal static Vector3 Approach(AnimalInCage cage, Vector3 from)
        {
            // CageObject.Doors are the room's doors (tens of metres away), not the cage's: use the doors that are part
            // of the cage object itself, nearest to its middle.
            var inside = Inside(cage);
            if (IsRodentCage(cage)) return new Vector3(inside.x, cage.transform.position.y, inside.z);   // walked up to, not into
            var root = cage._cage != null ? cage._cage.transform : cage.transform;
            var doors = root.GetComponentsInChildren<DoorInfo>(true);
            Vector3 best = inside;
            float bestD = float.MaxValue;
            foreach (var d in doors)
            {
                if (d == null) continue;
                float dist = Vector3.Distance(d.transform.position, inside);
                if (dist < bestD) { bestD = dist; best = d.transform.position; }
            }
            return best;
        }

        // ------------------------------------------------------------ job

        private static Vector3 VanBack(Van van)
        {
            var action = van.GetComponentInChildren<TakeInPetFromVanAction>(true);
            var sp = action != null ? action._spawnPoint : null;
            return sp != null ? sp.position : van.transform.position;
        }

        /// <summary>One step; true when the job is over.</summary>
        private static bool Step(Job job)
        {
            if (job.NpcGone) { Finish(job, true, "worker unspawned"); return true; }
            job.DisposeDropped();
            if (job.HoldForDialog(TickSeconds)) return false;

            if (job.Phase == Phase.Queued)
            {
                // Waiting for the task in progress to end (no new ones start meanwhile).
                if (job.Van == null || !job.Van.IsPetInside()) { Finish(job, true, "the van is empty now"); return true; }
                if (!job.Idle && Time.time - job.PhaseStarted < QueueSeconds) return false;
                if (job.Hand != null && !IsEmptyHand(job.Hand, job.Hand._itemInHand)) job.Dropped = job.Hand._itemInHand;
                job.StandUp();
                job.Phase = Phase.ToVan;
                job.NewPhase();
                return false;
            }
            if (job.Phase == Phase.AtVan) return StepAtVan(job);
            if (job.Phase == Phase.PutDown) return StepPutDown(job);

            Vector3 target;
            float reach;
            if (job.Phase == Phase.ToVan)
            {
                if (job.Van == null || !job.Van.IsPetInside()) { Finish(job, true); return true; }
                target = VanBack(job.Van);
                reach = VanDistance;
            }
            else
            {
                if (job.Pet == null || job.Pet.gameObject == null) { job.Resume(); return true; }
                // Re-checked with the animal itself (rodent cages: decorations, bowls, breed mix).
                if (job.Cage == null || !Allows(job.Cage, job.Pet)) job.Cage = PickCage(job.Pet);
                if (job.Cage == null) { Finish(job, true, "no free cage"); return true; }
                if (job.Phase == Phase.IntoCage) return StepIntoCage(job);
                target = Approach(job.Cage, job.Npc.transform.position);
                reach = IsRodentCage(job.Cage) ? RodentCageReach : VanDistance;
            }

            float dist = job.Progress(target, out float idle);
            if (dist <= reach || (dist <= CageDistance * 2f && idle > 4f))
            {
                if (job.Phase == Phase.ToCage && IsRodentCage(job.Cage))
                {
                    // A rodent cage is an enclosure on a stand: put in from where the worker stands, no stepping in or crouching.
                    job.StopMoving();
                    Face(job, Inside(job.Cage!));
                    job.Phase = Phase.PutDown;
                    job.Stage = 10;
                    job.NextAt = Time.time + 0.5f;
                    return false;
                }
                if (job.Phase == Phase.ToCage)
                {
                    job.Door = target;
                    job.Phase = Phase.IntoCage;
                    job.NewPhase();
                    return false;
                }
                job.StopMoving();
                job.Phase = Phase.AtVan;
                job.Stage = 0;
                job.NextAt = Time.time;
                return false;
            }

            if (Time.time - job.PhaseStarted > GiveUpSeconds || idle > StuckSeconds)
            {
                var at = job.Npc.transform.position;
                Module.Log.LogWarning($"Unload: {Name(job.Worker)} got stuck on the way to the {(job.Phase == Phase.ToVan ? "van" : "cage")}; the animal was put in its cage directly.");
                Finish(job, true, $"stuck {dist:0.0} m from the {(job.Phase == Phase.ToVan ? "van" : "cage")} after {Time.time - job.PhaseStarted:0} s; at {at}, target {target}, path on {job.Path!.IsPathfindingEnabled()}");
                return true;
            }
            job.SteerTo(target, reach);
            return false;
        }

        /// <summary>At the van, step by step like the player: doors, cage door, animal out, into the hands, close up.</summary>
        private static bool StepAtVan(Job job)
        {
            if (Time.time < job.NextAt) return false;
            var van = job.Van;
            switch (job.Stage)
            {
                case 0:
                    if (van == null || !van.IsPetInside()) { Finish(job, true); return true; }
                    Face(job, VanBack(van));
                    var doors = van.Doors;
                    if (doors != null && !doors.IsOpened())
                    {
                        doors.Open();
                        job.OpenedVanDoors = true;
                        job.NextAt = Time.time + 1.5f;
                    }
                    job.Stage = 1;
                    return false;
                case 1:
                    job.CageDoors = van.GetComponentInChildren<VanCageDoors>(true);
                    job.CageDoors?.Open();
                    job.NextAt = Time.time + 1f;
                    job.Stage = 2;
                    return false;
                case 2:
                    if (!TakeOut(job)) return true;
                    job.NextAt = Time.time + 0.6f;
                    job.Stage = 3;
                    return false;
                case 3:
                    var pet = job.Pet!;
                    if (!PickUp(job, pet, out var why))
                    {
                        Module.Log.LogWarning($"Unload: {Name(job.Worker)} couldn't pick the animal up ({why}); it was put in its cage directly.");
                        Finish(job, true, why);
                        return true;
                    }
                    job.Carried = true;
                    job.CageDoors?.Close();         // like TakeInPetFromVanAction's finish (CloseCageDoors)
                    job.NextAt = Time.time + 1f;
                    job.Stage = 4;
                    return false;
                default:
                    CloseVan(job);
                    job.Phase = Phase.ToCage;
                    job.NewPhase();
                    return false;
            }
        }

        private const float RodentCageReach = 1.3f;   // how close the worker walks to a rodent cage (m)
        private const float StepIn = 1.2f, StepInReach = 0.7f, MaxFromDoor = 2.5f, IntoCageSeconds = 6f;

        /// <summary>
        /// At the cage door: one step in through it, then put the animal down. Only a step: when the middle of the cage
        /// isn't reachable from the door the pathfinder heads for the nearest reachable spot, which can be the next cage.
        /// So the worker never goes further than <see cref="MaxFromDoor"/> from the door; otherwise it's done from the door.
        /// </summary>
        private static bool StepIntoCage(Job job)
        {
            var inside = Inside(job.Cage!);
            var dir = inside - job.Door;
            dir.y = 0f;
            var step = dir.sqrMagnitude > 0.01f ? job.Door + dir.normalized * Mathf.Min(StepIn, dir.magnitude) : job.Door;
            float dist = job.Progress(step, out float idle);
            bool strayed = Vector3.Distance(job.Npc.transform.position, job.Door) > MaxFromDoor;
            if (dist <= StepInReach || strayed || idle > 2f || Time.time - job.PhaseStarted > IntoCageSeconds)
            {
                job.StopMoving();
                Face(job, inside);
                job.Phase = Phase.PutDown;
                job.Stage = 0;
                job.NextAt = Time.time;
                return false;
            }
            job.SteerTo(step, StepInReach);
            return false;
        }

        /// <summary>At the cage: crouch, set the animal down, stand up (the game's "Human Crouch In/Out").</summary>
        private static bool StepPutDown(Job job)
        {
            if (Time.time < job.NextAt) return false;
            switch (job.Stage)
            {
                case 0:
                    PlayAnim(job, "Human Crouch In", false);
                    job.NextAt = Time.time + 0.8f;
                    job.Stage = 1;
                    return false;
                case 1:
                    Place(job, false, "");
                    PlayAnim(job, "Human Crouch Out");
                    job.NextAt = Time.time + 0.8f;
                    job.Stage = 2;
                    return false;
                case 10:   // rodent cage: straight in from the hands
                    Place(job, false, "");
                    job.NextAt = Time.time + 0.5f;
                    job.Stage = 11;
                    return false;
                default:
                    job.StandUp();
                    job.Resume();
                    return true;
            }
        }

        private static void Face(Job job, Vector3 point)
        {
            var dir = point - job.Npc.transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) job.Npc.transform.rotation = Quaternion.LookRotation(dir);
        }

        private static void CloseVan(Job job)
        {
            try
            {
                if (job.Stage >= 2 && job.Stage <= 3) job.CageDoors?.Close();   // stopped while the van's cage door was open
                if (job.OpenedVanDoors && job.Van != null && job.Van.Doors != null && job.Van.Doors.IsOpened()) job.Van.Doors.Close();
            }
            catch (Exception e) { Module.Log.LogWarning("Unload: closing the van failed: " + e.Message); }
            job.OpenedVanDoors = false;
            job.Stage = 4;
        }

        /// <summary>The animal comes out of the van's cage (spawned at TakeInPetFromVanAction._spawnPoint, as the game does).</summary>
        private static bool TakeOut(Job job)
        {
            var van = job.Van;
            var info = job.VanPet;
            var taking = TakingIn;
            if (info == null || taking == null || !van.IsPetInside()) { Finish(job, true); return false; }
            var pet = taking.TryToTakeInPet(VanBack(van), info);
            if (pet == null) { Module.Log.LogWarning("Unload: the animal couldn't be taken out of the van."); Finish(job, true); return false; }
            van.RemovePetFromVan();
            // The player's take-out (TakeInPetFromVanAction.PerformAction) adds the "animal taken from the van" stat; the
            // game's progress for the rescue (intervention) waits for it, and stays stuck without it.
            try
            {
                var action = van.GetComponentInChildren<TakeInPetFromVanAction>(true);
                if (action != null && action._statsManager != null && action._animalTakenFromVan != null)
                    action._statsManager.AddStat(action._animalTakenFromVan, null);
            }
            catch (Exception e) { Module.Log.LogWarning("Unload: adding the taken-from-van stat failed: " + e.Message); }
            job.VanPet = null;
            job.Pet = pet;
            Parts(pet);
            return true;
        }

        /// <summary>
        /// Puts the animal in its cage: set down / unleashed, assigned, placed inside. forced = the worker didn't make
        /// it there; an animal still in the van stays in the van.
        /// </summary>
        private static void Finish(Job job, bool forced, string why = "")
        {
            try
            {
                if (job.Phase == Phase.AtVan) CloseVan(job);
                Place(job, forced, why);
            }
            finally { job.Resume(); }
        }

        /// <summary>Set down, assigned to the cage, placed inside.</summary>
        private static void Place(Job job, bool forced, string why)
        {
            try
            {
                var pet = job.Pet;
                if (pet == null || pet.gameObject == null) return;   // stopped before taking it out: it stays in the van
                if (job.Carried) { SetDown(job, pet); job.Carried = false; }
                var cage = job.Cage != null && Allows(job.Cage, pet) ? job.Cage : PickCage(pet);
                if (cage == null) return;   // no free cage left: it stays where the worker put it down
                cage.AssignPet(pet);
                var putter = PutterOf(cage);
                if (putter != null) putter.MovePetToCage(pet);   // the player's put-in (PutPetInsideCageAction.ServerPerform)
                else Teleport(pet, Inside(cage));
            }
            catch (Exception e) { Module.Log.LogError("Unload finish: " + e); }
        }
    }
}
