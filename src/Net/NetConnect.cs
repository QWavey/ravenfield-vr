using System;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// The rich presence "connect" string a player in a lobby shows his Steam friends ("Join game" on him in their list): the lobby by
    /// its id. Pure: the offline net checks read it back.
    /// </summary>
    internal static class SteamConnect
    {
        internal const string Prefix = "+connect_lobby ";

        /// <summary>The lobby a connect string names (0: none, or not a lobby id).</summary>
        internal static ulong Lobby(string connect)
        {
            if (string.IsNullOrEmpty(connect))
            {
                return 0;
            }
            string key = Prefix.Trim();
            int at = connect.IndexOf(key, StringComparison.Ordinal);
            if (at < 0)
            {
                return 0;
            }
            string rest = connect.Substring(at + key.Length).Trim();
            int end = rest.IndexOf(' ');
            return ulong.TryParse(end >= 0 ? rest.Substring(0, end) : rest, out ulong id) ? id : 0;
        }
    }
}
