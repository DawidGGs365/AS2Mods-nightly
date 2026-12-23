using BepInEx.Configuration;
using BepInEx.Logging;

namespace UnofficialUpdate
{
    /// <summary>The plugin's log: writes only while "Verbose logging" is on.</summary>
    internal sealed class ModLog
    {
        private readonly ManualLogSource _source;
        private readonly ConfigEntry<bool> _verbose;

        internal ModLog(ManualLogSource source, ConfigEntry<bool> verbose)
        {
            _source = source;
            _verbose = verbose;
        }

        internal void LogDebug(object data) { if (_verbose.Value) _source.LogInfo(data); }   // Info: BepInEx's disk log drops Debug by default
        internal void LogInfo(object data) { if (_verbose.Value) _source.LogInfo(data); }
        internal void LogWarning(object data) { if (_verbose.Value) _source.LogWarning(data); }
        internal void LogError(object data) { if (_verbose.Value) _source.LogError(data); }
    }
}
