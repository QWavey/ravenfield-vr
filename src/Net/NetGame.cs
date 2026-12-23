using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using Ravenfield.Configuration;
using Ravenfield.Mutator.Configuration;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// The match over a session. Each PC owns soldiers: its own player, and the host all of the match's soldiers. An owner tells
    /// the others where each of his is (15 times a second) and what it carries; every other PC shows it as a soldier of the game
    /// (a stand-in: ActorManager.CreateAIActor, moved, turned and made to fire by what was told, through four small patches on
    /// the AI's answers). A PC that joined runs the match with no soldiers of its own: all it sees are stand-ins of the host's.
    ///
    /// Hits: the shooter's PC decides. A hit by one of my soldiers on a stand-in is sent to the stand-in's owner, who takes the
    /// damage; a stand-in's own bullets here hurt nobody (its owner's PC sends what they hit there). So nobody is hit twice, and
    /// a kill is the shooter's on every PC.
    ///
    /// The host starts a match from the game's own menu; the same map, mode and night go to everyone (<see cref="MatchStart"/>),
    /// also to who joins later. A map is named by its file, so a workshop map works when both have it.
    /// Vehicles and turrets: the host's, copied on the others (NetVehicles). Flags, the score and the end: the host's (MatchState).
    /// </summary>
    internal static class NetGame
    {
        internal const byte MatchStart = 16, ActorInfo = 17, ActorStates = 18, Hit = 19, NeedInfo = 20, LobbyState = 21, Knock = 22, VrPose = 23, MatchState = 24, BackToMenu = 25, Thrown = 26, Dropped = 28, DropGone = 29, KilledBy = 30,
            VehicleInfo = 31, VehicleStates = 32, VehicleGone = 33, VehicleSeat = 34, VehicleOwner = 35, VehicleHit = 36, VehicleKilled = 37, Pings = 38, Scores = 39, VehicleSeatRefused = 40, DeathDropTaken = 41, Spot = 42, GiveRounds = 43, Voice = 44, ShownDropTaken = 45, SandboxVehicle = 46, SandboxSoldiers = 47, Detonated = 48, DropSpare = 49;
        private const float SendEvery = 1f / 15f;
        internal const int Alive = 1, TeamOne = 2, Crouched = 4, Proned = 8, Sprinting = 16, Firing = 32, Aimed = 64, Seated = 128;
        /// <summary>A second byte of a soldier's state (the first was full): on a ladder, off the ground (a jump, a fall), swimming.</summary>
        internal const int OnLadder = 256, Airborne = 512, Swimming = 1024;
        /// <summary>Knocked over on his owner's PC (a blast, a blow, a kick there): the stand-in falls too (multiplayer scout, 2026-11-12).</summary>
        internal const int Fallen = 2048;
        /// <summary>Reloading on his owner's PC: the stand-in reloads then, and only then (it kept its own count and ran dry apart).</summary>
        internal const int Reloading = 4096;
        /// <summary>
        /// His own gun drawn in a seat the flat game allows none in (DrivingWeapons): the others' game put it away for the seat, and a friend
        /// firing out of a helicopter sat there with empty hands (journeys, 2026-12-23). An older version does not read it.
        /// </summary>
        internal const int ArmedInSeat = 8192;

        /// <summary>Whether <paramref name="a"/> is another PC's player with his own gun drawn in his seat.</summary>
        internal static bool IsArmedInSeat(Actor a)
        {
            Remote r = RemoteOfActor(a);
            return r != null && r.Is(ArmedInSeat) && r.Is(Seated);
        }

        /// <summary>A soldier owned by another PC, and its stand-in here.</summary>
        internal sealed class Remote
        {
            public byte Owner;
            public ushort Id;
            public Actor Actor;
            public string Name = "", Weapon = "";
            public string TagShown, NameTalking;
            /// <summary>His own word: his name not shown to the other team (VRConfig.HideNameFromEnemies on his PC); and the soldier's
            /// name the game gave his stand-in, shown in its place to an enemy.</summary>
            public bool HideName;
            public string GameName;
            /// <summary>The name last put on his stand-in (compared instead of reading the actor's name, a new string each read).</summary>
            public string AppliedName;

            /// <summary>Everything he carries, by slot (null: only the weapon in his hands was told), and the slot in his hands.</summary>
            public string[] Loadout;
            public int Slot = -1;
            public float NextSlotCheck, NextCarriedCheck;
            /// <summary>No respawn before this (a spawn the map refused left him dead, and it was tried again every frame; scout).</summary>
            public float NextRespawnAt;
            /// <summary>When a stand-in that could not be made is tried again (each frame it threw again, a log and a half-made soldier a frame; scout).</summary>
            public float NextCreateAt;
            public int Flags;
            public Vector3 Position, Velocity;
            /// <summary>The stand-in is walking toward its told place (it stands within 12 cm then, not 25: see RemoteVelocity).</summary>
            public bool Walking;

            /// <summary>The shared vehicle and seat his owner says he sits in (0: none; NetVehicles).</summary>
            public ushort SeatVehicle;
            public int SeatIndex;
            /// <summary>The seat refused him (taken, shut, the wrong side): tried again from then on, not every frame.</summary>
            public float SeatRetryAt;
            /// <summary>Where his stand-in was shown against the newest word, faded out while he is carried (a ladder, a jump, a fall).</summary>
            public Vector3 AirOffset;
            /// <summary>He is being carried (a ladder, a jump, a fall) since the last frame: the offset belongs to that.</summary>
            public bool Carried;

            /// <summary>
            /// Whether his told place is going anywhere: it moved 20 cm along the ground from where it was (<see cref="Anchor"/>) within
            /// the last half second. The told speed alone said "walking" for a player standing still (a VR player's soldier follows his
            /// head's sway, the 0.1 m/s steps), and the stand-in walked in place: the user and his friend, 1.17.8: "we still do the
            /// moonwalk walk when one stays still".
            /// </summary>
            public bool Moving;
            public Vector3 Anchor;
            public float AnchorAt = -10f;
            public float Yaw, Pitch;
            public float Heard = -1f;

            /// <summary>Since when his stand-in here lies knocked over while he is told on his feet (-1: it stands).</summary>
            public float FallenSince = -1f;
            public bool ToldReloading;
            /// <summary>His own gun was drawn in his seat when last looked at (<see cref="ArmedInSeat"/>).</summary>
            public bool SeatArmed;
            /// <summary>His reload told, not yet started here (the stand-in still drawing its gun): tried each frame until it starts.</summary>
            public bool ReloadPending;
            /// <summary>His owner has put his gun away (on foot): the stand-in holds none and draws none of its own.</summary>
            public bool Holstered;
            public bool HasState, HasInfo, WeaponChanged;

            /// <summary>A VR player's head, hands and gun as his game tells them (null: none told; NetAvatar).</summary>
            public NetAvatar.Pose Pose;

            /// <summary>Another player's name over his soldier (players only: id 0 of each owner).</summary>
            public TextMesh Tag;

            public bool Is(int flag) => (Flags & flag) != 0;
            public int Team => Is(TeamOne) ? 1 : 0;
            public Vector3 Facing => Quaternion.Euler(-Pitch, Yaw, 0f) * Vector3.forward;
        }

        private sealed class Own
        {
            public ushort Id;
            public string Weapon;
            public int Carried;
            public int Team = -1;
            public bool Told;
            /// <summary>The player's own name as last told: hidden from the other side or not, and the sides of the others then.</summary>
            public int NameTold;
            /// <summary>Tellings of his place since he died (the first second in full, then one in thirty).</summary>
            public int DeadTicks;
            /// <summary>When he last came back alive (unscaled): a hit sent at his last life is not his new one's.</summary>
            public float AliveSince = -10f;
            /// <summary>His scoreboard numbers as last told (see TellScores).</summary>
            public int ScoreTold = int.MinValue;
        }

        // Who is told how often (the user, 2026-11-10: "make sure we optimize multiplayer playing"). Every soldier's place went out
        // fifteen times a second, the dead and the far ones too: a host with sixty soldiers sent 17 kB a second to every player,
        // most of it about soldiers nobody could see. Now: a dead one for a second after his death, then every two seconds (so he
        // stays known); a living one farther than 150 m from every player, and not firing, five times a second; the rest as before.
        private static readonly List<Actor> ToTell = new List<Actor>();
        private static readonly List<Vector3> Eyes = new List<Vector3>();
        /// <summary>Whether <see cref="Eyes"/> begins with this PC's own player (the others' follow).</summary>
        private static bool _eyesOwnFirst;

        /// <summary>
        /// How far the nearest other player is from <paramref name="from"/> (metres), by the places gathered when the soldiers
        /// were last told (15 times a second); 0 when none is known yet (taken as near).
        /// </summary>
        internal static float NearestOtherPlayer(Vector3 from)
        {
            float best = float.MaxValue;
            for (int i = _eyesOwnFirst ? 1 : 0; i < Eyes.Count; i++)
            {
                best = Mathf.Min(best, (Eyes[i] - from).sqrMagnitude);
            }
            return best == float.MaxValue ? 0f : Mathf.Sqrt(best);
        }
        private static int _tellTick;
        private const float FarMetres = 150f;
        /// <summary>The check's: soldiers' places told in the last telling, of how many owned.</summary>
        internal static int LastTold, LastOwned;

        private static readonly Dictionary<int, Remote> Remotes = new Dictionary<int, Remote>();
        private static readonly Dictionary<Actor, Remote> ByActor = new Dictionary<Actor, Remote>();
        private static readonly Dictionary<Actor, Own> Owned = new Dictionary<Actor, Own>();
        private static readonly List<Actor> GoneScratch = new List<Actor>();
        private static readonly Dictionary<ushort, Actor> OwnedById = new Dictionary<ushort, Actor>();
        private static readonly List<Actor> Scratch = new List<Actor>();
        private static readonly NetWriter Out = new NetWriter(1400);
        private static NetSession _session;
        private static Harmony _harmony;
        private static bool _patched, _applying, _startingFromNet, _initialised;
        private static ushort _nextId = 1;
        private static float _nextSend;
        private static byte[] _lastStart;

        /// <summary>Stand-ins on the field (the patches' first, cheapest question).</summary>
        private static bool _anyRemote;

        /// <summary>The check's: how often a stand-in's speed was asked for, and the last answer.</summary>
        internal static int VelocityAsked;
        internal static Vector3 LastVelocity;

        /// <summary>A match is being started here because the host started it (read by the test's own match-size patch).</summary>
        internal static bool StartingFromNet => _startingFromNet;

        internal static int RemoteCount => Remotes.Count;
        internal static IEnumerable<Remote> AllRemotes => Remotes.Values;
        /// <summary>The same for a loop every frame: the collection itself, walked with no enumerator made on the heap.</summary>
        internal static Dictionary<int, Remote>.ValueCollection RemoteValues => Remotes.Values;

        internal static NetSession SessionNow => _session;
        internal static bool LoadingNow => _loading;
        internal static bool InMatchNow => InMatch;
        /// <summary>A told death or hit is being applied here (the patches let it through).</summary>
        internal static bool Applying => _applying;

        internal static Remote RemoteOfActor(Actor a) => a != null && _anyRemote && ByActor.TryGetValue(a, out Remote r) ? r : null;

        internal static Remote RemoteOf(byte owner, ushort id) => Remotes.TryGetValue(owner << 16 | id, out Remote r) ? r : null;

        /// <summary>This PC's own soldier's number as told (false: not one of this PC's told soldiers).</summary>
        internal static bool OwnedId(Actor a, out ushort id)
        {
            if (a != null && Owned.TryGetValue(a, out Own own))
            {
                id = own.Id;
                return true;
            }
            id = 0;
            return false;
        }

        private static readonly List<KeyValuePair<Actor, ushort>> OwnedScratch = new List<KeyValuePair<Actor, ushort>>();

        /// <summary>This PC's told soldiers with their numbers (a list kept for the call: read it before the next).</summary>
        internal static List<KeyValuePair<Actor, ushort>> OwnedIds()
        {
            OwnedScratch.Clear();
            foreach (KeyValuePair<Actor, Own> kv in Owned)
            {
                if (kv.Key != null)
                {
                    OwnedScratch.Add(new KeyValuePair<Actor, ushort>(kv.Key, kv.Value.Id));
                }
            }
            return OwnedScratch;
        }

        /// <summary>Whether a soldier here is another PC's (its stand-in).</summary>
        internal static bool IsRemote(Actor a) => a != null && _anyRemote && ByActor.ContainsKey(a);

        internal static void Init()
        {
            if (_initialised)
            {
                return;
            }
            _initialised = true;
            Multiplayer.Started += Attach;
            Multiplayer.Ended += Detach;
            // (Here too, not only from the VR side's scene handler: a flat player has none, his "loading" never ended and nothing
            // of the match was told or shown after the first level; scout, 2026-11-10. Run twice in VR, it only clears again.)
            UnityEngine.SceneManagement.SceneManager.activeSceneChanged += (from, to) => OnSceneChanged();
        }

        private static void Attach(NetSession session)
        {
            _session = session;
            _backPending = false;
            _pendingWinner = -9;
            NetMods.Clear();
            _hostWasInMatch = false; // (left over from a game hosted before, it sent a joined player's own match back to the menu; scout)
            session.Message += OnMessage;
            session.Joined += OnJoined;
            session.Left += OnLeft;
            Application.onBeforeRender -= FlatBeforeRender;
            Application.onBeforeRender += FlatBeforeRender;
            // (What every player tells of his soldiers goes on unreliably through the host too: relayed reliably, one lost packet
            // held every later hit and match start back on that line. Review of 2026-11-10.)
            session.ReliableKind = k => k != ActorStates && k != VrPose && k != VehicleStates && k != Voice; // (voice: late is worse than lost)
            Patch();
            // A game hosted from inside a running match: who joins is told that match (it was only told at a level's start).
            if (session.IsHost && InMatch && GameManager.instance.lastMapEntry != null)
            {
                RememberStart(GameManager.instance.lastMapEntry, GameManager.instance.gameModeParameters);
            }
        }

        private static void Detach(NetSession session)
        {
            session.Message -= OnMessage;
            session.Joined -= OnJoined;
            session.Left -= OnLeft;
            Application.onBeforeRender -= FlatBeforeRender;
            PendingDrops.Clear(); // (another session's: an entry keyed by an old player's id showed in the next one's match)
            _detonateTellAt = -1f; // (nor a set-off still to be told: it went to the next session's players; wave 56)
            _session = null;
            NetSpots.Clear();
            NetVoice.Shutdown();
            Log.Guard("Multiplayer: own rules back", GiveRulesBack);
            _lastStart = null;
            _loading = false;
            _lobbyTold = "";
            Clear(true);
            NetVehicles.Clear();
            // The match goes on alone: its vehicles come again (their spawners were stopped for the shared match).
            foreach (VehicleSpawner spawner in StoppedSpawners)
            {
                if (spawner != null)
                {
                    spawner.enabled = true;
                    spawner.SpawnVehicleWhenClear();
                }
            }
            StoppedSpawners.Clear();
            foreach (CapturePoint capture in HeldFlags)
            {
                if (capture != null)
                {
                    capture.canCapture = true; // (the match goes on alone: its flags are its own again)
                }
            }
            HeldFlags.Clear();
            _ended = false;
            Multiplayer.Map = "";
            Multiplayer.Mode = "";
        }

        private static readonly List<VehicleSpawner> StoppedSpawners = new List<VehicleSpawner>();
        private static bool _loading;
        /// <summary>Since when a level is said to be loading (Time.unscaledTime; -1: none).</summary>
        private static float _loadingSince = -1f;
        /// <summary>The host's "back to the menu" came while this PC was loading his match: followed once it is loaded.</summary>
        private static bool _backPending;

        /// <summary>The host's match end told while this PC was still loading (its winner), shown once the map is in (-9: none).</summary>
        private static int _pendingWinner = -9;

        /// <summary>The match that is on, as it is told to who joins (and what the list shows of it).</summary>
        private static void RememberStart(MapEntryData entry, GameModeParameters p)
        {
            // (A workshop map's file name with its mod's number: two workshop maps may share a file name, and the joiner loaded
            // the first of them it had.)
            string scene = entry.isCustomMap ? Path.GetFileName(entry.sceneName) : entry.sceneName;
            if (entry.isCustomMap && entry.sourceMod != null && entry.sourceMod.IsWorkshopItem())
            {
                scene += KeySeparator.ToString() + entry.sourceMod.workshopItemId.m_PublishedFileId;
            }
            string mode = p != null && p.gameMode != null ? p.gameMode.name : "";
            Out.Reset();
            Out.Bool(entry.isCustomMap);
            Out.String(scene, 512);
            Out.String(mode, 128);
            Out.Bool(p != null && p.nightMode);
            Out.Byte((byte)(p != null ? Mathf.Clamp(p.playerTeam, 0, 1) : 0));
            Out.Float(p != null ? p.GetRespawnTime() : 5f);
            Out.Byte((byte)(p != null ? Mathf.Clamp(p.GetGameLength(), 0, 255) : 1));
            PutRules(Out);
            _lastStart = Out.ToArray();
            Multiplayer.Map = !string.IsNullOrEmpty(entry.metaData.displayName) ? entry.metaData.displayName : Path.GetFileNameWithoutExtension(Path.GetFileName(entry.sceneName));
            Multiplayer.Mode = mode;
        }

        // ---- the host's rules: mutators and team skins ----------------------------------------------------------------------
        // Each PC started its own mutators and team skins (the host's infinite ammo or no knockdown on his PC only, a joiner's left over
        // from his own menu; the host's soldiers in another skin on each PC; modded multiplayer hunt, 2026-11-11). The host tells his with
        // the match; a joined PC plays with them (those it has: the others are named in a notice), and gets its own back when the session
        // ends. Each mutator runs with the host's settings for it too (those this PC's copy of it has; its own back at the end).

        private const int MaxRules = 32;

        private static string ModKey(string name, ModInformation mod) =>
            mod != null && mod.IsWorkshopItem() ? name + KeySeparator + mod.workshopItemId.m_PublishedFileId : name ?? "";

        private static void PutRules(NetWriter w)
        {
            GameInfoContainer info = GameManager.instance != null ? GameManager.instance.gameInfo : null;
            var mutators = info != null && info.activeMutators != null ? info.activeMutators.Where(m => m != null).Take(MaxRules).ToList() : new List<MutatorEntryData>();
            w.Byte((byte)mutators.Count);
            foreach (MutatorEntryData m in mutators)
            {
                w.String(ModKey(m.name, m.sourceMod), 160);
            }
            for (int team = 0; team < 2; team++)
            {
                ActorSkin skin = info != null && info.team != null && team < info.team.Length && info.team[team] != null ? info.team[team].skin : null;
                w.String(skin != null ? ModKey(skin.name, skin.sourceMod) : "", 160);
            }
            // Each mutator's settings as the host set them, after the skins (a reader of 1.17.8 stops before them). Each PC's own
            // were played: the host's 300% damage was 100% on the joined PC (Tasks 382.4).
            foreach (MutatorEntryData m in mutators)
            {
                PutSettings(w, m);
            }
        }

        private const int MaxSettings = 48;
        private static readonly List<SortableConfigurationField> SettingsScratch = new List<SortableConfigurationField>();

        private static void GatherSettings(MutatorConfiguration c)
        {
            SettingsScratch.Clear();
            if (c == null)
            {
                return;
            }
            void Add(IEnumerable<SortableConfigurationField> fields)
            {
                if (fields == null)
                {
                    return;
                }
                foreach (SortableConfigurationField f in fields)
                {
                    if (f != null && !string.IsNullOrEmpty(f.id) && SettingsScratch.Count < MaxSettings)
                    {
                        SettingsScratch.Add(f);
                    }
                }
            }
            Add(c.integers);
            Add(c.floats);
            Add(c.ranges);
            Add(c.strings);
            Add(c.bools);
            Add(c.dropdowns);
        }

        /// <summary>
        /// What a mutator runs with here: the game's options menu writes this and its scripts read it, while the fields of its definition keep the
        /// defaults for good. Null for one the game has not registered.
        /// </summary>
        private static ConfigurationData Running(MutatorEntryData m) =>
            m != null && ModManager.instance != null && ModManager.instance.mutatorConfiguration.TryGetValue(m, out ConfigurationData live) ? live : null;

        private static T Now<T>(ConfigurationData.ValueCollection<T> live, string id, T otherwise) => live != null && live.Has(id) ? live.Get(id) : otherwise;

        /// <remarks>(The values it runs with. The definition's own were told, its defaults: a joined PC ran every mutator with those, whatever the host
        /// had set; game parity, 2026-12-23.)</remarks>
        private static void PutSettings(NetWriter w, MutatorEntryData m)
        {
            GatherSettings(m.configuration);
            ConfigurationData live = Running(m);
            w.Byte((byte)SettingsScratch.Count);
            foreach (SortableConfigurationField f in SettingsScratch)
            {
                switch (f)
                {
                    case IntegerConfigurationField i:
                        w.Byte(0);
                        w.String(f.id, 64);
                        w.VarInt(Now(live?.integers, f.id, i.value));
                        break;
                    case FloatConfigurationField fl:
                        w.Byte(1);
                        w.String(f.id, 64);
                        w.Float(Now(live?.floats, f.id, fl.value));
                        break;
                    case RangeConfigurationField rg:
                        w.Byte(2);
                        w.String(f.id, 64);
                        w.Float(Now(live?.ranges, f.id, rg.value.value));
                        break;
                    case StringConfigurationField st:
                        w.Byte(3);
                        w.String(f.id, 64);
                        w.String(Now(live?.strings, f.id, st.value) ?? "", 256);
                        break;
                    case BoolConfigurationField b:
                        w.Byte(4);
                        w.String(f.id, 64);
                        w.Bool(Now(live?.bools, f.id, b.value));
                        break;
                    case DropdownConfigurationField d:
                        w.Byte(5);
                        w.String(f.id, 64);
                        w.VarInt(Now(live?.dropdowns, f.id, d.value.index));
                        break;
                    default:
                        w.Byte(255); // (a kind of a later game: its id alone, nothing set)
                        w.String(f.id, 64);
                        break;
                }
            }
        }

        /// <summary>This PC's own value of each mutator setting the host's replaced (put back with the rest of its own rules).</summary>
        private static readonly Dictionary<SortableConfigurationField, Action> OwnSettings = new Dictionary<SortableConfigurationField, Action>();

        /// <summary>
        /// One mutator's settings as the host told them, set on this PC's copy of it (<paramref name="m"/>; null: it is not here, read
        /// and passed over). A setting this copy lacks, or of another kind, is passed over.
        /// </summary>
        private static int TakeSettings(ref NetReader r, MutatorEntryData m)
        {
            int n = r.Byte(), set = 0;
            GatherSettings(m != null ? m.configuration : null);
            ConfigurationData live = Running(m);
            for (int i = 0; i < n; i++)
            {
                byte kind = r.Byte();
                string id = r.String(64);
                int whole = 0;
                float number = 0f;
                string text = null;
                bool on = false;
                switch (kind)
                {
                    case 0: whole = r.VarInt(); break;
                    case 1:
                    case 2: number = r.Float(); break;
                    case 3: text = r.String(256); break;
                    case 4: on = r.Bool(); break;
                    case 5: whole = r.VarInt(); break;
                }
                if (float.IsNaN(number) || float.IsInfinity(number))
                {
                    continue;
                }
                SortableConfigurationField f = SettingsScratch.FirstOrDefault(x => x.id == id);
                switch (f)
                {
                    case IntegerConfigurationField it when kind == 0:
                        Put(f, live?.integers, it.value, whole, v => it.value = v);
                        set++;
                        break;
                    case FloatConfigurationField fl when kind == 1:
                        Put(f, live?.floats, fl.value, number, v => fl.value = v);
                        set++;
                        break;
                    case RangeConfigurationField rg when kind == 2:
                        Put(f, live?.ranges, rg.value.value, rg.value.max > rg.value.min ? Mathf.Clamp(number, rg.value.min, rg.value.max) : number, v => rg.value.value = v);
                        set++;
                        break;
                    case StringConfigurationField st when kind == 3:
                        Put(f, live?.strings, st.value, text ?? "", v => st.value = v);
                        set++;
                        break;
                    case BoolConfigurationField b when kind == 4:
                        Put(f, live?.bools, b.value, on, v => b.value = v);
                        set++;
                        break;
                    case DropdownConfigurationField d when kind == 5:
                        int count = d.value.labels != null ? d.value.labels.Length : 0;
                        if (count > 0 && (whole < 0 || whole >= count))
                        {
                            break; // (the host's copy of the mod has more choices than this one)
                        }
                        Put(f, live?.dropdowns, d.value.index, whole, v => d.value.index = v);
                        set++;
                        break;
                }
            }
            return set;
        }

        /// <summary>The host's value into the definition and into what the mutator runs with, this PC's own kept the first time.</summary>
        private static void Put<T>(SortableConfigurationField f, ConfigurationData.ValueCollection<T> live, T own, T told, Action<T> put)
        {
            string id = f.id;
            if (!OwnSettings.ContainsKey(f))
            {
                bool had = live != null && live.Has(id);
                T was = had ? live.Get(id) : default;
                OwnSettings[f] = () =>
                {
                    put(own);
                    if (had)
                    {
                        live.Set(id, was);
                    }
                    else
                    {
                        live?.Remove(id);
                    }
                };
            }
            put(told);
            live?.Set(id, told);
        }

        /// <summary>This PC's own rules from before the first shared match, given back when the session ends (null: none taken).</summary>
        private static List<MutatorEntryData> _ownMutators;
        private static ActorSkin[] _ownSkins;

        private static bool SameMod(ModInformation mod, ulong id) =>
            id == 0ul ? mod == null || !mod.IsWorkshopItem() : mod != null && mod.IsWorkshopItem() && mod.workshopItemId.m_PublishedFileId == id;

        private static void SplitKey(string key, out string name, out ulong mod)
        {
            int cut = key.IndexOf(KeySeparator);
            name = cut >= 0 ? key.Substring(0, cut) : key;
            mod = cut >= 0 && ulong.TryParse(key.Substring(cut + 1), out ulong id) ? id : 0ul;
        }

        private static void TakeRules(ref NetReader r)
        {
            if (r.Remaining <= 0)
            {
                return; // (a host of before 1.17.7 tells none)
            }
            int n = Mathf.Min(r.Byte(), MaxRules);
            var keys = new List<string>();
            for (int i = 0; i < n; i++)
            {
                keys.Add(r.String(160));
            }
            string[] skins = { r.String(160), r.String(160) };
            GameInfoContainer info = GameManager.instance != null ? GameManager.instance.gameInfo : null;
            ModManager mods = ModManager.instance;
            if (info == null || mods == null)
            {
                return;
            }
            if (_ownMutators == null)
            {
                _ownMutators = info.activeMutators != null ? info.activeMutators.ToList() : new List<MutatorEntryData>();
                _ownSkins = info.team != null ? info.team.Select(t => t != null ? t.skin : null).ToArray() : new ActorSkin[0];
            }
            var lacking = new List<string>();
            var foundOf = new List<MutatorEntryData>();
            info.activeMutators.Clear();
            foreach (string key in keys)
            {
                SplitKey(key, out string name, out ulong mod);
                IEnumerable<MutatorEntryData> all = (mods.loadedMutators ?? new List<MutatorEntryData>()).Where(m => m != null && m.name == name);
                MutatorEntryData found = all.FirstOrDefault(m => SameMod(m.sourceMod, mod)) ?? all.FirstOrDefault();
                foundOf.Add(found);
                if (found != null)
                {
                    info.activeMutators.Add(found);
                }
                else
                {
                    lacking.Add(name);
                }
            }
            for (int team = 0; team < 2 && info.team != null && team < info.team.Length; team++)
            {
                if (info.team[team] == null)
                {
                    continue;
                }
                if (string.IsNullOrEmpty(skins[team]))
                {
                    info.team[team].skin = null; // (the host plays this team's default skin: so here, not this PC's own or an earlier host's)
                    continue;
                }
                SplitKey(skins[team], out string name, out ulong mod);
                IEnumerable<ActorSkin> all = (mods.actorSkins ?? new List<ActorSkin>()).Where(k => k != null && string.Equals(k.name, name, StringComparison.OrdinalIgnoreCase));
                ActorSkin found = all.FirstOrDefault(k => SameMod(k.sourceMod, mod)) ?? all.FirstOrDefault();
                if (found != null)
                {
                    info.team[team].skin = found;
                }
                else
                {
                    lacking.Add(name + " (skin)");
                }
            }
            int settings = 0;
            if (r.Remaining > 0) // (a host of 1.17.8 tells no settings)
            {
                for (int i = 0; i < foundOf.Count; i++)
                {
                    settings += TakeSettings(ref r, foundOf[i]);
                }
            }
            Log.Info($"Multiplayer: the host's rules: {keys.Count} mutator(s), {info.activeMutators.Count} on here, {settings} setting(s) of his; skins '{skins[0]}', '{skins[1]}'"
                     + (lacking.Count > 0 ? "; not on this PC: " + string.Join(", ", lacking) : "") + ".");
            if (lacking.Count > 0)
            {
                UI.UISystem.Instance?.Notice?.Show($"The host plays with {string.Join(", ", lacking.Take(4))}{(lacking.Count > 4 ? $" and {lacking.Count - 4} more" : "")}, "
                                                   + "which this PC does not have: the match goes on without. Get the host's mods.", 12f);
            }
        }

        /// <summary>The session ended: this PC's own mutators and skins back (the host's were its only while it played with him).</summary>
        private static void GiveRulesBack()
        {
            foreach (Action own in OwnSettings.Values)
            {
                try
                {
                    own();
                }
                catch (Exception)
                {
                    // (a mod unloaded since)
                }
            }
            OwnSettings.Clear();
            GameInfoContainer info = GameManager.instance != null ? GameManager.instance.gameInfo : null;
            if (_ownMutators == null || info == null)
            {
                _ownMutators = null;
                return;
            }
            info.activeMutators.Clear();
            foreach (MutatorEntryData m in _ownMutators)
            {
                info.activeMutators.Add(m);
            }
            for (int team = 0; team < _ownSkins.Length && info.team != null && team < info.team.Length; team++)
            {
                if (info.team[team] != null)
                {
                    info.team[team].skin = _ownSkins[team];
                }
            }
            _ownMutators = null;
            _ownSkins = null;
        }

        /// <summary>
        /// On a PC playing flat: each VR player's gun and magazine put where he holds them, and his hands given back when no pose comes.
        /// That ran only in the VR eyes' pass, so a flat player saw the VR player's hands reach for the grip of a gun that stayed in the
        /// soldier's own animated hand (scout, 2026-11-11). In VR the UI's pass does it.
        /// </summary>
        private static readonly Action FlatPoses = NetAvatar.BeforeRender; // (a method group is a new delegate at each call; allocation scout)

        private static void FlatBeforeRender()
        {
            if (!VRManager.Active)
            {
                Log.Guard("Multiplayer: flat VR poses", FlatPoses);
            }
        }

        private static void OnJoined(NetPlayer p)
        {
            // The newcomer knows none of my soldiers: each is told again. The host also tells him the match that is on.
            foreach (Own own in Owned.Values)
            {
                own.Told = false;
            }
            _lobbyResend = true;
            _nextLobbyTell = 0f;
            _matchTold = 0; // (the newcomer is told the flags and the end at the next telling)
            if (_session != null && _session.IsHost)
            {
                NetMods.Tell(_session, p.Id); // (the workshop mods he may lack: he is asked whether to fetch them)
            }
            if (_session != null && _session.IsHost && _lastStart != null && InMatch)
            {
                Out.Reset();
                Out.Bytes(_lastStart, 0, _lastStart.Length);
                _session.SendTo(p.Id, MatchStart, Out, true);
                StartTold.Add(p.Id);
            }
        }

        /// <summary>
        /// On the host: who has been told the match that is on. One who joined while the host's map was still loading was told nothing
        /// (the match was not in yet) and nothing told him later: he sat on "Starting ..." for the whole match (scout, 2026-11-11). He is
        /// told once the match is in.
        /// </summary>
        private static readonly HashSet<byte> StartTold = new HashSet<byte>();

        private static void OnLeft(NetPlayer p)
        {
            NetSpots.Forget(p.Id);
            NetVoice.Forget(p.Id);
            foreach (Remote r in Remotes.Values.Where(r => r.Owner == p.Id).ToArray())
            {
                Remove(r);
            }
            StartTold.Remove(p.Id); // (his number may be the next newcomer's: that one is told the match afresh)
            NetVehicles.OnLeft(p.Id);
            // (His dropped guns shown here go with him: he can no longer pick them up.)
            foreach (int key in PendingDrops.Keys.Where(k => k >> 16 == p.Id).ToArray())
            {
                PendingDrops.Remove(key);
            }
            foreach (int key in ShownDrops.Keys.Where(k => k >> 16 == p.Id).ToArray())
            {
                Weapons.WeaponSystem.Instance?.Drops?.RemoveShown(ShownDrops[key]);
                ShownDrops.Remove(key);
            }
        }

        private static bool InMatch => ActorManager.instance != null && LocalPlayer.actor != null && GameManager.instance != null && !GameManager.instance.isInNoGameplayScene;

        // ---- the patches --------------------------------------------------------------------------------------------

        private static void Patch()
        {
            if (_patched)
            {
                return;
            }
            _patched = true;
            _harmony = new Harmony(PluginInfo.Guid + ".net");
            Type ai = typeof(AiActorController);
            NetVehicles.Patch(_harmony);
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.Velocity)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteVelocity)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.FacingDirection)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteFacing)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.IsMoving)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteIsMoving)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.IdlePose)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteIdlePose)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.WantsToFire)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteFire)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.Crouch)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteCrouch)));
            _harmony.Patch(AccessTools.Method(ai, nameof(AiActorController.Prone)), postfix: new HarmonyMethod(typeof(NetGame), nameof(RemoteProne)));
            _harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.Damage), new[] { typeof(DamageInfo) }), prefix: new HarmonyMethod(typeof(NetGame), nameof(OnDamage)));
            _harmony.Patch(AccessTools.Method(typeof(GameModeBase), nameof(GameModeBase.SpawnActorListDeferred)), prefix: new HarmonyMethod(typeof(NetGame), nameof(HoldRemotes)));
            _harmony.Patch(AccessTools.Method(typeof(BattleMode), nameof(BattleMode.DrainTicket)), prefix: new HarmonyMethod(typeof(NetGame), nameof(OnDrainTicket)));
            _harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.SwitchWeapon)), prefix: new HarmonyMethod(typeof(NetGame), nameof(OnSwitchWeapon)));
            _harmony.Patch(AccessTools.Method(typeof(VictoryUi), nameof(VictoryUi.EndGame)), prefix: new HarmonyMethod(typeof(NetGame), nameof(OnEndGame)));
            _harmony.Patch(AccessTools.Method(typeof(ActorIk), "OnAnimatorIK"), prefix: new HarmonyMethod(typeof(NetAvatar), nameof(NetAvatar.BeforeIk)));
            _harmony.Patch(AccessTools.Method(typeof(Actor), nameof(Actor.KnockOver)), postfix: new HarmonyMethod(typeof(NetGame), nameof(OnKnockOver)));
            _harmony.Patch(AccessTools.Method(typeof(GameManager), nameof(GameManager.StartLevel)), postfix: new HarmonyMethod(typeof(NetGame), nameof(OnStartLevel)));
        }

        private static void RemoteVelocity(AiActorController __instance, ref Vector3 __result)
        {
            if (!_anyRemote || !ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                return;
            }
            // Where he was told to be, carried on by his speed since; the stand-in walks there (the game's own legs and ground).
            float age = Mathf.Min(Time.unscaledTime - r.Heard, 0.3f);
            Vector3 to = r.Position + r.Velocity * age - __instance.actor.Position();
            to.y = 0f;
            float pull = Multiplayer.OverSteam ? 5f : 10f; // (caught up twice as fast where the word comes twice as often and without jitter)
            Vector3 v = r.Velocity + to * pull;
            v.y = 0f;
            // Standing still where he was told to be: no walk. The stand-in seldom reaches the told place to the centimetre (its own
            // capsule and ground, the told speed's 0.1 m/s steps), and the pull of a few centimetres toward it read as a slow walk, so
            // a player standing still walked in place on the other PC (the user's friend, 2026-11-11). Within 25 cm while its owner
            // stands, and 12 cm once started (no flicker at the line), it stands.
            // (Along the ground only: the told speed carries its height's too since 1.17.8, in 0.2 m/s steps, and a player standing on a
            // slope or a step told one step of it and walked in place again; multiplayer scout, 2026-11-11.)
            bool owner = !r.Moving || r.Velocity.x * r.Velocity.x + r.Velocity.z * r.Velocity.z < 0.2f * 0.2f;
            float near = r.Walking ? 0.12f : 0.25f;
            if (owner && to.sqrMagnitude < near * near)
            {
                r.Walking = false;
                __result = Vector3.zero;
                VelocityAsked++;
                LastVelocity = __result;
                return;
            }
            r.Walking = true;
            if (!r.Moving)
            {
                v = to * pull; // (he stands: only back to his place, none of the told speed's noise)
            }
            __result = v.sqrMagnitude < 0.01f ? Vector3.zero : Vector3.ClampMagnitude(v, 9f);
            VelocityAsked++;
            LastVelocity = __result;
        }

        /// <summary>
        /// A stand-in's gun as his owner's: reloading when told so (its animation then), and otherwise never empty. It fired by the
        /// word, but on its own count, and went dry and reloaded at its own moments: it stood silent while his owner fired on, and
        /// the owner's reloads were never seen (joined-player scout, 2026-11-14).
        /// </summary>
        private static void KeepStandInAmmo(Remote r, Actor a)
        {
            Weapon held = a.activeWeapon;
            bool told = r.Is(Reloading);
            // (On its start only: his reload done sooner here than there, not begun again. Kept pending while the stand-in could not
            // start it (still drawing): one told in its first frames was never seen; shots scout, 2026-12-01.)
            if (told && !r.ToldReloading)
            {
                r.ReloadPending = true;
            }
            else if (!told)
            {
                r.ReloadPending = false;
            }
            bool started = told && r.ReloadPending;
            r.ToldReloading = told;
            // (Not a grenade or a kit: refilled, a thrower had grenades without end. Seated only with a gun of his own in hand.)
            if (held == null || held.configuration == null || held.configuration.ammo <= 0 || held is ThrowableWeapon || held is MountedWeapon
                || a.IsSeated() && (a.seat == null || !a.seat.CanUsePersonalWeapons()))
            {
                return;
            }
            if (told)
            {
                // From empty (a full gun's reload is refused), and only where it can start: unholstered, with rounds to take. A reload
                // the game refused had left the gun dry for the whole of his owner's (review, 2026-11-14).
                if (started && !held.reloading && held.unholstered)
                {
                    r.ReloadPending = false;
                    if (!held.HasSpareAmmo())
                    {
                        // (A stand-in's reserve is the told reloads', never its own count: -1 or 0 here, and the game refused the reload;
                        // the first in-game net check of it, 2026-11-14.)
                        held.spareAmmo = held.configuration.ammo;
                    }
                    try
                    {
                        held.ammo = 0;
                        held.Reload();
                    }
                    catch (Exception)
                    {
                    }
                    if (!held.reloading)
                    {
                        held.ammo = held.configuration.ammo; // (refused all the same: kept firing, not dry)
                    }
                    held.OnAmmoChanged();
                }
                return;
            }
            if (!held.reloading && held.ammo < held.configuration.ammo)
            {
                held.ammo = held.configuration.ammo;
                held.OnAmmoChanged(); // (the game's own "has ammo": left stale, its AI and its animation took the gun for empty)
            }
        }

        /// <summary>
        /// Whether the game would let this damage through to him (its own Actor.Damage's first tests): an invulnerable soldier, or
        /// one in a closed seat hit by a shot that does not pierce, takes none, and his hit marker showed all the same (damage scout).
        /// </summary>
        private static bool WouldTake(Actor a, DamageInfo info)
        {
            if (a.isInvulnerable || a.dead)
            {
                return false;
            }
            bool seated = a.IsSeated() && a.seat != null;
            bool enclosed = seated && a.seat.enclosed;
            bool byDirectFire = seated && a.seat.enclosedDamagedByDirectFire;
            return !(!info.isPiercing && enclosed && (!byDirectFire || info.isSplashDamage));
        }

        /// <summary>
        /// A stand-in walks (its walk animation, Actor's "moving") only while its player does: the AI's own answer is its path, and a
        /// stand-in with a path to its squad's goal walked in place for as long as its player stood (the copies check of 2026-11-14:
        /// "told speed 0, walk animation ON" for 10 s; the user: "the users are still moonwalking on the same position when standing").
        /// </summary>
        private static void RemoteIsMoving(AiActorController __instance, ref bool __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = r.Moving || r.Walking;
            }
        }

        /// <summary>
        /// A stand-in holds its gun up, toward where its player looks, as a player does: the AI's idle pose (not alert) carries it low and
        /// to the side, 105-111 degrees off the told aim while walking (the copies check; the user: "not aiming in the correct position").
        /// </summary>
        private static void RemoteIdlePose(AiActorController __instance, ref bool __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = false;
            }
        }

        private static void RemoteFacing(AiActorController __instance, ref Vector3 __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = r.Facing;
            }
        }

        private static void RemoteFire(AiActorController __instance, ref bool __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = r.Is(Firing);
            }
        }

        private static void RemoteCrouch(AiActorController __instance, ref bool __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = r.Is(Crouched);
            }
        }

        private static void RemoteProne(AiActorController __instance, ref bool __result)
        {
            if (_anyRemote && ByActor.TryGetValue(__instance.actor, out Remote r))
            {
                __result = r.Is(Proned);
            }
        }

        /// <summary>
        /// A stand-in knocked over here (a blow with the stock, a thrown body, a blast: the user, 2026-11-10, "all functions should
        /// work the same same as with npcs like when I hit the other player with my stock"): its owner is told and his soldier
        /// goes down there too, with the same push.
        /// </summary>
        private static void OnKnockOver(Actor __instance, Vector3 force)
        {
            if (!_anyRemote || _applying || _session == null || !ByActor.TryGetValue(__instance, out Remote r))
            {
                return;
            }
            Out.Reset();
            Out.UShort(r.Id);
            Out.Vector(Vector3.ClampMagnitude(force, 5000f));
            _session.SendTo(r.Owner, Knock, Out, true);
        }

        /// <summary>The check's: thrown things of other players shown here.</summary>
        internal static int ThrowsShown;

        /// <summary>
        /// A thing thrown by this game's own player with his hand (a grenade, an ammo bag, a medic kit): the others are told which
        /// of his slots it came from, from where and how fast, and see it fly from his soldier's hand. What it hits is decided here,
        /// on the thrower's PC, as for every shot.
        /// </summary>
        // ---- dropped guns ---------------------------------------------------------------------------------------------
        // The player's own gun let go of in a shared match (the user's friend, 2026-11-11: "when you drop your gun there is nothing"):
        // the others are told the gun, where it is and how fast; each shows a copy that falls there and cannot be picked up (it is
        // the dropper's). When his drop goes (picked up again, back to its holster), they take theirs away.

        private static int _nextDropId;

        /// <summary>The copies shown of other players' dropped guns (key: the sender's number and the drop's).</summary>
        private static readonly Dictionary<int, Weapons.DroppedWeapon> ShownDrops = new Dictionary<int, Weapons.DroppedWeapon>();

        /// <summary>
        /// This PC's player took another player's dropped gun (the user, 2026-11-14, co-op: a gun put down for the friend is his to take):
        /// its owner is told, and his PC takes his own copy away (its going is then told to everyone as his drop's).
        /// </summary>
        internal static void OnShownDropTaken(Weapons.DroppedWeapon drop)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected)
            {
                return;
            }
            foreach (KeyValuePair<int, Weapons.DroppedWeapon> kv in ShownDrops)
            {
                if (ReferenceEquals(kv.Value, drop))
                {
                    Out.Reset();
                    Out.UShort((ushort)(kv.Key & 0xFFFF));
                    session.SendTo((byte)(kv.Key >> 16), ShownDropTaken, Out, true);
                    return;
                }
            }
        }

        private static void TakeShownDropTaken(byte sender, ref NetReader r)
        {
            int id = r.UShort();
            Weapons.WeaponSystem system = Weapons.WeaponSystem.Instance;
            if (system == null || system.Drops == null || !system.Drops.RemoveOwnByNetId(id, out string weapon))
            {
                return;
            }
            NetPlayer taker = _session?.Player(sender);
            string name = taker != null && taker.Info != null && !string.IsNullOrEmpty(taker.Info.Name) ? taker.Info.Name : "Your friend";
            UI.UISystem.Instance?.Notice?.Show($"{name} took your {weapon}.", 3f);
        }

        /// <summary>
        /// This PC's VR player set off his charges with the detonator's button: the others set off their copies of them, after
        /// <paramref name="delay"/> (s, game time): a detonator with an animator sets them off after its own delay, and told at once the
        /// others' copies went off that much before his own (wave 54).
        /// </summary>
        internal static void OnDetonated(float delay = 0f)
        {
            if (delay > 0f)
            {
                // (A second press before the first's delay is over keeps the first's time: the others' copies go off with the first set-off. (wave 56))
                if (_detonateTellAt < 0f)
                {
                    _detonateTellAt = Time.time + delay;
                }
                return;
            }
            _detonateTellAt = -1f;
            NetSession session = _session;
            if (session != null && session.State == NetState.Connected && session.PlayerCount > 1)
            {
                Out.Reset();
                session.Send(Detonated, Out, true);
            }
        }

        private static void TakeDetonated(byte sender)
        {
            Actor a = RemoteOf(sender, 0)?.Actor;
            if (a == null || a.weapons == null)
            {
                return;
            }
            foreach (Weapon w in a.weapons)
            {
                if (w is RemoteDetonatorWeapon detonator)
                {
                    try
                    {
                        Weapons.ThrowableHandler.DetonateAll(detonator);
                    }
                    catch (Exception e)
                    {
                        Log.WarnOnce("net-detonate", "Multiplayer: another player's charges could not be set off here: " + e.Message);
                    }
                }
            }
        }

        private static float _vehicleAskedAt = -10f, _soldiersAskedAt = -10f; // (each its own: a vehicle and soldiers within a second both go)

        /// <summary>A joined player places a vehicle with the sandbox's tool: the host is asked to (his vehicles are the shared ones).</summary>
        internal static bool AskHostForVehicle(VehicleSpawner.VehicleSpawnType type, bool friendly, Vector3 at, Vector3 facing)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.IsHost || !Finite(at) || !Finite(facing)
                || Time.unscaledTime - _vehicleAskedAt < 1f)
            {
                return false; // (one a second at most: said so, not "the host places it")
            }
            _vehicleAskedAt = Time.unscaledTime;
            Out.Reset();
            Out.Byte((byte)type);
            Out.Bool(friendly);
            Out.Vector(at);
            Out.SmallVector(Vector3.ClampMagnitude(facing, 1f));
            session.SendTo(0, SandboxVehicle, Out, true);
            return true;
        }

        /// <summary>A joined player makes soldiers with the sandbox's tool: the host is asked to (his soldiers are the shared ones).</summary>
        internal static bool AskHostForSoldiers(Sandbox.SoldierSpec spec, Vector3 at, Vector3 facing)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.IsHost || spec == null || !Finite(at) || !Finite(facing)
                || Time.unscaledTime - _soldiersAskedAt < 1f)
            {
                return false;
            }
            _soldiersAskedAt = Time.unscaledTime;
            Out.Reset();
            Out.Byte((byte)spec.Side);
            Out.Byte((byte)spec.Behaviour);
            // (His own loadout is his PC's: asked with "mine", the host gives them the game's own pick.)
            Out.Byte((byte)(spec.Weapons == Sandbox.SoldierWeapons.Mine ? Sandbox.SoldierWeapons.Default : spec.Weapons));
            Out.Byte((byte)spec.Health);
            Out.Byte((byte)Mathf.Clamp(spec.Count, 1, 20));
            Out.Vector(at);
            Out.SmallVector(Vector3.ClampMagnitude(facing, 1f));
            session.SendTo(0, SandboxSoldiers, Out, true);
            return true;
        }

        private static void TakeSoldiersAsked(byte sender, ref NetReader r)
        {
            var spec = new Sandbox.SoldierSpec
            {
                Side = (Sandbox.SoldierSide)r.Byte(),
                Behaviour = (Sandbox.SoldierBehaviour)r.Byte(),
                Weapons = (Sandbox.SoldierWeapons)r.Byte(),
                Health = (Sandbox.SoldierHealth)r.Byte(),
                Count = Mathf.Clamp(r.Byte(), 1, 20)
            };
            Vector3 at = r.Vector();
            Vector3 facing = r.SmallVector();
            NetSession session = _session;
            if (session == null || !session.IsHost || !Sandbox.Sandbox.InMode || !Finite(at) || !Finite(facing)
                || !Enum.IsDefined(typeof(Sandbox.SoldierSide), spec.Side) || !Enum.IsDefined(typeof(Sandbox.SoldierBehaviour), spec.Behaviour)
                || !Enum.IsDefined(typeof(Sandbox.SoldierWeapons), spec.Weapons) || !Enum.IsDefined(typeof(Sandbox.SoldierHealth), spec.Health))
            {
                return;
            }
            Remote asker = RemoteOf(sender, 0);
            if (asker == null || asker.Actor == null)
            {
                return;
            }
            int team = asker.Actor.team;
            List<Actor> made = Sandbox.Sandbox.SpawnSoldiers(spec, at, facing, out string problem, team);
            Log.Info($"Sandbox: player {sender} asked for {spec.Count} soldier(s): {made.Count} made{(problem != null ? " (" + problem + ")" : "")}.");
        }

        private static void TakeVehicleAsked(byte sender, ref NetReader r)
        {
            int type = r.Byte();
            bool friendly = r.Bool();
            Vector3 at = r.Vector();
            Vector3 facing = r.SmallVector();
            NetSession session = _session;
            if (session == null || !session.IsHost || !Sandbox.Sandbox.InMode || !Finite(at) || !Finite(facing)
                || !Enum.IsDefined(typeof(VehicleSpawner.VehicleSpawnType), type))
            {
                return; // (the host's sandbox only: in another mode the field is not for placing)
            }
            Remote asker = RemoteOf(sender, 0);
            if (asker == null || asker.Actor == null)
            {
                return; // (his soldier not here yet: whose side it would be is not known)
            }
            int team = asker.Actor.team;
            Vehicle made = Sandbox.Sandbox.SpawnVehicle((VehicleSpawner.VehicleSpawnType)type, friendly, at, facing, out string problem, team);
            NetPlayer who = session.Player(sender);
            string name = who != null && who.Info != null && !string.IsNullOrEmpty(who.Info.Name) ? who.Info.Name : "A player";
            Log.Info($"Sandbox: {name} asked for a {(VehicleSpawner.VehicleSpawnType)type}: {(made != null ? "placed" : "not placed (" + problem + ")")}.");
        }

        /// <summary>A shown copy of another PC's gun gone here (taken away, its time over): its entry goes from <see cref="ShownDrops"/>.</summary>
        internal static void OnShownDropGone(Weapons.DroppedWeapon drop)
        {
            foreach (KeyValuePair<int, Weapons.DroppedWeapon> kv in ShownDrops)
            {
                if (ReferenceEquals(kv.Value, drop))
                {
                    ShownDrops.Remove(kv.Key);
                    return;
                }
            }
        }

        internal static void OnOwnDrop(Weapons.DroppedWeapon drop, Vector3 velocity)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.PlayerCount < 2 || drop == null || drop.Go == null || drop.Entry == null)
            {
                return;
            }
            _nextDropId = _nextDropId % 65000 + 1;
            drop.NetId = _nextDropId;
            WriteDrop(drop, velocity);
            session.Send(Dropped, Out, true);
        }

        /// <summary>
        /// A player come into the match is told the guns this PC's player has put down in it: they were told as they fell, and he found the
        /// ground empty of them (journeys, 2026-12-22). Not the soldiers' guns: each PC makes its own, gone in a minute and a half.
        /// </summary>
        private static void TellOwnDrops(byte to)
        {
            NetSession session = _session;
            Weapons.WeaponDrops drops = Weapons.WeaponSystem.Instance != null ? Weapons.WeaponSystem.Instance.Drops : null;
            if (session == null || session.State != NetState.Connected || drops == null)
            {
                return;
            }
            foreach (Weapons.DroppedWeapon drop in drops.All.ToArray())
            {
                if (drop.Shown || !drop.PlayerOwned || drop.Go == null || drop.Entry == null)
                {
                    continue;
                }
                if (drop.NetId <= 0)
                {
                    _nextDropId = _nextDropId % 65000 + 1; // (put down while alone: told to nobody, it had no number)
                    drop.NetId = _nextDropId;
                }
                WriteDrop(drop, Vector3.zero);
                session.SendTo(to, Dropped, Out, true);
            }
        }

        /// <summary>A drop as the others are told it, into <see cref="Out"/>.</summary>
        private static void WriteDrop(Weapons.DroppedWeapon drop, Vector3 velocity)
        {
            Transform t = drop.Go.transform;
            Out.Reset();
            Out.UShort((ushort)drop.NetId);
            Out.String(WeaponKey(drop.Entry), 160);
            Out.Vector(t.position);
            Out.Rotation(t.rotation);
            Out.SmallVector(Vector3.ClampMagnitude(velocity, 30f));
            // (Its rounds too, loaded and in reserve: the other player may take it now, as it is.)
            Out.VarInt(Mathf.Max(-1, drop.Ammo));
            Out.VarInt(Mathf.Max(-1, drop.Spare));
            // (As it was put down: its magazine out, its slide back or home, nothing chambered; an akimbo pair's second pistol's rounds. It
            // came to the others with its magazine in and its slide forward; wave 48. Older versions stop reading before these.)
            Out.Byte((byte)((drop.MagOut ? 1 : 0) | (drop.SlideBack ? 2 : 0) | (drop.SlideHome ? 4 : 0) | (drop.EmptyChamber ? 8 : 0)));
            Out.VarInt(Mathf.Max(-1, drop.PartnerLoaded) + 1);
        }

        /// <summary>This PC's player took a gun a soldier dropped dying: the others take their copy of it away (each PC made its own).</summary>
        internal static void OnDeathDropTaken(Actor diedWith, string weapon)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.PlayerCount < 2 || diedWith == null || string.IsNullOrEmpty(weapon))
            {
                return;
            }
            byte owner;
            ushort id;
            if (Owned.TryGetValue(diedWith, out Own own))
            {
                owner = session.LocalId;
                id = own.Id;
            }
            else if (ByActor.TryGetValue(diedWith, out Remote remote))
            {
                owner = remote.Owner;
                id = remote.Id;
            }
            else
            {
                return;
            }
            Out.Reset();
            Out.Byte(owner);
            Out.UShort(id);
            Out.String(weapon, 120);
            session.Send(DeathDropTaken, Out, true);
        }

        private static void TakeDeathDropTaken(ref NetReader r)
        {
            byte owner = r.Byte();
            ushort id = r.UShort();
            string weapon = r.String(120);
            NetSession session = _session;
            if (session == null)
            {
                return;
            }
            Actor diedWith = null;
            if (owner == session.LocalId)
            {
                OwnedById.TryGetValue(id, out diedWith);
            }
            else
            {
                diedWith = RemoteOf(owner, id)?.Actor;
            }
            if (diedWith != null)
            {
                Weapons.WeaponSystem.Instance?.Drops?.RemoveTakenElsewhere(diedWith, weapon);
            }
        }

        /// <summary>
        /// Rounds went back into the reserve of one of this PC's drops after it was told (a magazine of it put away or gone): the others'
        /// copy takes the new reserve, else a friend picking it up got the reserve it had when it fell (wave 54). An older version ignores it.
        /// </summary>
        internal static void OnOwnDropSpare(int id, int spare)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.PlayerCount < 2 || id <= 0)
            {
                return;
            }
            Out.Reset();
            Out.UShort((ushort)id);
            Out.VarInt(Mathf.Max(-1, spare) + 1);
            session.Send(DropSpare, Out, true);
        }

        internal static void OnOwnDropGone(int id)
        {
            NetSession session = _session;
            if (session == null || session.State != NetState.Connected || session.PlayerCount < 2 || id <= 0)
            {
                return;
            }
            Out.Reset();
            Out.UShort((ushort)id);
            session.Send(DropGone, Out, true);
        }

        /// <summary>A drop told while this PC loads the match: shown once it is in (it was lost, and the gun never seen here).</summary>
        private sealed class PendingDrop
        {
            public string Weapon;
            public Vector3 At, Velocity;
            public Quaternion Turn;
            public int Ammo = -1, Spare = -1;
            public int State, PartnerLoaded = -1;
        }

        private static readonly Dictionary<int, PendingDrop> PendingDrops = new Dictionary<int, PendingDrop>();

        private static void ShowDrop(byte sender, ref NetReader r)
        {
            int key = sender << 16 | r.UShort();
            string weapon = r.String(160);
            Vector3 at = r.Vector();
            Quaternion turn = r.Rotation();
            Vector3 velocity = r.SmallVector();
            int ammo = -1, spare = -1, state = 0, partner = -1;
            if (r.Remaining > 0)
            {
                ammo = Mathf.Clamp(r.VarInt(), -1, 10000);
                spare = Mathf.Clamp(r.VarInt(), -1, 100000);
            }
            if (r.Remaining > 0)
            {
                state = r.Byte(); // (its put-down state, from 1.20.12: none from an older version)
                partner = Mathf.Clamp(r.VarInt() - 1, -1, 1000);
            }
            if (_loading && Finite(at) && Finite(velocity) && PendingDrops.Count < 64)
            {
                PendingDrops[key] = new PendingDrop { Weapon = weapon, At = at, Turn = turn, Velocity = velocity, Ammo = ammo, Spare = spare, State = state, PartnerLoaded = partner };
                return;
            }
            ShowDropNow(key, weapon, at, turn, velocity, ammo, spare, state, partner);
        }

        /// <summary>The drops told while this PC loaded, now that the match is in.</summary>
        private static void ShowPendingDrops()
        {
            if (PendingDrops.Count == 0 || Weapons.WeaponSystem.Instance == null || Weapons.WeaponSystem.Instance.Drops == null)
            {
                return; // (none, or the match's weapon system not up yet: next frame)
            }
            foreach (KeyValuePair<int, PendingDrop> kv in PendingDrops.ToArray())
            {
                ShowDropNow(kv.Key, kv.Value.Weapon, kv.Value.At, kv.Value.Turn, kv.Value.Velocity, kv.Value.Ammo, kv.Value.Spare, kv.Value.State, kv.Value.PartnerLoaded);
            }
            PendingDrops.Clear();
        }

        private static void ShowDropNow(int key, string weapon, Vector3 at, Quaternion turn, Vector3 velocity, int ammo = -1, int spare = -1, int state = 0,
                                        int partner = -1)
        {
            Weapons.WeaponSystem system = Weapons.WeaponSystem.Instance;
            if (!InMatch || _loading || system == null || system.Drops == null || !Finite(at) || !Finite(velocity) || ShownDrops.Count > 64)
            {
                return;
            }
            WeaponManager.WeaponEntry entry = EntryNamed(weapon);
            if (entry == null)
            {
                return; // (a weapon this PC lacks: logged once by EntryNamed)
            }
            if (ShownDrops.TryGetValue(key, out Weapons.DroppedWeapon old))
            {
                system.Drops.RemoveShown(old);
            }
            Weapons.DroppedWeapon shown = system.Drops.Show(entry, new Runtime.RigidPose(at, turn), velocity, ammo, spare);
            if (shown != null)
            {
                shown.MagOut = (state & 1) != 0;
                shown.SlideBack = (state & 2) != 0;
                shown.SlideHome = (state & 4) != 0;
                shown.EmptyChamber = (state & 8) != 0;
                shown.PartnerLoaded = partner;
                if (shown.MagOut)
                {
                    Weapons.WeaponDrops.HideMagazine(shown); // (drawn without it, as its owner's lies)
                }
                ShownDrops[key] = shown;
            }
        }

        internal static void OnThrown(Projectile p, Vector3 velocity)
        {
            NetSession session = _session;
            Actor player = LocalPlayer.actor;
            if (session == null || session.State != NetState.Connected || session.PlayerCount < 2 || p == null || player == null || p.sourceWeapon == null
                || player.weapons == null || _applying)
            {
                return;
            }
            int slot = Array.IndexOf(player.weapons, p.sourceWeapon);
            if (slot < 0)
            {
                return;
            }
            Out.Reset();
            Out.Byte((byte)slot);
            Out.Vector(p.transform.position);
            // (Up to 150 m/s: a throw from a car or a jet leaves faster than 60, and the others saw it at 60, landing short; throw scout.)
            Out.SmallVector(Vector3.ClampMagnitude(velocity, MaxThrowSpeed));
            session.Send(Thrown, Out, true);
        }

        private const float MaxThrowSpeed = 150f;

        private static void ShowThrow(byte sender, ref NetReader r)
        {
            int slot = r.Byte();
            Vector3 from = r.Vector(), velocity = r.SmallVector();
            if (!Remotes.TryGetValue(sender << 16, out Remote thrower) || thrower.Actor == null || thrower.Actor.dead || !InMatch
                || !Finite(velocity) || !Finite(from) || velocity.sqrMagnitude > (MaxThrowSpeed + 1f) * (MaxThrowSpeed + 1f))
            {
                return;
            }
            Actor a = thrower.Actor;
            // (From near his soldier, wherever the told place is: a made-up message does not drop grenades across the map.)
            if ((from - a.CenterPosition()).sqrMagnitude > 3f * 3f)
            {
                from = a.CenterPosition() + Vector3.up * 0.4f;
            }
            Weapon weapon = a.weapons != null && slot < a.weapons.Length ? a.weapons[slot] : null;
            if (weapon == null || weapon.configuration == null || weapon.configuration.projectilePrefab == null)
            {
                return;
            }
            Vector3 dir = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : a.transform.forward;
            // (The weapon knows its thrower before the projectile starts: the projectile takes its side and what it may hit
            // from the weapon as it starts travelling, and a stand-in's weapon with no thrower set made one of nobody's side
            // that could hit its own; scout, 2026-11-10.)
            Actor creditBefore = weapon.killCredit;
            weapon.killCredit = a;
            Projectile p;
            try
            {
                p = weapon.SpawnProjectile(dir, from, false);
            }
            finally
            {
                weapon.killCredit = creditBefore;
            }
            if (p == null)
            {
                return;
            }
            p.killCredit = a; // (his: what it does to this PC's soldiers is dropped here and decided on his PC)
            p.velocity = velocity;
            p.transform.rotation = Quaternion.LookRotation(dir);
            if (p is RigidbodyProjectile)
            {
                Rigidbody body = p.GetComponent<Rigidbody>();
                if (body != null && !body.isKinematic)
                {
                    body.velocity = velocity;
                }
            }
            if (weapon is ThrowableWeapon && (thrower.Pose == null || !thrower.Pose.Fresh))
            {
                // (A player without a headset: his soldier throws as the game's do. A VR player's arms are where he really moved them.)
                if (weapon.projectileSpeed > 12f)
                {
                    a.EmoteThrow();
                }
                else
                {
                    a.EmoteToss();
                }
            }
            ThrowsShown++;
        }

        private static bool _switching;

        /// <summary>
        /// A stand-in holds the weapon its owner holds: its own AI's choice of another (for what it sees here) is not taken. Both
        /// switched it back and forth twice a second, and which gun was in its hands at a given moment was chance (net check,
        /// 2026-11-10: "he drew his sidearm: in the stand-in's hands 76 EAGLE" in two runs of five).
        /// </summary>
        private static bool OnSwitchWeapon(Actor __instance)
        {
            return _switching || !_anyRemote || !ByActor.TryGetValue(__instance, out Remote r) || r.Slot < 0 && !(r.Holstered && !__instance.IsSeated());
        }

        /// <summary>The shooter's PC decides (see the class's summary). False: the game's own damage is not run here.</summary>
        private static bool OnDamage(Actor __instance, DamageInfo info, ref bool __result)
        {
            if (!_anyRemote || _applying || _session == null)
            {
                return true;
            }
            Actor source = info.sourceActor;
            bool sourceRemote = source != null && ByActor.ContainsKey(source);
            if (ByActor.TryGetValue(__instance, out Remote victim))
            {
                if (source != null && !sourceRemote && Owned.TryGetValue(source, out Own shooter))
                {
                    SendHit(victim, shooter.Id, info);
                    if (source == LocalPlayer.actor && !__instance.dead && WouldTake(__instance, info))
                    {
                        // His hit marker, as on any soldier: the game's own Damage, which shows it, does not run on a stand-in (the
                        // hit is his owner's to apply), and a hit on another PC's soldier showed nothing (scout, 2026-11-11).
                        try
                        {
                            IngameUI.OnDamageDealt(info, new HitInfo(__instance), showHitIndicator: true);
                        }
                        catch (Exception)
                        {
                            // (the game's UI not up: no marker, nothing else)
                        }
                    }
                }
                __result = false;
                return false;
            }
            if (sourceRemote)
            {
                __result = false;
                return false;
            }
            return true;
        }

        // ---- the match's start ---------------------------------------------------------------------------------------

        private static void OnStartLevel(MapEntryData entry, GameModeParameters parameters)
        {
            if (_startingFromNet || _session == null || !_session.IsHost || entry == null || entry.isNoGameplayScene)
            {
                return;
            }
            try
            {
                RememberStart(entry, parameters ?? GameManager.instance.gameModeParameters);
                _session.Send(MatchStart, Out, true);
                StartTold.Clear();
                foreach (NetPlayer told in _session.Players)
                {
                    StartTold.Add(told.Id);
                }
                Clear(false);
                // (The last match's end forgotten: a restart on the same map has no scene change, and the old winner went on being told
                // and was shown as the new match loaded; match scout, 2026-12-02.)
                _ended = false;
                _winner = 0;
                _matchTold = 0;
                // (Until the new scene is there the old one's soldiers are still in the game's lists: not told as the new match's.)
                _loadingSince = -1f; // (the 90 s guard from this start, not from a load before it)
                _loading = true;
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-start", "Multiplayer: the match's start could not be told: " + e);
            }
        }

        /// <summary>The map on this PC by the name the host gave (a built-in scene; a workshop map's file name). Null: not here.</summary>
        internal static MapEntryData FindMap(bool custom, string scene)
        {
            int cut = scene != null ? scene.IndexOf(KeySeparator) : -1;
            ulong mod = cut >= 0 && ulong.TryParse(scene.Substring(cut + 1), out ulong id) ? id : 0ul;
            if (cut >= 0)
            {
                scene = scene.Substring(0, cut);
            }
            MapEntryData first = null;
            foreach (MapEntryData m in custom ? ModManager.AllCustomMaps() : ModManager.AllBuiltInMaps())
            {
                if (m == null || string.IsNullOrEmpty(m.sceneName))
                {
                    continue;
                }
                string name = custom ? Path.GetFileName(m.sceneName) : m.sceneName;
                if (!string.Equals(name, scene, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (mod == 0ul || m.sourceMod != null && m.sourceMod.IsWorkshopItem() && m.sourceMod.workshopItemId.m_PublishedFileId == mod)
                {
                    return m;
                }
                first = first ?? m;
            }
            if (first != null)
            {
                Log.WarnOnce("net-othermap:" + scene, $"Multiplayer: the host's map '{scene}' of workshop {mod} is not on this PC; another mod's map of that file name is loaded.");
                return first;
            }
            return custom ? null : MapEntryData.CreateBasicBuiltIn(scene);
        }

        private static void StartFromHost(ref NetReader r)
        {
            _backPending = false; // (a new start from him: the earlier leaving is no longer the last word)
            _pendingWinner = -9;
            bool custom = r.Bool();
            string scene = r.String(512);
            string modeName = r.String(128);
            bool night = r.Bool();
            int team = r.Byte();
            float respawn = r.Float();
            int length = r.Byte();
            TakeRules(ref r); // (before the level starts: the game spawns the mutators and skins the teams as it starts)
            MapEntryData map = FindMap(custom, scene);
            if (map == null)
            {
                int cut = scene.IndexOf(KeySeparator);
                string file = Path.GetFileNameWithoutExtension(cut >= 0 ? scene.Substring(0, cut) : scene);
                string where = cut >= 0 ? $" (workshop item {scene.Substring(cut + 1)})" : "";
                UI.UISystem.Instance?.Notice?.Show($"The host started on a map this PC does not have: {file}{where}. Subscribe to it and join again.", 12f);
                Log.Warn("Multiplayer: the host's map is not on this PC: " + scene);
                GiveRulesBack(); // (no match here: the host's mutators and skins stayed this PC's, in its own menu too, until the session ended)
                // Out of the match this PC was in: it stayed on the old map, and the host's new soldiers, numbered from 1 again, took over
                // its stand-ins and his flags were set on the old map by their order (multiplayer scout, 2026-11-12).
                Clear(true);
                if (InMatch)
                {
                    GameManager.ReturnToMenu();
                }
                return;
            }
            GameModeInfo mode = Sandbox.Sandbox.ModeByName(modeName)
                                ?? GameManager.instance.officialGameModes.FirstOrDefault(m => m != null && string.Equals(m.name, modeName, StringComparison.OrdinalIgnoreCase));
            GameModeParameters p = mode != null ? GameModeParameters.CreateForGameMode(mode) : GameModeParameters.GetDefault();
            if (mode == null && !string.IsNullOrEmpty(modeName))
            {
                // (A mod's game mode this PC lacks: the game's default mode was taken with nothing said, and the two PCs played two
                // modes. Modded multiplayer hunt, 2026-11-11.)
                UI.UISystem.Instance?.Notice?.Show($"The host plays the game mode '{modeName}', which this PC does not have: the default mode is played here. Get the host's mods.", 12f);
                Log.Warn($"Multiplayer: the host's game mode '{modeName}' is not on this PC; the default mode is played here.");
            }
            // None of this PC's own soldiers: the host's are shown here.
            p.configuration.SetInt("countTeam0", 0);
            p.configuration.SetInt("countTeam1", 0);
            p.configuration.SetFloat("respawnTime", Mathf.Clamp(respawn, 1f, 120f));
            p.configuration.SetDropdown("gameLength", length);
            p.nightMode = night;
            // (The joined player's own choice of side: the host's, or against him; Multiplayer.OtherSide, from his panel.)
            // (The team off the wire, 0 or 1 from a host of this build: clamped on both branches, not only the other side's; round 11 scout.)
            p.playerTeam = Multiplayer.OtherSide ? 1 - Mathf.Clamp(team, 0, 1) : Mathf.Clamp(team, 0, 1);
            Clear(false);
            _loadingSince = -1f; // (a new start during a load: the 90 s guard counted from the first and let go mid-load; match scout)
            _loading = true;
            _startingFromNet = true;
            try
            {
                Log.Info($"Multiplayer: the host starts {scene} ({modeName}{(night ? ", night" : "")}).");
                GameManager.StartLevel(map, p);
            }
            catch (Exception)
            {
                _loading = false; // (no level is loading after all: left on, nothing of the session was told or kept again until it ended)
                throw;
            }
            finally
            {
                _startingFromNet = false;
            }
        }

        // ---- what is told ---------------------------------------------------------------------------------------------

        private static void OnMessage(byte kind, byte sender, ref NetReader r)
        {
            // From a player of the session only: a state on the unreliable way may arrive after its sender's leaving was told on
            // the reliable one, and made his stand-ins anew for six seconds, a body left behind (scout, 2026-11-11).
            if (_session != null && _session.Player(sender) == null)
            {
                return;
            }
            try
            {
                switch (kind)
                {
                    case MatchStart:
                        if (sender == 0 && _session != null && !_session.IsHost)
                        {
                            StartFromHost(ref r);
                        }
                        break;
                    case ActorInfo:
                    {
                        Remote remote = Get(sender, r.UShort());
                        remote.Name = r.String(64);
                        string weapon = r.String(128);
                        remote.WeaponChanged |= remote.HasInfo && weapon != remote.Weapon;
                        remote.Weapon = weapon;
                        if (r.Remaining > 0)
                        {
                            // All he carries (the user, 2026-11-10: "gun hands with then gun models etc and inventory ... should be seen").
                            int slot = r.Byte();
                            int n = Mathf.Min(r.Byte(), 5);
                            var carried = new string[5];
                            for (int i = 0; i < n; i++)
                            {
                                carried[i] = r.String(128);
                            }
                            remote.WeaponChanged |= remote.HasInfo && (remote.Loadout == null || slot != remote.Slot || !carried.SequenceEqual(remote.Loadout));
                            remote.Loadout = carried;
                            remote.Slot = slot < 5 ? slot : -1;
                            remote.Holstered = slot == HolsteredSlot;
                        }
                        // (A byte more from 1.19.70: his name hidden from the other team; an older sender's word ends before it: shown.)
                        remote.HideName = r.Remaining > 0 && r.Byte() != 0;
                        remote.HasInfo = true;
                        break;
                    }
                    case ActorStates:
                    {
                        int count = r.Byte();
                        // (A packet that came after a newer one of the same sender is left out: a battle's soldiers go in two or more packets
                        // a tick, and a late one slid them back a tick and a dead one up again; states scout, 2026-12-01.)
                        if (r.Remaining == count * StateBytes + 1 && StaleStates(sender, r.PeekLast()))
                        {
                            break;
                        }
                        for (int i = 0; i < count; i++)
                        {
                            Remote remote = Get(sender, r.UShort());
                            int toldFlags = r.Byte();
                            toldFlags |= r.Byte() << 8;
                            Vector3 told = r.Vector();
                            if (Finite(told) && told.sqrMagnitude <= 1e10f)
                            {
                                remote.Flags = toldFlags; // (only with a place: a left-out entry's flags knocked him over where he last stood; scout)
                            }
                            if (!Finite(told) || told.sqrMagnitude > 1e10f)
                            {
                                // A place no map has (a broken or forged word): its entry read to its end and left out, his last place kept;
                                // a NaN went on into his spawn, his stand-up ray and every frame's placing (multiplayer scout, 2026-11-24).
                                r.Byte(); r.Byte(); r.Byte(); r.Byte(); r.Byte();
                                continue;
                            }
                            // (What he is shown at against the new word: faded out while he is carried, see the ladder and jump placing.)
                            // (Only while he is carried: a walking stand-in's lag behind the word went into the air with him at a jump,
                            // and glided out at 30 m/s; held to 0.6 m; scout.)
                            Vector3 shownOff = remote.Carried && remote.Actor != null && remote.HasState ? remote.Actor.Position() - told : Vector3.zero;
                            remote.AirOffset = Vector3.ClampMagnitude(shownOff, 0.6f);
                            remote.Position = told;
                            float vx = (sbyte)r.Byte() / 10f, vz = (sbyte)r.Byte() / 10f, vy = (sbyte)r.Byte() / 5f;
                            remote.Velocity = new Vector3(vx, vy, vz);
                            Vector3 moved = remote.Position - remote.Anchor;
                            moved.y = 0f;
                            if (moved.sqrMagnitude > 0.2f * 0.2f)
                            {
                                remote.Anchor = remote.Position;
                                remote.AnchorAt = Time.unscaledTime;
                                remote.Moving = true;
                            }
                            else if (Time.unscaledTime - remote.AnchorAt > 0.5f)
                            {
                                remote.Moving = false;
                            }
                            remote.Yaw = r.Byte() / 256f * 360f;
                            remote.Pitch = (sbyte)r.Byte() / 127f * 90f;
                            remote.Heard = Time.unscaledTime;
                            remote.HasState = true;
                        }
                        break;
                    }
                    case Hit:
                        TakeHit(sender, ref r);
                        break;
                    case Thrown:
                        ShowThrow(sender, ref r);
                        break;
                    case Dropped:
                        ShowDrop(sender, ref r);
                        break;
                    case ShownDropTaken:
                        TakeShownDropTaken(sender, ref r);
                        break;
                    case SandboxVehicle:
                        TakeVehicleAsked(sender, ref r);
                        break;
                    case SandboxSoldiers:
                        TakeSoldiersAsked(sender, ref r);
                        break;
                    case Detonated:
                        TakeDetonated(sender);
                        break;
                    case KilledBy:
                        TakeKill(sender, ref r);
                        break;
                    // (The vehicles' kinds in one group, each other kind on its own: the pings' case, put inside this group in 1.17.12, took
                    // five of the vehicles' seven kinds, and the scores' after it: no vehicle reached a joined PC; multiplayer scout,
                    // 2026-11-12.)
                    case VehicleInfo:
                    case VehicleStates:
                    case VehicleGone:
                    case VehicleSeat:
                    case VehicleOwner:
                    case VehicleHit:
                    case VehicleKilled:
                    case VehicleSeatRefused:
                        NetVehicles.OnMessage(kind, sender, ref r);
                        break;
                    case Scores:
                        TakeScores(sender, ref r);
                        break;
                    case Pings:
                        if (sender == 0 && _session != null && !_session.IsHost)
                        {
                            TakePings(ref r);
                        }
                        break;
                    case DeathDropTaken:
                        TakeDeathDropTaken(ref r);
                        break;
                    case Spot:
                        NetSpots.Take(sender, ref r);
                        break;
                    case GiveRounds:
                        NetHandover.Take(sender, ref r);
                        break;
                    case Voice:
                        NetVoice.Take(sender, ref r);
                        break;
                    case DropSpare:
                    {
                        int key = sender << 16 | r.UShort();
                        int spare = Mathf.Clamp(r.VarInt() - 1, -1, 100000);
                        if (PendingDrops.TryGetValue(key, out PendingDrop pending))
                        {
                            pending.Spare = spare; // (still to be shown: it shows with it)
                        }
                        if (ShownDrops.TryGetValue(key, out Weapons.DroppedWeapon shown) && shown != null)
                        {
                            shown.Spare = spare;
                        }
                        break;
                    }
                    case DropGone:
                    {
                        int key = sender << 16 | r.UShort();
                        PendingDrops.Remove(key);
                        if (ShownDrops.TryGetValue(key, out Weapons.DroppedWeapon gone))
                        {
                            ShownDrops.Remove(key);
                            Weapons.WeaponSystem.Instance?.Drops?.RemoveShown(gone);
                        }
                        break;
                    }
                    case NetMods.Kind:
                        NetMods.Take(sender, ref r, sender == 0 && _session != null && !_session.IsHost);
                        break;
                    case BackToMenu:
                        // The host left the match for the menu: so does everyone ("just follow what he does").
                        if (sender == 0 && _session != null && !_session.IsHost && InMatch && !_loading)
                        {
                            Log.Info("Multiplayer: the host went back to the menu.");
                            UI.UISystem.Instance?.Notice?.Show("The host went back to the menu.", 4f);
                            GameManager.ReturnToMenu();
                        }
                        else if (sender == 0 && _session != null && !_session.IsHost && _loading)
                        {
                            // (Still loading the match he just left: taken once it is loaded. It was dropped, and the joined
                            // player stood in the match alone; scout, 2026-11-10.)
                            _backPending = true;
                        }
                        break;
                    case MatchState:
                        if (sender == 0 && _session != null && !_session.IsHost)
                        {
                            TakeMatchState(ref r);
                        }
                        break;
                    case VrPose:
                        NetAvatar.Read(Get(sender, 0), ref r);
                        break;
                    case Knock:
                    {
                        ushort id = r.UShort();
                        Vector3 force = r.Vector();
                        Actor mine = id == 0 ? LocalPlayer.actor : OwnedById.TryGetValue(id, out Actor own) ? own : null;
                        bool sane = !float.IsNaN(force.x) && !float.IsNaN(force.y) && !float.IsNaN(force.z) && force.sqrMagnitude <= 5000f * 5000f + 1f;
                        if (mine != null && !mine.dead && !mine.fallenOver && sane)
                        {
                            _applying = true;
                            try
                            {
                                mine.KnockOver(force);
                            }
                            finally
                            {
                                _applying = false;
                            }
                        }
                        break;
                    }
                    case LobbyState:
                        if (sender == 0 && _session != null && !_session.IsHost)
                        {
                            int n = Mathf.Min(r.Byte(), 12);
                            var lines = new string[n];
                            for (int i = 0; i < n; i++)
                            {
                                lines[i] = r.String(200);
                            }
                            Multiplayer.SetHostLines(lines);
                        }
                        break;
                    case NeedInfo:
                        // Someone sees my soldiers move and does not know what they are (he loaded the map after I told it,
                        // and a new scene forgets the old one's soldiers): each is told again.
                        foreach (Own own in Owned.Values)
                        {
                            own.Told = false;
                        }
                        break;
                }
            }
            catch (NetFormatException e)
            {
                Log.WarnOnce("net-format-" + kind, $"Multiplayer: a message of kind {kind} from player {sender} could not be read: {e.Message}");
            }
            catch (Exception e)
            {
                // (The game's own code under a message, a hit's damage or a level's start: its throw ended the session's update
                // for the frame and, over Steam, lost the rest of the batch. Review of 2026-11-10.)
                Log.WarnOnce("net-handler-" + kind, $"Multiplayer: acting on a message of kind {kind} from player {sender} threw: {e}");
            }
        }

        /// <summary>The most soldiers of one player's that are stood in for (the game's largest matches have some hundreds in all).</summary>
        private const int MaxRemotesOfOne = 600;

        private static Remote Get(byte owner, ushort id)
        {
            int key = owner << 16 | id;
            if (!Remotes.TryGetValue(key, out Remote r))
            {
                // No more of one player's soldiers than a match has: every number a message names became a stand-in, a soldier
                // made for each, a thousand in one frame from one message after another (scout, 2026-11-11). What is over the
                // count is read into a spare that is kept nowhere.
                int ofOwner = 0;
                foreach (Remote other in Remotes.Values)
                {
                    ofOwner += other.Owner == owner && Time.unscaledTime - other.Heard < 60f ? 1 : 0; // (heard in the last minute: the long dead of a match with scripted waves filled the count, and no new soldier was shown; multiplayer scout)
                }
                if (ofOwner >= MaxRemotesOfOne)
                {
                    Log.WarnOnce("net-remotes-" + owner, $"Multiplayer: player {owner} tells of more than {MaxRemotesOfOne} soldiers; the rest are left out.");
                    return new Remote { Owner = owner, Id = id };
                }
                r = new Remote { Owner = owner, Id = id };
                Remotes[key] = r;
                if (id == 0)
                {
                    TellOwnDrops(owner); // (his own soldier, told for the first time: he is in the match now)
                }
            }
            return r;
        }

        private static void SendHit(Remote victim, ushort shooter, DamageInfo info)
        {
            Out.Reset();
            Out.UShort(victim.Id);
            Out.UShort(shooter);
            Out.Float(info.healthDamage);
            Out.Float(info.balanceDamage);
            Out.Byte((byte)((info.isSplashDamage ? 1 : 0) | (info.isPiercing ? 2 : 0) | (info.isCriticalHit ? 4 : 0) | (info.isKick ? 8 : 0)));
            Out.Byte((byte)info.type);
            Out.Vector(info.point);
            Out.SmallVector(info.direction);
            Out.SmallVector(info.impactForce);
            _session.SendTo(victim.Owner, Hit, Out, true);
        }

        /// <summary>
        /// A stand-in's side changed, its hitboxes with it: the game sets a hitbox's team once at its start, and a soldier switched
        /// sides kept his old one, so the shooter's PC judged friendly fire on him by the old side (damage scout, 2026-11-12).
        /// </summary>
        private static void SetTeamAndHitboxes(Actor a, int team)
        {
            a.SetTeam(team);
            foreach (Hitbox h in a.GetComponentsInChildren<Hitbox>(true)) // (a side change is rare: looked up then only)
            {
                h.team = team;
            }
        }

        private static bool Finite(Vector3 v) =>
            !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

        private static void TakeHit(byte sender, ref NetReader r)
        {
            ushort victimId = r.UShort();
            ushort shooterId = r.UShort();
            float health = r.Float(), balance = r.Float();
            int flags = r.Byte();
            int type = r.Byte();
            Vector3 point = r.Vector(), direction = r.SmallVector(), force = r.SmallVector();
            Actor victim = victimId == 0 ? LocalPlayer.actor : OwnedById.TryGetValue(victimId, out Actor a) ? a : null;
            if (victim == null || victim.dead || float.IsNaN(health) || health < 0f || health > 100000f)
            {
                return;
            }
            // (Not in the first half second of a new life: a shot at his last one, come late, hurt the soldier respawned into the same
            // body; damage scout, 2026-11-12.)
            // (The player too: his own record has its AliveSince, and a late shot at his last life hurt his new one; hits scout, 2026-12-01.)
            if (Owned.TryGetValue(victim, out Own life) && Time.unscaledTime - life.AliveSince < 0.5f)
            {
                return;
            }
            // (Numbers that are none: a hit's push or place that is not a number went into the ragdoll's physics as it came.)
            if (float.IsNaN(balance) || float.IsInfinity(balance))
            {
                balance = 0f;
            }
            balance = Mathf.Clamp(balance, -100000f, 100000f); // (bounded as the health and the push are)
            if (!Finite(point))
            {
                point = victim.CenterPosition();
            }
            direction = Finite(direction) ? direction : Vector3.zero;
            force = Finite(force) ? Vector3.ClampMagnitude(force, 100000f) : Vector3.zero;
            Remotes.TryGetValue(sender << 16 | shooterId, out Remote shooter);
            var info = new DamageInfo(Enum.IsDefined(typeof(DamageInfo.DamageSourceType), type) ? (DamageInfo.DamageSourceType)type : DamageInfo.DamageSourceType.Unknown,
                                      shooter != null ? shooter.Actor : null, null)
            {
                healthDamage = health, balanceDamage = balance, isSplashDamage = (flags & 1) != 0, isPiercing = (flags & 2) != 0,
                isCriticalHit = (flags & 4) != 0, isKick = (flags & 8) != 0, point = point, direction = direction, impactForce = force
            };
            _applying = true;
            try
            {
                victim.Damage(info);
            }
            finally
            {
                _applying = false;
            }
            if (victim.dead && _session != null)
            {
                // Killed by this hit: his PC is told, so the kill is counted there (the kills, the streak, the end of match's numbers;
                // the stand-in only died "of nothing" there, and a player never got a kill of another PC's soldier; scout, 2026-11-11).
                Out.Reset();
                Out.UShort(shooterId);
                Out.UShort(victimId);
                Out.Byte((byte)info.type); // (the kind of the kill: a blow or a kick counted as a shot; multiplayer scout)
                _session.SendTo(sender, KilledBy, Out, true);
            }
        }

        /// <summary>The PC of a soldier I hit says my hit killed him: counted as my kill, as the game counts its own.</summary>
        private static void TakeKill(byte sender, ref NetReader r)
        {
            ushort shooterId = r.UShort();
            ushort victimId = r.UShort();
            Actor player = LocalPlayer.actor;
            if (shooterId != 0 || player == null || GameManager.gameResultsTracker == null)
            {
                return; // (only the player's own kills are counted by the game; his soldiers' are theirs)
            }
            Remotes.TryGetValue(sender << 16 | victimId, out Remote dead);
            Actor hit = dead != null ? dead.Actor : null;
            if (hit == null)
            {
                return;
            }
            DamageInfo.DamageSourceType kind = DamageInfo.DamageSourceType.Projectile;
            if (r.Remaining > 0)
            {
                int told = r.Byte();
                kind = Enum.IsDefined(typeof(DamageInfo.DamageSourceType), told) ? (DamageInfo.DamageSourceType)told : DamageInfo.DamageSourceType.Projectile;
            }
            var info = new DamageInfo(kind, player, player.activeWeapon);
            try
            {
                GameManager.gameResultsTracker.AddPlayerKill(info, hit);
                // (And the game's own kill handling: the "KILLED" line, its chime and his scoreboard row. Only the results counted it: his row
                // here had none of the kills he made on another PC's soldiers, and with the rows shared it overwrote the host's.)
                player.OnGotKill(hit);
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-kill", "Multiplayer: a kill could not be counted: " + e.Message);
            }
        }

        // ---- each frame -----------------------------------------------------------------------------------------------

        /// <summary>When the set-off charges are told to the others (game time, as the detonator's own delay; -1: none due).</summary>
        private static float _detonateTellAt = -1f;

        /// <summary>Once a frame (after the session's own update): my soldiers told, the others' stand-ins kept.</summary>
        internal static void Update()
        {
            NetSpots.Update(); // (also while the line is down: a mark still times out)
            if (_detonateTellAt >= 0f && Time.time >= _detonateTellAt)
            {
                OnDetonated(); // (the detonator's delay over: the others' copies go off with his own)
            }
            NetSession session = _session;
            NetVoice.Update(session); // (it closes the microphone when off, alone or not connected)
            if (session == null || session.State != NetState.Connected)
            {
                return;
            }
            // The match runs at one speed for everyone: no slow motion, no pause (a pause on one PC left its soldiers standing
            // still on all the others). (The user, 2026-11-10: "Slowmotion shouldnt work in multiplayer.")
            if (Time.timeScale != 1f && session.PlayerCount > 0)
            {
                GameManager.UnpauseGame();
                GameManager.SetTimeScale(1f);
            }
            if (session.IsHost && session.PlayerCount > 2 && Time.unscaledTime >= _nextPingTell)
            {
                // Each player's ping as the host measures it, for the others: a joined PC measures only its own to the host, and its
                // panel showed "..." for every other player.
                _nextPingTell = Time.unscaledTime + 2f;
                Out.Reset();
                int count = 0;
                foreach (NetPlayer p in session.Players)
                {
                    count += p.Id != session.LocalId && p.Ping >= 0 ? 1 : 0;
                }
                Out.Byte((byte)Mathf.Min(count, 255));
                int written = 0;
                foreach (NetPlayer p in session.Players)
                {
                    if (p.Id != session.LocalId && p.Ping >= 0 && written < 255)
                    {
                        Out.Byte(p.Id);
                        Out.UShort((ushort)Mathf.Clamp((int)(p.Ping * 1000.0), 0, 65535));
                        written++;
                    }
                }
                session.Send(Pings, Out, true);
            }
            if (session.IsHost && Time.unscaledTime >= _nextLobbyTell)
            {
                _nextLobbyTell = Time.unscaledTime + 0.5f;
                TellLobby(session);
            }
            // The host out of a match he was in (back in the menu, not loading the next one): the others are told to come along.
            // A level that never came (the start refused inside the game, the same scene started again with no change of scene):
            // loading for more than a minute and a half is over. Left on, nothing was told or kept for the rest of the session.
            if (_loading && _loadingSince < 0f)
            {
                _loadingSince = Time.unscaledTime;
            }
            else if (!_loading)
            {
                _loadingSince = -1f;
            }
            else if (Time.unscaledTime - _loadingSince > 90f)
            {
                _loading = false;
                _loadingSince = -1f;
                Log.WarnOnce("net-loading-long", "Multiplayer: a level said to be loading for 90 s; taken as loaded.");
            }
            if (_loading && _scenesSinceLoad > 0 && InMatch)
            {
                _loading = false; // (the map is in and the player in it)
            }
            if (!_loading)
            {
                _scenesSinceLoad = 0;
            }
            NetMods.Keep(session); // (the host's mods told again when they change)
            bool inMatchNow = InMatch && !_loading;
            if (session.IsHost && _hostWasInMatch && !inMatchNow && !_loading && session.PlayerCount > 1)
            {
                Out.Reset();
                session.Send(BackToMenu, Out, true);
                _lastStart = null;
                Multiplayer.Map = "";
                Multiplayer.Mode = "";
            }
            if (session.IsHost && inMatchNow && _lastStart != null)
            {
                foreach (NetPlayer late in session.Players)
                {
                    if (late.Id != session.LocalId && StartTold.Add(late.Id))
                    {
                        Out.Reset();
                        Out.Bytes(_lastStart, 0, _lastStart.Length);
                        session.SendTo(late.Id, MatchStart, Out, true);
                    }
                }
            }
            _hostWasInMatch = inMatchNow;
            Multiplayer.InMatch = InMatch && !_loading;
            if (!InMatch || _loading)
            {
                if (!_loading)
                {
                    PendingDrops.Clear(); // (in the menus: a load that ended there has no match to show them in)
                }
                if (Remotes.Count > 0 || Owned.Count > 0)
                {
                    Clear(false);
                }
                return;
            }
            ShowPendingDrops();
            if (_pendingWinner != -9)
            {
                // (The host's end came while this PC loaded: kept, the joined player never saw who won; match scout, 2026-12-01.)
                int won = _pendingWinner;
                _pendingWinner = -9;
                if (_backPending)
                {
                    UI.UISystem.Instance?.Notice?.Show(won < 0 ? "The match ended in a draw." : $"The match ended: team {(won == 0 ? "Eagle" : "Raven")} won.", 6f);
                }
                else if (!VictoryUi.GameHasEnded())
                {
                    _takingEnd = true;
                    try
                    {
                        VictoryUi.EndGame(won);
                        EndTaken = true;
                    }
                    finally
                    {
                        _takingEnd = false;
                    }
                }
            }
            if (_backPending)
            {
                _backPending = false;
                if (_session != null && !_session.IsHost)
                {
                    Log.Info("Multiplayer: the host went back to the menu while this PC was loading; following now.");
                    UI.UISystem.Instance?.Notice?.Show("The host went back to the menu.", 4f);
                    GameManager.ReturnToMenu();
                    return;
                }
            }
            // (A new match is told by its new player: the actor manager is the same object in every match.)
            bool newMatch = !ReferenceEquals(_vehiclesOffFor, LocalPlayer.actor);
            if (newMatch || Time.unscaledTime >= _nextVehicleSweep)
            {
                _vehiclesOffFor = LocalPlayer.actor;
                _nextVehicleSweep = Time.unscaledTime + 5f;
                if (!NetVehicles.Enabled || !session.IsHost)
                {
                    NoVehicles(newMatch);
                }
            }
            if (!session.IsHost && (newMatch || Time.unscaledTime >= _nextOwnSweep))
            {
                _nextOwnSweep = Time.unscaledTime + 1f;
                NoOwnSoldiers();
            }
            if (Time.unscaledTime >= _nextSend)
            {
                // Twice as often on a LAN or this PC (the splitscreen copies): over Steam 15 a second hides its jitter, side by side on one
                // screen it showed each player's soldier well behind his own view (the user, 2026-11-15: "very very delayed").
                // (A splitscreen copy tells only its own player, over this PC: 60 a second costs nothing, and the others see him a frame
                // sooner. The host stays at 30: it tells every AI soldier too, on player 1's frames.)
                _nextSend = Time.unscaledTime + (Multiplayer.OverSteam ? SendEvery : Local.SplitGames.IsClient ? SendEvery * 0.25f : SendEvery * 0.5f);
                if (session.PlayerCount > 1)
                {
                    TellMine(session);
                }
            }
            NetAvatar.Tell(session);
            // (The palm slap: a high five felt in the hand, checked each frame; wave 55)
            NetAvatar.PalmSlap();
            try
            {
                NetVehicles.Update(session);
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-vehicles-update", "Multiplayer: the shared vehicles' update threw: " + e);
            }
            if (session.PlayerCount > 1 && Time.unscaledTime >= _nextScoreTell)
            {
                bool all = Time.unscaledTime >= _nextScoreAll;
                _nextScoreTell = Time.unscaledTime + 2f;
                if (all)
                {
                    _nextScoreAll = Time.unscaledTime + 10f;
                }
                TellScores(session, all);
            }
            if (session.IsHost && Time.unscaledTime >= _nextMatchTell)
            {
                _nextMatchTell = Time.unscaledTime + 1f;
                TellMatchState(session);
            }
            KeepRemotes();
        }

        // ---- the match's state: the host's flags and the host's end --------------------------------------------------

        private static readonly List<CapturePoint> HeldFlags = new List<CapturePoint>();
        private static float _nextMatchTell, _matchToldAt;
        private static int _matchTold;
        private static bool _ended, _takingEnd;
        private static int _winner;

        /// <summary>The check's: how often the host's flags were put on this PC's, and whether the host's end was taken.</summary>
        internal static int FlagsTaken, ScoreTaken;

        /// <summary>On a PC that joined, the fallen are counted by the host: its own count of tickets is held back (the host's is shown).</summary>
        private static bool OnDrainTicket() => _session == null || _session.IsHost;
        internal static bool EndTaken;

        /// <summary>
        /// The match's end is the host's (each PC counted its own flags and losses, and could call a victory nobody else saw):
        /// on a PC that joined, the game's own end is held back; the host's is told and shown here.
        /// </summary>
        private static bool OnEndGame(int winner)
        {
            if (_session == null || _takingEnd)
            {
                return true;
            }
            if (!_session.IsHost)
            {
                return false;
            }
            _ended = true;
            _winner = winner;
            _nextMatchTell = 0f;
            return true;
        }

        /// <summary>Who holds each flag and whether the match is over, once a second from the host; sent when changed, and every five seconds.</summary>
        private static void TellMatchState(NetSession session)
        {
            SpawnPoint[] points = ActorManager.instance.spawnPoints;
            if (points == null || session.PlayerCount < 2)
            {
                return;
            }
            int hash = _ended ? 7 + _winner : 3;
            if (GameModeBase.activeGameMode is BattleMode scored && scored.tickets != null)
            {
                hash = hash * 31 + scored.tickets[0] * 7 + scored.tickets[1] * 13 + scored.remainingBattalions[0] * 101 + scored.remainingBattalions[1] * 1009;
            }
            foreach (SpawnPoint point in points)
            {
                hash = hash * 31 + (point != null ? point.owner + 2 : 0);
                if (point is CapturePoint progress)
                {
                    hash = hash * 31 + Mathf.RoundToInt(progress.control * 20f) * 3 + progress.pendingOwner + 1; // (a flag being taken: told each second)
                }
            }
            if (hash == _matchTold && Time.unscaledTime - _matchToldAt < 5f)
            {
                return;
            }
            _matchTold = hash;
            _matchToldAt = Time.unscaledTime;
            Out.Reset();
            Out.Byte((byte)Mathf.Min(points.Length, 255));
            for (int i = 0; i < points.Length && i < 255; i++)
            {
                Out.Byte((byte)(points[i] != null ? points[i].owner + 2 : 0));
            }
            Out.Bool(_ended);
            Out.Byte((byte)Mathf.Clamp(_winner + 2, 0, 255));
            // The score, for the mode that has one known here (Battle: battalions and tickets a side).
            if (GameModeBase.activeGameMode is BattleMode battle && battle.tickets != null)
            {
                Out.Byte(1);
                for (int team = 0; team < 2; team++)
                {
                    Out.Byte((byte)Mathf.Clamp(battle.remainingBattalions[team], 0, 255));
                    Out.VarInt(battle.tickets[team]);
                }
            }
            else
            {
                Out.Byte(0);
            }
            // Each flag's progress: how far up its pole and for whom (a joined PC's flags change hands only by the host's word, and
            // their bars stood still while someone took one; the multiplayer ideas, 2026-11-11).
            Out.Byte((byte)Mathf.Min(points.Length, 255));
            for (int i = 0; i < points.Length && i < 255; i++)
            {
                CapturePoint progress = points[i] as CapturePoint;
                Out.Byte((byte)(progress != null ? Mathf.RoundToInt(Mathf.Clamp01(progress.control) * 255f) : 255));
                Out.Byte((byte)(progress != null ? Mathf.Clamp(progress.pendingOwner + 2, 0, 3) : 0));
            }
            session.Send(MatchState, Out, true);
        }

        private static void TakeMatchState(ref NetReader r)
        {
            int n = r.Byte();
            SpawnPoint[] points = InMatch && !_loading ? ActorManager.instance.spawnPoints : null;
            for (int i = 0; i < n; i++)
            {
                int owner = r.Byte() - 2;
                // (The same map on both PCs has the same flags in the same order. A flag held differently here is given to who
                // holds it on the host's PC: this PC's own counting is only a guess between two tellings.)
                if (points != null && i < points.Length && points[i] is CapturePoint capture && capture.canCapture)
                {
                    // (This PC's own counting of who stands at a flag took it neutral and back between two tellings, with the
                    // "captured" banner each time: flags change hands here only when the host says so.)
                    capture.canCapture = false;
                    HeldFlags.Add(capture);
                }
                if (points != null && i < points.Length && points[i] != null && owner >= -1 && owner <= 1 && points[i].owner != owner)
                {
                    points[i].SetOwner(owner);
                    FlagsTaken++;
                }
            }
            bool ended = r.Bool();
            int winner = r.Byte() - 2;
            if (winner < -1 || winner > 1)
            {
                winner = -1; // (the host sends 1 to 3: anything else is no team; net scout)
            }
            if (r.Remaining > 0 && r.Byte() == 1)
            {
                int[] battalions = new int[2], tickets = new int[2];
                for (int team = 0; team < 2; team++)
                {
                    battalions[team] = r.Byte();
                    tickets[team] = r.VarInt();
                }
                // The host's score shown here: this PC's own counting of the fallen is held back (OnDrainTicket).
                if (points != null && GameModeBase.activeGameMode is BattleMode battle && battle.tickets != null)
                {
                    for (int team = 0; team < 2; team++)
                    {
                        bool newWave = battle.remainingBattalions[team] != Mathf.Clamp(battalions[team], 0, 3);
                        battle.remainingBattalions[team] = Mathf.Clamp(battalions[team], 0, 3);
                        battle.tickets[team] = tickets[team];
                        if (newWave)
                        {
                            battle.UpdateInfantryPanels(team);
                        }
                        if (battle.remainingBattalions[team] > 0)
                        {
                            battle.UpdateTicketLabel(team);
                        }
                    }
                    ScoreTaken++;
                }
            }
            if (r.Remaining > 0)
            {
                int m = r.Byte();
                for (int i = 0; i < m; i++)
                {
                    float control = r.Byte() / 255f;
                    int pending = r.Byte() - 2;
                    if (points != null && i < points.Length && points[i] is CapturePoint progress && pending >= -1 && pending <= 1)
                    {
                        progress.control = control;
                        if (progress.pendingOwner != pending)
                        {
                            progress.SetPendingOwner(pending);
                        }
                        if (progress.flagRenderer != null)
                        {
                            progress.flagRenderer.enabled = control > 0f;
                        }
                    }
                }
            }
            if (ended && points == null && _loading)
            {
                _pendingWinner = winner; // (shown once the map is in: see the frame's check)
            }
            if (ended && points != null && !VictoryUi.GameHasEnded())
            {
                _takingEnd = true;
                try
                {
                    VictoryUi.EndGame(winner);
                    EndTaken = true;
                }
                finally
                {
                    _takingEnd = false;
                }
            }
        }

        private static float _nextPingTell, _nextScoreTell, _nextScoreAll;
        private static int _scenesSinceLoad;

        /// <summary>
        /// The scoreboard numbers (kills, deaths, flags, vehicles) of this PC's own soldiers, told when they change (every 2 s at most)
        /// and all of them every 10 s. Each PC counts only what happens on it: the host's soldiers showed no kills on a joined PC, his
        /// player none of the kills he made there, and the scoreboards of the two PCs never agreed (the open list: "the score of each
        /// PC's own soldiers").
        /// </summary>
        private static void TellScores(NetSession session, bool all)
        {
            Out.Reset();
            int countAt = Out.Length;
            Out.Byte(0);
            int n = 0;
            foreach (KeyValuePair<Actor, Own> kv in Owned)
            {
                ScoreboardActorEntry e = kv.Key != null ? kv.Key.scoreboardEntry : null;
                if (e == null)
                {
                    continue;
                }
                int hash = ((e.kills * 397 + e.deaths) * 397 + e.flagCaptures) * 397 + e.vehicleKills;
                if (!all && hash == kv.Value.ScoreTold)
                {
                    continue;
                }
                kv.Value.ScoreTold = hash;
                Out.UShort(kv.Value.Id);
                Out.VarInt(e.kills);
                Out.VarInt(e.deaths);
                Out.VarInt(e.flagCaptures);
                Out.VarInt(e.vehicleKills);
                if (++n == 120)
                {
                    Out.Buffer[countAt] = (byte)n;
                    session.Send(Scores, Out, true);
                    Out.Reset();
                    Out.Byte(0);
                    n = 0;
                }
            }
            if (n > 0)
            {
                Out.Buffer[countAt] = (byte)n;
                session.Send(Scores, Out, true);
            }
        }

        /// <summary>Another PC's soldiers' scoreboard numbers set on their stand-ins' rows here.</summary>
        private static void TakeScores(byte sender, ref NetReader r)
        {
            int n = r.Byte();
            for (int i = 0; i < n; i++)
            {
                ushort id = r.UShort();
                int kills = r.VarInt(), deaths = r.VarInt(), flags = r.VarInt(), vehicles = r.VarInt();
                Remote remote = RemoteOf(sender, id);
                ScoreboardActorEntry e = remote != null && remote.Actor != null ? remote.Actor.scoreboardEntry : null;
                if (e == null || e.kills == kills && e.deaths == deaths && e.flagCaptures == flags && e.vehicleKills == vehicles)
                {
                    continue;
                }
                try
                {
                    e.kills = kills;
                    e.deaths = deaths;
                    e.flagCaptures = flags;
                    e.vehicleKills = vehicles;
                    if (e.kText != null) e.kText.text = kills.ToString();
                    if (e.dText != null) e.dText.text = deaths.ToString();
                    if (e.fText != null) e.fText.text = flags.ToString();
                    if (e.vText != null) e.vText.text = vehicles.ToString();
                    e.Sort();
                }
                catch (Exception ex)
                {
                    Log.WarnOnce("net-scores", "Multiplayer: a scoreboard row could not be set: " + ex.Message);
                }
            }
        }

        /// <summary>The host's pings to the others: another joined player's ping here is his to the host and this PC's own to the host.</summary>
        private static void TakePings(ref NetReader r)
        {
            int n = r.Byte();
            NetPlayer host = _session.Player(0);
            double mine = host != null ? host.Ping : -1;
            for (int i = 0; i < n; i++)
            {
                byte id = r.Byte();
                double theirs = r.UShort() / 1000.0;
                NetPlayer p = _session.Player(id);
                if (p != null && id != 0 && id != _session.LocalId && mine >= 0)
                {
                    p.Ping = theirs + mine;
                }
            }
        }

        private static bool _hostWasInMatch;
        private static float _nextAsk, _nextLobbyTell;
        private static string _lobbyTold = "";

        /// <summary>
        /// What the host is doing, in a few lines, for the players who joined (they see it in their panel and cannot choose
        /// themselves; the user, 2026-11-10: "only lobby host etc can change stuff ... they ... see what the lobby host changes
        /// but not tip anything (just follow what he does)"). Read from the game's own match menu twice a second, sent when changed.
        /// </summary>
        private static void TellLobby(NetSession session)
        {
            var lines = new List<string>();
            try
            {
                if (InMatch && !_loading)
                {
                    lines.Add("In a match: " + Multiplayer.Map + (string.IsNullOrEmpty(Multiplayer.Mode) ? "" : ", " + Multiplayer.Mode));
                }
                else if (_loading)
                {
                    lines.Add("Starting: " + Multiplayer.Map + (string.IsNullOrEmpty(Multiplayer.Mode) ? "" : ", " + Multiplayer.Mode));
                }
                else
                {
                    InstantActionConfigMenu menu = InstantActionConfigMenu.instance;
                    if (menu != null && menu.isActiveAndEnabled && menu.selectedMap != null)
                    {
                        MapEntryData map = menu.selectedMap;
                        string name = !string.IsNullOrEmpty(map.metaData.displayName) ? map.metaData.displayName : Path.GetFileNameWithoutExtension(map.sceneName);
                        lines.Add("Map: " + name + (map.isCustomMap ? "   (a workshop map: you need it too)" : ""));
                        lines.Add("Mode: " + (menu.selectedGameMode != null ? menu.selectedGameMode.name : "?"));
                        string eagle = menu.botAmountEagleIF != null ? menu.botAmountEagleIF.text : "?", raven = menu.botAmountRavenIF != null ? menu.botAmountRavenIF.text : "?";
                        lines.Add($"Soldiers: {eagle} against {raven}");
                        lines.Add("Time of day: " + (PreviewTerrain.instance != null && PreviewTerrain.instance.isNight ? "night" : "day"));
                        if (menu.respawnTimeIF != null)
                        {
                            lines.Add("Respawn: " + menu.respawnTimeIF.text + " s");
                        }
                    }
                    else
                    {
                        lines.Add("In the main menu, not choosing a match yet.");
                    }
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-lobby", "Multiplayer: the host's menu could not be read: " + e.Message);
                lines.Add("In the menu.");
            }
            string all = string.Join("\n", lines.ToArray());
            if (all == _lobbyTold && !_lobbyResend)
            {
                return;
            }
            _lobbyTold = all;
            _lobbyResend = false;
            Out.Reset();
            Out.Byte((byte)lines.Count);
            foreach (string line in lines)
            {
                Out.String(line, 200); // (by its bytes, as it is read: 180 characters of a map's name in another script were more than the reader's 200 bytes, and the whole lobby state was refused)
            }
            session.Send(LobbyState, Out, true);
            Multiplayer.SetHostLines(lines.ToArray());
        }

        private static bool _lobbyResend;
        private static Actor _vehiclesOffFor;
        private static float _nextVehicleSweep;

        /// <summary>Vehicles taken off the field in this match by the multiplayer (the check's and the log's count).</summary>
        internal static int VehiclesRemoved;

        /// <summary>
        /// On a joined PC (since 1.17.10; on every PC before, when vehicles were not shared): its own vehicles are taken off and its spawners
        /// stopped, the host's being copied here (NetVehicles; turrets are matched, not taken off).
        /// At the match's start, when a session begins in a running match, and every five seconds for what a script brings.
        /// </summary>
        private static void NoVehicles(bool newMatch)
        {
            try
            {
                if (!newMatch && !ActorManager.instance.vehicles.Any(v => v != null && !v.isTurret && !NetVehicles.KeepOnJoined(v)))
                {
                    return;
                }
                foreach (VehicleSpawner spawner in UnityEngine.Object.FindObjectsOfType<VehicleSpawner>())
                {
                    if (spawner.enabled)
                    {
                        spawner.CancelInvoke();
                        spawner.StopAllCoroutines();
                        spawner.enabled = false;
                        StoppedSpawners.Add(spawner);
                    }
                }
                int removed = 0;
                foreach (Vehicle v in ActorManager.instance.vehicles.ToArray())
                {
                    if (v == null || v.isTurret || NetVehicles.KeepOnJoined(v))
                    {
                        continue; // (a turret is each PC's own; a copy of the host's vehicle is the match's)
                    }
                    if (v.seats != null)
                    {
                        foreach (Seat seat in v.seats)
                        {
                            if (seat != null && seat.occupant != null)
                            {
                                seat.occupant.LeaveSeat(false);
                            }
                        }
                    }
                    ActorManager.DropVehicle(v);
                    UnityEngine.Object.Destroy(v.gameObject);
                    removed++;
                }
                foreach (VehicleSpawner spawner in UnityEngine.Object.FindObjectsOfType<VehicleSpawner>())
                {
                    spawner.CancelInvoke(); // (a removed vehicle's spawner counts down to the next one)
                }
                if (removed > 0)
                {
                    VehiclesRemoved += removed;
                    Log.Info($"Multiplayer: {removed} vehicle(s) of this PC's own taken off the field (the host's are shown here).");
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-vehicles", "Multiplayer: the vehicles could not be taken off the field: " + e);
            }
        }

        private static float _nextOwnSweep;

        /// <summary>The check's: soldiers of this joined PC's own taken off the field this session.</summary>
        internal static int OwnSoldiersRemoved;

        /// <summary>
        /// On a joined PC, once a second: a soldier of this PC's own (none of the host's stand-ins) is taken off the field. The match
        /// starts here with no soldiers (countTeam 0), but a map's or mod's script brings its own (a wave, a boss, a guard), and the
        /// same script on the host brings them too, told here as his stand-ins: this PC's copies were seen on this PC alone, shot
        /// its player, and were shot at by him with no effect anywhere else (Tasks 382.4). Each is marked as waiting for a spawn, so
        /// the game's waves and the scripts leave it dead.
        /// </summary>
        private static void NoOwnSoldiers()
        {
            try
            {
                int removed = 0;
                // (Over a copy: a map's script told of a death may bring a soldier at once, and the list changed under the loop.)
                foreach (Actor a in ActorManager.instance.actors.ToArray())
                {
                    if (a == null || !a.aiControlled || ByActor.ContainsKey(a))
                    {
                        continue;
                    }
                    if (!a.dead)
                    {
                        _applying = true;
                        try
                        {
                            a.KillSilently();
                        }
                        finally
                        {
                            _applying = false;
                        }
                        removed++;
                    }
                    a.isScheduledToSpawn = true;
                }
                if (removed > 0)
                {
                    OwnSoldiersRemoved += removed;
                    Log.InfoOnce("net-own-soldiers", $"Multiplayer: {removed} soldier(s) of this PC's own (a map's or mod's script) taken off the field: the host's are shown here.");
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("net-own-soldiers-fail", "Multiplayer: this PC's own soldiers could not be taken off the field: " + e);
            }
        }

        private static Own OwnOf(Actor a, bool player)
        {
            if (!Owned.TryGetValue(a, out Own own))
            {
                own = new Own { Id = player ? (ushort)0 : _nextId++ };
                if (_nextId == 0)
                {
                    _nextId = 1;
                }
                Owned[a] = own;
                OwnedById[own.Id] = a;
            }
            return own;
        }

        private static void TellMine(NetSession session)
        {
            Scratch.Clear();
            Actor player = LocalPlayer.actor;
            if (player != null)
            {
                Scratch.Add(player);
            }
            if (session.IsHost)
            {
                foreach (Actor a in ActorManager.instance.actors)
                {
                    if (a != null && a.aiControlled && !ByActor.ContainsKey(a))
                    {
                        Scratch.Add(a);
                    }
                }
            }
            // What each carries and is called, when new or changed (reliable, one message each).
            foreach (Actor a in Scratch)
            {
                Own own = OwnOf(a, a == player);
                string weapon = !a.dead && a.activeWeapon != null ? WeaponKey(a.activeWeapon.weaponEntry) : "";
                // What he carries in each slot and which is in his hands: one number for "changed" (no string built each time).
                int slot = 255, carriedHash = 17;
                if (!a.dead && a.weapons != null)
                {
                    for (int i = 0; i < a.weapons.Length && i < 5; i++)
                    {
                        Weapon w = a.weapons[i];
                        carriedHash = carriedHash * 31 + (w != null && w.weaponEntry != null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(w.weaponEntry) : 0); // (the entry itself, not its name hashed per soldier per tick; net perf scout)
                        if (w != null && w == a.activeWeapon)
                        {
                            slot = i;
                        }
                    }
                }
                if (slot == 255 && a == player && !a.dead && a.activeWeapon == null && !a.IsSeated())
                {
                    slot = HolsteredSlot; // (his gun put away: shown so on the other PCs; 255 stays "not known")
                }
                carriedHash = carriedHash * 31 + slot;
                bool hide = a == player && VRConfig.HideNameFromEnemies.Value;
                // (Told again when the setting or another player's side changes: kept to weapon changes, a name hidden mid-match went on
                // being shown until the next weapon; review, 2026-12-01.)
                int nameTold = hide ? 1 + SidesHash(session, player.team) : 0;
                if (!own.Told || own.NameTold != nameTold || (!a.dead && (weapon != own.Weapon || carriedHash != own.Carried)))
                {
                    own.Told = true;
                    own.Weapon = weapon;
                    own.Carried = carriedHash;
                    own.NameTold = nameTold;
                    if (!hide)
                    {
                        WriteActorInfo(own, a == player ? session.LocalInfo.Name : a.name ?? "", weapon, slot, a, false);
                        session.Send(ActorInfo, Out, true);
                    }
                    else
                    {
                        // A hidden name goes only to the player's own side: the other side's PCs are sent none (it was sent to all and only not
                        // shown there; review, 2026-12-01). A player whose side is not known yet counts as the other side until it is.
                        foreach (NetPlayer p in session.Players)
                        {
                            if (p.Id == session.LocalId)
                            {
                                continue;
                            }
                            bool same = SideOf(p.Id) == player.team;
                            WriteActorInfo(own, same ? session.LocalInfo.Name : "", weapon, slot, a, true);
                            session.SendTo(p.Id, ActorInfo, Out, true);
                        }
                    }
                }
            }
            // Whose place is told this time (see ToTell).
            _tellTick++;
            Eyes.Clear();
            _eyesOwnFirst = player != null;
            if (player != null)
            {
                Eyes.Add(player.Position());
            }
            foreach (Remote r in Remotes.Values)
            {
                if (r.Id == 0 && r.Actor != null)
                {
                    Eyes.Add(r.Actor.Position());
                }
            }
            ToTell.Clear();
            foreach (Actor a in Scratch)
            {
                Own own = Owned[a];
                if (a.dead)
                {
                    own.DeadTicks++;
                    if (own.DeadTicks > 15 && own.DeadTicks % 30 != 0)
                    {
                        continue;
                    }
                }
                else
                {
                    if (own.DeadTicks > 0)
                    {
                        own.AliveSince = Time.unscaledTime; // (back alive: a pooled soldier respawned)
                    }
                    own.DeadTicks = 0;
                    if (a != player && (_tellTick + own.Id) % 3 != 0)
                    {
                        Vector3 p = a.Position();
                        bool near = false;
                        for (int e = 0; e < Eyes.Count && !near; e++)
                        {
                            near = (Eyes[e] - p).sqrMagnitude < FarMetres * FarMetres;
                        }
                        // (Not one falling or flying fast: told every third tick he moved 6 m between and his stand-in jumped; scout.)
                        if (!near && !FiredJustNow(a) && Mathf.Abs(a.Velocity().y) < 3f)
                        {
                            continue;
                        }
                    }
                }
                ToTell.Add(a);
            }
            LastTold = ToTell.Count;
            LastOwned = Scratch.Count;
            // Where each is: as many to a message as fit one packet.
            // (21 bytes each since 1.17.8, the second flag byte and the height's speed: 60 of them were 1261 bytes, over the 1200 a
            // packet carries, and a big battle's batch could be lost whole; multiplayer scout, 2026-11-11.)
            const int most = 56;
            int at = 0;
            while (at < ToTell.Count)
            {
                int n = Mathf.Min(most, ToTell.Count - at);
                Out.Reset();
                Out.Byte((byte)n);
                for (int i = 0; i < n; i++)
                {
                    Actor a = ToTell[at + i];
                    ActorController c = a.controller;
                    bool alive = !a.dead;
                    int flags = (alive ? Alive : 0) | (a.team == 1 ? TeamOne : 0);
                    Vector3 velocity = Vector3.zero, facing = a.transform.forward;
                    if (alive && c != null)
                    {
                        // (A trigger held on a dry gun is no fire: the stand-in, kept full on the other PCs, fired bursts its owner's
                        // empty gun only clicked; a VR trigger reaches the game's fire key whatever the gun holds. Guns with no
                        // magazine count of their own, and an endless one's -1, as before; net pass, 2026-12-05.)
                        Weapon inHand = a.activeWeapon;
                        bool wantsFire = c.WantsToFire() && (inHand == null || inHand.configuration == null || inHand.configuration.ammo <= 0 || inHand.ammo != 0);
                        flags |= (c.Crouch() || a.stance == Actor.Stance.Crouch ? Crouched : 0) | (a.stance == Actor.Stance.Prone ? Proned : 0) | (c.IsSprinting() ? Sprinting : 0)
                                 | (wantsFire || FiredJustNow(a) ? Firing : 0) | (c.Aiming() ? Aimed : 0) | (a.IsSeated() ? Seated : 0)
                                 | (a.IsOnLadder() ? OnLadder : 0) | (!a.IsSeated() && !a.IsOnLadder() && !c.OnGround() ? Airborne : 0) | (a.IsSwimming() ? Swimming : 0)
                                 | (a.fallenOver ? Fallen : 0)
                                 | (a.activeWeapon != null && a.activeWeapon.reloading ? Reloading : 0)
                                 | (a == player && Weapons.DrivingWeapons.Armed && a.IsSeated() ? ArmedInSeat : 0);
                        velocity = a.Velocity();
                        facing = c.FacingDirection();
                        // A VR player aims with his hand, not with his head: his soldier on the other PCs points the gun where
                        // the gun hand points it (he looked where the head looked, and shot "sideways" out of a level gun).
                        if (a == player && VRManager.Active && a.IsSeated()
                            && (a.activeWeapon is MountedTurret || a.activeWeapon is TankTurret || a.activeWeapon is MountedStabilizedTurret))
                        {
                            // (Where the barrel really points, since 2026-11-15: guns are aimed by their handles, the stick and the handwheels
                            // now, not the head, and the head's direction sent made the others' copy of the gun follow his look.)
                            Vector3 aim = Rig.TurretGrip.AimReference(a.activeWeapon).forward;
                            // At a mounted gun or a tank's turret: where the turret is steered (the head by default, the hand if set). The
                            // stand-in's turret on the other PCs follows his told facing (the game's own AI aim), and it was told the gun
                            // hand's pointer while the turret followed the head: the others saw it aimed elsewhere, or not turning
                            // (joined-player scout, 2026-11-14).
                            facing = aim;
                        }
                        else if (a == player && VRManager.Active && a.activeWeapon != null && Rig.VRRig.Instance != null && Rig.VRRig.Instance.Dominant.Tracked)
                        {
                            facing = Rig.VRRig.Instance.Dominant.TrackedPointer.Forward;
                        }
                    }
                    PutState(Out, Owned[a].Id, flags, a.Position(), velocity, facing);
                }
                Out.Byte((byte)(_tellTick & 255)); // (the tick at the end: a 1.19.71 PC reads its entries and stops before it)
                session.Send(ActorStates, Out, false);
                at += n;
            }
            // Soldiers of mine that are gone from the game (a list rebuilt by the match): forgotten.
            if (Owned.Count > Scratch.Count + 8)
            {
                GoneScratch.Clear(); // (a kept list: Where().ToArray() made two arrays a tick while the count stayed over; net perf scout)
                foreach (Actor k in Owned.Keys)
                {
                    if (k == null)
                    {
                        GoneScratch.Add(k);
                    }
                }
                foreach (Actor gone in GoneScratch)
                {
                    OwnedById.Remove(Owned[gone].Id);
                    Owned.Remove(gone);
                }
                GoneScratch.Clear();
            }
        }

        /// <summary>A shot within the last fifth of a second (the gun's own clock: however the trigger was pulled, a VR hand included).</summary>
        private static bool FiredJustNow(Actor a) => a.activeWeapon != null && Time.time - (a.activeWeapon.GetActiveSubWeapon() ?? a.activeWeapon).lastFiredTimestamp < 0.2f;

        /// <summary>The bytes of one soldier's state as PutState writes it and it goes over the line (21).</summary>
        internal const int StateBytes = 21;

        private static readonly int[] LastStateTick = NewTicks();
        private static readonly float[] LastStateAt = new float[256];

        private static int[] NewTicks()
        {
            var t = new int[256];
            for (int i = 0; i < t.Length; i++)
            {
                t[i] = -1;
            }
            return t;
        }

        /// <summary>Whether a states packet with this tick came after a newer one from its sender (within a second; the same tick is not).</summary>
        private static bool StaleStates(byte sender, int tick)
        {
            int last = LastStateTick[sender];
            float now = Time.unscaledTime;
            if (last >= 0 && now - LastStateAt[sender] < 1f)
            {
                int behind = (last - tick) & 255;
                if (behind > 0 && behind < 128)
                {
                    return true;
                }
            }
            LastStateTick[sender] = tick;
            LastStateAt[sender] = now;
            return false;
        }

        internal static void PutState(NetWriter w, ushort id, int flags, Vector3 position, Vector3 velocity, Vector3 facing)
        {
            w.UShort(id);
            w.Byte((byte)flags);
            w.Byte((byte)(flags >> 8));
            w.Vector(position);
            w.Byte((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(velocity.x * 10f), -127, 127));
            w.Byte((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(velocity.z * 10f), -127, 127));
            w.Byte((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(velocity.y * 5f), -127, 127)); // (up and down, 0.2 m/s steps: a jump, a fall, a ladder)
            float yaw = Mathf.Atan2(facing.x, facing.z) * Mathf.Rad2Deg;
            float pitch = Mathf.Asin(Mathf.Clamp(facing.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            w.Byte((byte)(Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 360f * 256f) & 255));
            w.Byte((byte)(sbyte)Mathf.Clamp(Mathf.RoundToInt(pitch / 90f * 127f), -127, 127));
        }

        /// <summary>The game's spawn wave (a fresh list of one team's dead): stand-ins stay out, their owners say when they are back.</summary>
        private static void HoldRemotes(List<Actor> actorsToSpawn)
        {
            if (ByActor.Count > 0 && actorsToSpawn != null)
            {
                actorsToSpawn.RemoveAll(a => a != null && ByActor.ContainsKey(a));
            }
        }

        /// <summary>
        /// A weapon as it is told to the other PCs: its name, and for a workshop mod's weapon the mod's number after a separator. Told by
        /// its name alone, two mods' weapons of one name ("AK-47", "M4A1", "Glock 17": common among workshop packs) were the same to the
        /// other PC, which took the first it had, often the other mod's gun (2026-11-11, modded multiplayer hunt).
        /// </summary>
        internal static string WeaponKey(WeaponManager.WeaponEntry e)
        {
            if (e == null || e.name == null)
            {
                return "";
            }
            // (Kept per entry: built anew for every soldier's weapon fifteen times a second, a modded match made some 900 strings a
            // second for the collector.)
            if (KeyOfEntry.TryGetValue(e, out string known))
            {
                return known;
            }
            ModInformation mod = e.sourceMod;
            string key = mod != null && mod.IsWorkshopItem() ? e.name + KeySeparator + mod.workshopItemId.m_PublishedFileId : e.name;
            KeyOfEntry[e] = key;
            return key;
        }

        private static readonly Dictionary<WeaponManager.WeaponEntry, string> KeyOfEntry = new Dictionary<WeaponManager.WeaponEntry, string>();

        private const char KeySeparator = '\u001F';

        /// <summary>
        /// The weapon told by <see cref="WeaponKey"/>: of that mod when this PC has it, else the first of that name (another mod's gun of the
        /// same name is closer than none), else null. Asked a few times a second at most; the answer is kept by the told text.
        /// </summary>
        private static WeaponManager.WeaponEntry EntryNamed(string key)
        {
            if (string.IsNullOrEmpty(key) || WeaponManager.instance == null)
            {
                return null;
            }
            if (EntryByKey.TryGetValue(key, out WeaponManager.WeaponEntry known) && known != null && known.prefab != null)
            {
                return known;
            }
            int cut = key.IndexOf(KeySeparator);
            string name = cut >= 0 ? key.Substring(0, cut) : key;
            ulong mod = cut >= 0 && ulong.TryParse(key.Substring(cut + 1), out ulong id) ? id : 0ul;
            WeaponManager.WeaponEntry first = null, exact = null;
            foreach (WeaponManager.WeaponEntry e in WeaponManager.instance.allWeapons)
            {
                if (e == null || e.prefab == null || e.name != name)
                {
                    continue;
                }
                first = first ?? e;
                if (mod != 0ul && e.sourceMod != null && e.sourceMod.IsWorkshopItem() && e.sourceMod.workshopItemId.m_PublishedFileId == mod)
                {
                    exact = e;
                    break;
                }
            }
            WeaponManager.WeaponEntry found = exact ?? first;
            if (found == null)
            {
                Log.InfoOnce("net-noweapon:" + key, $"Multiplayer: the weapon '{name}'{(mod != 0ul ? $" (workshop {mod})" : "")} is not on this PC: its holder is shown with another.");
            }
            else if (exact == null && mod != 0ul)
            {
                Log.InfoOnce("net-otherweapon:" + key, $"Multiplayer: the weapon '{name}' of workshop {mod} is not on this PC: shown with another mod's '{name}'.");
            }
            if (EntryByKey.Count > 512)
            {
                EntryByKey.Clear();
            }
            EntryByKey[key] = found;
            return found;
        }

        /// <summary>The weapons found by their told text (cleared with the scene: its weapons are the scene's).</summary>
        private static readonly Dictionary<string, WeaponManager.WeaponEntry> EntryByKey = new Dictionary<string, WeaponManager.WeaponEntry>();

        private static WeaponManager.LoadoutSet LoadoutOf(Remote r)
        {
            if (r.Loadout != null)
            {
                // (A weapon of a mod this PC does not have leaves its slot empty; with nothing known at all the game picks.)
                var all = new WeaponManager.LoadoutSet
                {
                    primary = EntryNamed(r.Loadout[0]), secondary = EntryNamed(r.Loadout[1]), gear1 = EntryNamed(r.Loadout[2]),
                    gear2 = EntryNamed(r.Loadout[3]), gear3 = EntryNamed(r.Loadout[4])
                };
                bool told = r.Loadout.Any(n => !string.IsNullOrEmpty(n));
                bool any = all.primary != null || all.secondary != null || all.gear1 != null || all.gear2 != null || all.gear3 != null;
                if (any || !told)
                {
                    return all;
                }
                return null;
            }
            if (string.IsNullOrEmpty(r.Weapon) || WeaponManager.instance == null)
            {
                return string.IsNullOrEmpty(r.Weapon) && r.HasInfo ? new WeaponManager.LoadoutSet() : null;
            }
            WeaponManager.WeaponEntry entry = EntryNamed(r.Weapon);
            if (entry == null)
            {
                return null; // (a weapon of a mod this PC does not have: the game's own pick stands in)
            }
            var set = new WeaponManager.LoadoutSet();
            switch (entry.slot)
            {
                case WeaponManager.WeaponSlot.Primary:
                    set.primary = entry;
                    break;
                case WeaponManager.WeaponSlot.Secondary:
                    set.secondary = entry;
                    break;
                default:
                    set.gear1 = entry;
                    break;
            }
            return set;
        }

        private static void KeepRemotes()
        {
            if (Remotes.Count == 0)
            {
                _anyRemote = false;
                return;
            }
            float now = Time.unscaledTime;
            foreach (Remote r in Remotes.Values)
            {
                if (!r.HasState)
                {
                    continue;
                }
                Actor a = r.Actor;
                bool alive = r.Is(Alive) && now - r.Heard < 6f; // (silent for six seconds: off the field until heard again)
                if (a == null)
                {
                    if (alive && !r.HasInfo && now >= _nextAsk && _session != null)
                    {
                        _nextAsk = now + 2f;
                        Out.Reset();
                        _session.SendTo(r.Owner, NeedInfo, Out, true);
                    }
                    if (!alive || !r.HasInfo || now < r.NextCreateAt)
                    {
                        continue;
                    }
                    try
                    {
                        if (!ReferenceEquals(r.Actor, null))
                        {
                            ByActor.Remove(r.Actor); // (destroyed under us: its key goes with it)
                        }
                        a = ActorManager.instance.CreateAIActor(r.Team);
                        r.Actor = a;
                        ByActor[a] = r;
                        if (r.Id == 0)
                        {
                            NetAvatar.Register(a, r);
                        }
                        _anyRemote = true;
                        r.GameName = a.name; // (the soldier's name the game gave it: what an enemy is shown instead of a hidden name)
                        r.AppliedName = null; // (a new stand-in: named again)
                        ApplyName(r, a);
                    }
                    catch (Exception e)
                    {
                        Log.WarnOnce("net-standin", "Multiplayer: a stand-in could not be made: " + e);
                        r.NextCreateAt = now + 1f;
                        continue;
                    }
                }
                if (alive && a.dead && now >= r.NextRespawnAt)
                {
                    r.NextRespawnAt = now + 0.5f;
                    if (a.team != r.Team)
                    {
                        SetTeamAndHitboxes(a, r.Team);
                    }
                    a.SpawnAt(r.Position, Quaternion.Euler(0f, r.Yaw, 0f), LoadoutOf(r));
                    r.AppliedName = null; // (named again after a respawn: a pooled soldier may come back with the game's name; review)
                    r.WeaponChanged = false;
                    r.NextSlotCheck = 0f;
                    if (a.controller is AiActorController ai && ai.squad == null)
                    {
                        new Squad(new[] { a }, ActorManager.RandomSpawnPointForTeam(a.team), null, null, 0f);
                    }
                }
                else if (!alive && a.dead && !a.isScheduledToSpawn)
                {
                    // (Marked as waiting for a spawn: a map's own scripts take any dead soldier that is not, and would bring a
                    // stand-in back as their own. Actor.SpawnAt clears the mark when its owner has it alive again.)
                    a.isScheduledToSpawn = true;
                }
                else if (!alive && !a.dead)
                {
                    _applying = true;
                    try
                    {
                        if (r.Is(Alive))
                        {
                            // Alive by his owner's word, only not heard for six seconds (his PC stalled, a loss of line): taken off quietly.
                            // A kill drained the host's tickets once a soldier and left bodies for deaths that never were (scout, 2026-11-11).
                            a.KillSilently();
                        }
                        else
                        {
                            a.Kill(new DamageInfo(DamageInfo.DamageSourceType.Unknown, null, null) { healthDamage = 1000f, point = a.CenterPosition(), direction = -r.Facing });
                        }
                    }
                    finally
                    {
                        _applying = false;
                    }
                }
                if (r.Id == 0)
                {
                    KeepTag(r, a, alive);
                    if (now >= r.NextCarriedCheck)
                    {
                        r.NextCarriedCheck = now + 0.5f;
                        NetAvatar.KeepCarried(r, a, alive && !a.dead);
                    }
                }
                if (!alive || a.dead)
                {
                    continue;
                }
                if (a.team != r.Team)
                {
                    // (Switched side alive, by a map's or mod's script on its owner's PC: taken on at once, not at his next death; this PC's
                    // own soldiers took him for the other side meanwhile. Modded multiplayer hunt, 2026-11-11.)
                    SetTeamAndHitboxes(a, r.Team);
                }
                {
                    if (r.WeaponChanged)
                    {
                        r.WeaponChanged = false;
                        r.NextSlotCheck = 0f;
                        if (r.Loadout != null)
                        {
                            for (int i = 0; i < 5 && i < a.weapons.Length; i++)
                            {
                                WeaponManager.WeaponEntry want = EntryNamed(r.Loadout[i]);
                                WeaponManager.WeaponEntry has = a.weapons[i] != null ? a.weapons[i].weaponEntry : null;
                                if (want != null && want != has)
                                {
                                    a.EquipNewWeaponEntry(want, i, false);
                                }
                                else if (want == null && has != null && string.IsNullOrEmpty(r.Loadout[i]))
                                {
                                    // (His owner dropped it: the slot goes empty here too. The stand-in kept the gun on his back or in his
                                    // hands until his next life; scout.)
                                    _switching = true;
                                    try
                                    {
                                        a.DropWeapon(i);
                                    }
                                    finally
                                    {
                                        _switching = false;
                                    }
                                }
                            }
                        }
                        else
                        {
                            WeaponManager.WeaponEntry entry = EntryNamed(r.Weapon);
                            if (entry != null)
                            {
                                a.EquipNewWeaponEntry(entry, 0, true);
                            }
                        }
                    }
                    // The weapon in his hands is the one his owner has in his (the stand-in's own AI would pick another for
                    // what it sees): looked at twice a second.
                    // (His gun put away there: put away here too. The stand-in kept the last one, or its own AI drew one; shots scout, 2026-12-01.)
                    if (r.Holstered && a.activeWeapon != null && !a.IsSeated() && !a.fallenOver && now >= r.NextSlotCheck)
                    {
                        r.NextSlotCheck = now + 0.5f;
                        _switching = true;
                        try
                        {
                            a.HolsterActiveWeapon();
                        }
                        finally
                        {
                            _switching = false;
                        }
                    }
                    bool seatArmed = r.Is(ArmedInSeat) && a.IsSeated();
                    if (r.SeatArmed && !seatArmed && a.IsSeated() && a.activeWeapon != null && !a.activeWeapon.IsMountedWeapon())
                    {
                        _switching = true;
                        try
                        {
                            a.HolsterActiveWeapon(); // (put away there: the seat allows it no more, and it stayed in his hands)
                        }
                        finally
                        {
                            _switching = false;
                        }
                    }
                    r.SeatArmed = seatArmed;
                    if (r.Slot >= 0 && now >= r.NextSlotCheck && !a.fallenOver)
                    {
                        r.NextSlotCheck = now + 0.5f;
                        if (r.Slot < a.weapons.Length && a.weapons[r.Slot] != null && a.activeWeapon != a.weapons[r.Slot])
                        {
                            _switching = true;
                            try
                            {
                                a.SwitchWeapon(r.Slot);
                            }
                            finally
                            {
                                _switching = false;
                            }
                        }
                    }
                    // Knocked over here only (a blast, a blow, a hand: none of that is told yet, his owner has him on his feet):
                    // he lies for two and a half seconds, then stands where his owner has him. Without it he lay behind, 1.8 m
                    // off and getting up in the game's own time, while his owner's soldier walked on (net check, 2026-11-10).
                    if (r.Is(Fallen) && r.Is(Alive) && !a.fallenOver && !a.dead && !a.IsSeated())
                    {
                        // (Knocked over on his owner's PC: here too. He stayed on his feet aiming while his owner had him lying.)
                        _applying = true;
                        try
                        {
                            a.KnockOver(Vector3.zero);
                        }
                        catch (Exception)
                        {
                            // (the game refused it: he stays up)
                        }
                        finally
                        {
                            _applying = false;
                        }
                    }
                    if (a.fallenOver)
                    {
                        if (r.Is(Fallen))
                        {
                            r.FallenSince = -1f; // (his owner has him lying: he lies here as long, and gets up by the word)
                            continue;
                        }
                        if (r.FallenSince < 0f)
                        {
                            r.FallenSince = now;
                        }
                        else if (now - r.FallenSince > 2.5f)
                        {
                            r.FallenSince = -1f;
                            // (Onto the ground under where he was told: stood up in the air over a slope, the game found no ground
                            // within its reach under him and dropped him again, for as long as he was told there.)
                            Vector3 stand = r.Position;
                            if (Physics.Raycast(stand + Vector3.up * 1.5f, Vector3.down, out RaycastHit under, 8f, 2232321, QueryTriggerInteraction.Ignore))
                            {
                                stand = under.point;
                            }
                            a.InstantGetUpAtPosition(stand);
                        }
                        continue;
                    }
                    r.FallenSince = -1f;
                    KeepStandInAmmo(r, a);
                    // A player's soldier stands turned the way the player does (his head's way when he is in VR, else his aim's): the
                    // game turns a soldier's body only into his walk, so one who had walked sideways stood sideways to his own gun,
                    // and the gun hand could not reach its grip across the chest (10 cm short in the check, 2026-11-10).
                    // A player's soldier is animated also where no camera sees him (the game stops an unseen soldier's
                    // animation: his arms were then set twice in two seconds instead of every frame and a weapon he drew stayed
                    // undrawn, until he stepped into view with the wrong gun and his arms catching up; the game's spawn resets it).
                    if (r.Id == 0)
                    {
                        a.forceAnimatorNeverCull = true;
                    }
                    if (r.Id == 0 && !a.IsSeated() && !a.IsOnLadder())
                    {
                        Vector3 way = r.Pose != null && r.Pose.Fresh ? r.Pose.HeadForward : r.Facing;
                        way.y = 0f;
                        if (way.sqrMagnitude > 1e-4f)
                        {
                            Quaternion turned = Quaternion.RotateTowards(a.transform.rotation, Quaternion.LookRotation(way, Vector3.up), 540f * Time.deltaTime);
                            a.transform.rotation = turned;
                            if (a.rigidbody != null)
                            {
                                a.rigidbody.rotation = turned;
                            }
                        }
                    }
                    // Far from where he was told to be (a jump, a vehicle, a fall): put there. Near: he walks it himself.
                    Vector3 off = r.Position - a.Position();
                    float flat = new Vector2(off.x, off.z).magnitude;
                    if (r.Is(Seated) || flat > 4f || Mathf.Abs(off.y) > 3f)
                    {
                        r.Carried = false;
                        if (!a.fallenOver && !a.IsSeated())
                        {
                            a.SetPositionAndRotation(r.Position, Quaternion.Euler(0f, r.Yaw, 0f));
                        }
                    }
                    else if ((r.Is(OnLadder) || r.Is(Airborne) || r.Is(Swimming) && Mathf.Abs(off.y) > 0.3f) && !a.fallenOver && !a.IsSeated())
                    {
                        // Up a ladder, in a jump or a fall: carried where he is told to be, his height too (his legs walk on the ground
                        // only: a climber walked beside the ladder and a jumper dropped back down in steps of 3 m; scout, 2026-11-11).
                        float age = Mathf.Min(Time.unscaledTime - r.Heard, 0.3f);
                        Vector3 want = r.Position + r.Velocity * age;
                        // Where the word puts him now, with what he was shown at against the newest word fading in a tenth of a second
                        // (eased toward it, he trailed by his speed over 12: a metre in a fall, as a copied vehicle did).
                        if (!r.Carried)
                        {
                            // (Into the carrying: from where he stands now, the difference held to 0.6 m and fading.)
                            r.Carried = true;
                            r.AirOffset = Vector3.ClampMagnitude(a.Position() - want, 0.6f);
                        }
                        r.AirOffset *= Mathf.Exp(-10f * Time.deltaTime);
                        Vector3 at = want + r.AirOffset;
                        a.SetPositionAndRotation(at, a.transform.rotation);
                    }
                    else
                    {
                        r.Carried = false;
                    }
                }
            }
        }

        /// <summary>The slot byte for "his gun put away" (255: not known; a 1.19.70 PC reads both as not known).</summary>
        private const int HolsteredSlot = 254;

        private static void WriteActorInfo(Own own, string name, string weapon, int slot, Actor a, bool hide)
        {
            Out.Reset();
            Out.UShort(own.Id);
            Out.String(name, 64);
            Out.String(weapon, 128);
            Out.Byte((byte)slot);
            Out.Byte(5);
            for (int i = 0; i < 5; i++)
            {
                Weapon w = !a.dead && a.weapons != null && i < a.weapons.Length ? a.weapons[i] : null;
                Out.String(w != null ? WeaponKey(w.weaponEntry) : "", 128);
            }
            Out.Byte((byte)(hide ? 1 : 0));
        }

        /// <summary>The side another player's own soldier is on, as his word says (-1: not heard yet).</summary>
        internal static int SideOf(byte owner)
        {
            foreach (Remote r in Remotes.Values)
            {
                if (r.Owner == owner && r.Id == 0 && r.HasState)
                {
                    return r.Team;
                }
            }
            return -1;
        }

        private static readonly int[] SidesScratch = new int[256];

        /// <summary>The other players' sides against this player's, in one number: a change tells the hidden name again.</summary>
        private static int SidesHash(NetSession session, int own)
        {
            int h = 17 + own;
            // (One pass over the soldiers for every side, not one per player: it ran each send tick; net perf scout.)
            for (int i = 0; i < SidesScratch.Length; i++)
            {
                SidesScratch[i] = -1;
            }
            foreach (Remote r in Remotes.Values)
            {
                if (r.Id == 0 && r.HasState && SidesScratch[r.Owner] == -1)
                {
                    SidesScratch[r.Owner] = r.Team;
                }
            }
            foreach (NetPlayer p in session.Players)
            {
                if (p.Id != session.LocalId)
                {
                    h = h * 31 + p.Id * 4 + (SidesScratch[p.Id] + 1);
                }
            }
            return h & 0x3FFFFFFF;
        }

        /// <summary>
        /// Whether this player's name is kept from this PC: he asked for it (HideName) and plays on the other side from the player here
        /// (the user, 2026-12-01: "when a player is on the enemy team he shouldnt be able to see my name, the same applys for me").
        /// </summary>
        private static bool NameHidden(Remote r, Actor a)
        {
            Actor own = LocalPlayer.actor;
            return r.HideName && own != null && a != null && a.team != own.team;
        }

        /// <summary>The stand-in's name as this PC may know it: his own, or, hidden, the soldier's name the game gave it (kill feed, scoreboard).</summary>
        private static void ApplyName(Remote r, Actor a)
        {
            if (a == null)
            {
                return;
            }
            // (No name sent: he hides it from this side, the soldier's name again, also after his real one was shown here before.)
            bool hidden = string.IsNullOrEmpty(r.Name) || NameHidden(r, a);
            string wanted = hidden ? r.GameName : r.Name;
            if (string.IsNullOrEmpty(wanted) || ReferenceEquals(r.AppliedName, wanted))
            {
                return;
            }
            r.AppliedName = wanted;
            a.name = wanted;
        }

        /// <summary>
        /// The other player's name over his soldier's head, turned to the eyes, the size held as seen (so it reads at 5 m and at
        /// 80): among thirty soldiers of the same side he could not be told apart. Hidden while he is dead.
        /// </summary>
        private static void KeepTag(Remote r, Actor a, bool alive)
        {
            ApplyName(r, a);
            bool show = alive && !a.dead && !string.IsNullOrEmpty(r.Name) && !NameHidden(r, a);
            if (r.Tag == null)
            {
                if (!show)
                {
                    return;
                }
                var go = new GameObject("RavenfieldVR Player Name");
                r.Tag = go.AddComponent<TextMesh>();
                Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                r.Tag.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                r.Tag.anchor = TextAnchor.LowerCenter;
                r.Tag.alignment = TextAlignment.Center;
                r.Tag.fontSize = 64;
                r.Tag.characterSize = 0.1f;
                r.Tag.color = new Color(1f, 1f, 1f, 0.9f);
            }
            GameObject tag = r.Tag.gameObject;
            if (tag.activeSelf != show)
            {
                tag.SetActive(show);
            }
            if (!show)
            {
                return;
            }
            // With "(talking)" under it while his voice comes in (the voice chat); the two texts are kept, compared by reference.
            bool talking = NetVoice.Talking(r.Owner);
            if (talking && (r.NameTalking == null || !r.NameTalking.StartsWith(r.Name, StringComparison.Ordinal)))
            {
                r.NameTalking = r.Name + "\n(talking)";
            }
            string wanted = talking ? r.NameTalking : r.Name;
            if (!ReferenceEquals(r.TagShown, wanted))
            {
                r.Tag.text = wanted; // (the shown name kept: the text's getter made a new string each read, two a frame per player)
                r.TagShown = wanted;
            }
            Camera eyes = Camera.main;
            Vector3 at = a.CenterPosition() + Vector3.up * 1.15f;
            Transform t = tag.transform;
            t.position = at;
            if (eyes != null)
            {
                Vector3 away = at - eyes.transform.position;
                float far = away.magnitude;
                if (far > 0.01f)
                {
                    t.rotation = Quaternion.LookRotation(away, Vector3.up);
                }
                // (About 1.1 degrees tall at any distance, never smaller than at 4 m. The letters are 0.64 units tall unscaled:
                // character size 0.1 at font size 64. At 0.0045 a unit of distance the name was 2.6 cm tall at 9 m and not to be
                // found in the check's picture, 2026-11-10.)
                t.localScale = Vector3.one * (Mathf.Max(far, 4f) * 0.05f); // (0.03 read 0.4 degrees in the next picture: small letters are half the line)
            }
        }

        private static void Remove(Remote r)
        {
            if (r.Tag != null)
            {
                UnityEngine.Object.Destroy(r.Tag.gameObject);
                r.Tag = null;
            }
            NetAvatar.Forget(r);
            Remotes.Remove(r.Owner << 16 | r.Id);
            Actor a = r.Actor;
            if (!ReferenceEquals(a, null))
            {
                ByActor.Remove(a);
                if (a != null && a.dead)
                {
                    a.isScheduledToSpawn = true;
                }
                if (a != null && !a.dead)
                {
                    _applying = true;
                    try
                    {
                        a.KillSilently();
                        // (And never a soldier of the match again: the next spawn wave took a leaver's soldier for one of the
                        // match's dead and brought him back as a plain bot, which the host then told to everyone as his own.)
                        a.isScheduledToSpawn = true;
                    }
                    catch (Exception)
                    {
                        // (a scene on its way out)
                    }
                    finally
                    {
                        _applying = false;
                    }
                }
            }
            _anyRemote = ByActor.Count > 0;
        }

        /// <summary>Everything of the match forgotten (a new scene: the actors went with the old one; the session's end).</summary>
        private static void Clear(bool removeActors)
        {
            if (removeActors)
            {
                foreach (Remote r in Remotes.Values.ToArray())
                {
                    Remove(r);
                }
            }
            foreach (Remote r in Remotes.Values)
            {
                if (r.Tag != null)
                {
                    UnityEngine.Object.Destroy(r.Tag.gameObject);
                    r.Tag = null;
                }
            }
            NetAvatar.Clear();
            Remotes.Clear();
            ByActor.Clear();
            Owned.Clear();
            OwnedById.Clear();
            _anyRemote = false;
            _nextId = 1;
        }

        internal static void OnSceneChanged()
        {
            NetSpots.Clear(); // (a spot is of the map it was made on)
            // (A start goes through the loading screen's own scene first: cleared at that change, the map's whole load went unguarded,
            // drops told meanwhile were lost and the host's way back to the menu ignored; multiplayer scout, 2026-11-12. Over once the
            // match is in: see Update.)
            if (_loading)
            {
                _scenesSinceLoad++;
            }
            EntryByKey.Clear(); // (the weapons found by name are the last scene's)
            ShownDrops.Clear(); // (their copies went with the scene; the drops told during the load are kept: PendingDrops)
            NetVehicles.Clear();
            _ended = false;
            _matchTold = 0;
            HeldFlags.Clear(); // (they went with the old scene)
            StoppedSpawners.Clear(); // (they went with the old scene)
            Clear(false);
        }
    }
}
