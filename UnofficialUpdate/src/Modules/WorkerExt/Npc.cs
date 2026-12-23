using System;
using System.Collections.Generic;
using HarmonyLib;
using Mirror;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UnofficialUpdate.WorkerExt
{
    /// <summary>
    /// One scripted job of a regular worker (a dog walk, unloading a van...). While it runs the worker's own AI is paused
    /// (AICore.ApplyTemporaryActionBlock) and the job steers it with the game's pathfinding.
    /// </summary>
    internal abstract class NpcJob
    {
        public Worker Worker = null!;
        public ServiceLocator Npc = null!;
        public AICore? Ai;
        public PathfindingService? Path;
        public CharacterHand? Hand;
        public SelectableItemsContainer? Container;
        public DialogDecider? Decider;
        public AnimationController? Anim;
        public ServiceLocator? Dropped;   // task item the worker held when the job began; deleted once it's out of the hand
        public ServiceLocator? Leash;     // leash this job spawned, if any

        public Vector3 Target = Vector3.positiveInfinity;
        public float PhaseStarted, BestDistance = float.MaxValue, LastProgress;

        /// <summary>Looks up the NPC's parts; false when it can't be steered.</summary>
        public bool Bind(Worker w, ServiceLocator npc)
        {
            Worker = w;
            Npc = npc;
            Ai = npc.GetComponentInChildren<AICore>(true);
            Path = npc.GetComponentInChildren<PathfindingService>(true);
            Hand = npc.GetComponentInChildren<CharacterHand>(true);
            Container = npc.GetComponentInChildren<SelectableItemsContainer>(true);
            Decider = npc.GetComponentInChildren<DialogDecider>(true);
            Anim = npc.GetComponentInChildren<AnimationController>(true);
            return Ai != null && Path != null;
        }

        /// <summary>Stops the current task and takes over (the task item it carried is remembered to be deleted).</summary>
        public void Pause()
        {
            if (Hand != null && !NpcTools.IsEmptyHand(Hand, Hand._itemInHand)) Dropped = Hand._itemInHand;
            Ai!.ApplyTemporaryActionBlock(true);
            NewPhase();
        }

        /// <summary>
        /// Back to the normal (walking/standing) animations. A task the worker was taken from can leave its pose behind,
        /// e.g. a kneeling task without its stand-up: the worker then walks crouched.
        /// </summary>
        public void StandUp()
        {
            if (Anim == null) return;
            try { Anim.ServerPlayAnimatorControllerOnEveryone(0.25f); }
            catch { try { Anim.PlayAnimatorController(0.25f); } catch (Exception e) { Module.Log.LogWarning("Stand up: " + e.Message); } }
            // Action poses (crouching at a cage, kneeling by an animal) play on the masked layers above the base one, which
            // the animator controller doesn't reset: a task cut short leaves the worker gliding around crouched. Fade every
            // upper layer out like the game ends an injected animation (HandleEndingAnimationClients, an RPC to everyone).
            try
            {
                var layers = Anim._animancer?.Layers;
                int n = layers?.Count ?? 0;
                for (int i = 1; i < n; i++)
                    if (layers![i] != null && layers[i].Weight > 0f) Anim.HandleEndingAnimationClients(i, 0.25f);   // only layers in use: one RPC each
            }
            catch (Exception e) { Module.Log.LogWarning("Stand up (layers): " + e.Message); }
        }

        /// <summary>
        /// Queues the job like a top-priority duty: the game's block with finishCurrentAction lets the task in
        /// progress end normally and only stops new decisions; check <see cref="Idle"/> before taking over.
        /// </summary>
        public void Queue()
        {
            Ai!.ApplyTemporaryActionBlock(true);
            NewPhase();
        }

        /// <summary>The worker's AI has no action running (AICoreActionController.ActionState == Nothing).</summary>
        public bool Idle
        {
            get
            {
                var ac = Ai?.ActionController;
                return ac == null || ac.ActionState == AIActionState.Nothing;
            }
        }

        public void Resume()
        {
            try { Path?.Stop(); } catch { }
            try { Ai?.LiftTemporaryActionBlock(); } catch { }
        }

        public void NewPhase()
        {
            PhaseStarted = LastProgress = Time.time;
            BestDistance = float.MaxValue;
            Target = Vector3.positiveInfinity;
        }

        /// <summary>The NPC this job drives was unspawned (end of day, sleep) or replaced.</summary>
        public bool NpcGone
        {
            get
            {
                var now = Worker.WorkerServiceLocator;
                return now == null || Npc == null || now.Pointer != Npc.Pointer;
            }
        }

        /// <summary>The player is talking to the worker: stand still, and it doesn't count as being stuck.</summary>
        public bool HoldForDialog(float tick)
        {
            if (Decider == null || !Decider.IsDuringDialog) return false;
            try { Path?.Stop(); } catch { }
            Target = Vector3.positiveInfinity;
            LastProgress = Time.time;
            PhaseStarted += tick;
            return true;
        }

        /// <summary>Distance to target; idle = seconds without getting closer.</summary>
        public float Progress(Vector3 target, out float idle)
        {
            float dist = Vector3.Distance(Npc.transform.position, target);
            if (dist < BestDistance - 0.5f) { BestDistance = dist; LastProgress = Time.time; }
            idle = Time.time - LastProgress;
            return dist;
        }

        /// <summary>
        /// Walks toward target. The game's move action switches pathfinding on (AIASPMoveToPlace inlines
        /// EnablePathfinding) before setting a destination; same here, and re-path only when the target moved.
        /// </summary>
        public void SteerTo(Vector3 target, float reach)
        {
            var path = Path!;
            bool wasOff = !path.IsPathfindingEnabled();
            if (wasOff) path.EnablePathfinding();
            if (wasOff || Vector3.Distance(Target, target) > 1f)
            {
                Target = target;
                path.SetDestination(target, reach * 0.7f);
            }
        }

        public void StopMoving()
        {
            try { Path?.Stop(); } catch { }
        }

        /// <summary>Empties the hand for something new; the task item in it is deleted (animals are only set down).</summary>
        public void FreeHand()
        {
            var held = Hand?._itemInHand;
            if (Hand == null || NpcTools.IsEmptyHand(Hand, held)) return;
            Hand.ServerEmptyHand();
            PutAway(held!);
        }

        /// <summary>Deletes the task item dropped when the job began, once it is out of the hand.</summary>
        public void DisposeDropped()
        {
            var item = Dropped;
            if (item == null) return;
            if (item.gameObject == null) { Dropped = null; return; }
            if (Hand != null && Hand._itemInHand != null && Hand._itemInHand.Pointer == item.Pointer) return;   // still held
            PutAway(item);
        }

        private void PutAway(ServiceLocator item)
        {
            if (Dropped != null && Dropped.Pointer == item.Pointer) Dropped = null;
            if (item.gameObject == null) return;
            if (item.TryCast<PetServiceLocator>() != null || item.GetComponentInChildren<PetBasicInfo>(true) != null) return;
            NpcTools.DestroyItem(item);
        }
    }

    /// <summary>Shared helpers, the scene hook and the update loop for the worker jobs (Walks, Unload).</summary>
    internal static class NpcTools
    {
        internal const float TickSeconds = 0.5f;

        internal static readonly System.Random Rng = new();
        internal static WorkerList? List;
        private static PetManager? _pets;
        private static AdopterList? _adopters;

        internal static PetManager? Pets => _pets != null ? _pets : (_pets = Object.FindObjectOfType<PetManager>());
        internal static AdopterList? Adopters => _adopters != null ? _adopters : (_adopters = Object.FindObjectOfType<AdopterList>());

        /// <summary>Worker busy with any of our jobs.</summary>
        internal static bool Busy(int workerId) => Walks.Busy(workerId) || Unload.Busy(workerId) || Adoptions.Busy(workerId) || Breakthroughs.Busy(workerId);

        [HarmonyPatch(typeof(WorkerList), nameof(WorkerList.CustomAwake))]
        private static class SceneStart
        {
            private static void Postfix(WorkerList __instance)
            {
                List = __instance;
                _pets = null;
                _adopters = null;
                PartsByPet.Clear();
                Carried.Clear();
                OurLeashes.Clear();
                LeashesInUse.Clear();
                IsReturnNpcCache.Clear();
                WorkerParts.Clear();
                _currency = null;
                _difficulty = null;
                _ownedDay = int.MinValue;
                Walks.SceneStart();
                Unload.SceneStart();
                Adoptions.SceneStart();
                Breakthroughs.SceneStart();
            }
        }

        internal sealed class Runner : MonoBehaviour
        {
            public Runner(IntPtr ptr) : base(ptr) { }
            private float _next;

            private void Update()
            {
                if (Time.time < _next) return;
                _next = Time.time + TickSeconds;
                var list = List;   // set when the shelter scene starts; nothing to do before that
                if (list == null || list.WorkersHired == null) return;
                try { Walks.Tick(list); } catch (Exception e) { Module.Log.LogError("Walks: " + e); }
                try { Unload.Tick(list); } catch (Exception e) { Module.Log.LogError("Unload: " + e); }
                try { Adoptions.Tick(list); } catch (Exception e) { Module.Log.LogError("Adoptions: " + e); }
                try { Breakthroughs.Tick(list); } catch (Exception e) { Module.Log.LogError("Breakthroughs: " + e); }
                try { SweepLeashes(); } catch (Exception e) { Module.Log.LogError("Leashes: " + e); }
            }

            private void LateUpdate()
            {
                try { HoldCarried(); } catch (Exception e) { Module.Log.LogError("Carry: " + e); }
            }
        }

        // ------------------------------------------------------------ workers

        internal static string Name(Worker w) => w.Settings?.PersonalInfo?.Name ?? $"worker {w.Settings?.ID}";

        private static readonly Dictionary<int, (AICore?, DialogDecider?)> WorkerParts = new();   // NPC instance ID → its AI and chat

        /// <summary>A worker NPC's AI and dialog components, looked up once per NPC (worker picking runs every few seconds).</summary>
        internal static (AICore? Ai, DialogDecider? Dialog) PartsOf(ServiceLocator npc)
        {
            int id = npc.GetInstanceID();
            if (!WorkerParts.TryGetValue(id, out var parts))
                WorkerParts[id] = parts = (npc.GetComponentInChildren<AICore>(true), npc.GetComponentInChildren<DialogDecider>(true));
            return parts;
        }

        private static readonly Dictionary<int, bool> IsReturnNpcCache = new();   // NPC instance ID → vanilla return NPC

        /// <summary>The vanilla "coming back with the dog" NPC (AIConditionReturnPetTakePet), not the normal worker.</summary>
        internal static bool IsReturnNpc(ServiceLocator npc)
        {
            int id = npc.GetInstanceID();
            if (!IsReturnNpcCache.TryGetValue(id, out bool r))
                IsReturnNpcCache[id] = r = npc.GetComponentInChildren<AIConditionReturnPetTakePet>(true) != null;
            return r;
        }

        /// <summary>A regular worker on shift whose normal NPC is in the shelter and not taken by a job or the player.</summary>
        internal static bool Available(Worker? w)
        {
            var s = w?.Settings;
            var npc = w?.WorkerServiceLocator;
            if (s == null || s.Volunteer || s.AwaitingReturn || s.PetTakenOutID > 0 || npc == null) return false;
            if (Busy(s.ID) || IsReturnNpc(npc)) return false;
            return true;
        }

        // ------------------------------------------------------------ items

        /// <summary>The hand holds the game's "Empty Hand" placeholder item when it is empty (CharacterHand._emptyHandServiceLocator).</summary>
        internal static bool IsEmptyHand(CharacterHand hand, ServiceLocator? item)
            => item == null || (hand._emptyHandServiceLocator != null && item.Pointer == hand._emptyHandServiceLocator.Pointer);

        /// <summary>Deletes a networked item by its root object (the one with the NetworkIdentity), not just a child.</summary>
        internal static void DestroyItem(ServiceLocator item)
        {
            if (item == null || item.gameObject == null) return;
            var id = item.GetComponentInParent<NetworkIdentity>();
            var root = id != null ? id.gameObject : item.gameObject;
            if (NetworkServer.active && id != null) NetworkServer.Destroy(root);
            else Object.Destroy(root);
        }

        // ------------------------------------------------------------ pets

        internal sealed class PetParts
        {
            public PetBasicInfo? Info;
            public AICtrlLeash? Leash;
            public AIStationInfo? Station;
            public AICtrlParkVisitEffects? Park;
            public AICtrlPetAdoptionStatus? Adoption;
            public HoldInfo? Hold;
            public PetPsychologicalProblemsController? Problems;
            public AILocomotionController? Locomotion;
        }

        private static readonly Dictionary<int, PetParts> PartsByPet = new();   // by instance ID, looked up once

        internal static PetParts Parts(PetServiceLocator pet)
        {
            if (!PartsByPet.TryGetValue(pet.GetInstanceID(), out var p))
            {
                var go = pet.gameObject;
                PartsByPet[pet.GetInstanceID()] = p = new PetParts
                {
                    Info = go.GetComponentInChildren<PetBasicInfo>(true),
                    Leash = go.GetComponentInChildren<AICtrlLeash>(true),
                    Station = go.GetComponentInChildren<AIStationInfo>(true),
                    Park = go.GetComponentInChildren<AICtrlParkVisitEffects>(true),
                    Adoption = go.GetComponentInChildren<AICtrlPetAdoptionStatus>(true),
                    Hold = go.GetComponentInChildren<HoldInfo>(true),
                    Problems = go.GetComponentInChildren<PetPsychologicalProblemsController>(true),
                    Locomotion = go.GetComponentInChildren<AILocomotionController>(true),
                };
            }
            return p;
        }

        internal static bool IsDog(PetType t) => t == PetType.Dog || t == PetType.Puppy;

        /// <summary>Moves an animal like AIASPVolunteerTeleportPet does (the game's own locomotion teleport).</summary>
        internal static void Teleport(PetServiceLocator pet, Vector3 pos)
        {
            if (pet == null || pet.gameObject == null) return;
            var loco = Parts(pet).Locomotion;
            if (loco != null) loco.TeleportToPosition(pos, false);
            else pet.transform.position = pos;
        }

        // ------------------------------------------------------------ leash

        /// <summary>Leashes we spawned; any not in use by a job any more is deleted on the next tick.</summary>
        private static readonly List<ServiceLocator> OurLeashes = new();
        private static readonly HashSet<IntPtr> LeashesInUse = new();

        /// <summary>
        /// Leash on, like HandlePetToWorkerToTakeOut does for volunteers: a leash item (ItemsManager.SpawnItem(
        /// WorkerList._leash)) into the worker's hand, Leash.TryAddPet + AICtrlLeash.SetOwnerAndLeash.
        /// </summary>
        /// <param name="pay">The worker buys the leash (<see cref="Buy"/>); false only when it replaces one already paid for.</param>
        /// <param name="keep">The worker keeps the leash for later today (a walk); false when it goes away with the animal (adoption).</param>
        internal static bool LeashOn(WorkerList list, NpcJob job, PetServiceLocator pet, bool pay = true, bool keep = false)
        {
            var petLeash = Parts(pet).Leash;
            if (job.Container == null || petLeash == null || list._leash == null || list._items == null) return false;
            job.StopMoving();
            if (pay && !Buy(list, job, list._leash, out _, reusable: keep)) return false;

            var leashSL = list._items.SpawnItem(list._leash, job.Npc.transform.position + Vector3.up, Quaternion.identity, null, true);
            var leash = leashSL != null ? leashSL.GetComponentInChildren<Leash>(true) : null;
            if (leashSL == null || leash == null) return false;
            job.Leash = leashSL;
            OurLeashes.Add(leashSL);
            LeashesInUse.Add(leashSL.Pointer);

            // A busy hand refuses the leash (it would drop to the floor and the dog walk unleashed).
            job.FreeHand();
            if (!job.Container.TryAddItemToContainer(leashSL, false) && job.Hand != null) job.Hand.ServerPlaceItemInHand(leashSL);
            leash.TryAddPet(pet);
            petLeash.SetOwnerAndLeash(job.Npc, leashSL, false);
            return true;
        }

        // ------------------------------------------------------------ buying

        private static CurrencyManager? _currency;
        private static DifficultyLevelManager? _difficulty;
        private static CurrencyManager? Currency => _currency != null ? _currency : (_currency = Object.FindObjectOfType<CurrencyManager>());
        private static DifficultyLevelManager? Difficulty => _difficulty != null ? _difficulty : (_difficulty = Object.FindObjectOfType<DifficultyLevelManager>());

        /// <summary>
        /// The worker pays for an item it is about to use, like the game's own workers (AIASPSpawnItem.Spawn with _payForSpawn):
        ///   price = ShopItem.Price x 0.25 x (1 - 0.4 x skill level / 100) (here the worker's average skill level);
        ///   affordable when the difficulty has Infinite funds or Currency &gt;= GetRealValue(price), else the worker's
        ///   "couldn't pay" sign and false; paid = ChangeCurrencyByAmount(-price), WorkerList.MoneyPaidForItemsToday += price
        ///   (the Workers window's money spent on items) and the floating price over the worker's head.
        /// Items without a shop price are free.
        /// </summary>
        internal static bool Buy(WorkerList list, NpcJob job, ItemData data, out float price, bool reusable = false)
        {
            price = 0f;
            if (reusable && OwnsToday(list, job.Worker, data)) return true;   // bought earlier today: taken out again
            price = WorkerPrice(job.Worker, data);
            if (price <= 0f) { if (reusable) MarkOwned(job.Worker, data); return true; }
            var cash = Currency;
            if (cash == null) return false;
            var visual = job.Npc.GetComponentInChildren<AICtrlWorkerPayForItemVisualizer>(true);
            bool infinite = false;
            try { infinite = Difficulty?.GetDifficultySettingBool(SettingName.InfiniteFunds) ?? false; } catch { }
            if (!infinite && cash.Currency < cash.GetRealValue(price))
            {
                try { visual?.LaunchCouldNotPaySignal(); } catch { }
                return false;
            }
            cash.ChangeCurrencyByAmount(-price, false);
            list.NetworkMoneyPaidForItemsToday = list.MoneyPaidForItemsToday + price;
            try { visual?.LaunchVisualizerForPayment(-price); } catch { }
            if (reusable) MarkOwned(job.Worker, data);
            return true;
        }

        // ---- reusable items: bought once per worker per work day ----
        // A gadget (leash, clicker, ball, laser) isn't used up: the worker keeps it until the end of the day. Between uses
        // nothing is kept in the world (a parked, hidden item could end up in the save); the next use spawns it again for
        // free. Kept in the save (SaveStore "owned" = "<day>|<workerId>:<item>,...") so loading it doesn't make the worker
        // pay twice.
        private static readonly HashSet<string> Owned = new();
        private static int _ownedDay = int.MinValue;

        /// <summary>A save was loaded: today's bought items are read again from it.</summary>
        internal static void ReloadSaved() => _ownedDay = int.MinValue;

        private static string OwnedKey(Worker w, ItemData d) => (w.Settings?.ID ?? -1) + ":" + d.name;

        private static bool OwnsToday(WorkerList list, Worker w, ItemData d)
        {
            LoadOwned(list);
            return Owned.Contains(OwnedKey(w, d));
        }

        private static void MarkOwned(Worker w, ItemData d)
        {
            if (!Owned.Add(OwnedKey(w, d))) return;
            SaveStore.Set("owned", _ownedDay + "|" + string.Join(",", Owned));
        }

        private static void LoadOwned(WorkerList list)
        {
            int day = list._worldTimeManager != null ? list._worldTimeManager.Days : 0;
            if (day == _ownedDay) return;
            _ownedDay = day;
            Owned.Clear();
            try
            {
                var text = SaveStore.Get("owned");
                if (text == null) return;
                var parts = text.Trim().Split('|');
                if (parts.Length != 2 || !int.TryParse(parts[0], out int saved) || saved != day) return;
                foreach (var k in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries)) Owned.Add(k);
            }
            catch (Exception e) { Module.Log.LogWarning("Reading today's worker items failed: " + e.Message); }
        }

        /// <summary>The game's worker price for an item: a quarter of the shop price, up to 40% less for a skilled worker.</summary>
        private static float WorkerPrice(Worker worker, ItemData data)
        {
            var shop = data.ShopItem;
            if (shop == null || shop.Price <= 0) return 0f;
            float level = 0f;
            var skills = worker.Settings?.SkillList?.Skills;
            if (skills != null && skills.Count > 0)
            {
                int sum = 0;
                for (int i = 0; i < skills.Count; i++) if (skills[i] != null) sum += skills[i].Level;
                level = sum / (float)skills.Count;
            }
            return shop.Price * 0.25f * (1f - 0.4f * Mathf.Clamp(level, 0f, 100f) / 100f);
        }

        /// <summary>Dog off the leash, leash out of the hand and deleted.</summary>
        internal static void LeashOff(NpcJob job, PetServiceLocator? pet)
        {
            try
            {
                if (pet != null && pet.gameObject != null)
                {
                    var pl = Parts(pet).Leash;
                    if (pl != null && pl.HasOwner) pl.GetOffLeash();
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Unleashing failed: " + e.Message); }

            var leashSL = job.Leash;
            job.Leash = null;
            if (leashSL == null) return;
            LeashesInUse.Remove(leashSL.Pointer);
            if (leashSL.gameObject == null) return;
            try
            {
                leashSL.GetComponentInChildren<Leash>(true)?.RemoveAllPets();
                job.Container?.RemoveFromCurrentSlot(leashSL);
            }
            catch (Exception e) { Module.Log.LogWarning("Removing the leash failed: " + e.Message); }
            DestroyItem(leashSL);
        }

        /// <summary>A leash we spawned that now belongs to someone else (handed to an adopter): never deleted by us.</summary>
        internal static void Forget(ServiceLocator leashSL)
        {
            LeashesInUse.Remove(leashSL.Pointer);
            for (int i = OurLeashes.Count - 1; i >= 0; i--)
                if (OurLeashes[i] == null || OurLeashes[i].Pointer == leashSL.Pointer) OurLeashes.RemoveAt(i);
        }

        private static void SweepLeashes()
        {
            for (int i = OurLeashes.Count - 1; i >= 0; i--)
            {
                var l = OurLeashes[i];
                if (l == null || l.gameObject == null) { OurLeashes.RemoveAt(i); continue; }
                if (LeashesInUse.Contains(l.Pointer)) continue;
                DestroyItem(l);
                OurLeashes.RemoveAt(i);
            }
        }

        // ------------------------------------------------------------ animations

        private static Dictionary<string, AnimationData>? _anims;

        /// <summary>
        /// Plays one of the game's human action animations (AnimationData assets such as "Human Crouch In",
        /// "Human Open Doors", "Human Pick Shelf") on the worker, the way AIASPPlayAnimation does
        /// (AnimationController.InjectAnimation). False when the clip or the controller isn't there.
        /// </summary>
        internal static bool PlayAnim(NpcJob job, string name, bool ending = true)
        {
            if (job.Anim == null) return false;
            if (_anims == null)
            {
                _anims = new Dictionary<string, AnimationData>();
                foreach (var a in Resources.FindObjectsOfTypeAll<AnimationData>())
                    if (a != null && !_anims.ContainsKey(a.name)) _anims[a.name] = a;
            }
            if (!_anims.TryGetValue(name, out var data) || data == null) return false;
            try { job.Anim.InjectAnimation(data, ending, 1f, null, -1f, true, true); return true; }
            catch (Exception e) { Module.Log.LogWarning($"Animation '{name}' failed: {e.Message}"); return false; }
        }

        // ------------------------------------------------------------ carrying in the hand

        /// <summary>
        /// Picks the animal up into the worker's hand, the server half of the player's pickup: CharacterHand
        /// .ServerPlaceItemInHand + HoldInfo.ServerOnPickedUp (holder, held animation, detection blocked).
        /// False when the hand didn't take it.
        /// </summary>
        internal static bool PickUp(NpcJob job, PetServiceLocator pet, out string why)
        {
            why = "";
            var hold = Parts(pet).Hold;
            if (job.Hand == null || hold == null) { why = $"hand {job.Hand != null}, hold info {hold != null}"; return false; }
            job.StopMoving();
            job.FreeHand();
            // The game moves the visible model ("Pet Visuals", with the animator) onto the holder's hold bone, posed by the
            // animal's third-person data (InventoryItemData.OffsetInHand/RotationInHand). That pose is off for some animals on a
            // worker (cats tilted ~55 degrees, some puppies turned sideways); HoldCarried sets the orientation itself.
            var vi = pet.GetComponentInChildren<PetVisualInitializator>(true);
            var visuals = vi?.transform;
            var visRot = visuals != null ? Quaternion.Inverse(pet.transform.rotation) * visuals.rotation : Quaternion.identity;
            Renderer? body = null;
            try { if (vi?.BodyMeshes != null && vi.BodyMeshes.Count > 0) body = vi.BodyMeshes[0]?._renderer; } catch { }
            job.Hand.ServerPlaceItemInHand(pet);
            var inHand = job.Hand._itemInHand;
            if (inHand == null || inHand.Pointer != pet.Pointer)
            {
                why = $"hand holds '{(inHand != null ? inHand.gameObject.name : "nothing")}'";
                return false;
            }
            hold.ServerOnPickedUp(job.Npc);
            // The client half of the player's pickup: character controller and physics off, so the animal can't walk
            // around in the worker's arms. Its AI and pathfinding are paused too (resumed in SetDown).
            try { hold.ClientOnPickedUp(job.Hand); } catch (Exception e) { Module.Log.LogWarning("Pickup (client side): " + e.Message); }
            try { hold.DisablePhysics(); } catch { }
            FreezePet(pet, true);
            // The player's take-out tweens the animal into the held pose (ItemInHandPositioner.GetHeldWorldDestination);
            // without it the animal keeps the rotation it had in the van's cage (sideways). Snap it to the held pose.
            // SetRealItemTransform leaves it under "Abstract parent" with its old offset (floating, sideways). The game's
            // held destination in local terms is the right one: e.g. "Heavy Front Hold Position" at (0,0,0), no rotation.
            try
            {
                var positioner = job.Hand.ItemInHandPositioner;
                if (positioner != null)
                {
                    var d = positioner.GetHeldDestination(pet, true, false);
                    // The hold point is a skeleton bone that sways with the walk animation, and the animal would sway
                    // (tilt) with it. Attach to the worker itself at the hold point's spot instead: steady and upright.
                    var point = d.Item3 != null ? d.Item3 : positioner.HeavyFrontPos;
                    var npc = job.Npc.transform;
                    pet.transform.SetParent(npc, true);
                    var local = point != null ? npc.InverseTransformPoint(point.position) : new Vector3(0f, 0.85f, 0.35f);
                    pet.transform.localPosition = local;
                    AlignHeld(job, pet);
                    Carried[pet.GetInstanceID()] = new Carry(pet.transform, npc, local, visuals, visRot, body);
                    HoldCarried();
                }
                else pet.transform.rotation = job.Npc.transform.rotation;
            }
            catch (Exception e) { Module.Log.LogWarning("Held pose: " + e.Message); }
            return true;
        }

        /// <summary>
        /// Upright, lying across the worker's arms (head to the worker's left). The hold point is a skeleton bone, so
        /// "no rotation relative to it" is tilted/upside down; the pose is set relative to the worker instead.
        /// </summary>
        internal static void AlignHeld(NpcJob job, PetServiceLocator pet)
        {
            if (pet == null || pet.gameObject == null) return;
            pet.transform.localRotation = HeldRotation;   // parented to the worker (PickUp)
        }

        private static readonly Quaternion HeldRotation = Quaternion.Euler(0f, 270f, 0f);

        /// <summary>
        /// Carried animals (by instance ID): the animal's (invisible) root is held at the hold point, and the visible model,
        /// which the game puts on the worker's hold bone, is levelled when the game's pose tilts it (cats). Held every frame
        /// after animation; removed in SetDown.
        /// </summary>
        private sealed class Carry
        {
            public readonly Transform Pet, Npc;
            public readonly Vector3 Local;
            public readonly Transform? Visuals;
            public readonly Quaternion VisRot;   // the model's rotation on the animal before the pickup
            public readonly Renderer? Body;
            public readonly Transform? Pivot;    // mid-spine bone: the model is turned around it, so the body stays put
            public Vector3 Applied;              // the push added last frame, in the hold bone's space
            public Vector3 LastLocal;            // the model's local position as left last frame (else the game moved it)
            public readonly float Since = Time.time;
            public bool Fitted;
            public Vector3 Shift;                // worker space: x centres the body, y to hand height, z clears the chest

            public Carry(Transform pet, Transform npc, Vector3 local, Transform? visuals, Quaternion visRot, Renderer? body)
            {
                Pet = pet; Npc = npc; Local = local; Visuals = visuals; VisRot = visRot; Body = body;
                Pivot = MiddleBone(body);
            }
        }

        private const float FitAfter = 1f;       // seconds after the pickup: the game's tween and the arms' pose have settled
        private const float CarryHeight = 1.26f;   // the body's middle above the worker's feet (m)
        private const float ChestFront = 0.15f;  // the worker's chest, in front of its centre (m)
        private const float Fur = 0.04f;         // skin and fur beyond the bones (m)
        private const float BoneReach = 0.8f;    // bones further than this from the skeleton's middle are helpers (m)

        private static readonly Dictionary<int, Carry> Carried = new();

        internal static void HoldCarried()
        {
            if (Carried.Count == 0) return;
            List<int>? gone = null;
            foreach (var kv in Carried)
            {
                var c = kv.Value;
                var pet = c.Pet;
                if (pet == null || c.Npc == null || pet.parent == null || pet.parent.Pointer != c.Npc.Pointer) { (gone ??= new List<int>()).Add(kv.Key); continue; }
                pet.localRotation = HeldRotation;
                pet.localPosition = c.Local;
                var vis = c.Visuals;
                if (vis == null) continue;
                // Last frame's push comes off first (unless the game has moved the model since), so it never adds up.
                if (c.Applied != Vector3.zero && vis.localPosition == c.LastLocal) vis.localPosition -= c.Applied;
                c.Applied = Vector3.zero;
                // Upright, lying across the worker's arms (the animal's root pose), turned around the middle of the body so
                // the body stays where the game put it.
                var target = pet.rotation * c.VisRot;
                var pivot = c.Pivot != null ? c.Pivot.position : vis.position;
                var q = target * Quaternion.Inverse(vis.rotation);
                vis.rotation = target;
                vis.position = pivot + q * (vis.position - pivot);
                // Fitted once, when the pickup has settled (the game's tween and the arms' pose). Not every frame: reading
                // ~200 bones through IL2CPP each frame costs visible frame spikes.
                if (!c.Fitted && Time.time - c.Since >= FitAfter) Fit(c);
                if (c.Shift != Vector3.zero && vis.parent != null)
                {
                    c.Applied = vis.parent.InverseTransformVector(c.Npc.TransformVector(c.Shift));
                    vis.localPosition += c.Applied;
                }
                c.LastLocal = vis.localPosition;
            }
            if (gone != null) foreach (var id in gone) Carried.Remove(id);
        }

        /// <summary>
        /// Once, after the pickup has settled: the body (its bones plus fur, helper bones far from the skeleton's middle
        /// skipped) is centred on the worker's midline, its middle just below the hands and its near side clear of the chest.
        /// </summary>
        private static void Fit(Carry c)
        {
            c.Fitted = true;
            var bones = c.Body?.TryCast<SkinnedMeshRenderer>()?.bones;   // a fresh copy per call: read once
            if (bones == null || bones.Length == 0) return;
            var points = new List<Vector3>(bones.Length);
            var sum = Vector3.zero;
            foreach (var t in bones) if (t != null) { var p = t.position; points.Add(p); sum += p; }
            if (points.Count == 0) return;
            var mid = sum / points.Count;
            Vector3 min = new(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            foreach (var p in points)
            {
                if ((p - mid).sqrMagnitude > BoneReach * BoneReach) continue;
                var l = c.Npc.InverseTransformPoint(p);
                min = Vector3.Min(min, l); max = Vector3.Max(max, l);
            }
            if (min.x == float.MaxValue) return;
            var centre = (min + max) * 0.5f;
            // One height for every animal, in the worker's own space. Not by the hands: the game's carry arm pose differs per
            // animal (hands ~1.06 m for dogs, ~1.21 m for cats), which put dogs lower than cats.
            c.Shift = new Vector3(-centre.x, CarryHeight - centre.y, Mathf.Max(0f, ChestFront - (min.z - Fur)));
        }

        /// <summary>The skinned body's spine bone nearest the middle of all its bones (mid-body).</summary>
        private static Transform? MiddleBone(Renderer? body)
        {
            var bones = body?.TryCast<SkinnedMeshRenderer>()?.bones;
            if (bones == null || bones.Length == 0) return null;
            var sum = Vector3.zero; var n = 0;
            foreach (var t in bones) if (t != null) { sum += t.position; n++; }
            if (n == 0) return null;
            var mid = sum / n;
            // Spine bones only (legs, tail and face pull the bones' middle off the body line).
            Transform? best = null; var bestD = float.MaxValue;
            foreach (var t in bones)
            {
                if (t == null || !t.name.ToLowerInvariant().Contains("spine")) continue;
                var d = (t.position - mid).sqrMagnitude;
                if (d < bestD) { bestD = d; best = t; }
            }
            return best;   // null: no spine bones, levelled around the model origin
        }

        /// <summary>Pauses (or resumes) the animal's own AI and pathfinding while it is carried.</summary>
        private static void FreezePet(PetServiceLocator pet, bool freeze)
        {
            try
            {
                // Without the action block the animal keeps animating (moving) in the worker's arms.
                var ai = pet.GetComponentInChildren<AICore>(true);
                var path = pet.GetComponentInChildren<PathfindingService>(true);
                if (freeze)
                {
                    ai?.ApplyTemporaryActionBlock(false);
                    // The block stops new actions only; an action already running (sniffing, grooming...) would keep
                    // animating in the worker's arms.
                    var ac = ai?.ActionController;
                    if (ac != null && ac.ActionState != AIActionState.Nothing) ac.InstantlyFinishAnyCurrentAction();
                    path?.DisablePathfinding();
                }
                else
                {
                    ai?.LiftTemporaryActionBlock();
                    path?.EnablePathfinding();
                }
            }
            catch (Exception e) { Module.Log.LogWarning("Pausing the animal: " + e.Message); }
        }

        /// <summary>Puts a carried animal down (hand emptied, HoldInfo.ServerOnDroppedItem).</summary>
        internal static void SetDown(NpcJob job, PetServiceLocator pet)
        {
            try
            {
                var inHand = job.Hand?._itemInHand;
                if (job.Hand != null && inHand != null && inHand.Pointer == pet.Pointer) job.Hand.ServerEmptyHand();
                var hold = Parts(pet).Hold;
                if (hold != null && hold._holder != null) hold.ServerOnDroppedItem();
                try { hold?.HolderDroppedItem(job.Npc); } catch { }   // client half: character controller back on
                try { hold?.EnablePhysics(); } catch { }
                FreezePet(pet, false);
                Carried.Remove(pet.GetInstanceID());
                // Off the worker's hold point again, upright (it was parented there by PickUp).
                if (pet.transform.parent != null && pet.transform.IsChildOf(job.Npc.transform)) pet.transform.SetParent(null, true);
                var e = pet.transform.eulerAngles;
                pet.transform.rotation = Quaternion.Euler(0f, e.y, 0f);
            }
            catch (Exception e) { Module.Log.LogWarning("Putting the animal down failed: " + e.Message); }
        }
    }
}
