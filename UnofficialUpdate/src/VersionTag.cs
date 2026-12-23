using HarmonyLib;

namespace UnofficialUpdate
{
    /// <summary>
    /// Marks the game's version string: "1.4.4 - Full" becomes "1.4.4 - Full-UnofficialUpdate_byDawidGGs".
    ///
    /// Game internals (GameAssembly disassembly): BuildInfo.versionFull (built from Application.version, cached in _cachedFull)
    /// is read by VersionLogger (the log line), SteamLobby.OnLobbyCreated / OnLobbyEntered (lobby "Version", compared with
    /// BuildInfo.IsVersionTheSame) and SaveDataPanelsController.CanBeLoaded, which parses it with SaveDataVersion: split on
    /// " - " / '-', then on '.', int.TryParse each number, the rest is Addition. The suffix therefore goes at the very end, so
    /// the numbers - and with them which saves can be loaded - stay exactly the game's.
    /// </summary>
    [HarmonyPatch(typeof(BuildInfo), nameof(BuildInfo.versionFull), MethodType.Getter)]
    internal static class VersionTag
    {
        internal const string Suffix = "-UnofficialUpdate_byDawidGGs";

        private static void Postfix(ref string __result)
        {
            if (__result != null && !__result.EndsWith(Suffix)) __result += Suffix;
        }
    }
}
