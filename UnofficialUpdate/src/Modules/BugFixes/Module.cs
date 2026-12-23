using System;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;

namespace UnofficialUpdate.BugFixes
{
    /// <summary>
    /// Fixes for the base game (and the libraries it ships): the grass streaming fix and the nosework preview
    /// (a dog's nosework level while you look at it with a nosework tool, see <see cref="NoseworkPreview"/>).
    /// Always on: no settings.
    /// </summary>
    internal static class Module
    {
        internal static ModLog Log => Plugin.SharedLog;

        internal static void Init(BasePlugin host)
        {
            try { GrassStreamingFix.Apply(); }
            catch (Exception e) { Log.LogError("Grass streaming fix failed: " + e); }

            try { host.AddComponent<NoseworkPreview>(); }
            catch (Exception e) { Log.LogError("Nosework preview failed to start: " + e); }
        }
    }
}
