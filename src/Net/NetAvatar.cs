using System.Collections.Generic;
using System.Linq;
using RavenfieldVR.Core;
using RavenfieldVR.Rig;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// The other player as a VR player (the user, 2026-11-10: "make sure i can see the arms of other players and hown they use the
    /// guns with physics and other stuff so its actually like a real multiplayer vr game"): thirty times a second each VR player
    /// tells where his head looks, where his two hands are and where his gun really is (its muzzle, as his hands hold it). On the
    /// other PCs his soldier's arms reach for those hands (the game's own arm IK, <c>ActorIk</c>: its hand targets and look-at
    /// point are the told ones), and the gun in the soldier's hands is put where his gun is, so a reload, a gun held sideways, one
    /// lifted over cover or dropped to the hip is seen as he does it.
    ///
    /// Told relative to his own soldier's place, and applied relative to the stand-in's: the stand-in walks a little behind what
    /// was told, and hands told in the world would trail off its body.
    /// </summary>
    internal static class NetAvatar
    {
        internal const int HasGun = 1, LeftHand = 2, RightHand = 4, GunInLeft = 8, Magazine = 16;

        /// <summary>
        /// With <see cref="Magazine"/>: the gun has its magazine in all the same (the old one in the hand after a seat). The copy keeps its
        /// magazine drawn; without it the gun looked empty to the others until the old one was put away (wave 45). Older versions ignore it.
        /// </summary>
        internal const int WellFull = 32;

        /// <summary>
        /// The old magazine palmed in his free hand beside the fresh one (a double magazine reload): the others drew one magazine in his hand,
        /// the old one appeared only once the fresh one was in (wave 45). Older versions ignore it.
        /// </summary>
        internal const int Palmed = 64;

        /// <summary>
        /// His gun takes magazines and has none in (between the old one out and the fresh one in): the copy draws it without its magazine.
        /// It showed a full gun through the whole reload while his hand was empty or the fresh one waited at its latch (wave 48). Older
        /// versions ignore it.
        /// </summary>
        internal const int GunEmpty = 128;
        private const float SendEvery = 1f / 30f, FreshFor = 0.6f;

        /// <summary>What a VR player's game told last, and where the stand-in's hands and gun are being eased to.</summary>
        internal sealed class Pose
        {
            public int Flags;
            public Vector3 HeadForward = Vector3.forward;
            public Vector3 Left, Right, Muzzle;
            /// <summary>
            /// His eyes' height over his feet as he told it (0: not told, an older build), and the scale up and down his places are drawn at
            /// on this soldier: a tall player's hands and gun hung over the soldier's hands, a short one's under them (the user,
            /// 2026-12-02: "make sure the weapons on the players all have the right position and not float in the air").
            /// </summary>
            public float HeadHeight, HeightScale = 1f;
            public Quaternion LeftRot = Quaternion.identity, RightRot = Quaternion.identity, MuzzleRot = Quaternion.identity;
            /// <summary>How far each hand's grip is squeezed (0 open, 1 a fist), eased here (see Fingers).</summary>
            public float GripL, GripR, GripNowL, GripNowR;
            /// <summary>The soldier's left hand is on the gun (the game's own hold: its fingers are the game's grip).</summary>
            public bool LeftOnGun;
            public float Heard = -10f;

            // Eased (the told ones come 30 times a second, the eyes are drawn 90 times).
            public Vector3 LeftNow, RightNow, MuzzleNow;
            public Quaternion MuzzleRotNow = Quaternion.identity;
            /// <summary>The wrists' turns as shown, eased like the palms (the told ones stepped 30 times a second while the palms glided).</summary>
            public Quaternion LeftRotNow = Quaternion.identity, RightRotNow = Quaternion.identity;
            public bool Eased;
            /// <summary>The frame the places were last eased (BeforeIk may run more than once a frame: the easing is once).</summary>
            public int EasedFrame = -10;
            public Transform TargetL, TargetR;

            /// <summary>The gun model being moved, and where it sat in the soldier's hand before (given back when no pose is told).</summary>
            public Transform Model;
            public Vector3 ModelLocalPosition;
            public Quaternion ModelLocalRotation;
            public Vector3 MuzzleInModel;
            public Quaternion MuzzleRotInModel;
            public bool GunPlaced;

            /// <summary>The magazine in his free hand, as a plain dark box (the gun's own magazine model is the weapon mod's; this shows the reload's moves).</summary>
            public GameObject MagazineBox;
            /// <summary>
            /// The gun in his free hand (his second weapon): its slot (-1: none), where it is and how it is turned (its weapon's own
            /// root, as his PC holds it), and his shots with it counted (a new count is a shot here: its sound at his hand).
            /// </summary>
            public int SecondSlot = -1;
            public Vector3 SecondAt;
            public Quaternion SecondRot = Quaternion.identity;
            public byte SecondShots;
            public bool SecondShotsKnown;
            /// <summary>His hands' mechanical sounds counted as told (<see cref="OnMechSound"/>): a new count plays the ones told with it.</summary>
            public byte MechCount;
            public bool MechCountKnown;
            public GameObject SecondCopy;
            public Weapon SecondCopyOf;
            public Vector3 SecondModelPos;
            public AudioSource SecondSound;
            public Quaternion SecondModelRot = Quaternion.identity;
            /// <summary>His akimbo pair (AkimboHide): the copy whose far pistol is hidden, and his gun hand's weapon with its far pistol hidden.</summary>
            public GameObject AkimboCopyOf;
            public List<Renderer> AkimboCopyAway;
            public Transform AkimboModelOf;
            public List<Renderer> AkimboModelAway;
            /// <summary>An akimbo weapon whose model did not split into two pistols: shown without a copy in the free hand.</summary>
            public Weapon AkimboFailedFor;
            /// <summary>
            /// The free hand's gun has its magazine out on his PC (its reload, or an akimbo pistol's dropped magazine): its magazine is not
            /// drawn on the copy (it showed a full gun through the whole reload; net pass, 2026-12-05). The copy's magazine pieces, found once a copy.
            /// </summary>
            public bool SecondMagOut;
            public GameObject SecondMagOf;
            public List<Renderer> SecondMagParts;
            /// <summary>The weapon whose magazine the copy in his hand is (made again when he holds another), and its middle in the copy.</summary>
            public Weapon MagazineOf;
            public Vector3 MagazineMiddle;
            /// <summary>The old magazine palmed beside the one in his hand (<see cref="Palmed"/>): a copy of his gun's, its middle, its width across the hand.</summary>
            public GameObject PalmedBox;
            public Weapon PalmedOf;
            public Vector3 PalmedMiddle;
            public float PalmedWidth;
            /// <summary>The gun's own magazine part, not drawn while his hand holds one (two magazines showed: one seated, one in his hand).</summary>
            public Transform MagazinePart;
            public bool MagazinePartHidden;

            /// <summary>The game's own right-hand target on this gun, or (with none) the hand bone's place on the gun taken once, before ours moved it.</summary>
            public Transform OwnRight;
            public bool GripKnown;
            /// <summary>The frame the arms were let go to take the grip off the animation (see BeforeIk).</summary>
            public int IkOffFrame = -10;
            public Vector3 GripInModel;

            /// <summary>
            /// His palm's turn against the soldier's hand bone, each hand (the controller's axes are not the glove's): learnt while the
            /// hand is on the gun, where the game's own hold gives the bone's turn; with it, a hand off the gun turns with his wrist.
            /// </summary>
            public Quaternion PalmToBoneL = Quaternion.identity, PalmToBoneR = Quaternion.identity;
            public bool PalmKnownL, PalmKnownR;
            public Quaternion GripRotInModel;

            /// <summary>The game's own left-hand target on this gun (kept while ours stands in for it).</summary>
            public Transform OwnLeft;
            public Vector3 ModelPosition;
            public Quaternion ModelRotation;

            public bool Fresh => Time.unscaledTime - Heard < FreshFor;
            public bool Is(int flag) => (Flags & flag) != 0;
        }

        private static readonly Dictionary<ActorIk, NetGame.Remote> ByIk = new Dictionary<ActorIk, NetGame.Remote>();
        private static readonly NetWriter Out = new NetWriter(128);
        private static float _nextSend;

        /// <summary>The check's: how often a stand-in's arms were set from a told pose.</summary>
        internal static int ArmsSet;

        internal static void Register(Actor standIn, NetGame.Remote remote)
        {
            if (standIn != null && standIn.ik != null)
            {
                // (One key per remote: a re-made stand-in left its old key, and Fingers curled his hands once per key; scout.)
                foreach (ActorIk old in ByIk.Where(kv => ReferenceEquals(kv.Value, remote) && kv.Key != standIn.ik).Select(kv => kv.Key).ToList())
                {
                    ByIk.Remove(old);
                }
                ByIk[standIn.ik] = remote;
            }
        }

        internal static void Forget(NetGame.Remote remote)
        {
            Transform ownLeft = null, ownRight = null;
            ForgetCarried(remote);
            AliveSince.Remove(remote);
            Heads.Remove(remote);
            if (remote.Pose != null)
            {
                ShowMagazinePart(remote.Pose);
                GiveBack(remote.Pose);
                if (remote.Pose.MagazineBox != null)
                {
                    Object.Destroy(remote.Pose.MagazineBox);
                }
                if (remote.Pose.PalmedBox != null)
                {
                    Object.Destroy(remote.Pose.PalmedBox);
                }
                if (remote.Pose.SecondCopy != null)
                {
                    Object.Destroy(remote.Pose.SecondCopy);
                }
                if (remote.Pose.TargetL != null)
                {
                    Object.Destroy(remote.Pose.TargetL.gameObject);
                }
                if (remote.Pose.TargetR != null)
                {
                    Object.Destroy(remote.Pose.TargetR.gameObject);
                }
                ownLeft = remote.Pose.OwnLeft;
                ownRight = remote.Pose.OwnRight;
                remote.Pose = null;
            }
            // (Every key of his: each new stand-in of his added one, and only the first was taken away.)
            foreach (ActorIk gone in ByIk.Where(kv => ReferenceEquals(kv.Value, remote)).Select(kv => kv.Key).ToList())
            {
                ByIk.Remove(gone);
                if (gone != null)
                {
                    // (Our targets are destroyed above: the soldier's IK does not keep them, but gets back the gun's own ones it had.)
                    gone.handTargetL = ownLeft;
                    gone.handTargetR = ownRight;
                    gone.SetHandIkEnabled(false, false);
                }
            }
        }

        internal static void Clear()
        {
            BoneCache.Clear();
            BoneMissed.Clear();
            // Every player's gun given back, his hands' targets let go and his copies (a second weapon, a magazine) destroyed, as Forget
            // does: a match restart or a return to the menu with the soldiers kept left his gun where it was last put and a second
            // weapon hanging in the air (the user, 2026-12-02: weapons on other players floating; avatar scout).
            var known = new HashSet<NetGame.Remote>(ByIk.Values);
            known.UnionWith(Inventories.Keys);
            known.UnionWith(Heads.Keys);
            foreach (NetGame.Remote remote in known)
            {
                if (remote != null)
                {
                    Log.Guard("NetAvatar.Clear", () => Forget(remote));
                }
            }
            ByIk.Clear();
            Heads.Clear(); // (keyed by remote, each holding a bone of the old scene; scout)
            // (Destroyed here too: a clear before the scene goes (a match start) left copies on soldiers that outlived it; net scout.)
            foreach (Carried[] carried in Inventories.Values)
            {
                if (carried == null)
                {
                    continue;
                }
                foreach (Carried c in carried)
                {
                    if (c != null && c.Copy != null)
                    {
                        Object.Destroy(c.Copy);
                    }
                }
            }
            Inventories.Clear();
            AliveSince.Clear();
        }

        /// <summary>
        /// The muzzle a gun's place is told by and put by: its first, always. The one it fires from next changes with every shot
        /// of a gun with two barrels, and the gun on the other PCs jumped by the barrels' spacing at each shot.
        /// </summary>
        internal static Transform FirstMuzzle(Weapon gun)
        {
            Transform[] all = gun.configuration != null ? gun.configuration.muzzles : null;
            return all != null && all.Length > 0 && all[0] != null ? all[0] : gun.CurrentMuzzle();
        }

        /// <summary>One pose as it goes over the line (the check's second player writes the same).</summary>
        internal static void Put(NetWriter w, int flags, Vector3 headForward, Vector3 left, Quaternion leftRot, Vector3 right, Quaternion rightRot,
                                 Vector3 muzzle, Quaternion muzzleRot, float gripL = 0f, float gripR = 0f)
        {
            w.Byte((byte)flags);
            w.SmallVector(headForward);
            w.SmallVector(left);
            w.Rotation(leftRot);
            w.SmallVector(right);
            w.Rotation(rightRot);
            w.SmallVector(muzzle);
            w.Rotation(muzzleRot);
            w.Byte((byte)Mathf.RoundToInt(Mathf.Clamp01(gripL) * 255f));
            w.Byte((byte)Mathf.RoundToInt(Mathf.Clamp01(gripR) * 255f));
        }

        private static byte _secondShots;

        /// <summary>This player's hands' last three mechanical sounds, newest first (kind, hand, level: <see cref="OnMechSound"/>), and their count.</summary>
        private static readonly byte[] MechRecent = new byte[3];
        private static byte _mechCount;

        /// <summary>A sound being played for another player's hands: not his own to tell.</summary>
        private static bool _playingRemote;

        private static readonly int MechSoundKinds = System.Enum.GetValues(typeof(Weapons.MechSound)).Length;

        /// <summary>
        /// A mechanical sound at this player's hands (WeaponSounds and SoundVoices, where the showcase hears them: a magazine out and in, a
        /// rack, the pouch, a dry click): counted with the last three, so the other PCs play it at his hand. A hand reload sets no game
        /// flag, so his soldier there played no reload and his reloads were silent (parked in Tasks 453, built 2026-12-05). Not one more
        /// than a metre from his hands (another's, a soldier's), not one played for another player, not the cases (the game's own fall).
        /// </summary>
        internal static void OnMechSound(Weapons.MechSound kind, Vector3 at, float volume)
        {
            if (_playingRemote || kind == Weapons.MechSound.Casing || kind == Weapons.MechSound.CasingSoft || (int)kind >= 32)
            {
                return;
            }
            Weapons.WeaponSystem sys = Weapons.WeaponSystem.Instance;
            if (sys == null || sys.Rig == null)
            {
                return;
            }
            VRHand left = sys.Rig.Hand(Input.Hand.Left), right = sys.Rig.Hand(Input.Hand.Right);
            if (left == null || right == null)
            {
                return; // (a rig still being made: net review)
            }
            float toLeft = (at - left.Palm.position).sqrMagnitude, toRight = (at - right.Palm.position).sqrMagnitude;
            if (Mathf.Min(toLeft, toRight) > 1f)
            {
                return;
            }
            int level = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(volume) * 3f), 1, 3);
            MechRecent[2] = MechRecent[1];
            MechRecent[1] = MechRecent[0];
            MechRecent[0] = (byte)((int)kind | (toLeft < toRight ? 0x20 : 0) | level << 6);
            _mechCount++;
        }

        /// <summary>One of his hands' mechanical sounds as told: played at that hand with the game's sound for it, his gun's own where this PC knows it.</summary>
        private static void MechSoundAt(NetGame.Remote remote, Pose p, byte told)
        {
            Actor a = remote.Actor;
            Weapons.WeaponSystem sys = Weapons.WeaponSystem.Instance;
            int kind = told & 0x1F;
            if (a == null || a.dead || a.fallenOver || sys == null || sys.Sounds == null || kind >= MechSoundKinds) // (fallen: his hands are not where told; net review)
            {
                return;
            }
            Vector3 at = a.Position() + Fit((told & 0x20) != 0 ? p.Left : p.Right, p.HeightScale);
            float volume = (told >> 6 & 3) / 3f;
            Weapons.WeaponRigData d = a.activeWeapon != null ? Weapons.WeaponAnalyzer.Known(a.activeWeapon) : null;
            _playingRemote = true;
            try
            {
                sys.Sounds.Play((Weapons.MechSound)kind, at, volume, 0f, d);
            }
            finally
            {
                _playingRemote = false;
            }
        }

        /// <summary>The gun takes magazines and has none in (<see cref="GunEmpty"/>).</summary>
        private static bool GunMagazineOut(Weapon w)
        {
            Weapons.AmmoState s = w != null && Weapons.WeaponSystem.Instance != null ? Weapons.WeaponSystem.Instance.StateFor(w, false) : null;
            return s != null && s.UsesDetachableMag && !s.MagInserted;
        }

        /// <summary>The gun has its magazine in (<see cref="WellFull"/>).</summary>
        private static bool GunLoaded(Weapon w)
        {
            Weapons.AmmoState s = w != null && Weapons.WeaponSystem.Instance != null ? Weapons.WeaponSystem.Instance.StateFor(w, false) : null;
            return s != null && s.MagInserted;
        }

        /// <summary>This player fired the gun in his free hand: counted, so the others hear it at his hand.</summary>
        internal static void OnSecondShot() => _secondShots++;

        /// <summary>His shot with the gun in his free hand: that gun's own report (the game's sound of it) at his hand.</summary>
        private static void SecondShot(NetGame.Remote remote, Pose p)
        {
            Actor a = remote.Actor;
            Weapon w = a != null && a.weapons != null && p.SecondSlot < a.weapons.Length ? a.weapons[p.SecondSlot] : null;
            AudioSource own = w != null ? w.audio : null;
            if (own == null || p.SecondCopy == null)
            {
                return;
            }
            // The game's own fire clips of that gun (one picked as it picks them), else its source's clip, through a source on the
            // copy in his hand set as the gun's own (its mixer group, so the game's volume applies; its distances).
            AudioClip clip = w.fireClips != null && w.fireClips.Length > 0 ? w.fireClips[Random.Range(0, w.fireClips.Length)] : own.clip;
            if (clip == null)
            {
                return;
            }
            if (p.SecondSound == null)
            {
                p.SecondSound = p.SecondCopy.AddComponent<AudioSource>();
                p.SecondSound.playOnAwake = false;
                p.SecondSound.outputAudioMixerGroup = own.outputAudioMixerGroup;
                p.SecondSound.spatialBlend = 1f;
                p.SecondSound.rolloffMode = own.rolloffMode;
                p.SecondSound.minDistance = own.minDistance;
                p.SecondSound.maxDistance = own.maxDistance;
                p.SecondSound.dopplerLevel = 0f;
            }
            p.SecondSound.PlayOneShot(clip, Mathf.Clamp01(own.volume > 0f ? own.volume : 1f));
        }

        /// <summary>
        /// The copy of his second weapon in his free hand, each frame before the eyes are drawn: its third-person model at the place
        /// his PC holds the weapon (the model's own offset under its weapon kept); gone when he has none in that hand.
        /// </summary>
        private static void PlaceSecond(NetGame.Remote remote, Pose p)
        {
            Actor a = remote.Actor;
            bool show = p.SecondSlot >= 0 && Usable(remote, out _, out _) && a.weapons != null && p.SecondSlot < a.weapons.Length;
            Weapon w = show ? a.weapons[p.SecondSlot] : null;
            if (w == null || a == null || !ReferenceEquals(w, a.activeWeapon))
            {
                AkimboShow(p); // (his second pistol back beside the first, or no akimbo weapon: the hidden one in his gun hand shown again)
            }
            if (p.SecondCopy != null && (!show || !ReferenceEquals(p.SecondCopyOf, w)))
            {
                Object.Destroy(p.SecondCopy);
                p.SecondCopy = null;
                p.SecondCopyOf = null;
                p.SecondSound = null;
            }
            if (w == null || w.thirdPersonTransform == null)
            {
                if (p.SecondCopy != null)
                {
                    Object.Destroy(p.SecondCopy); // (his weapon gone from under it: not left hanging in the air)
                    p.SecondCopy = null;
                    p.SecondCopyOf = null;
                }
                return;
            }
            if (p.SecondCopy == null && IsAkimbo(w, a) && ReferenceEquals(p.AkimboFailedFor, w))
            {
                return; // (its model would not split into two pistols: no copy)
            }
            if (p.SecondCopy == null)
            {
                p.SecondCopy = Object.Instantiate(w.thirdPersonTransform.gameObject);
                p.SecondCopy.name = "RavenfieldVR Net Second Weapon";
                p.SecondCopy.SetActive(true);
                foreach (MonoBehaviour script in p.SecondCopy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    Object.Destroy(script);
                }
                foreach (Collider collider in p.SecondCopy.GetComponentsInChildren<Collider>(true))
                {
                    Object.Destroy(collider);
                }
                foreach (ParticleSystem particles in p.SecondCopy.GetComponentsInChildren<ParticleSystem>(true))
                {
                    particles.gameObject.SetActive(false);
                }
                p.SecondCopy.transform.SetParent(null, false);
                p.SecondCopy.transform.localScale = w.thirdPersonTransform.lossyScale;
                p.SecondCopyOf = w;
                // (Where the model sits under its weapon's root: placed on the told root, the model is where his gun is.)
                p.SecondModelPos = w.transform.InverseTransformPoint(w.thirdPersonTransform.position);
                p.SecondModelRot = Quaternion.Inverse(w.transform.rotation) * w.thirdPersonTransform.rotation;
                remote.NextCarriedCheck = 0f; // (The upkeep ran before this copy existed and showed the gun at his hip too: the next check is asked for now, not in 0.5 s.) (wave 59)
            }
            Vector3 root = a.Position() + Fit(p.SecondAt, p.HeightScale); // (at this soldier's height, as his hands)
            p.SecondCopy.transform.SetPositionAndRotation(root + p.SecondRot * Vector3.Scale(p.SecondModelPos, w.transform.lossyScale), p.SecondRot * p.SecondModelRot);
            if (IsAkimbo(w, a) && !AkimboHide(remote, p))
            {
                // (Not two pistols this model could be split into: no copy, as before, rather than four pistols; not tried again for this
                // weapon, it was made and destroyed every frame; review.)
                p.AkimboFailedFor = w;
                Object.Destroy(p.SecondCopy);
                p.SecondCopy = null;
                p.SecondCopyOf = null;
                p.SecondSound = null;
                return;
            }
            ShowSecondMagazine(p);
        }

        /// <summary>
        /// The copy's magazine drawn as his PC has it: hidden while the free hand's gun has its magazine out. Its pieces are the copy's parts
        /// named as ammunition (as <see cref="MagazineCopy"/> finds the gun's), not an akimbo copy's far pistol (AkimboHide keeps that hidden).
        /// </summary>
        private static void ShowSecondMagazine(Pose p)
        {
            if (p.SecondCopy == null)
            {
                return;
            }
            if (!ReferenceEquals(p.SecondMagOf, p.SecondCopy))
            {
                p.SecondMagOf = p.SecondCopy;
                p.SecondMagParts = new List<Renderer>();
                Transform root = p.SecondCopy.transform;
                foreach (Transform t in p.SecondCopy.GetComponentsInChildren<Transform>(true))
                {
                    if (t == root || !Weapons.WeaponAnalyzer.NamedAsAmmunition(t.name))
                    {
                        continue;
                    }
                    foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        if (r.bounds.size.magnitude < 0.6f && !p.SecondMagParts.Contains(r) && (p.AkimboCopyAway == null || !p.AkimboCopyAway.Contains(r)))
                        {
                            p.SecondMagParts.Add(r);
                        }
                    }
                }
            }
            bool drawn = !p.SecondMagOut;
            foreach (Renderer r in p.SecondMagParts)
            {
                if (r != null && r.enabled != drawn)
                {
                    r.enabled = drawn;
                }
            }
        }

        /// <summary>His held weapon told as his free hand's gun: an akimbo weapon (two muzzles fired by turns) whose second pistol he holds there.</summary>
        private static bool IsAkimbo(Weapon w, Actor a) =>
            w != null && a != null && ReferenceEquals(w, a.activeWeapon) && w.configuration != null && !w.configuration.fireFromAllMuzzles
            && w.configuration.muzzles != null && w.configuration.muzzles.Length == 2;

        /// <summary>
        /// His akimbo weapon with its second pistol in his free hand (told as his free hand's gun, the weapon he holds): in the copy there the
        /// pistol away from that hand is hidden, in the weapon in his gun hand the one away from that hand. False when a model does not split
        /// into two pistols.
        /// </summary>
        private static bool AkimboHide(NetGame.Remote remote, Pose p)
        {
            Actor a = remote.Actor;
            Vector3 left = a.Position() + Fit(p.Left, p.HeightScale), right = a.Position() + Fit(p.Right, p.HeightScale);
            Vector3 gunAt = a.Position() + Fit(p.Muzzle, p.HeightScale); // (the told muzzle: the model is still where the game drew it on its first frame; review)
            // (His gun hand as told, when his hands are: the told muzzle is the weapon's first, which is the free hand's pistol when the grip
            // pistol is the second, and the two pistols were swapped on the other PCs; reload 30.)
            bool gunLeft = p.Is(LeftHand) || p.Is(RightHand) ? p.Is(GunInLeft) : (left - gunAt).sqrMagnitude < (right - gunAt).sqrMagnitude;
            Vector3 gunHand = gunLeft ? left : right, freeHand = gunLeft ? right : left;
            if (!ReferenceEquals(p.AkimboCopyOf, p.SecondCopy))
            {
                p.AkimboCopyOf = p.SecondCopy;
                p.AkimboCopyAway = null;
            }
            if (p.AkimboCopyAway == null)
            {
                if (!SplitTwo(p.SecondCopy.GetComponentsInChildren<Renderer>(true), p.SecondCopy.transform, out List<Renderer> one, out List<Renderer> other))
                {
                    return false;
                }
                p.AkimboCopyAway = Centre(one).HasValue && (Centre(one).Value - freeHand).sqrMagnitude > (Centre(other).Value - freeHand).sqrMagnitude ? one : other;
                foreach (Renderer r in p.AkimboCopyAway)
                {
                    r.enabled = false;
                }
            }
            if (p.Model != null)
            {
                if (!ReferenceEquals(p.AkimboModelOf, p.Model))
                {
                    AkimboShow(p);
                    p.AkimboModelOf = p.Model;
                    if (SplitTwo(p.Model.GetComponentsInChildren<Renderer>(true), p.Model, out List<Renderer> one, out List<Renderer> other))
                    {
                        p.AkimboModelAway = (Centre(one).Value - gunHand).sqrMagnitude > (Centre(other).Value - gunHand).sqrMagnitude ? one : other;
                    }
                }
                if (p.AkimboModelAway != null)
                {
                    foreach (Renderer r in p.AkimboModelAway)
                    {
                        if (r != null && r.enabled)
                        {
                            r.enabled = false; // (each frame: the game shows its weapon's renderers again)
                        }
                    }
                }
            }
            return true;
        }

        /// <summary>The pistol hidden in his gun hand's weapon shown again (his second pistol back beside the first, or another weapon).</summary>
        private static void AkimboShow(Pose p)
        {
            if (p.AkimboModelAway != null)
            {
                foreach (Renderer r in p.AkimboModelAway)
                {
                    if (r != null)
                    {
                        r.enabled = true;
                    }
                }
            }
            p.AkimboModelAway = null;
            p.AkimboModelOf = null;
        }

        /// <summary>
        /// A model's drawn parts in two groups 8 cm or more apart (two pistols side by side): along the line through its two farthest parts or
        /// one of the model's own axes, whichever has the widest gap (the farthest pair's line runs across two pistols side by side and
        /// their parts interleave on it; review).
        /// </summary>
        private static bool SplitTwo(Renderer[] all, Transform frame, out List<Renderer> one, out List<Renderer> other)
        {
            one = new List<Renderer>();
            other = new List<Renderer>();
            var parts = new List<Renderer>();
            foreach (Renderer r in all)
            {
                if (r != null && !(r is ParticleSystemRenderer) && !(r is LineRenderer) && !(r is TrailRenderer))
                {
                    parts.Add(r);
                }
            }
            if (parts.Count < 2)
            {
                return false;
            }
            Vector3 a = parts[0].bounds.center, b = a;
            float far = -1f;
            for (int i = 0; i < parts.Count; i++)
            {
                for (int j = i + 1; j < parts.Count; j++)
                {
                    float d = (parts[i].bounds.center - parts[j].bounds.center).sqrMagnitude;
                    if (d > far)
                    {
                        far = d;
                        a = parts[i].bounds.center;
                        b = parts[j].bounds.center;
                    }
                }
            }
            if ((b - a).sqrMagnitude < 0.08f * 0.08f)
            {
                return false;
            }
            Vector3[] axes = { (b - a).normalized, frame != null ? frame.right : Vector3.right, frame != null ? frame.up : Vector3.up, frame != null ? frame.forward : Vector3.forward };
            float bestGap = 0.08f;
            Vector3 bestAxis = Vector3.zero;
            float bestCutAt = 0f;
            var along = new float[parts.Count];
            foreach (Vector3 axis in axes)
            {
                for (int i = 0; i < parts.Count; i++)
                {
                    along[i] = Vector3.Dot(parts[i].bounds.center - a, axis);
                }
                float[] sorted = (float[])along.Clone();
                System.Array.Sort(sorted);
                for (int i = 0; i + 1 < sorted.Length; i++)
                {
                    float g = sorted[i + 1] - sorted[i];
                    if (g > bestGap)
                    {
                        bestGap = g;
                        bestAxis = axis;
                        bestCutAt = (sorted[i] + sorted[i + 1]) * 0.5f;
                    }
                }
            }
            if (bestAxis == Vector3.zero)
            {
                return false;
            }
            foreach (Renderer r in parts)
            {
                (Vector3.Dot(r.bounds.center - a, bestAxis) < bestCutAt ? one : other).Add(r);
            }
            return one.Count > 0 && other.Count > 0;
        }

        private static Vector3? Centre(List<Renderer> parts)
        {
            if (parts == null || parts.Count == 0)
            {
                return null;
            }
            Vector3 sum = Vector3.zero;
            foreach (Renderer r in parts)
            {
                sum += r.bounds.center;
            }
            return sum / parts.Count;
        }

        private const float SlapReach = 0.14f, SlapSpeed = 1.2f, SlapCos = 0.5f, SlapCooldown = 0.8f, SlapOpen = 0.3f;

        /// <summary>When each of my hands (by side) may slap again.</summary>
        private static readonly float[] SlapNext = { -10f, -10f };

        /// <summary>
        /// The palm slap: a high five felt in my hand. Once a frame, each of my free, empty hands swung fast into the open free hand of a
        /// VR player's stand-in (his hand as drawn, LeftNow/RightNow) buzzes once (HapticTell, Touch included). Game sounds only: none is
        /// played here. Allocation free: the stand-ins are walked through ByIk, not a LINQ query. (Waves 55, 56.)
        /// </summary>
        internal static void PalmSlap()
        {
            if (ByIk.Count == 0 || !VRManager.Active)
            {
                return;
            }
            Actor player = LocalPlayer.actor;
            VRRig rig = VRRig.Instance;
            if (player == null || player.dead || rig == null || player.fallenOver || !HandsFree(player))
            {
                return;
            }
            float now = Time.unscaledTime;
            foreach (KeyValuePair<ActorIk, NetGame.Remote> kv in ByIk)
            {
                if (!Usable(kv.Value, out Actor a, out Pose p))
                {
                    continue;
                }
                // His free hand: the one his gun is not in (as BeforeIk reads it). It counts only told and open.
                bool gunLeft = p.Is(GunInLeft);
                if (!(gunLeft ? p.Is(RightHand) : p.Is(LeftHand)) || (gunLeft ? p.GripR : p.GripL) > SlapOpen)
                {
                    continue;
                }
                // (The hand as drawn, RightNow or LeftNow: where BeforeIk puts it, already scaled to his height; the told one leads it; wave 56)
                Vector3 theirs = a.Position() + (gunLeft ? p.RightNow : p.LeftNow);
                TrySlap(rig.Off, theirs, now);
                TrySlap(rig.Dominant, theirs, now);
            }
        }

        private static void TrySlap(VRHand hand, Vector3 theirs, float now)
        {
            // Mine: free and empty (no gun, magazine, loose round, seat or pointer), tracked, and past its cooldown.
            if (hand == null || !hand.Tracked || hand.Role != HandRole.Free || hand.Held != null || now < SlapNext[(int)hand.Side])
            {
                return;
            }
            Vector3 toThem = theirs - hand.PalmCentre;
            float dist = toThem.magnitude, speed = hand.Velocity.magnitude;
            // Near, fast enough, and moving toward him (a hand brushed past or resting on his does not slap).
            if (dist > SlapReach || speed < SlapSpeed || Vector3.Dot(hand.Velocity, toThem) < SlapCos * speed * dist)
            {
                return;
            }
            SlapNext[(int)hand.Side] = now + SlapCooldown;
            hand.HapticTell(0.04f, 160f, 0.6f);
        }

        /// <summary>A told place over his feet, scaled up and down to this soldier's height (sideways as told).</summary>
        private static Vector3 Fit(Vector3 v, float heightScale) => new Vector3(v.x, v.y * heightScale, v.z);

        /// <summary>My own pose told (a VR player on his feet), thirty times a second with another player near.</summary>
        internal static void Tell(NetSession session)
        {
            if (Time.unscaledTime < _nextSend || session.PlayerCount < 2 || !VRManager.Active)
            {
                return;
            }
            _nextSend = Time.unscaledTime + SendEvery;
            Actor player = LocalPlayer.actor;
            VRRig rig = VRRig.Instance;
            if (player == null || player.dead || rig == null || player.fallenOver)
            {
                return;
            }
            Vector3 origin = player.Position();
            // Less often with nobody near to see the hands: every pose goes through the host to every other player, so its cost
            // grows with the square of the players (16 VR players at 30 a second: about 250 kB/s through the host; scout,
            // 2026-11-11). Past 40 m from the nearest other player 15 a second, past 120 m 5 (a pose is fresh for 0.6 s, and the
            // stand-in's hands are eased between two).
            float nearest = NetGame.NearestOtherPlayer(origin);
            if (nearest > 40f)
            {
                _nextSend = Time.unscaledTime + (nearest > 120f ? 0.2f : 1f / 15f);
            }
            VRHand left = rig.Hand(Input.Hand.Left), right = rig.Hand(Input.Hand.Right);
            // In a seat whose hands are the game's (on a wheel, a turret's grips): the head only, his hands told as none (it was not sent
            // at all, and his head stayed still while he drove and looked about; joined-player scout, 2026-11-14).
            bool handsOwn = HandsFree(player);
            int flags = handsOwn ? (left.Tracked ? LeftHand : 0) | (right.Tracked ? RightHand : 0) | (Input.VRInput.GunHand == Input.Hand.Left ? GunInLeft : 0)
                        // (A magazine, or the hand on a seated one: a loose round or shell in the hand has the role too, and the others saw a
                        // magazine in it and the gun's own hidden; wave 46.)
                        | (rig.Off.Role == HandRole.Magazine && (rig.Off.Held is Weapons.MagazineProp || ReferenceEquals(rig.Off.Held, Weapons.ReloadInteractions.SeatedHold))
                            // (WellFull only for a magazine in the hand itself: the hand on a seated one holds the gun's own, drawn twice; wave 49.)
                            ? Magazine | (GunLoaded(player.activeWeapon) && rig.Off.Held is Weapons.MagazineProp ? WellFull : 0) : 0)
                        | (Weapons.WeaponSystem.Instance != null && Weapons.WeaponSystem.Instance.Held != null && Weapons.WeaponSystem.Instance.Held.Reload != null
                           && Weapons.WeaponSystem.Instance.Held.Reload.HasPalmed ? Palmed : 0)
                        | (GunMagazineOut(player.activeWeapon) ? GunEmpty : 0) : 0;
            Vector3 muzzle = Vector3.zero;
            Quaternion muzzleRot = Quaternion.identity;
            Weapon gun = handsOwn ? player.activeWeapon : null;
            if (gun != null)
            {
                Transform m = null;
                try
                {
                    m = FirstMuzzle(gun);
                }
                catch (System.Exception)
                {
                    // (a weapon with no muzzle: told without its gun's place)
                }
                if (m != null)
                {
                    flags |= HasGun;
                    muzzle = m.position - origin;
                    muzzleRot = m.rotation;
                }
            }
            Out.Reset();
            Put(Out, flags, rig.Head.forward, left.Palm.position - origin, left.Palm.rotation, right.Palm.position - origin, right.Palm.rotation, muzzle, muzzleRot,
                left.Grip, right.Grip);
            // The gun in the free hand, if any (the others saw it on his hip and never firing; 2026-11-14): its slot, its shots, and
            // where its weapon is.
            Weapons.SecondWeapon second = Weapons.WeaponSystem.Instance != null ? Weapons.WeaponSystem.Instance.Second : null;
            int secondSlot = second != null && second.Weapon != null && player.weapons != null ? System.Array.IndexOf(player.weapons, second.Weapon) : -1;
            // Or an akimbo weapon's second pistol in the free hand: the weapon's own slot, and where its root would be with that pistol in the hand
            // (the others draw a copy of it there with its other pistol hidden, and hide that one in the gun hand's; AkimboPair, 2026-12-04).
            Weapons.AkimboPair akimbo = secondSlot < 0 ? Weapons.AkimboPair.Current : null;
            Runtime.RigidPose? akimboRoot = akimbo != null && akimbo.InOffHand ? akimbo.OffRootPose : null;
            if (akimboRoot.HasValue && player.weapons != null)
            {
                secondSlot = System.Array.IndexOf(player.weapons, akimbo.Weapon);
            }
            Out.Byte((byte)(secondSlot >= 0 && secondSlot < 255 ? secondSlot : 255));
            Out.Byte(_secondShots);
            if (secondSlot >= 0)
            {
                Vector3 at = akimboRoot.HasValue ? akimboRoot.Value.position : second.Weapon.transform.position;
                Quaternion turn = akimboRoot.HasValue ? akimboRoot.Value.rotation : second.Weapon.transform.rotation;
                Out.SmallVector(Vector3.ClampMagnitude(at - origin, 4f));
                Out.Rotation(turn);
            }
            // His eyes' height over his feet, in centimetres (last: an older build stops reading before it, and one that is not told it
            // draws as before).
            Out.UShort((ushort)Mathf.Clamp(Mathf.RoundToInt(Vector3.Dot(rig.Head.position - origin, Vector3.up) * 100f), 0, 300));
            // The free hand's gun with its magazine out (bit 0), after the eyes' height: a build that does not know it stops before it.
            bool secondMagOut = secondSlot >= 0 && (akimboRoot.HasValue ? akimbo.Ammo != null && !akimbo.Ammo.MagInserted
                : second != null && second.Ammo != null && second.Ammo.UsesDetachableMag && !second.Ammo.MagInserted);
            Out.Byte((byte)(secondMagOut ? 1 : 0));
            // His hands' mechanical sounds (OnMechSound): the count and the last three, after the magazine bit (an older build stops before).
            Out.Byte(_mechCount);
            Out.Byte(MechRecent[0]);
            Out.Byte(MechRecent[1]);
            Out.Byte(MechRecent[2]);
            session.Send(NetGame.VrPose, Out, false);
        }

        internal static void Read(NetGame.Remote remote, ref NetReader r)
        {
            Pose p = remote.Pose ?? (remote.Pose = new Pose());
            p.Flags = r.Byte();
            p.HeadForward = r.SmallVector();
            if (p.HeadForward.sqrMagnitude < 1e-6f)
            {
                p.HeadForward = Vector3.forward; // (a zero told: his aim point and the head's turn want a direction; scout)
            }
            p.Left = r.SmallVector();
            p.LeftRot = r.Rotation();
            p.Right = r.SmallVector();
            p.RightRot = r.Rotation();
            p.Muzzle = r.SmallVector();
            p.MuzzleRot = r.Rotation();
            if (r.Remaining >= 2)
            {
                p.GripL = r.Byte() / 255f;
                p.GripR = r.Byte() / 255f;
            }
            int slotBefore = p.SecondSlot;
            p.SecondSlot = -1;
            if (r.Remaining >= 2)
            {
                int slot = r.Byte();
                byte shots = r.Byte();
                if (slot != 255 && r.Remaining >= 7)
                {
                    p.SecondSlot = slot;
                    p.SecondAt = Vector3.ClampMagnitude(r.SmallVector(), 4f);
                    p.SecondRot = r.Rotation();
                }
                int delta = (byte)(shots - p.SecondShots);
                if (p.SecondShotsKnown && p.SecondSlot >= 0 && delta >= 1 && delta <= 127)
                {
                    // (Only a count ahead of the last: a late packet's older count played a shot again.)
                    for (int i = 0; i < Mathf.Min(delta, 3); i++)
                    {
                        SecondShot(remote, p);
                    }
                }
                if (!p.SecondShotsKnown || delta >= 1 && delta <= 127)
                {
                    p.SecondShots = shots;
                }
                p.SecondShotsKnown = true;
            }
            p.HeadHeight = r.Remaining >= 2 ? r.UShort() / 100f : 0f;
            p.SecondMagOut = r.Remaining >= 1 && (r.Byte() & 1) != 0;
            byte mechCount = 0, mech0 = 0, mech1 = 0, mech2 = 0;
            bool mechTold = r.Remaining >= 4;
            if (mechTold)
            {
                mechCount = r.Byte();
                mech0 = r.Byte();
                mech1 = r.Byte();
                mech2 = r.Byte();
            }
            // (Held to what an arm can do: a broken or made-up message does not throw a hand a kilometre off.)
            p.Left = Vector3.ClampMagnitude(p.Left, 3f);
            p.Right = Vector3.ClampMagnitude(p.Right, 3f);
            p.Muzzle = Vector3.ClampMagnitude(p.Muzzle, 4f);
            if (mechTold)
            {
                // His hands' mechanical sounds (OnMechSound), at the hands held to an arm's reach above (net review).
                int delta = (byte)(mechCount - p.MechCount);
                if (p.MechCountKnown && delta >= 1 && delta <= 127)
                {
                    // Oldest first, at most the three told (more since the last packet: the rest are lost; only a count ahead plays, as his shots).
                    int n = Mathf.Min(delta, 3);
                    if (n >= 3)
                    {
                        MechSoundAt(remote, p, mech2);
                    }
                    if (n >= 2)
                    {
                        MechSoundAt(remote, p, mech1);
                    }
                    MechSoundAt(remote, p, mech0);
                }
                if (!p.MechCountKnown || delta >= 1 && delta <= 127)
                {
                    p.MechCount = mechCount;
                }
                p.MechCountKnown = true;
            }
            if (p.SecondSlot != slotBefore)
            {
                // (The hip copies follow the free hand's gun at once: on the 0.5 s upkeep alone the gun showed twice, at the hip and in
                // the hand, or not at all, for up to half a second; net pass, 2026-12-05.)
                remote.NextCarriedCheck = 0f;
            }
            p.Heard = Time.unscaledTime;
        }

        private static Material _magazineMaterial;

        private static readonly float[] MostCurl = { 75f, 85f, 60f }; // (one array, not one a call: a hand's curl per frame per remote)

        private static bool Usable(NetGame.Remote r, out Actor a, out Pose p)
        {
            a = r.Actor;
            p = r.Pose;
            return p != null && p.Fresh && a != null && !a.dead && !a.fallenOver && HandsFree(a);
        }

        /// <summary>
        /// On his feet, or seated where he uses his own gun (a passenger's or gunner's seat with no wheel or stick of its own): his VR
        /// hands and gun are shown. Left out in every seat, a player in a vehicle sat with the game's still arms and no gun in them (the
        /// user, 2026-11-11: "make sure that when players are sitting etc I can still see their arms with guns"). A seat whose
        /// controls hold the hands (a driver's wheel, a turret's handles) keeps the game's own.
        /// </summary>
        internal static bool HandsFree(Actor a)
        {
            Seat seat = a != null ? a.seat : null;
            if (seat == null || NetGame.IsArmedInSeat(a) || Weapons.DrivingWeapons.Armed && a == Util.GameContext.PlayerActor)
            {
                return true; // (with his own gun drawn, at the wheel too: his hands are where he told them)
            }
            try
            {
                return seat.CanUsePersonalWeapons() && !seat.HasHandIkTargets();
            }
            catch (System.Exception)
            {
                return false;
            }
        }

        /// <summary>
        /// Before the game's own arm IK runs for a soldier (Harmony prefix on ActorIk.OnAnimatorIK): a VR player's stand-in gets
        /// his hands as targets and his head's direction as the point looked at.
        /// </summary>
        internal static void BeforeIk(ActorIk __instance)
        {
            if (ByIk.Count == 0 || !ByIk.TryGetValue(__instance, out NetGame.Remote r) || !Usable(r, out Actor a, out Pose p))
            {
                return;
            }
            Vector3 origin = a.Position();
            if (p.TargetL == null)
            {
                p.TargetL = new GameObject("RavenfieldVR Net Hand L").transform;
                p.TargetR = new GameObject("RavenfieldVR Net Hand R").transform;
            }
            bool stepFrame = p.EasedFrame != Time.frameCount;
            p.EasedFrame = Time.frameCount;
            float ease = stepFrame ? 1f - Mathf.Exp(-25f * Time.deltaTime) : 0f;
            if (!p.Eased)
            {
                p.Eased = true;
                ease = 1f;
                p.MuzzleNow = Fit(p.Muzzle, p.HeightScale);
                p.MuzzleRotNow = p.MuzzleRot;
                p.LeftRotNow = p.LeftRot;
                p.RightRotNow = p.RightRot;
            }
            // His places drawn at this soldier's height: scaled up and down by the soldier's eyes over his (held to 0.7-1.3), eased.
            float scale = 1f;
            Transform headBone = a.animator != null ? BoneOf(a.animator, HumanBodyBones.Head) : null;
            if (p.HeadHeight > 0.5f && headBone != null)
            {
                float soldierEyes = Vector3.Dot(headBone.position - origin, Vector3.up) + 0.13f; // (the eyes about 13 cm over the head bone)
                scale = Mathf.Clamp(soldierEyes / p.HeadHeight, 0.7f, 1.3f);
            }
            p.HeightScale = Mathf.Lerp(p.HeightScale, scale, stepFrame ? 1f - Mathf.Exp(-4f * Time.deltaTime) : 0f);
            p.LeftNow = Vector3.Lerp(p.LeftNow, Fit(p.Left, p.HeightScale), ease);
            // (OnAnimatorIK may run more than once a frame on a soldier with several IK layers: the frame let go stays let go.)
            if (p.IkOffFrame == Time.frameCount)
            {
                __instance.SetHandIkEnabled(false, false);
                return;
            }
            p.RightNow = Vector3.Lerp(p.RightNow, Fit(p.Right, p.HeightScale), ease);
            p.MuzzleNow = Vector3.Lerp(p.MuzzleNow, Fit(p.Muzzle, p.HeightScale), ease);
            p.MuzzleRotNow = Quaternion.Slerp(p.MuzzleRotNow, p.MuzzleRot, ease);
            p.LeftRotNow = Quaternion.Slerp(p.LeftRotNow, p.LeftRot, ease);
            p.RightRotNow = Quaternion.Slerp(p.RightRotNow, p.RightRot, ease);
            Animator animator = a.animator;
            Transform boneL = animator != null ? BoneOf(animator, HumanBodyBones.LeftHand) : null;
            Transform boneR = animator != null ? BoneOf(animator, HumanBodyBones.RightHand) : null;
            // The hand he does not hold the gun with (or, with no gun, each hand where it is): its own turn is the soldier's.
            Vector3 freeAt = origin + (p.Is(GunInLeft) ? p.RightNow : p.LeftNow);
            bool freeTold = p.Is(GunInLeft) ? p.Is(RightHand) : p.Is(LeftHand);
            p.GunPlaced = false;
            if (p.Is(HasGun) && FindGun(a, p) && boneR != null)
            {
                // Where the gun goes (its muzzle on the told one), and the soldier's gun hand on its grip exactly as his own
                // animation holds this gun: the hand bone's place and turn against the gun at rest in his hand, carried over to
                // the gun's told place. So the wrist is right without knowing the glove's axes.
                Transform parent = p.Model.parent;
                Vector3 restAt = parent != null ? parent.TransformPoint(p.ModelLocalPosition) : p.ModelLocalPosition;
                Quaternion restTurn = parent != null ? parent.rotation * p.ModelLocalRotation : p.ModelLocalRotation;
                Quaternion inRest = Quaternion.Inverse(restTurn);
                p.ModelRotation = p.MuzzleRotNow * Quaternion.Inverse(p.MuzzleRotInModel);
                p.ModelPosition = origin + p.MuzzleNow - p.ModelRotation * p.MuzzleInModel;
                p.GunPlaced = true;
                // (Where the game itself aims the gun hand on this gun, when it has such a point on the gun's model; else the hand
                // bone's own place against the gun. The bone alone fed on itself: where the arm's IK left it last frame became the
                // next target, and the hand hung 10 cm off the grip.)
                Transform ownR = __instance.handTargetR == p.TargetR ? p.OwnRight : __instance.handTargetR;
                if (ownR != null && ownR != p.TargetR && ownR.IsChildOf(p.Model))
                {
                    p.OwnRight = ownR;
                    p.TargetR.SetPositionAndRotation(p.ModelPosition + p.ModelRotation * (inRest * (ownR.position - restAt)), p.ModelRotation * (inRest * ownR.rotation));
                }
                else
                {
                    if (!p.GripKnown)
                    {
                        // Measured from the soldier's own animation only: the hand bone holds where last frame's IK put it, and after a
                        // switch of guns (no gun for a moment: the arms on his free hands) that was his VR hand, not this gun's grip. The
                        // grip was taken there and the arm hung off the gun for as long as he held it (the user's friend, 2026-11-11: "when
                        // switched guns my arm bugged out"). The arms are let go for one frame, and the grip taken on the next.
                        if (p.IkOffFrame != Time.frameCount - 1)
                        {
                            if (p.IkOffFrame != Time.frameCount)
                            {
                                p.IkOffFrame = Time.frameCount;
                            }
                            __instance.SetHandIkEnabled(false, false);
                            return;
                        }
                        p.GripKnown = true;
                        p.GripInModel = inRest * (boneR.position - restAt);
                        p.GripRotInModel = inRest * boneR.rotation;
                    }
                    p.TargetR.SetPositionAndRotation(p.ModelPosition + p.ModelRotation * p.GripInModel, p.ModelRotation * p.GripRotInModel);
                }
                __instance.handTargetR = p.TargetR;
                if (p.Is(RightHand) && !p.Is(GunInLeft))
                {
                    Learn(ref p.PalmToBoneR, ref p.PalmKnownR, p.RightRot, p.TargetR.rotation);
                }
                // The other hand: on the gun as the game has it (its own left-hand target rides on the gun's model) while his
                // free hand is near the gun; off it, where his free hand is.
                Transform own = __instance.handTargetL == p.TargetL ? p.OwnLeft : __instance.handTargetL; // (ours stands in for it from the second frame on)
                bool onGun = own != null && own != p.TargetL && own.IsChildOf(p.Model);
                Vector3 gunHold = onGun ? p.ModelPosition + p.ModelRotation * (inRest * (own.position - restAt)) : Vector3.zero;
                if (onGun && (!freeTold || Vector3.Distance(gunHold, freeAt) < 0.22f))
                {
                    Quaternion hold = p.ModelRotation * (inRest * own.rotation);
                    if (freeTold && !p.Is(GunInLeft) && Vector3.Distance(gunHold, freeAt) < 0.12f)
                    {
                        Learn(ref p.PalmToBoneL, ref p.PalmKnownL, p.LeftRot, hold);
                    }
                    p.TargetL.SetPositionAndRotation(gunHold, hold);
                    p.LeftOnGun = true;
                    p.OwnLeft = own;
                    __instance.handTargetL = p.TargetL;
                    __instance.SetHandIkEnabled(true, true);
                }
                else
                {
                    p.LeftOnGun = false;
                    if (onGun)
                    {
                        p.OwnLeft = own;
                    }
                    // (His wrist's turn once learnt on the gun; a left-handed player's free hand is his right, the soldier's left: not
                    // the same hand's axes, so the soldier's own turn stays.)
                    p.TargetL.SetPositionAndRotation(freeAt, p.PalmKnownL && !p.Is(GunInLeft) ? p.LeftRotNow * p.PalmToBoneL : boneL != null ? boneL.rotation : Quaternion.identity);
                    __instance.handTargetL = p.TargetL;
                    __instance.SetHandIkEnabled(freeTold, true);
                }
            }
            else
            {
                // (No gun: each hand where his is, turned with his wrist where that was learnt on a gun.)
                p.LeftOnGun = false; // (kept from the last gun, his free hand stayed open, never closed; hunt, 2026-12-22)
                p.TargetL.SetPositionAndRotation(origin + p.LeftNow, p.PalmKnownL ? p.LeftRotNow * p.PalmToBoneL : boneL != null ? boneL.rotation : Quaternion.identity);
                p.TargetR.SetPositionAndRotation(origin + p.RightNow, p.PalmKnownR ? p.RightRotNow * p.PalmToBoneR : boneR != null ? boneR.rotation : Quaternion.identity);
                __instance.handTargetL = p.TargetL;
                __instance.handTargetR = p.TargetR;
                __instance.SetHandIkEnabled(p.Is(LeftHand), p.Is(RightHand));
            }
            __instance.aimPoint = a.CenterPosition() + Vector3.up * 0.6f + p.HeadForward.normalized * 100f;
            __instance.turnBody = false; // (the head looks there; the body stays as the walk has it)
            __instance.weight = 1f;
            ArmsSet++;
        }

        /// <summary>
        /// The gun model in the stand-in's hands taken note of (where it rests in the hand, where its muzzle is in it); a model
        /// held before is given back to its hand first. False with no gun, no model or no muzzle on it.
        /// </summary>
        private static bool FindGun(Actor a, Pose p)
        {
            Weapon gun = a.activeWeapon;
            Transform model = gun != null ? gun.thirdPersonTransform : null;
            if (model != p.Model)
            {
                GiveBack(p);
                if (model == null)
                {
                    return false;
                }
                Transform muzzle;
                try
                {
                    muzzle = FirstMuzzle(gun);
                }
                catch (System.Exception)
                {
                    return false;
                }
                if (muzzle == null || !muzzle.IsChildOf(model))
                {
                    return false;
                }
                p.Model = model;
                p.ModelLocalPosition = model.localPosition;
                p.ModelLocalRotation = model.localRotation;
                Quaternion inModel = Quaternion.Inverse(model.rotation);
                p.MuzzleInModel = inModel * (muzzle.position - model.position);
                p.MuzzleRotInModel = inModel * muzzle.rotation;
                p.OwnLeft = null;
                p.OwnRight = null;
                p.GripKnown = false;
            }
            return p.Model != null;
        }

        /// <summary>
        /// The palm's turn against the hand bone, from one moment the hand is on the gun (<paramref name="bone"/>: the bone's turn there):
        /// taken at once the first time, then eased toward each new reading (a hand never sits on a gun exactly as the game's hold).
        /// </summary>
        private static void Learn(ref Quaternion palmToBone, ref bool known, Quaternion palm, Quaternion bone)
        {
            Quaternion now = Quaternion.Inverse(palm) * bone;
            if (float.IsNaN(now.x) || float.IsNaN(now.w))
            {
                return;
            }
            palmToBone = known ? Quaternion.Slerp(palmToBone, now, 0.05f) : now;
            known = true;
        }

        // ---- his fingers ---------------------------------------------------------------------------------------------------

        private static readonly HumanBodyBones[][] FingerBones =
        {
            new[] { HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftIndexIntermediate, HumanBodyBones.LeftIndexDistal },
            new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftMiddleIntermediate, HumanBodyBones.LeftMiddleDistal },
            new[] { HumanBodyBones.LeftRingProximal, HumanBodyBones.LeftRingIntermediate, HumanBodyBones.LeftRingDistal },
            new[] { HumanBodyBones.LeftLittleProximal, HumanBodyBones.LeftLittleIntermediate, HumanBodyBones.LeftLittleDistal },
            new[] { HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexIntermediate, HumanBodyBones.RightIndexDistal },
            new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightMiddleIntermediate, HumanBodyBones.RightMiddleDistal },
            new[] { HumanBodyBones.RightRingProximal, HumanBodyBones.RightRingIntermediate, HumanBodyBones.RightRingDistal },
            new[] { HumanBodyBones.RightLittleProximal, HumanBodyBones.RightLittleIntermediate, HumanBodyBones.RightLittleDistal },
        };

        /// <summary>The check's: fingers curled in the last frame.</summary>
        internal static int FingersCurled;

        /// <summary>
        /// A VR player's free hand closes on the other PCs as he squeezes its grip, and opens as he lets go (the open list of VR
        /// presence: "the fingers"). After the animation and the arms' IK: each finger's joints are bent toward the palm by up to 75, 85
        /// and 60 degrees, about the axis across the hand worked out from the bones' own places (no rig's axes assumed). The hand on the
        /// gun keeps the game's grip pose.
        /// </summary>
        private static void Fingers()
        {
            FingersCurled = 0;
            if (ByIk.Count == 0)
            {
                return;
            }
            float ease = 1f - Mathf.Exp(-20f * Time.deltaTime);
            foreach (KeyValuePair<ActorIk, NetGame.Remote> kv in ByIk)
            {
                Pose p = kv.Value.Pose;
                Actor a = kv.Value.Actor;
                if (p == null || !Usable(kv.Value, out Actor _, out Pose _) || a == null || a.animator == null)
                {
                    continue;
                }
                p.GripNowL = Mathf.Lerp(p.GripNowL, p.GripL, ease);
                p.GripNowR = Mathf.Lerp(p.GripNowR, p.GripR, ease);
                bool gunLeft = p.Is(GunInLeft);
                if (p.Is(HasGun))
                {
                    // With a gun the soldier's right hand is on its grip (the game's pose) and his left is the free hand: the VR left
                    // hand's, or a left-handed player's right (see BeforeIk). On the gun's own hold, the game's fingers.
                    if (!p.LeftOnGun && p.Is(gunLeft ? RightHand : LeftHand))
                    {
                        Curl(a.animator, 0, gunLeft ? p.GripNowR : p.GripNowL);
                    }
                }
                else
                {
                    if (p.Is(LeftHand))
                    {
                        Curl(a.animator, 0, p.GripNowL);
                    }
                    if (p.Is(RightHand))
                    {
                        Curl(a.animator, 4, p.GripNowR);
                    }
                }
            }
        }

        /// <summary>
        /// A soldier's bone, kept per animator (asked again only when the kept one is gone): the finger curl and the arm reach asked
        /// the animator for up to 31 bones a hand a frame (NetAvatar perf scout, 2026-12-02).
        /// </summary>
        private static Transform BoneOf(Animator animator, HumanBodyBones bone)
        {
            if (!BoneCache.TryGetValue(animator, out Transform[] bones))
            {
                if (BoneCache.Count > 128)
                {
                    BoneCache.Clear(); // (soldiers come and go: a bound, not a cleanup per death)
                    BoneMissed.Clear();
                }
                bones = new Transform[(int)HumanBodyBones.LastBone];
                BoneCache[animator] = bones;
                BoneMissed[animator] = new float[(int)HumanBodyBones.LastBone];
            }
            int at = (int)bone;
            Transform t = bones[at];
            if (t == null)
            {
                // A bone the rig has not (no toes, no third finger joints) asked again once a second, not every call (net scout).
                float[] missed = BoneMissed[animator];
                float now = Time.unscaledTime;
                if (missed[at] > now)
                {
                    return null;
                }
                t = animator.GetBoneTransform(bone);
                bones[at] = t;
                missed[at] = t == null ? now + 1f : 0f;
            }
            return t;
        }

        private static readonly Dictionary<Animator, Transform[]> BoneCache = new Dictionary<Animator, Transform[]>();
        private static readonly Dictionary<Animator, float[]> BoneMissed = new Dictionary<Animator, float[]>();

        private static void Curl(Animator animator, int first, float amount)
        {
            if (amount < 0.03f)
            {
                return;
            }
            Transform index = BoneOf(animator, FingerBones[first][0]);
            Transform little = BoneOf(animator, FingerBones[first + 3][0]);
            Transform middleTip = BoneOf(animator, FingerBones[first + 1][1]);
            Transform middle = BoneOf(animator, FingerBones[first + 1][0]);
            if (index == null || little == null || middle == null || middleTip == null)
            {
                return;
            }
            // Across the hand (index to little), along it (knuckle to the next joint): the joints bend about the line across.
            Vector3 across = (little.position - index.position).normalized;
            Vector3 along = (middleTip.position - middle.position).normalized;
            // (Which side the palm is on: the bend turns the finger's tip to it. Index to little runs the other way on a right hand.)
            Vector3 palm = Vector3.Cross(along, across).normalized * (first >= 4 ? -1f : 1f);
            if (across.sqrMagnitude < 0.5f || palm.sqrMagnitude < 0.5f)
            {
                return;
            }
            float[] most = MostCurl;
            for (int f = first; f < first + 4; f++)
            {
                for (int j = 0; j < 3; j++)
                {
                    Transform bone = BoneOf(animator, FingerBones[f][j]);
                    if (bone == null)
                    {
                        continue;
                    }
                    // The axis that turns this finger's direction toward the palm: the finger's own way crossed with the palm's.
                    // (The tip: its finger's own last segment's way, from the joint before; the middle finger's, taken for every tip,
                    // bent the others' tips sideways; scout.)
                    Transform from = j < 2 ? bone : BoneOf(animator, FingerBones[f][1]);
                    Transform next = j < 2 ? BoneOf(animator, FingerBones[f][j + 1]) : bone;
                    Vector3 dir = next != null && from != null && next != from ? (next.position - from.position).normalized : along;
                    Vector3 axis = Vector3.Cross(dir, palm);
                    if (axis.sqrMagnitude < 1e-4f)
                    {
                        continue;
                    }
                    bone.rotation = Quaternion.AngleAxis(most[j] * amount, axis.normalized) * bone.rotation;
                }
            }
            FingersCurled++;
        }

        // ---- his head, where he looks ---------------------------------------------------------------------------------

        /// <summary>A player's soldier's head: the bone's own forward (learnt once, as it stands), and his look eased.</summary>
        private sealed class Head
        {
            public Transform Bone;
            public Vector3 LocalForward;
            public Vector3 Look;
            public bool Eased;
        }

        private static readonly Dictionary<NetGame.Remote, Head> Heads = new Dictionary<NetGame.Remote, Head>();

        /// <summary>The check's: players' heads turned in the last frame.</summary>
        internal static int HeadsTurned;

        /// <summary>
        /// Each other player's soldier's head turned where he looks (a VR player: his headset's way; a flat one: his aim), after the
        /// animation and before the eyes draw it: the game's own look turned it only part of the way, and a player looking around stood
        /// with his face straight ahead (the user, 2026-11-11: "The face needs to be able to turn where the player is looking"). Held to
        /// what a neck does: 80 degrees either side of his body, 60 up or down.
        /// </summary>
        internal static void TurnHeads()
        {
            HeadsTurned = 0;
            if (NetGame.RemoteCount == 0)
            {
                return;
            }
            foreach (NetGame.Remote r in NetGame.RemoteValues)
            {
                Actor a = r.Actor;
                if (r.Id != 0 || a == null || a.dead || a.fallenOver || !r.HasState || a.animator == null)
                {
                    continue;
                }
                if (!Heads.TryGetValue(r, out Head h) || h.Bone == null)
                {
                    if (a.IsSeated() || a.IsOnLadder() || a.stance != Actor.Stance.Stand)
                    {
                        continue; // (learnt standing only: a head bent in a seat or a crouch would be wrong by that for his life)
                    }
                    Transform bone = a.animator.GetBoneTransform(HumanBodyBones.Head);
                    if (bone == null)
                    {
                        continue;
                    }
                    // (And only while he looks about level and the body's way: the game's own look-at turns the head toward his aim
                    // before this runs, and a head learnt turned stayed off by that angle for his life; remote visuals scout.)
                    Vector3 facing = r.Facing;
                    Vector3 flat = new Vector3(facing.x, 0f, facing.z);
                    if (facing.sqrMagnitude > 1e-4f && (Mathf.Abs(facing.normalized.y) > 0.2f
                        || flat.sqrMagnitude > 1e-4f && Vector3.Angle(flat, a.transform.forward) > 10f))
                    {
                        continue;
                    }
                    // (Learnt as he stands: the animation holds the head about the body's way then.)
                    h = new Head { Bone = bone, LocalForward = Quaternion.Inverse(bone.rotation) * a.transform.forward };
                    Heads[r] = h;
                }
                Vector3 want = r.Pose != null && r.Pose.Fresh ? r.Pose.HeadForward : r.Facing;
                if (want.sqrMagnitude < 1e-4f)
                {
                    continue;
                }
                want.Normalize();
                Vector3 body = a.transform.forward;
                body.y = 0f;
                if (body.sqrMagnitude < 1e-4f)
                {
                    continue;
                }
                body.Normalize();
                Vector3 look = HeadLook(body, want);
                h.Look = h.Eased ? Vector3.Slerp(h.Look, look, 1f - Mathf.Exp(-18f * Time.deltaTime)) : look;
                h.Eased = true;
                Vector3 now = h.Bone.rotation * h.LocalForward;
                h.Bone.rotation = Quaternion.FromToRotation(now, h.Look) * h.Bone.rotation;
                HeadsTurned++;
            }
        }

        /// <summary>
        /// Where a head looks for <paramref name="want"/> (a unit direction) on a body facing <paramref name="body"/> (level, unit): at
        /// most 80 degrees to either side and 60 up or down. Pure (no engine call): the offline tests check it.
        /// </summary>
        internal static Vector3 HeadLook(Vector3 body, Vector3 want)
        {
            Vector3 flat = new Vector3(want.x, 0f, want.z);
            float yaw = flat.sqrMagnitude > 1e-4f ? Mathf.Clamp(Vector3.SignedAngle(body, flat, Vector3.up), -80f, 80f) * Mathf.Deg2Rad : 0f;
            float pitch = Mathf.Clamp(Mathf.Asin(Mathf.Clamp(want.y, -1f, 1f)) * Mathf.Rad2Deg, -60f, 60f) * Mathf.Deg2Rad;
            Vector3 right = Vector3.Cross(Vector3.up, body);
            Vector3 turned = body * Mathf.Cos(yaw) + right * Mathf.Sin(yaw);
            return turned * Mathf.Cos(pitch) + Vector3.up * Mathf.Sin(pitch);
        }

        /// <summary>The gun back where the soldier's hand has it, and the game's own left-hand target back (no pose told any more).</summary>
        private static void GiveBack(Pose p)
        {
            AkimboShow(p);
            if (p.Model != null)
            {
                p.Model.localPosition = p.ModelLocalPosition;
                p.Model.localRotation = p.ModelLocalRotation;
            }
            p.Model = null;
            p.GunPlaced = false;
        }

        /// <summary>Before the eyes are drawn: each VR player's gun put where he holds it (its muzzle on the told one).</summary>
        internal static void BeforeRender()
        {
            TurnHeads();
            Fingers();
            if (ByIk.Count == 0)
            {
                return;
            }
            foreach (KeyValuePair<ActorIk, NetGame.Remote> kv in ByIk)
            {
                Pose p = kv.Value.Pose;
                if (p == null)
                {
                    continue;
                }
                PlaceSecond(kv.Value, p);
                // The magazine in his free hand while he reloads by hand.
                bool magazine = p.Is(Magazine) && Usable(kv.Value, out Actor holder, out Pose _);
                Weapon held = kv.Value.Actor != null ? kv.Value.Actor.activeWeapon : null;
                if ((magazine && p.MagazineBox != null || p.MagazinePartHidden) && !ReferenceEquals(p.MagazineOf, held))
                {
                    ShowMagazinePart(p);
                    if (p.MagazineBox != null)
                    {
                        Object.Destroy(p.MagazineBox); // (another gun in his hands since: its own magazine)
                        p.MagazineBox = null;
                    }
                }
                if (magazine && p.MagazineBox == null)
                {
                    // His gun's own magazine, copied from its model (the plain box only when it has none by name).
                    p.MagazineOf = held;
                    p.MagazineBox = MagazineCopy(held, out p.MagazineMiddle, out p.MagazinePart);
                }
                // (Also while his gun has no magazine in and his hand none either: the copy drew a full gun through the reload; wave 48.)
                bool emptyGun = p.Is(GunEmpty) && Usable(kv.Value, out Actor _, out Pose _);
                // (Once a gun: after a switch the last gun's part was kept and would have been hidden on this one; review 48.)
                if (emptyGun && held != null && !ReferenceEquals(p.MagazineOf, held))
                {
                    // (Its part found once a gun, as the copy in the hand finds it: none made before the first magazine came into his hand.)
                    p.MagazineOf = held;
                    if (p.MagazineBox != null)
                    {
                        Object.Destroy(p.MagazineBox);
                    }
                    p.MagazineBox = MagazineCopy(held, out p.MagazineMiddle, out p.MagazinePart);
                }
                if ((magazine || emptyGun) && !p.Is(WellFull) && !p.MagazinePartHidden && p.MagazinePart != null)
                {
                    SetPartDrawn(p.MagazinePart, false);
                    p.MagazinePartHidden = true;
                }
                else if ((!(magazine || emptyGun) || p.Is(WellFull)) && p.MagazinePartHidden)
                {
                    ShowMagazinePart(p);
                }
                if (magazine && p.MagazineBox == null)
                {
                    p.MagazineMiddle = Vector3.zero;
                    p.MagazineBox = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(p.MagazineBox.GetComponent<Collider>());
                    p.MagazineBox.name = "RavenfieldVR Net Magazine";
                    p.MagazineBox.transform.localScale = new Vector3(0.026f, 0.12f, 0.062f);
                    var renderer = p.MagazineBox.GetComponent<Renderer>();
                    // (One material for all of them: one made for each box was never destroyed with it, a leak each reload; scout.)
                    if (_magazineMaterial == null)
                    {
                        Shader lit = Shader.Find("Standard");
                        _magazineMaterial = new Material(lit != null ? lit : Shader.Find("Sprites/Default")) { color = new Color(0.13f, 0.13f, 0.14f) };
                    }
                    renderer.sharedMaterial = _magazineMaterial;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                if (p.MagazineBox != null)
                {
                    if (p.MagazineBox.activeSelf != magazine)
                    {
                        p.MagazineBox.SetActive(magazine);
                    }
                    if (magazine)
                    {
                        bool left = !p.Is(GunInLeft);
                        Quaternion turn = left ? p.LeftRotNow : p.RightRotNow;
                        Vector3 at = kv.Value.Actor.Position() + (left ? p.LeftNow : p.RightNow);
                        p.MagazineBox.transform.SetPositionAndRotation(at - turn * p.MagazineMiddle, turn);
                    }
                }
                PlacePalmed(kv.Value, p, held);
                if (kv.Value.Actor != null && kv.Value.Actor.dead && p.Heard > 0f)
                {
                    // Dead: the pose is the last life's. A quick respawn showed its hands, gun and head for up to 0.6 s (the pose was still
                    // fresh; remote visuals scout, 2026-11-12). The next life starts from its own first word.
                    p.Heard = -10f;
                }
                // (One Usable check for the two tests below: nothing it reads changes between them.) (Tasks 433)
                bool usable = Usable(kv.Value, out Actor _, out Pose _);
                if (!usable && p.Eased)
                {
                    // (No pose told any more: the soldier's arms are his own again, with a gun or without.)
                    p.Eased = false;
                    if (kv.Key != null)
                    {
                        if (kv.Key.handTargetL == p.TargetL)
                        {
                            kv.Key.handTargetL = p.OwnLeft;
                        }
                        if (kv.Key.handTargetR == p.TargetR)
                        {
                            kv.Key.handTargetR = p.OwnRight;
                        }
                        // (Only a hand that was ours: in a seat with hand targets of its own (a wheel, a turret's handles) the game set the
                        // flags itself, and they were written off, his hands left the controls on the other PCs; scout, 2026-11-11.)
                        bool ownSeat = kv.Value.Actor != null && kv.Value.Actor.seat != null && kv.Value.Actor.seat.HasHandIkTargets();
                        if (!ownSeat)
                        {
                            kv.Key.SetHandIkEnabled(kv.Key.handTargetL != null && p.OwnLeft != null, kv.Key.handTargetR != null && p.OwnRight != null);
                        }
                    }
                }
                if (!usable || !p.Is(HasGun))
                {
                    if (p.Model != null)
                    {
                        // (No pose told any more, or he is down: the gun is the soldier's own again, and his left hand's hold.)
                        GiveBack(p);
                        if (kv.Key != null && p.OwnLeft != null && kv.Key.handTargetL == p.TargetL)
                        {
                            kv.Key.handTargetL = p.OwnLeft;
                        }
                        if (kv.Key != null && p.OwnRight != null && kv.Key.handTargetR == p.TargetR)
                        {
                            kv.Key.handTargetR = p.OwnRight;
                        }
                        p.Eased = false;
                    }
                    continue;
                }
                if (p.GunPlaced && p.Model != null)
                {
                    p.Model.SetPositionAndRotation(p.ModelPosition, p.ModelRotation);
                }
                else if (p.Model != null)
                {
                    GiveBack(p); // (found but not placed this frame (no hand bone): left where it was moved, it hung off the hand; avatar scout)
                }
            }
        }

        private static void ShowMagazinePart(Pose p)
        {
            if (p.MagazinePartHidden && p.MagazinePart != null)
            {
                SetPartDrawn(p.MagazinePart, true);
            }
            p.MagazinePartHidden = false;
        }

        private static void SetPartDrawn(Transform part, bool drawn)
        {
            foreach (MeshRenderer r in part.GetComponentsInChildren<MeshRenderer>(true))
            {
                r.forceRenderingOff = !drawn;
            }
        }

        /// <summary>
        /// His old magazine palmed beside the fresh one (<see cref="Palmed"/>): a copy of his gun's magazine, beside the one in his hand on the
        /// side of his fingers, or at the hand alone while the fresh one waits at its latch. None for a gun with no magazine part by name.
        /// </summary>
        private static void PlacePalmed(NetGame.Remote remote, Pose p, Weapon held)
        {
            bool show = p.Is(Palmed) && held != null && remote.Actor != null && !remote.Actor.dead && Usable(remote, out Actor _, out Pose _);
            if (p.PalmedBox != null && !ReferenceEquals(p.PalmedOf, held))
            {
                Object.Destroy(p.PalmedBox); // (another gun in his hands since)
                p.PalmedBox = null;
                p.PalmedOf = null; // (made again when he holds that gun once more: it was never shown again for it; wave 46)
            }
            if (show && p.PalmedBox == null && !ReferenceEquals(p.PalmedOf, held))
            {
                p.PalmedOf = held; // (tried once a gun: a gun with no magazine part makes none, every frame)
                p.PalmedBox = MagazineCopy(held, out p.PalmedMiddle, out Transform _);
                p.PalmedWidth = 0.03f;
                if (p.PalmedBox != null)
                {
                    // Its width across the hand, measured as made (at the origin, unturned): the copy is turned with the hand as the held one is.
                    Bounds b = new Bounds();
                    bool any = false;
                    foreach (Renderer r in p.PalmedBox.GetComponentsInChildren<Renderer>())
                    {
                        if (!any)
                        {
                            b = r.bounds;
                            any = true;
                        }
                        else
                        {
                            b.Encapsulate(r.bounds);
                        }
                    }
                    if (any)
                    {
                        p.PalmedWidth = Mathf.Clamp(b.size.x, 0.02f, 0.05f);
                    }
                }
            }
            if (p.PalmedBox == null)
            {
                return;
            }
            if (p.PalmedBox.activeSelf != show)
            {
                p.PalmedBox.SetActive(show);
            }
            if (!show)
            {
                return;
            }
            bool left = !p.Is(GunInLeft);
            Quaternion turn = left ? p.LeftRotNow : p.RightRotNow;
            Vector3 at = remote.Actor.Position() + (left ? p.LeftNow : p.RightNow);
            if (p.Is(Magazine))
            {
                // Beside the held one, toward the fingers (the hand's own side: the left hand's mirrored), at its depth (the hand's own
                // pose puts it 2.5 cm lower along the magazine's way in, which the copy does not know).
                at += turn * new Vector3((left ? 1f : -1f) * (p.PalmedWidth + 0.004f), 0f, 0f);
            }
            p.PalmedBox.transform.SetPositionAndRotation(at - turn * p.PalmedMiddle, turn);
        }

        /// <summary>
        /// A copy of the magazine of <paramref name="w"/>'s model (the largest part named as a magazine, with its rounds), without its
        /// scripts and colliders, for a VR player's free hand while he reloads; <paramref name="middle"/>: its middle in its own frame.
        /// Null when the model has none by name (the plain box is shown then).
        /// </summary>
        private static GameObject MagazineCopy(Weapon w, out Vector3 middle, out Transform part)
        {
            middle = Vector3.zero;
            part = null;
            Transform model = w != null ? w.thirdPersonTransform : null;
            if (model == null)
            {
                return null;
            }
            GameObject copy = null;
            try
            {
                Transform best = null;
                float bestSize = 0f;
                foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                {
                    if (t == model || !Weapons.WeaponAnalyzer.NamedAsAmmunition(t.name))
                    {
                        continue;
                    }
                    float size = 0f;
                    // (Plain meshes only: a skinned part's copy still follows the gun's own bones, and showed in the gun, not the hand.)
                    foreach (MeshRenderer r in t.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        size = Mathf.Max(size, r.bounds.size.magnitude);
                    }
                    if (size > bestSize && size < 0.6f)
                    {
                        bestSize = size;
                        best = t;
                    }
                }
                if (best == null)
                {
                    return null;
                }
                Vector3 scale = best.lossyScale;
                copy = Object.Instantiate(best.gameObject);
                copy.name = "RavenfieldVR Net Magazine";
                copy.SetActive(true);
                foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    Object.Destroy(script);
                }
                foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
                {
                    Object.Destroy(collider);
                }
                foreach (SkinnedMeshRenderer skinned in copy.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    skinned.enabled = false;
                }
                Transform ct = copy.transform;
                ct.SetParent(null, false);
                ct.localScale = scale;
                ct.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var box = new Bounds();
                bool any = false;
                foreach (MeshRenderer r in copy.GetComponentsInChildren<MeshRenderer>(true))
                {
                    r.enabled = true;
                    r.forceRenderingOff = false;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (!any)
                    {
                        box = r.bounds;
                        any = true;
                    }
                    else
                    {
                        box.Encapsulate(r.bounds);
                    }
                }
                if (!any)
                {
                    Object.Destroy(copy);
                    return null;
                }
                middle = box.center; // (the copy at the origin, unturned: its middle in its own frame)
                part = best; // (only for a made copy: set before, a failed one hid the gun's own magazine; net scout)
                return copy;
            }
            catch (System.Exception e)
            {
                Log.WarnOnce("net-magcopy", "Multiplayer: a player's magazine could not be copied: " + e.Message);
                if (copy != null)
                {
                    Object.Destroy(copy); // (net scout)
                }
                return null;
            }
        }

        // ---- what he carries, on his soldier -------------------------------------------------------------------------

        /// <summary>One carried weapon shown on a player's soldier: a copy of its model on his back or at his hip.</summary>
        private sealed class Carried
        {
            public Weapon Source;
            public GameObject Copy;
        }

        private static readonly Dictionary<NetGame.Remote, Carried[]> Inventories = new Dictionary<NetGame.Remote, Carried[]>();
        /// <summary>Since when each player's soldier has been alive, as the carried copies saw it (KeepCarried).</summary>
        private static readonly Dictionary<NetGame.Remote, float> AliveSince = new Dictionary<NetGame.Remote, float>();

        /// <summary>The check's: weapons shown on players' soldiers now.</summary>
        internal static int CarriedShown
        {
            get
            {
                int n = 0;
                foreach (Carried[] slots in Inventories.Values)
                {
                    foreach (Carried c in slots)
                    {
                        n += c != null && c.Copy != null && c.Copy.activeSelf ? 1 : 0;
                    }
                }
                return n;
            }
        }

        /// <summary>
        /// The other player's inventory seen on him (the user, 2026-11-10: "hands (gun hands with then gun models etc and
        /// inventory) should be seen"): the long gun he is not holding lies across his soldier's back, the sidearm he is not
        /// holding sits at the right thigh. Copies of the weapons' own third-person models (no scripts, no colliders), hung on
        /// the chest and the thigh bone. Looked at twice a second from the stand-ins' upkeep.
        /// </summary>
        internal static void KeepCarried(NetGame.Remote r, Actor a, bool alive)
        {
            // (Not in a life's first half second: made on its spawn frame, the copy was hung from the chest bone's pose before the animator
            // had posed him, and kept that offset, tilted or shifted, for the whole life; avatar scout, 2026-12-02.)
            if (!alive)
            {
                AliveSince.Remove(r);
            }
            else if (!AliveSince.TryGetValue(r, out float since))
            {
                AliveSince[r] = Time.unscaledTime;
                return;
            }
            else if (Time.unscaledTime - since < 0.5f)
            {
                return;
            }
            if (!Inventories.TryGetValue(r, out Carried[] slots))
            {
                if (!alive)
                {
                    return;
                }
                slots = new Carried[2];
                Inventories[r] = slots;
            }
            for (int slot = 0; slot < 2; slot++)
            {
                Weapon w = alive && a.weapons != null && slot < a.weapons.Length ? a.weapons[slot] : null;
                bool show = w != null && w != a.activeWeapon && w.thirdPersonTransform != null && !a.fallenOver
                            && !(r.Pose != null && r.Pose.SecondCopy != null && r.Pose.SecondSlot == slot); // (shown in his free hand, not on his hip)
                Carried c = slots[slot];
                if (c != null && (c.Copy == null || c.Source != w))
                {
                    if (c.Copy != null)
                    {
                        Object.Destroy(c.Copy);
                    }
                    slots[slot] = c = null;
                }
                if (show && c == null)
                {
                    GameObject copy = MakeCopy(w, a, slot == 0);
                    if (copy != null)
                    {
                        slots[slot] = c = new Carried { Source = w, Copy = copy };
                    }
                }
                if (c != null && c.Copy.activeSelf != show)
                {
                    c.Copy.SetActive(show);
                }
            }
        }

        private static GameObject MakeCopy(Weapon w, Actor a, bool onBack)
        {
            Animator animator = a.animator;
            Transform bone = animator != null ? animator.GetBoneTransform(onBack ? HumanBodyBones.Chest : HumanBodyBones.RightUpperLeg) : null;
            if (bone == null && animator != null && onBack)
            {
                bone = animator.GetBoneTransform(HumanBodyBones.Spine);
            }
            if (bone == null)
            {
                return null;
            }
            GameObject copy = null;
            try
            {
                Transform model = w.thirdPersonTransform;
                Vector3 size = model.lossyScale;
                copy = Object.Instantiate(model.gameObject);
                copy.name = "RavenfieldVR Net Carried " + (onBack ? "long gun" : "sidearm");
                copy.SetActive(true);
                foreach (MonoBehaviour script in copy.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    Object.Destroy(script);
                }
                foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true))
                {
                    Object.Destroy(collider);
                }
                foreach (ParticleSystem particles in copy.GetComponentsInChildren<ParticleSystem>(true))
                {
                    particles.gameObject.SetActive(false); // (its muzzle flash does not hang on his back)
                }
                Transform t = copy.transform;
                t.SetParent(null, false);
                t.localScale = size;
                t.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                // The model's box in its own frame: its long side is the gun's length. Its own parts only (ModelBox): a laser's beam made a
                // pistol a metre long and the copy, placed by the box's middle, hung half a metre off his thigh or back.
                bool any = RavenfieldVR.Weapons.ModelBox.Of(copy, null, out Bounds box, includeInactive: false, hideStrays: true);
                if (!any)
                {
                    Object.Destroy(copy);
                    return null;
                }
                Vector3 e = box.extents;
                Vector3 along = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
                // (The thinnest of the other two: on a box with equal sides both picked x, and the turn's forward and up were one; review.)
                Vector3 thin = along == Vector3.right ? (e.y <= e.z ? Vector3.up : Vector3.forward)
                    : along == Vector3.up ? (e.x <= e.z ? Vector3.right : Vector3.forward)
                    : (e.x <= e.y ? Vector3.right : Vector3.up);
                // Where it goes on him, in the world now: across the back, leaning to his right shoulder, its thin side against
                // him; or down along the right thigh.
                Vector3 up = a.transform.up, forward = a.transform.forward, right = a.transform.right;
                // (Slung flatter across the back: at 35 degrees off upright a rifle or launcher stood half a metre over his head and read as a gun
                // floating above him; the user, 2026-12-02: "weapons on other players are floating in the air over the character".)
                Vector3 wantAlong = onBack ? (up * 0.62f + right * 0.78f).normalized : -up;
                if (onBack)
                {
                    // (A launcher too long for the back's height lies flatter: from a hand over the chest to 20 cm over his feet.)
                    float span = Vector3.Dot(bone.position - a.transform.position, up) + 0.25f - 0.2f;
                    wantAlong = RavenfieldVR.Weapons.ModelBox.FitUpright(wantAlong, 2f * Mathf.Max(e.x, Mathf.Max(e.y, e.z)), span, right);
                }
                Vector3 wantThin = onBack ? -forward : right;
                Quaternion turn = Quaternion.LookRotation(wantAlong, wantThin) * Quaternion.Inverse(Quaternion.LookRotation(along, thin));
                float halfLength = Mathf.Max(e.x, Mathf.Max(e.y, e.z));
                // Its top end at most a hand over the chest bone (about the shoulder): a long one hangs lower down the back instead.
                float sink = onBack ? Mathf.Clamp(halfLength * wantAlong.y - 0.25f, 0f, 0.45f) : 0f;
                Vector3 place = onBack ? bone.position - forward * (0.13f + Mathf.Min(e.x, Mathf.Min(e.y, e.z))) + up * (0.02f - sink)
                    : bone.position + right * (0.07f + Mathf.Min(e.x, Mathf.Min(e.y, e.z))) - up * 0.14f;
                t.rotation = turn;
                t.position = place - turn * box.center;
                t.SetParent(bone, true);
                return copy;
            }
            catch (System.Exception e)
            {
                Log.WarnOnce("net-carried", "Multiplayer: a carried weapon could not be shown on a player's soldier: " + e.Message);
                if (copy != null)
                {
                    Object.Destroy(copy); // (left at the origin, one more every 0.5 s retry; net scout)
                }
                return null;
            }
        }

        internal static void ForgetCarried(NetGame.Remote r)
        {
            if (Inventories.TryGetValue(r, out Carried[] slots))
            {
                foreach (Carried c in slots)
                {
                    if (c != null && c.Copy != null)
                    {
                        Object.Destroy(c.Copy);
                    }
                }
                Inventories.Remove(r);
            }
        }
    }
}
