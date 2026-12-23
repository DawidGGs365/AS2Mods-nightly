using Mirror;

namespace UnofficialUpdate.AutosaveTools
{
    /// <summary>
    /// Single player is a host (server + local client), so a guest is "client running, no server here".
    /// A guest only holds a copy of the host's world: writing it to a local save file would overwrite the guest's own save
    /// when the names match, so every save path stays out of the way while this is true.
    /// </summary>
    internal static class Multiplayer
    {
        internal static bool IsGuest
        {
            get
            {
                try { return NetworkClient.active && !NetworkServer.active; }
                catch { return false; }
            }
        }
    }
}
