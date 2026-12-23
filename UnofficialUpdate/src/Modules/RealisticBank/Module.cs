using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using UnofficialUpdate.NativeModUI;

namespace UnofficialUpdate.RealisticBank
{
    /// <summary>Realistic Bank: the Bank tablet app, daily rent and loans.</summary>
    internal static class Module
    {
        /// <summary>Stable ID of this module (tablet app / Harmony instance).</summary>
        internal const string Id = "com.dawidggs.realbank";
        internal const string Name = "Realistic Bank";

        internal static ModLog Log => Plugin.SharedLog;
        internal static ConfigEntry<bool> Enabled = null!;
        internal static ConfigEntry<bool> RentEnabled = null!;

        /// <summary>Binds the settings into <paramref name="section"/>, registers the Bank tablet app and adds the Mods-tab rows.</summary>
        internal static void Init(BasePlugin host, ModPage page, string section)
        {
            Enabled = host.Config.Bind(section, "Enabled", true,
                "Turn the whole bank on or off: the tablet app, daily rent and loan installments. A running loan is paused while off, not lost.");
            RentEnabled = host.Config.Bind(section, "RentEnabled", true, "Charge rent every in-game day.");

            BankApp.Register();

            page.Toggle("Enable bank", Enabled)
                .Toggle("Charge daily rent", RentEnabled).EnabledWhen(Enabled, true)
                .Label(() => $"Charge daily rent ({Bank.Usd(Bank.DailyRent)})");
        }
    }
}
