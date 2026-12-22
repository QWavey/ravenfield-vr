using System;
using System.Collections.Generic;
using System.Linq;
using RavenfieldVR.Net;
using RavenfieldVR.Local;
using RavenfieldVR.Core;
using RavenfieldVR.Rig;
using UnityEngine;
using UnityEngine.UI;

namespace RavenfieldVR.UI
{
    /// <summary>
    /// The multiplayer panel (opened from the VR settings' footer): host a game (Steam, public or for friends; LAN), Steam's list
    /// of open games with a Join on each, a LAN game joined by its address (typed on the panel's own keys), and, in a game, who is
    /// in it with his ping, the invitation of friends and the way out.
    /// </summary>
    internal sealed class MultiplayerPanel : ModPanel
    {
        private const int LobbiesPerPage = 6;
        private static readonly string[] Keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "0", ".", ":" };

        private string _address = "";
        private bool _typing;
        private int _kickArmed = -1;
        private float _kickArmedAt;
        /// <summary>The player the Kick was armed for: a newcomer given his number within the 4 s is not "Sure?" (panel scout).</summary>
        private NetPlayer _kickArmedFor;
        private float _nextListLook;
        private int _page;
        /// <summary>The page outside a game: 0 the choice, 1 Local (LAN, splitscreen), 2 Online (Steam, IP).</summary>
        private int _choice;

        protected override float CanvasWidth => 1000f;
        protected override float WorldWidth => 1.0f;
        protected override float RefreshSeconds => 1f; // (pings, players coming and going)

        public MultiplayerPanel(VRRig rig, Camera eventCamera) : base(rig, eventCamera, "RavenfieldVR Multiplayer")
        {
            _onChanged = () => Changed = true;
            Multiplayer.Changed += _onChanged;
        }

        /// <summary>The session's "changed" as this panel hears it: taken off again with the panel (every panel made anew, F6's
        /// reload, left another one listening for good; scout, 2026-11-11).</summary>
        private readonly System.Action _onChanged;

        public override void Dispose()
        {
            Multiplayer.Changed -= _onChanged;
            base.Dispose();
        }

        /// <summary>A joined player outside a match follows the host: his panel stays (its Close only made it jump back).</summary>
        internal static bool Following => Multiplayer.Active && !Multiplayer.Hosting && !RavenfieldVR.Util.GameContext.InGame
                                          && UnityEngine.SceneManagement.SceneManager.GetActiveScene().buildIndex <= 1;

        protected override bool HasClose => !Following;

        protected override int Shown()
        {
            // (Pings to the nearest 10 ms: a ping moving by a millisecond is no reason to build the panel again.)
            int shown = (Multiplayer.Active ? 1 : 0) | (Following ? 2 : 0) | _choice << 3;
            if (!Multiplayer.Active && _choice == 1)
            {
                LanDiscovery.Listen(); // (the LAN page hears the hosts on this network while it shows)
                foreach (LanGame g in LanDiscovery.Games)
                {
                    // (The map, mode and name too: a LAN game that changed its map kept its old label until its player count moved; wave 55)
                    shown = shown * 31 + g.Address.GetHashCode() + g.Players * 7 + (g.Map ?? "").GetHashCode() * 3 + (g.Mode ?? "").GetHashCode() * 5 + (g.Name ?? "").GetHashCode();
                }
                shown = shown * 31 + Splitscreen.Players * 3 + (int)Splitscreen.Layout + (Splitscreen.FullGames ? 1000 : 0);
            }
            if (!Multiplayer.Active)
            {
                // The open games asked for again every 15 s while the panel shows them (a game closed since kept its Join until
                // Refresh), and the list's own state in what is shown, so it is built again when it changes (panel scout, 2026-11-11).
                // (Only on the Online page, which shows them: asked every 15 s on the choice and Local pages too; panel scout.)
                if (_choice == 2 && SteamLobbies.Available && !Multiplayer.Listing && Time.unscaledTime >= _nextListLook)
                {
                    _nextListLook = Time.unscaledTime + 15f;
                    Multiplayer.RefreshLobbies();
                }
                List<LobbyInfo> lobbies = Multiplayer.Lobbies;
                shown = shown * 31 + (lobbies != null ? lobbies.Count * 7 + lobbies.Sum(l => (int)(l.Id & 0x7fffffff) + l.Players) : 0) + (Multiplayer.ListStatus ?? "").GetHashCode();
            }
            // The invitations as they are (one ten minutes old let go: it kept its Join until something else changed), and while the friends
            // show, who is online, read every 5 s (a friend coming online did not show until another change; panel scout, 2026-12-02).
            Multiplayer.Invitations.RemoveAll(i => Time.unscaledTime - i.At > 600f);
            foreach (Multiplayer.Invitation inv in Multiplayer.Invitations)
            {
                shown = shown * 31 + (int)(inv.Lobby & 0x7fffffff);
            }
            if (Multiplayer.Active && Multiplayer.OverSteam)
            {
                if (Time.unscaledTime >= _nextFriendLook)
                {
                    _nextFriendLook = Time.unscaledTime + 5f;
                    _friendsShown = 0;
                    foreach (SteamLobbies.Friend f in Multiplayer.OnlineFriends())
                    {
                        _friendsShown = _friendsShown * 31 + (int)(f.Id & 0x7fffffff) + (f.InRavenfield ? 1 : 0);
                    }
                }
                shown = shown * 31 + _friendsShown;
            }
            if (Multiplayer.Active)
            {
                foreach (NetPlayer p in Multiplayer.Session.Players)
                {
                    shown = shown * 31 + p.Id * 7 + (p.Ping >= 0 ? (int)(p.Ping * 100) : -1);
                }
                shown = shown * 31 + (int)Multiplayer.Session.State;
                shown = shown * 31 + (_kickArmed >= 0 && Time.unscaledTime - _kickArmedAt < 4f ? _kickArmed + 1 : 0); // ("Sure?" back to "Kick" after 4 s)
                foreach (string line in Multiplayer.HostLines)
                {
                    shown = shown * 31 + line.GetHashCode();
                }
                if (NetMods.HostCount > 0)
                {
                    shown = shown * 31 + NetMods.Missing(out int off) * 5 + off * 3 + (NetMods.Asked ? 1 : 0) + NetMods.HostCount * 7;
                }
            }
            return shown;
        }

        public override void Open()
        {
            base.Open();
            if (!Multiplayer.Active && Multiplayer.Lobbies == null)
            {
                Multiplayer.RefreshLobbies();
            }
        }

        protected override void Build()
        {
            Title("Multiplayer", Multiplayer.Status);
            InvitationRows();
            if (Multiplayer.Active)
            {
                InGame();
                return;
            }
            // Two ways first (the user, 2026-11-14: "when the player selects multiplayer just 2 optios, local or over the internet"):
            // Local is this network (LAN) or this PC (splitscreen), Online is Steam or an address.
            if (_choice == 0)
            {
                Section("How do you want to play?");
                ActionRow("Local: on this network (LAN), or at this PC (splitscreen).", "Local", () => { _choice = 1; Rebuild(); });
                ActionRow("Online: over Steam (friends, open games), or by an IP address.", "Online", () => { _choice = 2; _nextListLook = 0f; Rebuild(); });
                return;
            }
            ActionRow(_choice == 1 ? "Local play" : "Online play", "Back", () => { _choice = 0; Rebuild(); });
            if (_choice == 1)
            {
                Lan();
                SplitscreenRows();
            }
            else
            {
                Host();
                Lobbies();
                Address();
            }
        }

        private void Lan()
        {
            Section("LAN: this network");
            ActionRow("Host a game here: others on this network see it in their list.", "Host", () => Multiplayer.HostLan());
            List<LanGame> games = LanDiscovery.Games;
            if (games.Count == 0)
            {
                Label("No games on this network yet.", 19, FontStyle.Italic, UiKit.MutedText);
            }
            foreach (LanGame g in games)
            {
                string what = string.IsNullOrEmpty(g.Map) ? "in the menu" : g.Map + (string.IsNullOrEmpty(g.Mode) ? "" : ", " + g.Mode);
                string line = Cut($"{Cut(g.Name, 28)}   {g.Players}/{g.MaxPlayers}   {what}", 70);
                if (g.Version != PluginInfo.Version)
                {
                    Label(line, 22);
                    Label($"   Cannot join: it runs Ravenfield VR {g.Version}, this PC {PluginInfo.Version}.", 19, FontStyle.Italic, UiKit.MutedText);
                    continue;
                }
                string address = g.Address;
                ActionRow(line, "Join", () => Multiplayer.JoinAddress(address), null, null, 150f);
            }
        }

        private void SplitscreenRows()
        {
            Section("Splitscreen: this PC");
            ActionRow($"Players: {Splitscreen.Players} (you and {Splitscreen.Players - 1} more, on controllers or a second keyboard and mouse).", "More",
                      () => { Splitscreen.Players = Splitscreen.Players >= 4 ? 2 : Splitscreen.Players + 1; Rebuild(); });
            ActionRow($"Screen: {Splitscreen.LayoutName}.", "Change", () => { Splitscreen.NextLayout(); Rebuild(); });
            ActionRow(Splitscreen.FullGames ? "Players as: whole games (each the same as you: view, display, deploy, every feature)."
                                            : "Players as: soldiers in this game (lighter on the PC).",
                      "Change", () => { Splitscreen.FullGames = !Splitscreen.FullGames; Rebuild(); });
            ActionRow(Splitscreen.On ? "Splitscreen is on: start a match from the game's menu." : "Turn it on, then start a match from the game's menu.",
                      Splitscreen.On ? "Turn off" : "Turn on", () => { Splitscreen.On = !Splitscreen.On; Rebuild(); });
        }

        private void InGame()
        {
            NetSession session = Multiplayer.Session;
            Section(session.State == NetState.Connecting ? "Joining" : session.IsHost ? "Your game" : "The game you are in");
            foreach (NetPlayer p in session.Players.OrderBy(p => p.Id))
            {
                string ping = p.Id == session.LocalId ? "you" : p.Ping >= 0 ? (p.Ping < 0.01f ? "<10 ms" : $"{(int)(p.Ping * 100f) * 10} ms") : "..."; // (in the 10 ms steps the row is drawn again by)
                string shown = Cut(p.Info.Name ?? "", 28); // (a 64-letter name ran under the Kick button)
                string line = $"{(p.Id == 0 ? "Host   " : "Player ")}{shown}{(p.Info.Vr ? "   VR" : "")}   ({ping})";
                byte who = p.Id;
                string mute = NetVoice.Muted.Contains(who) ? "Unmute" : "Mute";
                Action onMute = () =>
                {
                    if (!NetVoice.Muted.Remove(who))
                    {
                        NetVoice.Muted.Add(who);
                    }
                    Rebuild();
                };
                if (session.IsHost && p.Id != session.LocalId)
                {
                    // The host's Kick, pressed twice (a laser's stray click must not throw a friend out).
                    byte id = p.Id;
                    NetPlayer player = p;
                    bool armed = _kickArmed == id && ReferenceEquals(_kickArmedFor, player) && Time.unscaledTime - _kickArmedAt < 4f;
                    ActionRow(line, armed ? "Sure?" : "Kick", () =>
                    {
                        if (!ReferenceEquals(Multiplayer.Session, session) || session.Player(id) != player)
                        {
                            return; // (the session ended, or he left, while the press was held: nothing to kick)
                        }
                        if (_kickArmed == id && ReferenceEquals(_kickArmedFor, player) && Time.unscaledTime - _kickArmedAt < 4f)
                        {
                            _kickArmed = -1;
                            _kickArmedFor = null;
                            session.Kick(id);
                        }
                        else
                        {
                            _kickArmed = id;
                            _kickArmedFor = player;
                            _kickArmedAt = Time.unscaledTime;
                            Rebuild(); // (the button reads "Sure?" now)
                        }
                    }, mute, onMute, 130f);
                }
                else if (p.Id != session.LocalId)
                {
                    ActionRow(line, mute, onMute);
                }
                else
                {
                    Label(line, 22, FontStyle.Normal, UiKit.TextColor);
                }
            }
            if (session.State == NetState.Connecting)
            {
                Label("Waiting for the host's answer ...");
            }
            else if (!session.IsHost)
            {
                Section("The host chooses, you follow");
                string[] lines = Multiplayer.HostLines;
                if (lines.Length == 0)
                {
                    Label("Waiting for word from the host ...");
                }
                foreach (string line in lines)
                {
                    Label(line, 24, FontStyle.Normal, UiKit.TextColor);
                }
                Label("When the host starts the match, it starts here by itself.", 19, FontStyle.Italic);
                // His side: with the host, or against him (from the next match the host starts).
                ActionRow(Multiplayer.OtherSide ? "You play AGAINST the host (from his next match)." : "You play on the host's side.",
                          Multiplayer.OtherSide ? "Join his side" : "Play against", () =>
                          {
                              Multiplayer.OtherSide = !Multiplayer.OtherSide;
                              Rebuild();
                          });
                if (NetMods.HostCount > 0)
                {
                    // The host's workshop mods this PC lacks: asked for through Steam on the player's word.
                    Section("The host's mods");
                    int missing = NetMods.Missing(out int off);
                    if (missing > 0 && !NetMods.Asked)
                    {
                        ActionRow($"{missing} of the host's {NetMods.HostCount} workshop mods are not on this PC.", "Get them", () => UISystem.Instance?.Notice?.Show(NetMods.GetThem(), 6f));
                        Label("Steam downloads them from the workshop; start the game again once they are there. Without them his weapons and maps are missing here.", 18, FontStyle.Italic, UiKit.MutedText, 50f);
                    }
                    else if (missing > 0)
                    {
                        ActionRow($"Steam is fetching the host's mods: {missing} still to come.", "Ask again", () => UISystem.Instance?.Notice?.Show(NetMods.GetThem(), 6f));
                        Label("Once they are downloaded, start the game again: the game loads mods only when it starts.", 18, FontStyle.Italic, UiKit.MutedText, 34f);
                    }
                    else
                    {
                        Label($"You have all {NetMods.HostCount} of the host's workshop mods.", 22, FontStyle.Normal, UiKit.TextColor);
                    }
                    if (off > 0)
                    {
                        Label($"{off} of them are switched off on this PC (the game's Mods page turns them on).", 18, FontStyle.Italic, UiKit.MutedText, 34f);
                    }
                }
            }
            Label("No slow motion and no pause in a shared match: it runs at one speed for everyone.", 19, FontStyle.Italic);
            Gap(8f);
            if (Multiplayer.OverSteam && session.State != NetState.Connecting)
            {
                FriendRows();
            }
            if (session.IsHost)
            {
                Label($"Who joins is told your {NetMods.Mine().Count} workshop mods and asked whether to fetch the ones he lacks. Everyone needs the VR mod itself.", 19, FontStyle.Italic, UiKit.MutedText, 50f);
                Label("Start a match from the game's own menu: everyone in your game comes along.", 19, FontStyle.Italic);
            }
            ActionRow(session.IsHost ? "Close your game (everyone leaves)." : "Leave this game.", session.IsHost ? "Close" : "Leave", Multiplayer.Leave);
        }

        /// <summary>Invitations friends sent: joined from here, in the headset (Steam's own pop-up is on the desktop only; the user,
        /// 2026-12-01: "the invite doesnt work nothing pops up for me to click").</summary>
        private void InvitationRows()
        {
            Multiplayer.Invitations.RemoveAll(i => Time.unscaledTime - i.At > 600f);
            if (Multiplayer.Invitations.Count == 0)
            {
                return;
            }
            Section("Invitations");
            foreach (Multiplayer.Invitation inv in Multiplayer.Invitations.Take(3).ToList())
            {
                ActionRow(Cut($"{inv.Name} invites you{(Multiplayer.Active ? " (you leave this game)" : "")}", 48), "Join", () => Multiplayer.AcceptInvitation(inv),
                          "No", () => Multiplayer.DeclineInvitation(inv), 150f);
            }
        }

        private int _friendPage;
        private float _nextFriendLook;
        private int _friendsShown;
        private const int FriendsPerPage = 5;

        /// <summary>Friends online, each invited with one press, the ones playing Ravenfield first (no overlay needed in the headset).</summary>
        private void FriendRows()
        {
            Section("Invite friends");
            List<SteamLobbies.Friend> friends = Multiplayer.OnlineFriends();
            if (friends.Count == 0)
            {
                ActionRow("No friends online right now.", "Overlay", Multiplayer.InviteFriends);
                return;
            }
            int pages = (friends.Count + FriendsPerPage - 1) / FriendsPerPage;
            _friendPage = Mathf.Clamp(_friendPage, 0, pages - 1);
            for (int i = _friendPage * FriendsPerPage; i < Mathf.Min(friends.Count, (_friendPage + 1) * FriendsPerPage); i++)
            {
                SteamLobbies.Friend f = friends[i];
                bool sent = Multiplayer.InvitedFriends.Contains(f.Id);
                ActionRow(Cut(f.Name, 30) + (f.InRavenfield ? "   in Ravenfield" : ""), sent ? "Again" : "Invite", () => Multiplayer.InviteFriend(f.Id, f.Name), null, null, 150f);
            }
            string under = $"{friends.Count} online" + (pages > 1 ? $"   Page {_friendPage + 1} of {pages}." : ".");
            if (pages > 1)
            {
                ActionRow(under, "Next", () => { _friendPage = (_friendPage + 1) % pages; Rebuild(); }, "Overlay", Multiplayer.InviteFriends, 150f);
            }
            else
            {
                ActionRow(under, "Overlay", Multiplayer.InviteFriends, null, null, 150f);
            }
        }

        private void Host()
        {
            Section("Host a game over Steam");
            RectTransform row = Row(UiKit.RowHeight);
            Text t = UiKit.MakeText(row, SteamLobbies.Available ? "Over Steam: no port to open." : "Steam is not running: use Local, LAN, or an address.", 22, FontStyle.Normal,
                                    UiKit.TextColor, TextAnchor.MiddleLeft);
            UiKit.Stretch(t.rectTransform, 34f, 34f + 2f * 198f);
            if (SteamLobbies.Available)
            {
                ButtonIn(row, "Friends", 34f, 190f, () => Multiplayer.HostSteam(true));
                ButtonIn(row, "Public", 34f + 198f, 190f, () => Multiplayer.HostSteam(false));
            }
        }

        private void Lobbies()
        {
            Section("Open games");
            List<LobbyInfo> list = Multiplayer.Lobbies ?? new List<LobbyInfo>();
            int pages = Mathf.Max(1, (list.Count + LobbiesPerPage - 1) / LobbiesPerPage);
            _page = Mathf.Clamp(_page, 0, pages - 1);
            int build = Multiplayer.GameBuild;
            for (int i = _page * LobbiesPerPage; i < Mathf.Min(list.Count, (_page + 1) * LobbiesPerPage); i++)
            {
                LobbyInfo lobby = list[i];
                string what = string.IsNullOrEmpty(lobby.Map) ? "in the menu" : lobby.Map + (string.IsNullOrEmpty(lobby.Mode) ? "" : ", " + lobby.Mode);
                string mismatch = lobby.Mismatch(build);
                string name = string.IsNullOrEmpty(lobby.Name) ? "A game" : lobby.Name;
                // (Held to what fits beside the button: a long name ran under Join and the reason was cut off; panel scout.)
                string line = Cut($"{Cut(name, 32)}   {lobby.Players}/{lobby.MaxPlayers}   {what}", 70);
                if (mismatch != null)
                {
                    Label(line, 22);
                    Label("   Cannot join: " + mismatch, 19, FontStyle.Italic, UiKit.MutedText);
                }
                else
                {
                    ActionRow(line, "Join", () => Multiplayer.JoinLobby(lobby.Id), null, null, 150f);
                }
            }
            string under = Multiplayer.ListStatus + (pages > 1 ? $"   Page {_page + 1} of {pages}." : "");
            if (pages > 1)
            {
                ActionRow(under, "Refresh", Multiplayer.RefreshLobbies, "Next", () => _page = (_page + 1) % pages, 150f);
            }
            else
            {
                ActionRow(under, "Refresh", Multiplayer.RefreshLobbies, null, null, 150f);
            }
        }

        private static string Cut(string s, int most) => s.Length <= most ? s : s.Substring(0, most - 1) + "…";

        private void Address()
        {
            Section("Join by IP address");
            ActionRow(_address.Length > 0 ? _address : "No address typed.  Example: 192.168.1.20", _typing ? "Done" : "Type", () => _typing = !_typing,
                      "Join", () =>
                      {
                          if (_address.Length > 0)
                          {
                              _typing = false;
                              Multiplayer.JoinAddress(_address);
                          }
                      }, 150f);
            if (!_typing)
            {
                return;
            }
            // The address's own keys: figures, the dot, the colon before a port, and one back.
            RectTransform row = Row(UiKit.RowHeight);
            const float width = 64f, gap = 6f;
            // (Keys pressed again quickly are meant: "100" lost its second 0 to the quarter-second bounce guard; only a rebuild's bounce, a frame
            // or two, is dropped; wave 55.)
            ButtonIn(row, "<", 34f, 90f, () => _address = _address.Length > 0 ? _address.Substring(0, _address.Length - 1) : "", againAfter: 0.06f);
            for (int i = 0; i < Keys.Length; i++)
            {
                string key = Keys[i];
                ButtonIn(row, key, 34f + 90f + gap + (Keys.Length - 1 - i) * (width + gap), width, () =>
                {
                    if (_address.Length < 21)
                    {
                        _address += key;
                    }
                }, againAfter: 0.06f);
            }
        }
    }
}
