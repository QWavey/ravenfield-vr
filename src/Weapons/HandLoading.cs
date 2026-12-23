using System;
using System.Collections.Generic;
using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// Magazines loaded by hand (Weapons/LoadMagazinesByHand: experimental, off by default). As the user put it after trying the first
    /// version (2026-11-03): "when this setting is on everything is normal but I have infinite bullets, so when i dont have any mags left
    /// that are full, I can take infinite empty mags and fill them up with bullets myself". The pouch hands out magazines from the
    /// reserve as without the option (full while it lasts, then what is left), and once the reserve gives none, empty ones, as many as
    /// wanted. Rounds from the pouch are without end: with the gun put away, a squeeze at the pouch takes one of its magazines, and with
    /// a magazine that is not full in the other hand, one round into the hand; a live round held to the magazine's top goes in. A
    /// magazine in a hand that is not the gun's gives its rounds out one by one on that hand's trigger. Cases and rounds lying around
    /// can be picked up with a free hand and are pushed by bullets. (The first version carried three magazines, two empty in the pouch,
    /// and the reserve as loose rounds.)
    /// Not for machine guns' boxes, en-bloc clips or guns loaded through the action (their reload is round by round already),
    /// nor with the assisted reload.
    /// </summary>
    internal static class HandLoading
    {
        /// <summary>How near (m) a held round's middle must come to a magazine's top to go in.</summary>
        private const float LoadReach = 0.045f;

        /// <summary>How near (m) a free hand's grip point must be to a case or round lying around to take it.</summary>
        private const float TakeReach = 0.06f;

        /// <summary>The push (N s) a bullet gives a case or round it passes through: a 12 g case flies off at about 3 m/s.</summary>
        private const float ShotPush = 0.035f;

        internal static bool Enabled => VRConfig.LoadsMagazinesByHand && VRConfig.ReloadNow == ReloadMode.Manual;

        /// <summary>A single round goes into an open chamber by hand (Weapons/ChamberByHand, with manual reloading).</summary>
        internal static bool ChamberEnabled => VRConfig.ChamberByHand != null && VRConfig.ChamberByHand.Value && VRConfig.ReloadNow == ReloadMode.Manual;

        /// <summary>How near (m) a held round's middle must come to the gun's ejection port to go into the open chamber.</summary>
        private const float ChamberReach = 0.06f;

        private static float _chamberSaidAt = -10f;

        /// <summary>A round made for a hand (the reload's single round from the pouch) is that hand's from here: followed, let go, loaded.</summary>
        internal static void HoldRound(VRHand hand, Casings.Case round) => Hold(hand, round);

        /// <summary>Where the drawn gun's chamber is reached from: its ejection port, or where its slide or bolt is taken.</summary>
        private static Vector3 ChamberWorld(HeldWeapon gun)
        {
            if (Casings.TryPort(gun.ActiveWeapon, out Vector3 port))
            {
                return port;
            }
            // (Over the chamber, where its cases leave by: the rack point was a pump's grip on the ARS M500; scout, 2026-12-01.)
            return gun.ActiveRig.ToWorld(Casings.GuessedPort(gun.ActiveRig.Data));
        }

        /// <summary>
        /// A live round of the drawn gun held to its ejection port with the chamber open and empty: it goes in (the user, 2026-11-11:
        /// "make me able to load bullets into chambers of guns"). True when it went in (the round is gone from the hand).
        /// </summary>
        private static bool TryChamber(WeaponSystem sys, VRHand h, Casings.Case c)
        {
            HeldWeapon gun = sys.Held;
            // (Not a break action or a revolver: their rounds go into the barrels or the cylinder from the pouch, and ACTION NOT OPEN was
            // said over an open gun; wave 46.)
            if (!ChamberEnabled || gun == null || !c.Live || c.Key == null || h == sys.Rig.Dominant || gun.ActiveAmmo == null || gun.ActiveRig == null
                || gun.ActiveWeapon == null || gun.ActiveRig.Data.Key != c.Key || gun.ActiveRig.Data.Action == ActionType.BreakOpen)
            {
                return false;
            }
            AmmoState ammo = gun.ActiveAmmo;
            Vector3 port = ChamberWorld(gun);
            float fromPort = Vector3.Distance(Casings.CentreOf(c), port);
            if (AwayFirst.Contains(c))
            {
                if (fromPort > ChamberReach * 1.4f)
                {
                    AwayFirst.Remove(c); // (come into the fingers from the palm at the port: it goes in once drawn back and brought again)
                }
                return false;
            }
            if (fromPort > ChamberReach)
            {
                return false;
            }
            float open = gun.Reload != null ? gun.Reload.OpenFraction : 1f;
            // (Not for a shell on its way into a tube, which TakeLooseShells loads with the action anywhere: OPEN IT was said for it; review last.)
            bool toTube = gun.ActiveRig.Data.Action == ActionType.ShellFed && ammo.TubeRoom > 0 && !(ammo.ChamberOpenEmpty && ammo.ChamberHasRoom);
            if (open > 0.05f && open < 0.8f && !toTube)
            {
                // (An action drawn only part of the way: the round went in where the chamber is not drawn open, and looked lost; it waits
                // for the action to be open all the way. A gun with no moving part of its own reads 0 and loads as before. Wave 46 parked.)
                if (Time.unscaledTime - _chamberSaidAt > 1.5f)
                {
                    _chamberSaidAt = Time.unscaledTime;
                    sys.FlashMessage("OPEN IT"); // (said, as the other refusals are: the bolt looks open; wave 49)
                    h.Haptic(0.08f, 40f, 0.5f);
                }
                return false;
            }
            if (!ammo.ChamberOpenEmpty || !ammo.ChamberHasRoom)
            {
                if (gun.ActiveRig.Data.Action == ActionType.ShellFed && ammo.TubeRoom > 0)
                {
                    return false; // (on its way past the port into the tube, TakeLooseShells: no refusal said for a load that then works; wave 47)
                }
                // At the port and it cannot go in: said why, now and then (a round held to a shut gun did nothing and said nothing).
                if (Time.unscaledTime - _chamberSaidAt > 1.5f)
                {
                    _chamberSaidAt = Time.unscaledTime;
                    sys.FlashMessage(ammo.Chambered ? "CHAMBER NOT EMPTY" : ammo.SpentInChamber ? "CASE IN CHAMBER" : !ammo.ChamberHasRoom ? "NO ROOM" : "ACTION NOT OPEN"); // (a fired case named: "ACTION NOT OPEN" over an open bolt; wave 32)
                    h.Haptic(0.08f, 40f, 0.5f);
                }
                return false;
            }
            if (!ammo.ChamberByHand())
            {
                return false;
            }
            // (A round that came out of no reserve, the pouch's without end when magazines are loaded by hand, is simply in the gun now;
            // one out of the reserve was taken from it when it came into the hand.)
            // Seen going in (RoundPressIn): lined up over the port along the bore, then on forward into the chamber on the bore's line; it
            // vanished from the fingers at the port (the user, 2026-12-05, "like in h3vr"). The gun is loaded at once; the sound with it.
            WeaponRig rig = gun.ActiveRig;
            Vector3 aim = rig.AimWorld.normalized, up = rig.UpWorld;
            RoundPressIn.Size(c, out float radius, out float length);
            Vector3 muzzle = rig.ToWorld(rig.Data.MuzzlePoint);
            Vector3 bore = muzzle + aim * Vector3.Dot(port - muzzle, aim);
            if ((bore - port).sqrMagnitude > 0.06f * 0.06f)
            {
                bore = port; // (a bore line far off the port: an odd analysis; into the port itself then)
            }
            // Where Casings.ShowChamber draws a chambered round (on the bore at the port, at most a centimetre toward it, half its length
            // back): an open action shows the round there once it is in, so it ends where it then lies.
            Vector3 chamber = bore + Vector3.ClampMagnitude(port - bore, 0.01f) - aim * (length * 0.5f);
            VRHand roundHand = h, gunHand = sys.Rig.Dominant;
            Action click = () =>
            {
                if (!ReferenceEquals(sys.Held, gun))
                {
                    return; // (a press cut short by a knockdown or the gun put away: no click on a gun already released; wave 44)
                }
                // (The gun's own shell sound, as its seats play it: the system's generic one was heard here; sound pass, 2026-12-05.)
                if (gun.Sounds != null)
                {
                    gun.Sounds.Play(MechSound.ShellIn, port, 0.6f);
                }
                else
                {
                    sys.Sounds.Play(MechSound.ShellIn, port, 0.6f);
                }
                gun.Nudge(-rig.UpWorld * 0.03f);
                roundHand.Haptic(0.03f, 150f, 0.55f);
                gunHand.Haptic(0.02f, 150f, 0.35f);
            };
            RoundPressIn press = rig.GunBody != null
                ? RoundPressIn.Start(c, rig.GunBody, chamber - aim * (length * 0.45f) + (port - bore) + up * (radius * 0.5f), chamber, aim, up, click, null)
                : null;
            Casings.LoadedAway(c);
            NextIntoFingers(h); // (a palmed one into the fingers, or the hand free)
            if (press == null)
            {
                click();
            }
            Log.InfoOnce("chamber-hand:" + c.Key, $"{c.Key}: a round put into the open chamber by hand ({(ammo.SlideLocked ? "the slide caught back" : "the bolt open")}).");
            return true;
        }

        /// <summary>Whether <paramref name="a"/>'s magazines are loaded by hand: the setting on, a box magazine, not a machine gun's or a clip.</summary>
        internal static bool Applies(AmmoState a) =>
            Enabled && a != null && a.Weapon != null && a.UsesDetachableMag && !a.Rig.IsMachineGun && !a.Rig.EnBloc;

        /// <summary>
        /// The rounds of a magazine from the pouch, loaded by hand: what the reserve gives a fresh one (<paramref name="fresh"/>,
        /// AmmoState.RoundsForFreshMagazine: full while it lasts, as without the option), and none once it gives none: an empty one, to
        /// be filled by hand, as many as wanted. Pure: the offline tests check it.
        /// </summary>
        internal static int PouchMagazineRounds(int fresh) => Mathf.Max(0, fresh);

        /// <summary>
        /// Each frame before the held gun's update: a hand holding a magazine that is not the gun hand gives one round out of its top
        /// on its trigger (a squeeze each).
        /// </summary>
        internal static void Update(WeaponSystem sys)
        {
            // (Knocked over: no round squeezed out of a magazine in the hand lying on the ground; wave 44.)
            // (With only ChamberByHand on, the default, a round in the fingers still palms more lying ones: the magazine part below stays
            // LoadMagazinesByHand's; wave 45.)
            // (Nor dead: the death frame's trigger palmed or loaded a round let go the same frame; wave 46.)
            if (!Enabled && !ChamberEnabled || sys.Rig == null || GameContext.GameMenuOpen || GameManager.IsPaused()
                || GameContext.PlayerActor != null && (GameContext.PlayerActor.dead || GameContext.PlayerActor.fallenOver))
            {
                return;
            }
            foreach (VRHand h in sys.Rig.Hands)
            {
                // Each hand's own trigger: the gun hand's is Fire, the other's Use (VRInput.Slot); read as Fire alone, the off
                // hand's trigger never let a round out.
                DigitalAction trigger = h.Side == VRInput.GunHand ? DigitalAction.Fire : DigitalAction.Use;
                if (h.Held is Casings.Case inFingers && inFingers.Held && inFingers.Live && h.Tracked && !(sys.Held != null && h == sys.Rig.Dominant))
                {
                    // A round in the fingers: the hand's trigger palms one more (PalmMore), as H3VR's hand takes a handful. Only where one
                    // can be taken (the pouch with its magazine in the other hand, a round lying in reach): elsewhere the trigger stays the
                    // game's (its Use, leaving a seat), not eaten for a dull tap (palm review).
                    if (!CanPalmMore(sys, h, inFingers))
                    {
                        continue;
                    }
                    if (trigger == DigitalAction.Use)
                    {
                        VRGameInput.SupportTriggerOwned = true; // (the trigger is the round's here: not the game's Use too)
                        VRGameInput.SupportTriggerLightsOnly = false;
                    }
                    if (!VRGameInput.GunInputBlocked && VRInput.GetPressed(trigger, h.Side))
                    {
                        VRInput.Consume(trigger, h.Side);
                        PalmMore(sys, h, inFingers);
                    }
                    continue;
                }
                if (!Enabled)
                {
                    continue; // (rounds out of a magazine in the hand: loading magazines by hand only)
                }
                if ((sys.Held != null && h == sys.Rig.Dominant) || !h.Tracked || !(h.Held is MagazineProp mag) || mag.Go == null
                    || mag.Kind != PropKind.Magazine
                    // (Not a belt box's or an en-bloc clip's rounds, which loading by hand leaves alone everywhere else: Applies; scout.)
                    || mag.Owner != null && mag.Owner.Rig != null && (mag.Owner.Rig.IsMachineGun || mag.Owner.Rig.EnBloc))
                {
                    continue;
                }
                if (trigger == DigitalAction.Use)
                {
                    // The trigger is the magazine's while it holds one: not the game's Use too (a vehicle beside entered as a round came out).
                    VRGameInput.SupportTriggerOwned = true;
                    VRGameInput.SupportTriggerLightsOnly = false;
                }
                // (Its top is inside the well on the rail: no round out through the gun. Nor with the laser on a panel: the click let one out.)
                // (Nor while the round before still goes in under the lips: its press shares this top; wave 45.)
                if (mag.OnRail || RoundPressIn.Busy(mag.Go.transform) || VRGameInput.GunInputBlocked || !VRInput.GetPressed(trigger, h.Side))
                {
                    continue;
                }
                VRInput.Consume(trigger, h.Side);
                if (mag.Rounds <= 0)
                {
                    h.Haptic(0.05f, 40f, 0.4f); // empty: a dull tap
                    continue;
                }
                mag.Rounds--;
                bool fromPouch = mag.PouchRounds > 0; // (the last in, the first out: a pouch round goes to no reserve at the pouch)
                if (fromPouch)
                {
                    mag.PouchRounds--;
                }
                Transform t = mag.Go.transform;
                Vector3 top = t.TransformPoint(mag.TipLocal), up = t.TransformDirection(mag.InsertDirLocal), front = t.TransformDirection(mag.FrontLocal);
                // Out over the top and forward off the feed lips, as a thumb pushes it; at the hand's own speed besides.
                Casings.RoundOut(mag.Owner != null ? mag.Owner.Rig : null, mag.WeaponKey, fromPouch ? null : mag.Owner, top + up * 0.012f,
                    Quaternion.LookRotation(front, up), h.Velocity + up * 0.7f + front * 0.35f);
                // (The start of its gun's magazine-out sound, as the round leaves the lips: game audio only, GameSounds.)
                float fullness = mag.Owner != null && mag.Owner.Weapon != null && mag.Owner.Capacity > 0 ? (float)mag.Rounds / mag.Owner.Capacity : 0.5f;
                GameSounds.PlayPart(mag.Data, MechSound.MagOut, top, 0f, 0.25f, 0.25f, 1f + 0.3f * fullness);
                h.Haptic(0.015f, 180f, 0.3f);
                if (mag.Rounds == 0)
                {
                    LookAgain(sys, h, mag); // its last round out: drawn as the gun's magazine looks empty
                }
            }
        }

        /// <summary>
        /// A free hand's squeeze at the pouch (no gun in it) with a magazine of a weapon loaded by hand in the other hand, not full:
        /// one round of it into the hand, without end (the reserve is not touched, and the round is no one's: put away unused it goes
        /// to no reserve). True when the squeeze was this (the round taken, or "FULL").
        /// </summary>
        internal static bool RoundFromPouch(WeaponSystem sys, VRHand hand)
        {
            if (!Enabled || hand.Held != null || !hand.GrabPressed)
            {
                return false;
            }
            VRHand other = sys.Rig.Hands[0] == hand ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
            if (!(other.Held is MagazineProp mag) || mag.Kind != PropKind.Magazine || !Applies(mag.Owner) || !sys.Zones.InPouch(hand.Palm.position)
                || sys.Zones.HolsterNearerThanPouch(hand.Palm.position, -1))
            {
                return false;
            }
            AmmoState a = mag.Owner;
            if (mag.Rounds >= a.Capacity)
            {
                sys.FlashMessage("FULL");
                hand.Haptic(0.12f, 35f, 0.6f);
                return true;
            }
            Casings.Case round = Casings.RoundInHand(a.Rig, mag.WeaponKey, null, hand);
            Hold(hand, round);
            LogHeldRound(hand, round);
            _roundSeenCheckAt = _roundSeenChecked ? -1f : Time.unscaledTime + 0.6f;
            sys.Sounds.Play(MechSound.Pouch, hand.Palm.position, 0.4f);
            hand.Haptic(0.02f, 160f, 0.35f);
            return true;
        }

        /// <summary>
        /// A free hand's squeeze at the top of a magazine held in the other hand: its top round off the lips into the fingers, as H3VR takes
        /// one (its trigger only let one fly out over the top; H3VR scout, 2026-12-05). The round is the magazine's: back to its reserve when
        /// put away, no one's when it was pressed in from the pouch. True when the squeeze was this.
        /// </summary>
        internal static bool TopRoundOff(WeaponSystem sys, VRHand hand)
        {
            if (!Enabled || hand.Held != null || !hand.GrabPressed)
            {
                return false;
            }
            VRHand other = sys.Rig.Hands[0] == hand ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
            if (!other.Tracked || !(other.Held is MagazineProp mag) || mag.Go == null || mag.OnRail || mag.Kind != PropKind.Magazine || mag.Rounds <= 0
                || mag.Owner != null && mag.Owner.Rig != null && (mag.Owner.Rig.IsMachineGun || mag.Owner.Rig.EnBloc))
            {
                return false;
            }
            Transform t = mag.Go.transform;
            Vector3 top = t.TransformPoint(mag.TipLocal);
            if (Vector3.Distance(PinchPoint(hand), top) > TopReach || RoundPressIn.Busy(t)) // (the last one still going under the lips: wave 32)
            {
                return false;
            }
            mag.Rounds--;
            bool fromPouch = mag.PouchRounds > 0; // (the last in, the first out, as the trigger lets them out)
            if (fromPouch)
            {
                mag.PouchRounds--;
            }
            WeaponRigData d = mag.Data ?? (mag.Owner != null ? mag.Owner.Rig : null);
            Casings.Case round = Casings.RoundInHand(d, mag.WeaponKey, fromPouch ? null : mag.Owner, hand);
            Hold(hand, round);
            AwayFirst.Add(round); // (it stays out until it has left the lips once: at the top still, it went straight back in)
            float fullness = mag.Owner != null && mag.Owner.Weapon != null && mag.Owner.Capacity > 0 ? (float)mag.Rounds / mag.Owner.Capacity : 0.5f;
            GameSounds.PlayPart(mag.Data, MechSound.MagOut, top, 0f, 0.25f, 0.25f, 1f + 0.3f * fullness);
            hand.Haptic(0.015f, 180f, 0.3f);
            other.Haptic(0.015f, 180f, 0.25f);
            if (mag.Rounds == 0)
            {
                LookAgain(sys, other, mag); // its last round off: drawn as the gun's magazine looks empty
            }
            return true;
        }

        /// <summary>How near (m) the free hand's fingers must be to a held magazine's top to take its top round off.</summary>
        private const float TopReach = 0.05f;

        /// <summary>
        /// Rounds that go in only once they have been away from the lips or the port (<see cref="LoadReach"/> x 1.4, <see cref="ChamberReach"/>
        /// x 1.4): one taken off a magazine's top (at the top still, it went straight back in), and one come into the fingers from the palm
        /// (it would follow the last one in at once: one round a touch, as H3VR's palm gives them).
        /// </summary>
        private static readonly HashSet<Casings.Case> AwayFirst = new HashSet<Casings.Case>();

        /// <summary>
        /// Rounds held in the palm behind the one in the fingers, a handful as H3VR palms them (the user, 2026-12-05: "the real bullets going
        /// in the mag with animation like in h3vr"): taken on that hand's trigger at the pouch or off the ground, and each one loaded brings
        /// the next into the fingers. Per hand; the one in the fingers is the hand's Held.
        /// </summary>
        private static readonly Dictionary<VRHand, List<Casings.Case>> Palms = new Dictionary<VRHand, List<Casings.Case>>();

        /// <summary>At most this many rounds behind the one in the fingers.</summary>
        private const int MaxPalmed = 4;

        /// <summary>How far (m) from the round in the fingers into the hand the palmed ones may lie, side by side.</summary>
        private const float PalmSpan = 0.05f;

        /// <summary>
        /// How many rounds of this <paramref name="radius"/> (m) lie side by side behind the one in the fingers: as many as fit in
        /// <see cref="PalmSpan"/> with 2 mm between them, 1 to <see cref="MaxPalmed"/> (a pistol's or a rifle's 4, a shotgun shell's 2). Pure:
        /// the offline tests check it.
        /// </summary>
        internal static int PalmRoom(float radius) => Mathf.Clamp(Mathf.FloorToInt(PalmSpan / Mathf.Max(0.002f, 2f * radius + 0.002f)), 1, MaxPalmed);

        /// <summary>The hand's palmed rounds, those no longer palmed there left out (let go by the clean-up, gone with their scene).</summary>
        private static List<Casings.Case> PalmOf(VRHand h)
        {
            if (!Palms.TryGetValue(h, out List<Casings.Case> list))
            {
                list = new List<Casings.Case>();
                Palms[h] = list;
            }
            for (int i = list.Count - 1; i >= 0; i--)
            {
                // (A loop, not RemoveAll with a lambda holding the hand: that made a closure each frame a round was held; review 1.20.10.)
                Casings.Case p = list[i];
                if (p == null || p.Go == null || !p.Go.activeSelf || !p.Held || !p.Palmed || !ReferenceEquals(p.Holder, h))
                {
                    list.RemoveAt(i);
                }
            }
            return list;
        }

        /// <summary>The pouch with a magazine of the round's weapon in the other hand, where <see cref="PalmMore"/> takes from it: that magazine, else null.</summary>
        private static MagazineProp PouchFor(WeaponSystem sys, VRHand h, Casings.Case front)
        {
            VRHand other = sys.Rig.Hands[0] == h ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
            return front.Key != null && other.Held is MagazineProp mag && mag.Kind == PropKind.Magazine && mag.WeaponKey == front.Key && Applies(mag.Owner)
                   && sys.Zones.InPouch(h.Palm.position)
                   // (The drawn gun's own empty holster is no nearer place, as the stow has it: the palm at the pouch was refused; wave 46.)
                   && !sys.Zones.HolsterNearerThanPouch(h.Palm.position, sys.Held != null && sys.Held.Weapon != null && sys.Held.Weapon.user != null ? sys.Held.Weapon.user.activeWeaponSlot : -1) ? mag : null;
        }

        /// <summary>Whether the trigger of a hand holding <paramref name="front"/> would palm one more now (<see cref="PalmMore"/>'s places, nothing taken).</summary>
        private static bool CanPalmMore(WeaponSystem sys, VRHand h, Casings.Case front)
        {
            if (front.Key == null)
            {
                return false;
            }
            if (PouchFor(sys, h, front) != null)
            {
                return true; // (also when it is full there: the trigger says so)
            }
            RoundPressIn.Size(front, out float radius, out float _);
            return PalmOf(h).Count < PalmRoom(radius) && Casings.HasLying(PinchPoint(h), TakeReach, front.Key);
        }

        /// <summary>
        /// The trigger of a hand holding a live round: one more of the same into its palm. At the pouch with a magazine of its weapon in
        /// the other hand (as <see cref="RoundFromPouch"/> gives them, without end): as many as the magazine still takes; else a live round
        /// of its weapon lying within the fingers' reach. True when the press was this.
        /// </summary>
        private static bool PalmMore(WeaponSystem sys, VRHand h, Casings.Case front)
        {
            List<Casings.Case> palm = PalmOf(h);
            RoundPressIn.Size(front, out float radius, out float _);
            int room = PalmRoom(radius);
            MagazineProp mag = PouchFor(sys, h, front);
            if (mag != null)
            {
                if (palm.Count >= room || mag.Rounds + 1 + palm.Count >= mag.Owner.Capacity)
                {
                    sys.FlashMessage(palm.Count >= room ? "HAND FULL" : "ENOUGH");
                    h.Haptic(0.12f, 35f, 0.6f);
                    return true;
                }
                Casings.Case more = Casings.RoundInHand(mag.Owner.Rig, mag.WeaponKey, null, h);
                more.Palmed = true;
                palm.Add(more);
                FollowPalm(h, front);
                sys.Sounds.Play(MechSound.Pouch, h.Palm.position, 0.35f);
                h.Haptic(0.02f, 160f, 0.35f);
                return true;
            }
            VRHand otherHand = sys.Rig.Hands[0] == h ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
            if (front.Key != null && otherHand.Held is MagazineProp held && held.Kind == PropKind.Magazine && held.WeaponKey == front.Key && Applies(held.Owner)
                && held.Rounds + 1 + palm.Count >= held.Owner.Capacity)
            {
                // (Its magazine in the other hand takes no more than the hand holds: refused as at the pouch. Taken, the last one stuck in
                // the fingers at the full magazine's lips without a word; wave 32.)
                sys.FlashMessage("ENOUGH");
                h.Haptic(0.12f, 35f, 0.6f);
                return true;
            }
            Casings.Case lying = front.Key != null && palm.Count < room ? Casings.Take(h, PinchPoint(h), TakeReach, front.Key) : null;
            if (lying == null)
            {
                return false;
            }
            lying.Palmed = true;
            palm.Add(lying);
            FollowPalm(h, front);
            TakeSound(sys, lying, h);
            h.Haptic(0.015f, 170f, 0.3f);
            return true;
        }

        /// <summary>A case, round or shell taken up: a shell's own sound, a cartridge's small ring by its size (a 9 mm case sounded like a shotgun's shell).</summary>
        private static void TakeSound(WeaponSystem sys, Casings.Case c, VRHand hand) =>
            sys?.Sounds?.Play(c.Shell ? MechSound.ShellIn : MechSound.Casing, hand.Palm.position, 0.3f, pitch: c.Sound != null ? c.Sound.Ring : 1f);

        /// <summary>
        /// The palmed rounds behind the one in the fingers: each a round's width further into the hand (toward the palm's middle, across
        /// the round), turned as it is, a little back along it, fanned as a handful lies in the fingers.
        /// </summary>
        private static void FollowPalm(VRHand h, Casings.Case front)
        {
            if (!Palms.TryGetValue(h, out List<Casings.Case> palm) || palm.Count == 0 || front.Go == null)
            {
                return;
            }
            Quaternion frontRot = front.Go.transform.rotation;
            Quaternion made = frontRot * Quaternion.Inverse(front.Turn); // (+Z along the round, its bullet forward)
            Vector3 axis = made * Vector3.forward;
            Vector3 pinch = Casings.CentreOf(front);
            Vector3 into = Vector3.ProjectOnPlane(h.PalmCentre - pinch, axis);
            into = into.sqrMagnitude > 1e-6f ? into.normalized : -h.Palm.Up;
            RoundPressIn.Size(front, out float radius, out float _);
            float step = 2f * radius + 0.002f;
            for (int i = 0; i < palm.Count; i++)
            {
                Casings.Case p = palm[i];
                if (p == null || p.Go == null)
                {
                    continue;
                }
                Transform t = p.Go.transform;
                Quaternion r = made * p.Turn;
                Vector3 at = pinch + into * (step * (i + 1)) - axis * (0.004f * (i + 1));
                t.SetPositionAndRotation(at - r * Vector3.Scale(p.Collider.center, t.localScale), r);
            }
        }

        /// <summary>
        /// The round in the fingers gone in: the next palmed one comes into the fingers, to go in once the hand has drawn back from the lips
        /// or the port (<see cref="AwayFirst"/>). None left: the hand is free.
        /// </summary>
        private static void NextIntoFingers(VRHand h)
        {
            List<Casings.Case> palm = PalmOf(h);
            if (palm.Count == 0)
            {
                Free(h);
                return;
            }
            Casings.Case next = palm[0];
            palm.RemoveAt(0);
            next.Palmed = false;
            h.Held = next;
            AwayFirst.Add(next);
            // Slid up from where it lay in the palm, in the hand's frame (the hand moves meanwhile), not snapped a round's width forward (wave 32).
            Transform nt = next.Go.transform;
            Quaternion palmInv = Quaternion.Inverse(h.Palm.rotation);
            Slides[h] = new Slide { Round = next, Pos = palmInv * (nt.position - h.Palm.position), Rot = palmInv * nt.rotation, At = Time.unscaledTime };
            Casings.Follow(next, h);
            SlideUp(h, next);
            FollowPalm(h, next);
        }

        /// <summary>A round come up from the palm into the fingers: where it lay, in the hand's frame, and when (<see cref="SlideUp"/>).</summary>
        private struct Slide
        {
            public Casings.Case Round;
            public Vector3 Pos;
            public Quaternion Rot;
            public float At;
        }

        private static readonly Dictionary<VRHand, Slide> Slides = new Dictionary<VRHand, Slide>();

        /// <summary>How long (s) a round takes to come up from the palm into the fingers.</summary>
        private const float SlideUpTime = 0.08f;

        /// <summary>The round just come into the fingers drawn on its way up from its place in the palm (after Casings.Follow put it in the fingers).</summary>
        private static void SlideUp(VRHand h, Casings.Case c)
        {
            if (!Slides.TryGetValue(h, out Slide s))
            {
                return;
            }
            float t = (Time.unscaledTime - s.At) / SlideUpTime;
            if (!ReferenceEquals(s.Round, c) || t >= 1f || c.Go == null)
            {
                Slides.Remove(h);
                return;
            }
            t = t * t * (3f - 2f * t);
            Transform tr = c.Go.transform;
            Vector3 from = h.Palm.position + h.Palm.rotation * s.Pos;
            Quaternion fromRot = h.Palm.rotation * s.Rot;
            tr.SetPositionAndRotation(Vector3.Lerp(from, tr.position, t), Quaternion.Slerp(fromRot, tr.rotation, t));
        }

        /// <summary>A held or palmed round let go: back into the pouch there (true), else falling with the hand's throw.</summary>
        private static bool LetGoOne(WeaponSystem sys, VRHand h, Casings.Case c, bool atPouch, Vector3 spread)
        {
            AwayFirst.Remove(c); // (let go: taken up again at the lips it goes in as any round; review 1.20.8)
            if (c.Live && atPouch)
            {
                // A live round let go at the pouch goes back into it, as a magazine does (it fell to the ground): to its weapon's
                // reserve if it came out of a magazine, to none if it came from the pouch (those are without end).
                if (c.Owner != null && c.Owner.Weapon != null)
                {
                    c.Owner.ReturnSpareCapped(1);
                }
                else if (c.Owner != null)
                {
                    sys.Drops?.ReturnRoundsToOwnDrop(c.Key, 1); // (its rifle let fall since: to that drop, as a magazine's rounds go)
                }
                Casings.LoadedAway(c);
                return true;
            }
            Casings.LetGo(c, h.ThrowVelocity() + spread, h.AngularVelocity);
            return false;
        }

        /// <summary>Where a free hand's fingers pinch (as a lying case or round is taken).</summary>
        private static Vector3 PinchPoint(VRHand hand) => hand.Palm.position + hand.Palm.rotation * new Vector3(0f, 0.012f, 0.05f);

        /// <summary>The gun last held is put away and still carried: the pouch works for it (<see cref="MagazineFromPouch"/>, the pouch shown).</summary>
        internal static bool CarriedStill(Weapon last) => Enabled && Carried(last);

        /// <summary>The player still has this weapon (put away, not dropped or swapped).</summary>
        internal static bool Carried(Weapon last)
        {
            Actor player = GameContext.PlayerActor;
            return last != null && player != null && player.weapons != null && System.Array.IndexOf(player.weapons, last) >= 0;
        }

        /// <summary>
        /// With the gun put away, a free hand's squeeze at the pouch, the other hand holding no magazine: a magazine of the gun last held
        /// (<paramref name="last"/>, still carried) out of the pouch into the hand, as the drawn gun's reload hands one out
        /// (<see cref="PouchMagazineRounds"/>: from the reserve, or empty), to be loaded there. Only a drawn gun's reload handed them out,
        /// so loading by hand meant drawing the gun for a magazine and putting it away again with it held. True when it was this.
        /// </summary>
        internal static bool MagazineFromPouch(WeaponSystem sys, VRHand hand, Weapon last)
        {
            if (!Enabled || sys.Held != null || hand.Held != null || !hand.GrabPressed || last == null || !GameContext.PlayerOnFoot || !sys.Zones.InPouch(hand.Palm.position)
                || sys.Zones.HolsterNearerThanPouch(hand.Palm.position, -1)) // (the off hip's pistol: a squeeze for it took a magazine)
            {
                return false;
            }
            VRHand other = sys.Rig.Hands[0] == hand ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
            if (other.Held is MagazineProp || !CarriedStill(last))
            {
                return false;
            }
            AmmoState a = sys.StateFor(last, create: false);
            if (!Applies(a))
            {
                return false;
            }
            int rounds = PouchMagazineRounds(a.RoundsForFreshMagazine());
            WeaponRig rig = sys.RigFor(last);
            MagazineProp prop = rig != null ? MagazineProp.Create(rig, PropKind.Magazine, rounds) : null;
            if (prop == null || prop.Go == null)
            {
                prop?.Destroy();
                return true;
            }
            a.TakeSpare(rounds);
            if (rounds <= 0)
            {
                sys.FlashMessage("EMPTY MAG"); // (the reserve is out: to be filled by hand, not a fault of the pouch)
            }
            prop.Owner = a;
            prop.Attach(hand);
            prop.FollowHand();
            sys.Sounds.Play(MechSound.Pouch, hand.Palm.position, 0.6f);
            hand.Haptic(0.03f, 140f, 0.45f);
            return true;
        }

        /// <summary>A free hand's squeeze that found no magazine or grenade to pick up: a case or round lying within reach of its fingers, taken.</summary>
        internal static bool TakeLying(VRHand hand)
        {
            if (!Enabled && !ChamberEnabled || hand.Held != null)
            {
                return false;
            }
            Casings.Case lying = Casings.Take(hand, PinchPoint(hand), TakeReach);
            if (lying == null)
            {
                return false;
            }
            Hold(hand, lying);
            TakeSound(WeaponSystem.Instance, lying, hand);
            hand.Haptic(0.015f, 170f, 0.3f);
            return true;
        }

        private static void Hold(VRHand hand, Casings.Case c)
        {
            AwayFirst.Remove(c); // (an entry kept from before: a pooled case the clean-up let go held this one back; palm review)
            hand.Held = c;
            hand.Role = HandRole.Magazine; // (a small thing in the fingers: no weapon drawn into this hand meanwhile)
        }

        /// <summary>
        /// Before rendering: a case or round in a hand follows its fingers; let go it flies with the hand's throw; a live round held to
        /// the top of a magazine of its own weapon in the other hand, not full, goes into it.
        /// </summary>
        internal static void BeforeRender(WeaponSystem sys)
        {
            if (sys.Rig == null)
            {
                return;
            }
            foreach (VRHand h in sys.Rig.Hands)
            {
                if (!(h.Held is Casings.Case c))
                {
                    continue;
                }
                if (c.Go == null || !c.Go.activeSelf || !c.Held)
                {
                    // Gone with its scene, or put away: the palmed ones behind it fall from the hand (palm review).
                    LetGoOfPalm(h, h.Velocity);
                    Free(h);
                    continue;
                }
                Casings.Follow(c, h);
                SlideUp(h, c);
                FollowPalm(h, c);
                if (_roundSeenCheckAt >= 0f && Time.unscaledTime >= _roundSeenCheckAt)
                {
                    // Once a session: whether a camera really drew it (the user saw none; the line made at the take could not tell).
                    _roundSeenCheckAt = -1f;
                    _roundSeenChecked = true;
                    Log.Info($"Round in the {h.Side} hand a moment on: {(c.Renderer != null && c.Renderer.isVisible ? "drawn by a camera" : "NOT drawn by any camera")}, "
                             + $"layer {c.Go.layer}, {Vector3.Distance(sys.Rig.Head.position, c.Go.transform.position):0.00} m from the eye.");
                }
                if (!h.GrabHeld || !Enabled && !ChamberEnabled)
                {
                    // (The drawn gun's own holster, empty with the gun in the other hand, left out of the tie-break as the magazine's stow does:
                    // a round let go between the two fell to the ground; review 1.20.10.)
                    int drawnSlot = sys.Held != null && sys.Held.Weapon != null && sys.Held.Weapon.user != null ? sys.Held.Weapon.user.activeWeaponSlot : -1;
                    bool atPouch = sys.Zones.InPouch(h.Palm.position) && !sys.Zones.HolsterNearerThanPouch(h.Palm.position, drawnSlot) && h.BodyGestureVelocity().magnitude < 1.2f; // (the holster's tie-break, as every pouch test; zones scout)
                    bool back = LetGoOne(sys, h, c, atPouch, Vector3.zero);
                    // The palmed ones with it: into the pouch all, or falling from the opened hand a little apart.
                    List<Casings.Case> palm = PalmOf(h);
                    for (int i = 0; i < palm.Count; i++)
                    {
                        back |= LetGoOne(sys, h, palm[i], atPouch, UnityEngine.Random.insideUnitSphere * 0.3f);
                    }
                    palm.Clear();
                    if (back)
                    {
                        sys.Sounds.Play(MechSound.Pouch, h.Palm.position, 0.3f);
                        h.Haptic(0.015f, 150f, 0.25f);
                    }
                    Free(h);
                    continue;
                }
                if (TryChamber(sys, h, c))
                {
                    continue;
                }
                List<Casings.Case> handful = PalmOf(h);
                if (sys.Held != null && sys.Held.Reload != null && sys.Held.Reload.TakeLooseShells(h, c, handful))
                {
                    // (Loose shells at a tube's port or an open barrel: the pouch's shells now, in the hand as those are; wave 46.)
                    AwayFirst.Remove(c);
                    for (int i = 0; i < handful.Count; i++)
                    {
                        AwayFirst.Remove(handful[i]);
                    }
                    handful.Clear();
                    Slides.Remove(h);
                    continue;
                }
                VRHand other = sys.Rig.Hands[0] == h ? sys.Rig.Hands[1] : sys.Rig.Hands[0];
                if (c.Live && c.Key != null && other.Held is MagazineProp mag && mag.Go != null && !mag.OnRail && mag.Kind == PropKind.Magazine
                    && mag.WeaponKey == c.Key && Applies(mag.Owner) && mag.Rounds < mag.Owner.Capacity) // (Applies: the setting on, not a machine gun's box or a clip; with ChamberByHand alone a round went into the magazine too; not on the rail, its top in the well, as a round is let out only off it)
                {
                    Vector3 top = mag.Go.transform.TransformPoint(mag.TipLocal);
                    float fromTop = Vector3.Distance(Casings.CentreOf(c), top);
                    if (AwayFirst.Contains(c))
                    {
                        if (fromTop > LoadReach * 1.4f)
                        {
                            AwayFirst.Remove(c); // (away from the lips: it may go in now)
                        }
                    }
                    else if (fromTop < LoadReach && !RoundPressIn.Busy(mag.Go.transform)) // (the one before still going under the lips: this one waits)
                    {
                        mag.Rounds++;
                        if (c.Owner == null)
                        {
                            mag.PouchRounds++;
                        }
                        // Seen going in, as in H3VR: the round lines up across the feed lips, clicks under them and is pressed down into
                        // the magazine (RoundPressIn); it vanished from the fingers 4.5 cm off it (the user, 2026-12-05). The count is
                        // the magazine's at once, the click and the first round's new look come as it goes under the lips.
                        Transform frame = mag.Go.transform;
                        Vector3 up = frame.TransformDirection(mag.InsertDirLocal).normalized;
                        Vector3 front = Vector3.ProjectOnPlane(frame.TransformDirection(mag.FrontLocal), up).normalized;
                        RoundPressIn.Size(c, out float radius, out float length);
                        MagazineProp into = mag;
                        VRHand roundHand = h, magHand = other;
                        float pitch = 0.95f + 0.35f * mag.Rounds / mag.Owner.Capacity;
                        bool first = mag.Rounds == 1;
                        Action click = () =>
                        {
                            // Clicked in a little higher with each round, as the spring under them is pressed down (idea 7: counted by ear):
                            // the end of the gun's own magazine-in sound, the latch's click, game audio only.
                            Vector3 at = into.Go != null ? into.Go.transform.TransformPoint(into.TipLocal) : top;
                            Net.NetAvatar.OnMechSound(MechSound.MagIn, at, 0.3f); // (told to the other PCs: the press-in clicks were silent there; wave 48)
                            GameSounds.PlayPart(into.Data, MechSound.MagIn, at, 0.6f, 0.4f, 0.3f, pitch);
                            roundHand.Haptic(0.02f, 160f, 0.45f);
                            magHand.Haptic(0.02f, 160f, 0.45f);
                        };
                        Action done = () =>
                        {
                            if (first && into.Go != null && into.Rounds > 0)
                            {
                                LookAgain(sys, magHand, into);
                            }
                        };
                        RoundPressIn press = RoundPressIn.Start(c, frame, top + up * (radius + 0.0015f), top - up * (radius * 1.8f) - front * (length * 0.12f),
                            front, up, click, done);
                        Casings.LoadedAway(c);
                        NextIntoFingers(h); // (a palmed one into the fingers, or the hand free)
                        if (press == null)
                        {
                            click();
                            done();
                        }
                    }
                }
            }
        }

        /// <summary>
        /// An empty magazine given its first round: drawn as the gun's magazine looks loaded from now on. Made empty, it was a copy of
        /// the gun's magazine as it showed then, and a see-through one (the BRN180 EO's) went on showing no rounds as it was filled.
        /// Its last round let out: drawn as the gun's magazine looks empty (MagazineProp.KeepsEmptyLook), not with the rounds it showed.
        /// The same magazine made again with its rounds, in the same hand, where it was; with no such look kept, it stays as it is.
        /// </summary>
        private static void LookAgain(WeaponSystem sys, VRHand hand, MagazineProp mag)
        {
            bool kept = mag.Rounds > 0 ? MagazineProp.KeepsLoadedLook(mag.WeaponKey) : MagazineProp.KeepsEmptyLook(mag.WeaponKey);
            // (With the gun drawn too, but not on the well's line: the reload has it there. Only with the gun away, one emptied by its
            // trigger with the gun drawn kept its rounds' look; scout, 2026-11-03.)
            if (mag.OnRail || mag.Owner == null || mag.Owner.Weapon == null || !kept || !ReferenceEquals(hand.Held, mag))
            {
                return;
            }
            WeaponRig rig = sys.RigFor(mag.Owner.Weapon);
            if (rig == null || rig.Data.Key != mag.WeaponKey)
            {
                return;
            }
            MagazineProp loaded = MagazineProp.Create(rig, PropKind.Magazine, mag.Rounds);
            if (loaded == null || loaded.Go == null)
            {
                loaded?.Destroy();
                return;
            }
            loaded.Owner = mag.Owner;
            loaded.PouchRounds = mag.PouchRounds; // (and which of them came from the pouch: lost, they went to a reserve; review)
            mag.PouchRounds = 0;
            mag.Rounds = 0; // (its rounds are the new one's)
            mag.Destroy(); // frees the hand
            loaded.Attach(hand);
            loaded.FollowHand();
        }

        private static bool _loggedRound, _roundSeenChecked;
        private static float _roundSeenCheckAt = -1f;

        /// <summary>Once a session: the round made in a hand, where it is drawn and how (the user saw none; Tasks 359).</summary>
        private static void LogHeldRound(VRHand hand, Casings.Case c)
        {
            if (_loggedRound || c == null || c.Go == null)
            {
                return;
            }
            _loggedRound = true;
            Transform head = WeaponSystem.Instance != null && WeaponSystem.Instance.Rig != null ? WeaponSystem.Instance.Rig.Head : null;
            Renderer r = c.Go.GetComponent<Renderer>();
            Log.Info($"Round from the pouch in the {hand.Side} hand: active {c.Go.activeInHierarchy}, renderer {(r != null && r.enabled ? "on" : "OFF")}, "
                     + $"layer {c.Go.layer}, {(r != null ? r.bounds.size.magnitude * 100f : 0f):0.0} cm across, "
                     + $"{(head != null ? Vector3.Distance(head.position, c.Go.transform.position) : -1f):0.00} m from the eye, glove {(hand.Model != null && hand.Model.Suppressed ? "hidden (weapon's arms: held out at the fingertips)" : "shown")}.");
        }

        /// <summary>A dead hand lets go of a round too: held through the death screen it stayed in the next life's fist, and that hand took nothing else.</summary>
        internal static void LetGoOfRound(VRHand h)
        {
            LetGoOfPalm(h, h.Velocity); // (the palmed ones too)
            if (h.Held is Casings.Case c)
            {
                AwayFirst.Remove(c);
                Casings.LetGo(c, h.Velocity, Vector3.zero);
                Free(h);
            }
        }

        /// <summary>The hand's palmed rounds let go, a little apart, at <paramref name="velocity"/>.</summary>
        private static void LetGoOfPalm(VRHand h, Vector3 velocity)
        {
            List<Casings.Case> palm = PalmOf(h);
            for (int i = 0; i < palm.Count; i++)
            {
                AwayFirst.Remove(palm[i]);
                Casings.LetGo(palm[i], velocity + UnityEngine.Random.insideUnitSphere * 0.2f, Vector3.zero);
            }
            palm.Clear();
        }

        private static void Free(VRHand h)
        {
            h.Held = null;
            if (h.Role == HandRole.Magazine)
            {
                h.Role = HandRole.Free;
            }
        }

        private static int _layer = -1, _layerFrame = -1;

        /// <summary>The loose props' layer, looked up once a frame (bullets ask it every step of every flight).</summary>
        private static int PropLayer
        {
            get
            {
                if (_layerFrame != Time.frameCount)
                {
                    _layerFrame = Time.frameCount;
                    _layer = PropPhysics.Layer;
                }
                return _layer;
            }
        }

        /// <summary>
        /// A bullet's step through the world (Projectile.ProjectileRaycast): a case or round lying on the props' layer (which bullets
        /// otherwise pass through) along it, up to what it hits, is pushed along the bullet's line.
        /// </summary>
        internal static void ShotThrough(Ray ray, float distance)
        {
            int layer = PropLayer;
            if (layer < 0 || !(distance > 0f))
            {
                return;
            }
            if (Physics.Raycast(ray, out RaycastHit hit, distance, 1 << layer, QueryTriggerInteraction.Ignore)
                && hit.rigidbody != null && !hit.rigidbody.isKinematic && Casings.IsCase(hit.collider))
            {
                hit.rigidbody.AddForceAtPosition(ray.direction * ShotPush * hit.rigidbody.mass / 0.012f, hit.point, ForceMode.Impulse); // (the push a 12 g case took: about 3 m/s whatever its cartridge)
            }
        }
    }

    /// <summary>Bullets push the cases and rounds lying around (magazines loaded by hand: <see cref="HandLoading.ShotThrough"/>).</summary>
    [HarmonyPatch(typeof(Projectile), nameof(Projectile.ProjectileRaycast))]
    internal static class LooseRoundsShotPatch
    {
        private static void Postfix(Ray ray, float distance, bool __result, ref RaycastHit hitInfo)
        {
            if (HandLoading.Enabled)
            {
                HandLoading.ShotThrough(ray, __result ? hitInfo.distance : distance);
            }
        }
    }
}
