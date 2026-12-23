using System;
using HarmonyLib;
using I2.Loc;

namespace UnofficialUpdate.RealisticBank
{
    // ---------------------------------------------------------------------------------------------
    // Day change.
    //   WorldTimeManager.PassTime:  Time >= 24  =>  Time -= 24; NetworkDays = Days + 1;
    //   Days is a Mirror SyncVar with hook SyncDay(prev, cur) whose whole body is OnDayPassed?.Invoke().
    //   WorldTimeManager.Initialize(save) ALSO sets NetworkDays (0 -> saved day), and on a host the hook
    //   fires => vanilla OnDayPassed fires once on every save load. We hook SyncDay itself, ignore it while
    //   Initialize runs, and require cur == prev + 1 and cur > LastProcessedDay (saved).
    // ---------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(WorldTimeManager))]
    internal static class TimePatches
    {
        private static bool _initializing;

        [HarmonyPrefix, HarmonyPatch(nameof(WorldTimeManager.Initialize))]
        private static void Initialize_Prefix() => _initializing = true;

        [HarmonyPostfix, HarmonyPatch(nameof(WorldTimeManager.Initialize))]
        private static void Initialize_Postfix(WorldTimeManager __instance)
        {
            _initializing = false;
            if (BankState.Current.LastProcessedDay < 0) BankState.Current.LastProcessedDay = __instance.Days;
        }

        [HarmonyPostfix, HarmonyPatch(nameof(WorldTimeManager.SyncDay))]
        private static void SyncDay_Postfix(int previousDay, int currentDay)
        {
            try
            {
                var s = BankState.Current;
                if (_initializing || currentDay != previousDay + 1 || currentDay <= s.LastProcessedDay)
                {
                    Module.Log.LogDebug($"SyncDay {previousDay}->{currentDay} ignored ({(_initializing ? "save load" : "not a new day")}, last processed {s.LastProcessedDay}).");
                    if (_initializing && s.LastProcessedDay < 0) s.LastProcessedDay = currentDay;
                    return;
                }
                Bank.OnNewDay(currentDay);
            }
            catch (Exception ex) { Module.Log.LogError($"Day processing failed: {ex}"); }
        }
    }

    // Ledger = real balance changes only, measured at the one place the balance is written:
    //   set_Network_currency is called by ServerChangeCurrencyByAmount (normal changes, only when the server is active),
    //   Initialize (save load: balance = saved value) and SetCurrencyValue (new game / reset / debug).
    // Load and set are not income or expenses, so they are excluded. Hooking the old ServerChangeCurrencyByAmount
    // prefix counted amounts the game then rejected (server not active yet during loading), and load-time charges
    // landed on the stale pre-load day, which was saved and grew on every load.
    // (HandleCurrencyUpdate can't be patched: its native code is shared with 7 other methods.)
    // Bank operations set Bank.CurrentCategory around their call; the setter runs synchronously inside it.
    [HarmonyPatch(typeof(CurrencyManager))]
    internal static class CurrencyPatch
    {
        private static int _suppress;

        [HarmonyPrefix, HarmonyPatch(nameof(CurrencyManager.Initialize))]
        private static void InitPre() => _suppress++;
        [HarmonyFinalizer, HarmonyPatch(nameof(CurrencyManager.Initialize))]
        private static void InitFin() => _suppress--;

        [HarmonyPrefix, HarmonyPatch(nameof(CurrencyManager.SetCurrencyValue))]
        private static void SetPre() => _suppress++;
        [HarmonyFinalizer, HarmonyPatch(nameof(CurrencyManager.SetCurrencyValue))]
        private static void SetFin() => _suppress--;

        [HarmonyPrefix, HarmonyPatch(nameof(CurrencyManager.Network_currency), MethodType.Setter)]
        private static void SetterPre(CurrencyManager __instance, out float __state) => __state = __instance.Network_currency;

        [HarmonyPostfix, HarmonyPatch(nameof(CurrencyManager.Network_currency), MethodType.Setter)]
        private static void SetterPost(CurrencyManager __instance, float __state)
        {
            if (_suppress > 0) return;
            try { Bank.Record(__instance.Network_currency - __state); }
            catch (Exception ex) { Module.Log.LogError($"Ledger: {ex.Message}"); }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Persistence inside the save file (BinaryFormatter => no new fields possible).
    //   PadlockManager.CollectData builds SaveData.UnlockedPadlocks (List<string>) from scratch on every save;
    //   PadlockManager.Initialize only calls UnlockedPadlocks.Contains(padlock.Guid). One extra entry is inert.
    // ---------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(PadlockManager))]
    internal static class SavePatches
    {
        [HarmonyPostfix, HarmonyPatch(nameof(PadlockManager.CollectData))]
        private static void CollectData_Postfix(SaveData __result)
        {
            try
            {
                if (__result == null) return;
                __result.UnlockedPadlocks ??= new Il2CppSystem.Collections.Generic.List<string>();
                var list = __result.UnlockedPadlocks;
                for (int i = list.Count - 1; i >= 0; i--)
                    if (list[i] != null && list[i].StartsWith(BankState.Prefix, StringComparison.Ordinal)) list.RemoveAt(i);
                list.Add(BankState.Current.Encode());
                Module.Log.LogDebug($"Bank state written to save: {BankState.Current}");
            }
            catch (Exception ex) { Module.Log.LogError($"Writing bank state to save failed: {ex}"); }
        }

        [HarmonyPrefix, HarmonyPatch(nameof(PadlockManager.Initialize))]
        private static void Initialize_Prefix(SaveData save)
        {
            try
            {
                BankState? found = null;
                var list = save?.UnlockedPadlocks;
                if (list != null)
                    for (int i = 0; i < list.Count; i++)
                        if (BankState.TryDecode(list[i], out var st)) { found = st; break; }

                BankState.Current = found ?? new BankState();
                Module.Log.LogDebug(found != null ? $"Bank state loaded from save: {found}" : "No bank state in this save - starting fresh.");
            }
            catch (Exception ex)
            {
                BankState.Current = new BankState();
                Module.Log.LogError($"Reading bank state failed, starting fresh: {ex}");
            }
        }
    }

}

namespace UnofficialUpdate.RealisticBank
{
    // ---------------------------------------------------------------------------------------------
    // Worker wages (ledger only): WorkerList.SpawnWorkerIfGotEnoughMoney pays the day's wage when a worker comes in;
    // the money change inside it is labelled "worker wages" in the 7-day summary.
    // ---------------------------------------------------------------------------------------------
    [HarmonyPatch(typeof(WorkerList))]
    internal static class WagePatches
    {

        [HarmonyPrefix, HarmonyPatch(nameof(WorkerList.SpawnWorkerIfGotEnoughMoney))]
        private static void Spawn_Prefix() => Bank.CurrentCategory ??= MoneyCategory.Wages;

        [HarmonyPostfix, HarmonyPatch(nameof(WorkerList.SpawnWorkerIfGotEnoughMoney))]
        private static void Spawn_Postfix() { if (Bank.CurrentCategory == MoneyCategory.Wages) Bank.CurrentCategory = null; }
    }
}
