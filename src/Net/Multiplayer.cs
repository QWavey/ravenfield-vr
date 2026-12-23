using System;
using System.Collections.Generic;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// Multiplayer as the player sees it (the user, 2026-11-09: "players can just easily join over steam or see lobbys over the
    /// program (which pulls data from steam) and join to lobbys directly like raven m does"): a game hosted over Steam (public or
    /// for friends) or on the LAN, Steam's list of open games, one joined from the list, by a friend's invitation or by an address.
    /// One session at a time; <see cref="Update"/> pumps it each frame. What is played over it is the game layer's
    /// (<see cref="Session"/>'s messages from kind 16 on).
    /// </summary>
    internal static class Multiplayer
    {
        public const int DefaultPort = 7133;

        private static INetTransport _transport;
        private static SteamLobbies _lobbies;
        private static float _nextDescribe;
        private static bool _busy, _listening;
        private static float _busySince, _listSince, _refusedAt = -100f;
        private static string _refusedName;
        private const float SteamAnswerWait = 25f;
        private static int _request;
        private static float _nextListenTry;

        public static NetSession Session { get; private set; }

        /// <summary>The line the panel shows: what is going on, or why the last try did not work.</summary>
        public static string Status { get; private set; } = "Not in a game.";

        /// <summary>Steam's list of open games as last fetched (null before the first), and the line under it.</summary>
        public static List<LobbyInfo> Lobbies { get; private set; }
        public static string ListStatus { get; private set; } = "";
        public static bool Listing { get; private set; }

        /// <summary>Raised on every change the panel shows (players, state, the list).</summary>
        public static event Action Changed;

        /// <summary>A session began (hosted or joined and welcomed) or ended: the game layer puts its handlers on or takes them off.</summary>
        public static event Action<NetSession> Started, Ended;

        public static bool Active => Session != null && Session.State != NetState.Closed;
        public static bool Hosting => Active && Session.IsHost;
        public static bool OverSteam => _transport is SteamTransport;

        /// <summary>Hosting a game on a UDP port (LAN, or the splitscreen's copies of the game on this PC).</summary>
        public static bool LanHosting => Hosting && _transport is UdpTransport;

        /// <summary>A line on the multiplayer pages' status (the splitscreen's notices).</summary>
        internal static void Notice(string status) => Say(status);
        public static bool Busy => _busy;

        /// <summary>This PC's game version, as the players compare it.</summary>
        public static int GameBuild
        {
            get
            {
                try
                {
                    return GameManager.instance != null ? NetGameBuild.Of(GameManager.instance.buildNumber, UnityEngine.Application.buildGUID) : 0;
                }
                catch (Exception)
                {
                    return 0;
                }
            }
        }

        private static SteamLobbies Steam
        {
            get
            {
                if (_lobbies == null && SteamLobbies.Available)
                {
                    _lobbies = new SteamLobbies();
                    // A friend's invitation or "Join game" in Steam's overlay: joined at once, whatever was going on.
                    _lobbies.JoinRequested += lobby => JoinLobby(lobby);
                    _lobbies.Invited += OnInvited;
                    _lobbies.OwnerLeft += () =>
                    {
                        if (Active && !Hosting)
                        {
                            End("The host left.");
                        }
                    };
                }
                return _lobbies;
            }
        }

        /// <summary>Called once the game's Steam is up: invitations taken from then on, also with the panel never opened.</summary>
        public static void ListenForInvitations()
        {
            _ = Steam;
        }

        private static NetPlayerInfo OwnInfo() => new NetPlayerInfo
        {
            // Splitscreen players at one PC share one Steam name: "(Player N)" after it tells them apart (the user, 2026-11-14: "we just
            // have my steam name twice or 4 times").
            Name = SteamLobbies.OwnName + (Local.SplitGames.IsClient ? $" (Player {Local.SplitGames.ClientIndex + 1})"
                                           : Local.Splitscreen.On && Local.Splitscreen.FullGames ? " (Player 1)" : ""),
            GameBuild = GameBuild,
            ModVersion = PluginInfo.Version,
            Vr = VRManager.Active,
            SteamId = SteamLobbies.Available ? Steamworks.SteamUser.GetSteamID().m_SteamID : 0
        };

        private static void Say(string status)
        {
            Status = status;
            Log.Info("Multiplayer: " + status);
            Changed?.Invoke();
        }

        private static void Begin(NetSession session, INetTransport transport)
        {
            Session = session;
            _transport = transport;
            session.Joined += p =>
            {
                Say($"{p.Info.Name} joined{(p.Info.Vr ? " (VR)" : "")}.");
                _nextDescribe = 0f;
            };
            session.Refused += (info, why) =>
            {
                string who = info != null && !string.IsNullOrEmpty(info.Name) ? info.Name : "A player";
                if (who == _refusedName && Time.unscaledTime - _refusedAt < 30f)
                {
                    return; // (his hello comes every 2 s: said once, not every time)
                }
                _refusedName = who;
                _refusedAt = Time.unscaledTime;
                Say($"{who} could not join: {why}.");
                UI.UISystem.Instance?.Notice?.Show($"{who} could not join: {why}.", 8f);
            };
            session.Left += p =>
            {
                Say($"{p.Info.Name} left.");
                _nextDescribe = 0f;
            };
            session.Closed += reason =>
            {
                if (ReferenceEquals(Session, session))
                {
                    End(reason == "left" ? "Not in a game." : reason == "the host ended the game" ? "The host ended the game." : "The game ended: " + reason + ".");
                    // The line to the host lost (not a kick, not his game closed): joined again by itself, three tries 4 s apart. A
                    // dropout of a few seconds ended the game for good, and the joined player had to find it again in the list.
                    if (!session.IsHost && reason != null && (reason.Contains("lost") || reason.Contains("timed out") || _rejoinTries > 0 && reason.Contains("no answer"))
                        && (_rejoinLobby != 0 || _rejoinAddress != null) && _rejoinTries < 3)
                    {
                        _rejoinTries++;
                        _rejoinAt = Time.unscaledTime + 4f;
                        Say($"The line to the host was lost: joining again in 4 s (try {_rejoinTries} of 3).");
                    }
                }
            };
            if (session.IsHost)
            {
                Started?.Invoke(session);
            }
            else
            {
                session.Connected += () =>
                {
                    _connectedAt = Time.unscaledTime; // (the tries start anew only once he has stayed in 30 s: see RejoinWhenDue)
                    Say($"In {HostName()}'s game.");
                    Started?.Invoke(session);
                };
            }
        }

        private static string HostName()
        {
            NetPlayer host = Session != null ? Session.Player(0) : null;
            return host != null && !string.IsNullOrEmpty(host.Info.Name) ? host.Info.Name : "the host";
        }

        private static void End(string status)
        {
            InvitedFriends.Clear();
            NetSession session = Session;
            Session = null;
            if (session != null)
            {
                try
                {
                    Ended?.Invoke(session);
                }
                catch (Exception e)
                {
                    Log.WarnOnce("mp-ended", "Multiplayer: the game layer's end threw: " + e);
                }
                if (session.State != NetState.Closed)
                {
                    try
                    {
                        session.Leave();
                    }
                    catch (Exception e)
                    {
                        // (Steam already gone, the game closing: the transport and the lobby are still let go below; Steam scout.)
                        Log.WarnOnce("mp-leave", "Multiplayer: leaving threw: " + e.Message);
                    }
                }
            }
            try
            {
                _transport?.Dispose();
            }
            catch (Exception e)
            {
                Log.WarnOnce("mp-dispose", "Multiplayer: closing the line threw: " + e.Message);
            }
            _transport = null;
            try
            {
                _lobbies?.Leave();
            }
            catch (Exception e)
            {
                Log.WarnOnce("mp-lobby-leave", "Multiplayer: leaving the lobby threw: " + e.Message);
            }
            _busy = false;
            _request++;
            HostLines = new string[0];
            if (status == "The host left." || status == "The host ended the game.")
            {
                UI.UISystem.Instance?.Notice?.Show(status, 6f);
            }
            Say(status);
        }

        /// <summary>A game hosted over Steam: a lobby the list shows (or only friends see), the players' messages relayed by Steam.</summary>
        /// <param name="friendsOnly">Only friends see the lobby and may join it.</param>
        /// <param name="maxPlayers">How many may be in the game, the host counted.</param>
        /// <param name="hidden">A lobby nobody sees or can find (the self-check's: made, read back and left again).</param>
        public static void HostSteam(bool friendsOnly, int maxPlayers = 8, bool hidden = false)
        {
            DropLookup();
            ForgetRejoin();
            if (_busy)
            {
                StillWaiting();
                return;
            }
            if (Steam == null)
            {
                Say("Steam is not running: host on the LAN, or start the game from Steam.");
                return;
            }
            End("Opening a lobby ...");
            _busy = true;
            _busySince = Time.unscaledTime;
            int request = ++_request;
            Steam.Create(maxPlayers, friendsOnly, (lobby, problem) =>
            {
                if (request != _request)
                {
                    // (Left or started something else while Steam was answering: this lobby is nobody's any more. Also with a LAN or
                    // address game begun meanwhile: kept, it stayed listed with no game behind it; Steam scout.)
                    _lobbies?.LeaveStale(lobby);
                    return;
                }
                _busy = false;
                if (lobby == 0)
                {
                    Say("No lobby: " + problem + ".");
                    return;
                }
                SteamTransport transport = null;
                try
                {
                    transport = new SteamTransport { Accept = id => _lobbies != null && _lobbies.IsMember(id) };
                    NetSession session = NetSession.Host(transport, OwnInfo());
                    session.MaxPlayers = maxPlayers;
                    Begin(session, transport);
                }
                catch (System.Exception e)
                {
                    // (Thrown into Steam's callback: the lobby stayed listed with no game behind it; panel scout.)
                    if (Session == null)
                    {
                        transport?.Dispose(); // (not yet the session's: End below closes it once Begin took it)
                    }
                    _lobbies?.LeaveStale(lobby);
                    End("Not hosted: " + e.Message); // (a throw after Begin left Session set on a dead session; review)
                    return;
                }
                _nextDescribe = 0f;
                Say(friendsOnly ? "Hosting for friends. Invite them, or they join from their friends list." : "Hosting: the game is in the list.");
            }, hidden);
        }

        /// <summary>A game hosted on a UDP port: for the LAN, a forwarded port, or two games on one PC.</summary>
        public static void HostLan(int port = DefaultPort, int maxPlayers = 8)
        {
            DropLookup();
            ForgetRejoin();
            if (_busy)
            {
                StillWaiting();
                return;
            }
            End("Not in a game.");
            try
            {
                var transport = new UdpTransport(port);
                NetSession session = NetSession.Host(transport, OwnInfo());
                session.MaxPlayers = maxPlayers;
                Begin(session, transport);
                LanDiscovery.HostPort = port; // (said on the local network: others find it on their LAN page)
                Say($"Hosting on port {port} (UDP). Others on this network see it under Local, LAN; others join by this PC's address.");
            }
            catch (Exception e)
            {
                Say($"Port {port} could not be opened: {e.Message}");
            }
        }

        /// <summary>One of Steam's lobbies joined, then its host's game.</summary>
        public static void JoinLobby(ulong lobby)
        {
            DropLookup();
            if (_busy)
            {
                StillWaiting();
                return;
            }
            if (Steam == null)
            {
                Say("Steam is not running.");
                return;
            }
            if (lobby != 0 && lobby == Lobby && Active)
            {
                Say("You are already in this game."); // (joined again, the game was left and joined anew, or lost if the join failed; scout)
                return;
            }
            End("Joining ...");
            OwnJoin();
            _rejoinLobby = lobby;
            _rejoinAddress = null;
            _busy = true;
            _busySince = Time.unscaledTime;
            int request = ++_request;
            Steam.Join(lobby, (host, problem) =>
            {
                if (request != _request)
                {
                    if (host != 0)
                    {
                        _lobbies?.LeaveStale(lobby); // (the lobby this late answer entered, not the one in use now: Current left a game joined since; flow scout)
                    }
                    return;
                }
                _busy = false;
                if (host == 0)
                {
                    Say("Not joined: " + (problem ?? "Steam did not say why") + ".");
                    if (_rejoinTries > 0 && _rejoinTries < 3 && _rejoinLobby == lobby)
                    {
                        _rejoinTries++;
                        _rejoinAt = Time.unscaledTime + 4f; // (a rejoin Steam refused for now: its next try)
                    }
                    return;
                }
                SteamTransport transport = null;
                try
                {
                    transport = new SteamTransport { Accept = id => _lobbies != null && _lobbies.IsMember(id) };
                    Begin(NetSession.Join(transport, host, OwnInfo()), transport);
                }
                catch (System.Exception e)
                {
                    if (Session == null)
                    {
                        transport?.Dispose();
                    }
                    _lobbies?.LeaveStale(lobby); // (panel scout)
                    End("Not joined: " + e.Message);
                    return;
                }
                Invitations.RemoveAll(i => i.Lobby == lobby); // (joined from the overlay, its invitation stayed in the list for a rejoin of a gone game; dropped once the join is under way; panel scout)
                Say("Joining the host ...");
            });
        }

        /// <summary>A game joined by its address ("192.168.1.20" or "host.name:7133").</summary>
        public static void JoinAddress(string address)
        {
            if (_busy)
            {
                StillWaiting();
                return;
            }
            if (_lookingUp != null)
            {
                DropLookup(); // (the newest address wins: a hung lookup refused every other one for as long as the resolver took; wave 59)
            }
            if (!_rejoining)
            {
                ForgetRejoin(); // (a join of his own: a rejoin still pending to the last game does not fire after it; flow scout)
            }
            string name = UdpTransport.NameToLookUp(address);
            if (name != null)
            {
                // (A name, not a number: looked up off the game's thread, the join carried on in Update when it is found. Looked up here, a slow
                // or dead resolver held the whole game until it gave up; wave 57.)
                _lookingUp = address;
                _lookupRejoin = _rejoining; // (a rejoin's lookup stays a rejoin when its answer comes: its tries were counted from 1 again; wave 58)
                int id;
                lock (LookupLock)
                {
                    id = ++_lookupId;
                }
                Say($"Looking up {name} ...");
                System.Threading.ThreadPool.QueueUserWorkItem(_ =>
                {
                    string found = UdpTransport.LookUp(name);
                    lock (LookupLock)
                    {
                        if (id == _lookupId) // (a dropped lookup's late answer took the slot of the current one's, which was then lost; wave 59)
                        {
                            _lookedUp = found;
                            _lookedUpFor = id;
                        }
                    }
                });
                return;
            }
            JoinFound(address, UdpTransport.Parse(address, DefaultPort));
        }

        /// <summary>A name being looked up to join (null: none), and what was found ("" for nothing; null: not back yet).</summary>
        private static string _lookingUp, _lookedUp;
        private static readonly object LookupLock = new object();
        /// <summary>The lookup asked last and the one an answer is for: an answer for another was dropped by a leave, a host or a join since.</summary>
        private static int _lookupId, _lookedUpFor;
        private static bool _lookupRejoin;

        /// <summary>No lookup waited for any more: its answer, when it comes, joins nothing (wave 58).</summary>
        private static void DropLookup()
        {
            lock (LookupLock)
            {
                _lookupId++;
                _lookedUp = null;
            }
            _lookingUp = null;
        }

        /// <summary>The join by address once its peer is known (0: not found).</summary>
        private static void JoinFound(string address, ulong host)
        {
            try
            {
                if (host == 0)
                {
                    // (Said at once: joined all the same, it read "Joining ..." and "no answer from the host" 15 s later.)
                    Say($"\"{address}\" is not an address this PC finds (a number like 192.168.1.20, or a name, with :port if it is not {DefaultPort}).");
                    return;
                }
                End("Not in a game."); // (only once the address is one: a typo ended the game everyone was in; wave 36)
                var transport = new UdpTransport(0);
                Begin(NetSession.Join(transport, host, OwnInfo()), transport);
                OwnJoin();
                _rejoinAddress = address;
                _rejoinLobby = 0;
                Say($"Joining {address} ...");
            }
            catch (Exception e)
            {
                Say($"\"{address}\" could not be joined: {e.Message}");
            }
        }

        // What this player joined last, to join it again by itself after a lost line (see Begin's Closed).
        private static ulong _rejoinLobby;
        private static string _rejoinAddress;
        private static int _rejoinTries;
        private static float _rejoinAt = -1f;

        private static void ForgetRejoin()
        {
            _rejoinLobby = 0;
            _rejoinAddress = null;
            _rejoinTries = 0;
            _rejoinAt = -1f;
        }

        private static float _connectedAt = -1f;
        private static bool _rejoining;

        /// <summary>A join the player made himself (not a rejoin): no tries left over from an earlier dropout.</summary>
        private static void OwnJoin()
        {
            if (!_rejoining)
            {
                _rejoinTries = 0;
                _rejoinAt = -1f;
            }
        }

        private static void RejoinWhenDue()
        {
            // (Reset only after 30 s in the game: reset at each connect, a line that dropped seconds after every join rejoined forever;
            // review, 2026-12-01.)
            if (_rejoinTries > 0 && _connectedAt >= 0f && Active && Session.State == NetState.Connected && Time.unscaledTime - _connectedAt > 30f)
            {
                _rejoinTries = 0;
            }
            if (_rejoinAt < 0f || Time.unscaledTime < _rejoinAt)
            {
                return;
            }
            _rejoinAt = -1f;
            if (Active || _busy)
            {
                return; // (in a game again by the player's own hand meanwhile)
            }
            ulong lobby = _rejoinLobby;
            string address = _rejoinAddress;
            _rejoining = true;
            try
            {
                if (lobby != 0)
                {
                    JoinLobby(lobby);
                }
                else if (address != null)
                {
                    JoinAddress(address);
                }
            }
            finally
            {
                _rejoining = false;
            }
        }

        public static void Leave()
        {
            string wasLookingUp = _lookingUp;
            DropLookup(); // (a name still being looked up: its answer joined it after he left; wave 58)
            ForgetRejoin(); // (left by the player: not joined again)
            if (wasLookingUp != null && Session == null && !_busy)
            {
                Say($"Not joining {wasLookingUp}."); // (the "Looking up" line stayed on as if it still went on; wave 59)
            }
            if (Session != null || _busy)
            {
                End("Not in a game.");
            }
        }

        /// <summary>Steam's list fetched again (the panel shows it when it arrives).</summary>
        public static void RefreshLobbies()
        {
            if (Listing)
            {
                return;
            }
            if (Steam == null)
            {
                ListStatus = "Steam is not running: no list. A LAN game is joined by its address.";
                Changed?.Invoke();
                return;
            }
            Listing = true;
            _listSince = Time.unscaledTime;
            ListStatus = "Asking Steam ...";
            Changed?.Invoke();
            Steam.List((list, problem) =>
            {
                if (!Listing)
                {
                    return; // (given up on already: Update's wait ran out)
                }
                Listing = false;
                if (list == null)
                {
                    ListStatus = "No list: " + problem + ".";
                }
                else
                {
                    Lobbies = list;
                    ListStatus = list.Count == 0 ? "No open game right now. Host one: it shows here for everyone." : $"{list.Count} open game(s).";
                }
                Changed?.Invoke();
            });
        }

        public static void InviteFriends() => _lobbies?.InviteFriends();

        /// <summary>An invitation a friend sent (Steam's own pop-up shows on the desktop only, never in the headset).</summary>
        internal sealed class Invitation
        {
            public ulong From, Lobby;
            public string Name;
            public float At;
        }

        /// <summary>The invitations not yet taken or turned down, the newest first (each kept 10 minutes).</summary>
        public static readonly List<Invitation> Invitations = new List<Invitation>();

        private static void OnInvited(ulong from, ulong lobby)
        {
            Invitations.RemoveAll(i => i.From == from || i.Lobby == lobby || Time.unscaledTime - i.At > 600f);
            string name = SteamLobbies.FriendName(from);
            Invitations.Insert(0, new Invitation { From = from, Lobby = lobby, Name = name, At = Time.unscaledTime });
            // (In the headset: the wrist/settings footer's Multiplayer opens the panel, its top row joins.)
            UI.UISystem.Instance?.Notice?.Show($"{name} invited you to a game. Open the VR settings, then Multiplayer: Join is at the top.", 20f); // (time to finish what is going on; the panel keeps it for ten minutes)
            Log.Info($"Multiplayer: invitation from {name} into lobby {lobby}.");
            Changed?.Invoke();
        }

        /// <summary>An invitation taken: its game joined.</summary>
        public static void AcceptInvitation(Invitation inv)
        {
            if (_busy)
            {
                StillWaiting(); // (kept for a press once the earlier call is answered: taken off first, it was lost to the busy refusal)
                return;
            }
            Invitations.Remove(inv);
            JoinLobby(inv.Lobby);
        }

        public static void DeclineInvitation(Invitation inv)
        {
            Invitations.Remove(inv);
            Changed?.Invoke();
        }

        /// <summary>The friends online, for the panel's invite list (empty without Steam).</summary>
        public static List<SteamLobbies.Friend> OnlineFriends()
        {
            try
            {
                return Steam?.OnlineFriends() ?? new List<SteamLobbies.Friend>();
            }
            catch (Exception e)
            {
                Log.WarnOnce("mp-friends", "Friends list not read: " + e.Message);
                return new List<SteamLobbies.Friend>();
            }
        }

        /// <summary>The friends invited in this game (the panel's buttons read "Invited").</summary>
        public static readonly HashSet<ulong> InvitedFriends = new HashSet<ulong>();

        /// <summary>One friend invited into this player's game, straight from the headset.</summary>
        public static void InviteFriend(ulong friend, string name)
        {
            bool sent = _lobbies != null && _lobbies.InviteFriend(friend);
            if (sent)
            {
                InvitedFriends.Add(friend);
            }
            Say(sent ? $"Invitation sent to {name}. It shows in their game and on their Steam." : $"The invitation to {name} could not be sent.");
        }

        /// <summary>What the host is choosing, as his game told it (for a player who joined: he follows, he does not choose).</summary>
        public static string[] HostLines { get; private set; } = new string[0];

        internal static void SetHostLines(string[] lines)
        {
            HostLines = lines ?? new string[0];
            Changed?.Invoke();
        }

        /// <summary>The Steam lobby this player is in (0: none), and a line of its data as Steam has it.</summary>
        public static ulong Lobby => _lobbies != null ? _lobbies.Current : 0;
        public static string LobbyData(string key) => _lobbies != null ? _lobbies.Get(key) : "";

        /// <summary>What the hosted game shows in Steam's list (the game layer names the map and mode; before a match: the menu).</summary>
        public static string Map = "", Mode = "";

        /// <summary>A joined player plays on the side against the host's (from the next match the host starts).</summary>
        public static bool OtherSide;
        public static bool InMatch;

        /// <summary>Once a frame, in the menu and in a match alike.</summary>
        public static void Update()
        {
            string found = null;
            int foundFor = 0;
            lock (LookupLock)
            {
                if (_lookedUp != null)
                {
                    found = _lookedUp;
                    foundFor = _lookedUpFor;
                    _lookedUp = null;
                }
            }
            if (found != null && _lookingUp != null && foundFor == _lookupId)
            {
                string address = _lookingUp;
                _lookingUp = null;
                bool wasRejoining = _rejoining;
                _rejoining = _lookupRejoin;
                try
                {
                    JoinFound(address, found.Length > 0 ? UdpTransport.Parse(address, DefaultPort, found) : 0);
                }
                finally
                {
                    _rejoining = wasRejoining;
                }
            }
            RejoinWhenDue();
            if (ReliableChannel.LastDeliverError != null)
            {
                Log.ExceptionOnce("net-deliver", ReliableChannel.LastDeliverError); // (a handler threw; the stream went on: see ReliableChannel.Deliver)
                ReliableChannel.LastDeliverError = null;
            }
            SteamStatus.Update(); // (friends see what the player is doing)
            LanDiscovery.Update(); // (a LAN host says so; the LAN page hears them)
            Local.SplitPlayers.Update(); // (the splitscreen's players, while it is on and a match runs)
            Local.SplitGames.Update(); // (or each player in a copy of the game of their own)
            if (!_listening && Time.unscaledTime >= _nextListenTry)
            {
                // (Steam comes up with the game's first scene: asked until it is there, then never again.)
                _nextListenTry = Time.unscaledTime + 2f;
                if (SteamLobbies.Available)
                {
                    _listening = true;
                    ListenForInvitations();
                }
            }
            // Steam never answering a lobby's making or joining (offline mid-call): the buttons came back only with a restart (every
            // click was ignored while busy, and no Leave is shown then). Given up after a while, and said (Steam scout, 2026-11-12).
            if (_busy && Session == null && Time.unscaledTime - _busySince > SteamAnswerWait)
            {
                _busy = false;
                _request++;
                try
                {
                    _lobbies?.Leave();
                }
                catch (Exception)
                {
                }
                Say("Steam did not answer. Try again.");
            }
            if (Listing && Time.unscaledTime - _listSince > SteamAnswerWait)
            {
                Listing = false;
                ListStatus = "Steam did not answer with the list. It is asked again shortly.";
                Changed?.Invoke();
            }
            NetSession session = Session;
            if (session == null)
            {
                return;
            }
            try
            {
                session.Update(Time.realtimeSinceStartupAsDouble);
                NetGame.Update();
            }
            catch (Exception e)
            {
                Log.WarnOnce("mp-update", "Multiplayer: the session's update threw: " + e);
            }
            if (Hosting && OverSteam && _lobbies != null && Time.unscaledTime >= _nextDescribe)
            {
                _nextDescribe = Time.unscaledTime + 5f;
                try
                {
                    _lobbies.Describe(session.LocalInfo.Name + "'s game", Map, Mode, session.PlayerCount, GameBuild, InMatch);
                }
                catch (Exception e)
                {
                    // (Steam gone while hosting: it threw into the game's update every 5 s; Steam scout.)
                    Log.WarnOnce("mp-describe", "Multiplayer: describing the lobby threw: " + e.Message);
                }
            }
        }

        /// <summary>The plugin is going (F6 reload, the game closing): the others are told, the lobby left.</summary>
        public static void Shutdown()
        {
            try
            {
                Leave();
            }
            finally
            {
                try
                {
                    _lobbies?.Dispose();
                }
                catch (Exception e)
                {
                    Log.WarnOnce("mp-lobbies-dispose", "Multiplayer: letting Steam's lobbies go threw: " + e.Message);
                }
                _lobbies = null;
                LanDiscovery.Shutdown(); // (its beacon's socket closed)
                // (Asked for again once Steam is there: after a VR setup that failed mid-game, a friend's invitation was ignored
                // until the panel was opened; Steam scout.)
                _listening = false;
            }
        }

        private static void StillWaiting()
        {
            Say("Still waiting for Steam's answer ...");
        }
    }
}
