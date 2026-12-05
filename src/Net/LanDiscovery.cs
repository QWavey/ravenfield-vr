using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>A game heard on the local network (<see cref="LanDiscovery"/>).</summary>
    internal sealed class LanGame
    {
        public string Address;
        public string Name, Map, Mode, Version;
        public int Players, MaxPlayers, Port;
        public float SeenAt;
    }

    /// <summary>
    /// Games on the local network, found without typing an address (the user, 2026-11-14: "Local then will show LAN or Splitscreen"). A host
    /// over UDP (not over Steam) says so once a second by a broadcast on <see cref="BeaconPort"/>, to this PC too (a second game on the same
    /// PC hears it); the LAN page listens while it is open and lists what it heard in the last 4 seconds. Joining is the address join.
    /// </summary>
    internal static class LanDiscovery
    {
        public const int BeaconPort = 7134;
        private const string Tag = "RFVRLAN1";

        private static UdpClient _sender, _listener;
        private static float _nextBeacon;
        private static readonly Dictionary<string, LanGame> Heard = new Dictionary<string, LanGame>();
        private static float _bindRetryAt;
        private static List<LanGame> _games;
        private static float _gamesAt = -10f;

        /// <summary>A beacon's text held to 40 characters (one large datagram filled the list).</summary>
        private static string Cut(string s) => s == null ? "" : s.Length > 40 ? s.Substring(0, 40) : s;

        /// <summary>The LAN page is open: listen for hosts (set by the page each frame it shows; off after 2 s without).</summary>
        public static void Listen() => _listenUntil = Time.unscaledTime + 2f;
        private static float _listenUntil;

        /// <summary>The port this PC's LAN game is hosted on (set by <see cref="Multiplayer.HostLan"/>).</summary>
        public static int HostPort;

        public static List<LanGame> Games
        {
            get
            {
                // (Made again four times a second at most: the panels read it every frame, a new sorted list each; LAN scout, 2026-11-25.
                // A new list each time it is made, so a reader holding the last one is not changed under it.)
                if (_games != null && Time.unscaledTime - _gamesAt < 0.25f)
                {
                    return _games;
                }
                var list = new List<LanGame>();
                foreach (LanGame g in Heard.Values)
                {
                    if (Time.unscaledTime - g.SeenAt < 4f)
                    {
                        list.Add(g);
                    }
                }
                list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
                _games = list;
                _gamesAt = Time.unscaledTime;
                return list;
            }
        }

        public static void Update()
        {
            // (Each on its own: a beacon that could not go out (the Wi-Fi gone) stopped the listening too, every frame; LAN scout, 2026-11-25.)
            try
            {
                Announce();
            }
            catch (Exception e)
            {
                Log.WarnOnce("lan-send", "LAN discovery, telling this game: " + e.Message);
            }
            try
            {
                Hear();
            }
            catch (Exception e)
            {
                Log.WarnOnce("lan", "LAN discovery: " + e.Message);
            }
        }

        private static void Announce()
        {
            if (!(Multiplayer.Hosting && !Multiplayer.OverSteam && HostPort > 0))
            {
                if (_sender != null)
                {
                    // (Hosting over: the broadcast socket let go; it stayed bound until the game closed; net scout, 2026-12-01.)
                    try
                    {
                        _sender.Close();
                    }
                    catch (System.Exception)
                    {
                    }
                    _sender = null;
                }
                return;
            }
            if (Time.unscaledTime < _nextBeacon)
            {
                return;
            }
            _nextBeacon = Time.unscaledTime + 1f;
            if (_sender == null)
            {
                _sender = new UdpClient { EnableBroadcast = true };
            }
            NetSession s = Multiplayer.Session;
            string text = string.Join("|", new[]
            {
                Tag, Clean(s.LocalInfo.Name + "'s game"), Clean(Multiplayer.Map), Clean(Multiplayer.Mode), s.PlayerCount.ToString(), s.MaxPlayers.ToString(),
                HostPort.ToString(), NetSession.ProtocolVersion.ToString(), PluginInfo.Version
            });
            byte[] data = Encoding.UTF8.GetBytes(text);
            // (Each on its own: a broadcast with no route (Wi-Fi, a VPN) threw, and the same PC's game never heard the host either; LAN scout.)
            try
            {
                _sender.Send(data, data.Length, new IPEndPoint(IPAddress.Broadcast, BeaconPort));
            }
            catch (SocketException e)
            {
                Core.Log.WarnOnce("lan-broadcast", "LAN: the broadcast could not go out (" + e.SocketErrorCode + "); games on this PC still hear it.");
            }
            _sender.Send(data, data.Length, new IPEndPoint(IPAddress.Loopback, BeaconPort)); // (a game on this PC hears it too)
        }

        private static string Clean(string s) => (s ?? "").Replace("|", "/");

        private static void Hear()
        {
            if (Time.unscaledTime > _listenUntil)
            {
                if (_listener != null)
                {
                    _listener.Close();
                    _listener = null;
                }
                return;
            }
            if (_listener == null)
            {
                if (Time.unscaledTime < _bindRetryAt)
                {
                    return;
                }
                var listener = new UdpClient();
                try
                {
                    listener.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                    listener.Client.Bind(new IPEndPoint(IPAddress.Any, BeaconPort));
                }
                catch (Exception)
                {
                    // (Kept unbound before, the page heard nothing for its whole visit: tried again in 2 s; LAN scout.)
                    listener.Close();
                    _bindRetryAt = Time.unscaledTime + 2f;
                    throw;
                }
                _listener = listener;
            }
            for (int i = 0; i < 32 && _listener.Client.Poll(0, SelectMode.SelectRead); i++) // (Poll, not Available: an empty beacon stalled the list; wave 39)
            {
                var from = new IPEndPoint(IPAddress.Any, 0);
                byte[] data = _listener.Receive(ref from);
                string[] f = Encoding.UTF8.GetString(data).Split('|');
                if (f.Length < 9 || f[0] != Tag || !int.TryParse(f[6], out int port) || port < 1 || port > 65535)
                {
                    continue; // (and a port no game is on: an unjoinable entry)
                }
                string address = (IPAddress.IsLoopback(from.Address) ? "127.0.0.1" : from.Address.ToString()) + ":" + port;
                if (!Heard.TryGetValue(address, out LanGame g))
                {
                    if (Heard.Count >= 64)
                    {
                        Prune();
                        if (Heard.Count >= 64)
                        {
                            continue; // (a flood of beacons on new ports: the list grew without end, read whole every quarter second; LAN scout)
                        }
                    }
                    g = new LanGame { Address = address };
                    Heard[address] = g;
                }
                g.Name = Cut(f[1]);
                g.Map = Cut(f[2]);
                g.Mode = Cut(f[3]);
                int.TryParse(f[4], out g.Players);
                int.TryParse(f[5], out g.MaxPlayers);
                g.Port = port;
                g.Version = f[8];
                g.SeenAt = Time.unscaledTime;
            }
        }

        private static readonly List<string> Stale = new List<string>();

        /// <summary>Forgets games not heard for 4 s (the list hides them already).</summary>
        private static void Prune()
        {
            Stale.Clear();
            foreach (KeyValuePair<string, LanGame> kv in Heard)
            {
                if (Time.unscaledTime - kv.Value.SeenAt >= 4f)
                {
                    Stale.Add(kv.Key);
                }
            }
            foreach (string k in Stale)
            {
                Heard.Remove(k);
            }
        }

        public static void Shutdown()
        {
            _sender?.Close();
            _sender = null;
            _listener?.Close();
            _listener = null;
            Heard.Clear();
            _games = null;
        }
    }
}
