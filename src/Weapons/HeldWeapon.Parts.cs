using System.Collections.Generic;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    // HeldWeapon, part: the parts the mod poses on the held gun itself. Weapon overrides, the loaded rocket, a hinge,
    // the shells in the chambers, companions moved with a part, and the magazine put back.
    // The class and the frame's work: HeldWeapon.cs.
    public sealed partial class HeldWeapon
    {
        private void ApplyPartOverrides()
        {
            WeaponRigData d = Rig.Data;
            float fraction = SlideOffset / Mathf.Max(d.SlideTravel.magnitude, 0.005f); // (the floor ReloadInteractions.Travel has: under it a full stroke overshot; parts scout)
            // A charging handle apart from the bolt (a separate part, or one cut out of an AR's receiver) comes back only with
            // the hand: when the bolt locks open on an empty magazine, the handle stays forward (it showed pulled back). A hand-
            // driven action left open part-way (BoltOpen, not locked) keeps its handle with it: the handle snapped home on
            // release while the pump stayed back (2026-10-19, ARS M500: handleTravel 7.5 cm, slideTravel 12.4 cm).
            bool heldOpenByHand = ActiveAmmo != null && ActiveAmmo.BoltOpen && !ActiveAmmo.SlideLocked;
            // (An operating rod, HandleCycles, is no such handle: it stays back with the bolt.)
            // (Springing home it rides with the carrier, as the carrier pushes it: it was home in one frame while the carrier ran 7.5 cm
            // after it; charging-handle scout, 2026-12-04.)
            // (Only a handle the carrier drives: an AR's T, carved or its own, the K13's bar. An HK-style cocking handle has its own spring
            // and snaps home; review.)
            bool carrierDrivesHandle = SlideRidesHandle || d.CarveHandle
                                       || d.SlideMethod != null && (d.SlideMethod.Contains("(AR-pattern") || d.SlideMethod.Contains("comes back whole"));
            float handle = Reload != null && !Reload.IsRacking && !(Reload.IsReturning && carrierDrivesHandle) && !heldOpenByHand && !d.HandleCycles
                           && (Rig.Handle != null || (d.CarveHandle || d.AddedHandle) && d.SlidePath != null) ? 0f : fraction;
            // Locked open with the bolt under the racked handle: the handle home (or where the hand has it), the bolt back.
            bool boltAlone = BoltLockedAlone;
            float slideShare = boltAlone && !Reload.IsRacking ? 0f : fraction;
            // The knob or the T worked from home while the bolt or carrier stays on its catch until it is let go (from its first
            // frame: the offset starts at nothing there, and the carrier was sent home for that frame).
            bool lockRack = Reload != null && Reload.IsRacking && Reload.RackFromLock && (KnobLockedAlone || HandleLockedAlone);
            if (lockRack)
            {
                slideShare = 1f;
            }
            if (SlideOffset > 0.0005f || lockRack)
            {
                // A slide under the handle (the K13's carrier under its whole charging handle) rides on it: its own offset is
                // what it has beyond the handle's, or the two strokes added up.
                Vector3 onHandle = SlideRidesHandle ? d.HandleTravel * Mathf.Clamp01(handle) : Vector3.zero;
                if (d.LeverTurns)
                {
                    // A lever turns about its pin by the stroke's share; what rides with it (its bolt) goes straight back.
                    TurnLever(d, Mathf.Clamp01(slideShare));
                    MoveCompanions(-d.AimAxis * Mathf.Min(d.SlideTravel.magnitude, 0.07f) * slideShare);
                }
                else
                {
                    MovePart(Rig.Slide, d.SlideRestLocal, d.SlideTravel * slideShare - onHandle);
                    MoveCompanions(d.SlideTravel * slideShare);
                }
                // A handle on the slide (the K13 S's T '416F ZG' under its bolt) rides on it: its own offset is what it has beyond the
                // slide's, as a slide under its handle above, or the two strokes added up and the T went back twice as far (gun pass 2).
                // Only for a stroke the same way: a bolt-action handle that lifts keeps its own.
                bool handleRidesSlide = Rig.Handle != null && Rig.Slide != null && Rig.Handle != Rig.Slide && Rig.Handle.IsChildOf(Rig.Slide) && !d.LeverTurns
                                        && d.SlideTravel.sqrMagnitude > 1e-6f && d.HandleTravel.sqrMagnitude > 1e-6f
                                        && Vector3.Dot(d.HandleTravel.normalized, d.SlideTravel.normalized) > 0.8f;
                // (Only while the hand drives the T: at rest, and on a shot, it rides its slide as before; review 1.20.9.)
                Vector3 onSlide = handleRidesSlide && handle > 0f ? d.SlideTravel * slideShare : Vector3.zero;
                MovePart(Rig.Handle, d.HandleRestLocal, d.HandleTravel * Mathf.Clamp01(handle) - onSlide);
                MoveHandleCompanions(d.HandleTravel * Mathf.Clamp01(handle));
                _slideMoved = true;
            }
            else
            {
                if (_slideMoved || d.SlideRestsBackInAnimation)
                {
                    // (Every frame where the gun's idle animation holds it back: the ARS MP9's bolt stayed 44 mm back after the
                    // slide release, the animation's pose again once it was let go; the user's "pulling back doesnt even work",
                    // 2026-11-14.)
                    // Home once when the offset drops to nothing in one step (a bolt let go near the front, a sub weapon
                    // switched mid-slam): the slide kept its last drawn place, up to 1.5 cm back. Only once: after that the
                    // gun's own animation moves it again (its shots).
                    if (d.LeverTurns)
                    {
                        TurnLever(d, 0f);
                    }
                    else
                    {
                        MovePart(Rig.Slide, d.SlideRestLocal, Vector3.zero);
                    }
                    MoveCompanions(Vector3.zero);
                    _slideMoved = false;
                }
                if (Rig.Handle != null)
                {
                    MovePart(Rig.Handle, d.HandleRestLocal, Vector3.zero);
                    MoveHandleCompanions(Vector3.zero);
                }
            }
            // (Its own statement: hung as an "else if" between the two above, the slide was sent home every frame it was
            // moved, and no slide, bolt or handle could be pulled back by hand: Tasks 254.)
            if (boltAlone)
            {
                // Its place under the handle: back by what the handle is short of its full travel.
                MovePart(Rig.Bolt, d.BoltRestLocal, d.SlideTravel * (1f - Mathf.Clamp01(slideShare)));
                _boltMoved = true;
            }
            else if (_boltMoved)
            {
                MovePart(Rig.Bolt, d.BoltRestLocal, Vector3.zero); // rides on the handle again
                _boltMoved = false;
            }
            _boltPiece?.SetOffset(Rig, d.SlideTravel * ((d.CarveHandle || d.AddedHandle) && d.SlidePath != null ? handle : fraction));
            ApplyBoltTurn(d, slideShare, handle);
            ApplyHinge(d);
            ApplyTrigger(d);
            TickTriggerReset();
            ApplyChamberShells(d);
            ApplyBoltRounds(d);
            ApplyMagazineRounds(d);
            ApplySightParts();

            AmmoState ammo = ActiveAmmo ?? Ammo;
            ApplyBeltParts(ammo);
            Rig.HideSpareParts(); // the flat reload's spare magazines are not drawn while held (WeaponRigData.SparePartPaths)
            // The magazine parts are this gun's own, so they follow the parent's magazine even while a fire-mode variant is
            // active: the variant's state could say the magazine is in while it is still in the hand (task 249).
            if (Rig.MagazineParts.Length > 0 && Ammo != null && Ammo.UsesDetachableMag)
            {
                // While the magazine is out a prop represents it (sliding in or out, in the hand, on the ground).
                // Scaling hides mesh-renderer and skinned magazines alike.
                bool hide = !Ammo.MagInserted || Time.unscaledTime < MagazineShowAfter; // (or a box gliding onto its seat: ShellSlideIn.Glide)
                if (hide)
                {
                    if (!_magHidden)
                    {
                        CutSkinnedMagazine(true); // (before the bones fold: the cut is found with the magazine where it sits)
                    }
                    Vector3 tiny = Vector3.one * 1e-4f;
                    foreach (Transform part in Rig.MagazineParts)
                    {
                        if (part != null && part.localScale != tiny) // a mod may swap or destroy magazine pieces at runtime
                        {
                            part.localScale = tiny;
                        }
                    }
                    _magHidden = true;
                }
                else if (_magHidden)
                {
                    RestoreMagazine();
                }
            }
            if (Rig.Magazine != null && Ammo != null && Ammo.Participates && Ammo.UsesDetachableMag && Ammo.MagInserted && !d.SeatOnHinge
                && VRConfig.ReloadNow == ReloadMode.Manual && ReferenceEquals(ActiveRig, Rig) && !(Weapon != null && Weapon.reloading))
            {
                // The seated magazine sits on its seat on the gun body, where a fresh one slides in. On many models it hangs
                // off the armature, not the gun body, and the flat animation's poses (loaded, empty, slide locked) moved it a
                // few centimetres against the gun: a fresh magazine went in beside the well (an M1911's 4 cm, a P220's 4.4).
                Rig.GunBodyPose.Multiply(d.MagSeat).ApplyTo(Rig.Magazine);
            }
            ShowMagazineLoaded();
            bool rocketLoaded = Rig.Magazine != null && ammo != null && d.Action == ActionType.SingleShot && !ammo.UsesDetachableMag && ammo.MagRounds > 0
                                && VRConfig.ReloadNow == ReloadMode.Manual && ReferenceEquals(ActiveRig, Rig) && !(Weapon != null && Weapon.reloading)
                                && (d.MagSeat.position - d.GripPoint).sqrMagnitude < 1.5f * 1.5f;
            if (rocketLoaded)
            {
                // A launcher loaded by hand shows its rocket on its seat: the game parks a fired one away (the Panzerfaust 3's
                // warhead 30 m off) and only its own reload animation, which a hand-loaded launcher never plays, brings it
                // back; the launcher looked empty once loaded.
                Rig.GunBodyPose.Multiply(d.MagSeat).ApplyTo(Rig.Magazine);
            }
            ShowLoadedRocket(rocketLoaded);
        }

        private sealed class RocketShown
        {
            public readonly HashSet<Renderer> RenderersOn = new HashSet<Renderer>();
            public readonly HashSet<GameObject> ObjectsOn = new HashSet<GameObject>();
            public readonly Dictionary<Transform, Vector3> ScalesRestored = new Dictionary<Transform, Vector3>();
        }

        /// <summary>
        /// What was switched on per launcher, not per hold: one holstered loaded and drawn again found its rocket already shown,
        /// recorded nothing, and the rocket stayed on it after the shot (the game hides it only once).
        /// </summary>
        private static readonly Dictionary<Weapon, RocketShown> RocketsShown = new Dictionary<Weapon, RocketShown>();
        private static readonly List<Weapon> GoneLaunchers = new List<Weapon>();

        private RocketShown Shown()
        {
            if (ReferenceEquals(Weapon, null))
            {
                return null; // (no weapon to key by: the dictionary threw each frame; parts scout)
            }
            if (RocketsShown.TryGetValue(Weapon, out RocketShown s))
            {
                return s;
            }
            if (RocketsShown.Count >= 16)
            {
                GoneLaunchers.Clear();
                foreach (Weapon w in RocketsShown.Keys)
                {
                    if (w == null)
                    {
                        GoneLaunchers.Add(w);
                    }
                }
                foreach (Weapon w in GoneLaunchers)
                {
                    RocketsShown.Remove(w);
                }
                GoneLaunchers.Clear();
            }
            return RocketsShown[Weapon] = new RocketShown();
        }

        /// <summary>
        /// While a launcher is loaded, its rocket as it shows loaded is drawn: parts the game shrank to nothing get their scale
        /// back, renderers and objects it switched off after the shot are switched on (the Panzerfaust 3's warhead stayed
        /// hidden on a launcher loaded by hand: placing it on its seat was not enough). What this switched on is switched
        /// off again once it is fired, so the game's own hiding is left as it was (it hides nothing a second time).
        /// </summary>
        private void ShowLoadedRocket(bool loaded)
        {
            if (ReferenceEquals(Weapon, null))
            {
                return;
            }
            if (loaded)
            {
                for (int i = 0; i < Rig.MagazineParts.Length && i < Rig.MagazinePartScales.Length; i++)
                {
                    Transform p = Rig.MagazineParts[i];
                    // (Shrunk against its own scale: the game leaves some at 3%, which a fixed 0.1% took for drawn, and the tube looked empty loaded.)
                    if (p == null || Rig.MagazineHideOnly.Contains(p) || p.localScale.sqrMagnitude > Rig.MagazinePartScales[i].sqrMagnitude * 0.25f
                        || Rig.MagazinePartScales[i].sqrMagnitude < 1e-6f)
                    {
                        continue;
                    }
                    RocketShown shown = Shown();
                    if (!shown.ScalesRestored.ContainsKey(p))
                    {
                        shown.ScalesRestored[p] = p.localScale;
                    }
                    p.localScale = Rig.MagazinePartScales[i];
                }
                foreach (Renderer r in Rig.MagShownLoaded)
                {
                    if (r == null)
                    {
                        continue;
                    }
                    if (!r.gameObject.activeSelf)
                    {
                        r.gameObject.SetActive(true);
                        Shown().ObjectsOn.Add(r.gameObject);
                    }
                    if (!r.enabled)
                    {
                        r.enabled = true;
                        Shown().RenderersOn.Add(r);
                    }
                }
                return;
            }
            if (!RocketsShown.TryGetValue(Weapon, out RocketShown was))
            {
                return;
            }
            RocketsShown.Remove(Weapon);
            foreach (Renderer r in was.RenderersOn)
            {
                if (r != null)
                {
                    r.enabled = false;
                }
            }
            foreach (GameObject g in was.ObjectsOn)
            {
                if (g != null)
                {
                    g.SetActive(false);
                }
            }
            foreach (KeyValuePair<Transform, Vector3> kv in was.ScalesRestored)
            {
                if (kv.Key != null)
                {
                    kv.Key.localScale = kv.Value;
                }
            }
        }

        private bool _slideMoved;
        private bool _boltMoved;

        /// <summary>
        /// The action is locked open and the slide part is a handle carrying the bolt: the bolt alone stays back, the handle
        /// is home (an M4's charging handle on an empty magazine).
        /// </summary>
        internal bool BoltLockedAlone => Rig.Bolt != null && Rig.Slide != null && Reload != null && (ActiveAmmo ?? Ammo) is AmmoState a && a.SlideLocked
                                         && ReferenceEquals(ActiveRig, Rig);

        /// <summary>
        /// Locked open with a made knob (carved out or added) on a moving part that has no bolt of its own: the knob stays forward
        /// (a non-reciprocating handle, as the CZ Bren 2's) while the part, the bolt, waits back on its catch. The grab zone and
        /// the stroke start at the knob then: they sat 11.5 cm back with the bolt, so the knob drawn at home was hardly in reach
        /// and jumped back from the hand on the grab (Bren hunt, 2026-10-19, task 302).
        /// </summary>
        internal bool KnobLockedAlone => Rig.Bolt == null && Rig.Slide != null && (Rig.Data.CarveHandle || Rig.Data.AddedHandle) && Reload != null
                                         && (ActiveAmmo ?? Ammo) is AmmoState a && a.SlideLocked && ReferenceEquals(ActiveRig, Rig);

        /// <summary>The slide hangs under the handle part (moved with it), so its own offset is taken off the handle's.</summary>
        private bool SlideRidesHandle => Rig.Handle != null && Rig.Slide != null && Rig.Slide != Rig.Handle && Rig.Slide.IsChildOf(Rig.Handle);

        /// <summary>
        /// Locked open with a charging handle of its own (an M4's T): the T is drawn home (ApplyPartOverrides) while the carrier
        /// waits back on its catch, so the grab zone and the stroke start at the T. They started 7.5 cm behind it with the carrier,
        /// so after the last round the T was hardly in reach, the sight switch or the magnifier took the grab, and a rack that did
        /// start drew the T jumping back out of the hand (user, 2026-10-20: "some m4a1 racks got unrackable again"; rack hunt).
        /// </summary>

        internal bool HandleLockedAlone => Rig.Handle != null && !Rig.Data.HandleCycles && !BoltLockedAlone && !KnobLockedAlone && Reload != null
                                           && (ActiveAmmo ?? Ammo) is AmmoState a && a.SlideLocked && ReferenceEquals(ActiveRig, Rig);

        /// <summary>A shot of a gun that fires once a pull, its trigger not yet let forward.</summary>
        private bool _triggerResetDue;

        /// <summary>The trigger let forward after a shot: the sear's small click in the finger, where the gun can fire again.</summary>
        private void TickTriggerReset()
        {
            if (_triggerResetDue && Input.VRInput.GetTrigger(Input.VRInput.GunHand) < 0.45f)
            {
                _triggerResetDue = false;
                _system.Rig.Dominant.Haptic(0.004f, 240f, 0.12f);
            }
        }

        private Quaternion _triggerRest;
        private Vector3 _triggerRestPos;
        private bool _triggerTaken;

        /// <summary>The gun's trigger as far back as the finger has pulled the controller's. Written whole each frame: the fire clip moves some of them too.</summary>
        private void ApplyTrigger(WeaponRigData d)
        {
            Transform t = Rig.Trigger;
            if (t == null)
            {
                return;
            }
            if (!_triggerTaken)
            {
                _triggerRest = t.localRotation;
                _triggerRestPos = t.localPosition;
                _triggerTaken = true;
            }
            float pull = Input.VRInput.GetTrigger(Input.VRInput.GunHand);
            Quaternion turn = Quaternion.identity;
            if (d.TriggerAngle > 0f)
            {
                Vector3 axisWorld = Rig.DirToWorld(d.TriggerAxis);
                turn = Quaternion.AngleAxis(d.TriggerAngle * pull, t.parent != null ? t.parent.InverseTransformDirection(axisWorld) : axisWorld);
            }
            t.localRotation = turn * _triggerRest;
            Vector3 move = Rig.DirToWorld(d.TriggerMove) * pull;
            t.localPosition = _triggerRestPos + (t.parent != null ? t.parent.InverseTransformVector(move) : move);
        }

        /// <summary>Swings the hinged part, and a catch that turns with it, about their own pivots, on the axes the mod's reload opens them.</summary>
        private void ApplyHinge(WeaponRigData d)
        {
            Swing(Rig.Hinge, d.HingeAxis, d.HingeOpenAngle, ref _hingeRestLocal, ref _hingeOverridden);
            SwingAboutPin(d);
            Swing(Rig.HingeCatch, d.HingeCatchAxis, d.HingeCatchAngle, ref _catchRestLocal, ref _catchOverridden);
        }

        private Vector3 _leverRestPos;
        private Vector3 _hingeRestPos;
        private bool _hingePosKept;

        /// <summary>A hinge part whose pin lies apart from its origin (a cylinder on its crane): its place turned about the pin as Swing turns
        /// it, so it swings out instead of spinning in place.</summary>
        private void SwingAboutPin(WeaponRigData d)
        {
            Transform part = Rig.Hinge;
            if (part == null || !d.HingePinApart)
            {
                return;
            }
            if (HingeOpenness <= 0.001f || !_hingeOverridden)
            {
                if (_hingePosKept)
                {
                    part.localPosition = _hingeRestPos;
                    _hingePosKept = false;
                }
                return;
            }
            if (!_hingePosKept)
            {
                _hingeRestPos = part.localPosition;
                _hingePosKept = true;
            }
            Transform parent = part.parent;
            Vector3 restWorld = parent != null ? parent.TransformPoint(_hingeRestPos) : _hingeRestPos;
            Vector3 pinWorld = Rig.ToWorld(d.HingePivot);
            Quaternion turn = Quaternion.AngleAxis(d.HingeOpenAngle * HingeOpenness, Rig.DirToWorld(d.HingeAxis));
            Vector3 world = pinWorld + turn * (restWorld - pinWorld);
            part.localPosition = parent != null ? parent.InverseTransformPoint(world) : world;
        }

        private Quaternion _leverRest;
        private bool _leverOverridden;

        /// <summary>The lever turned by <paramref name="share"/> of its angle about its pin (its own origin, as a hinge turns).</summary>
        private void TurnLever(WeaponRigData d, float share)
        {
            Transform part = Rig.Slide;
            if (part == null)
            {
                return;
            }
            if (share <= 0.001f)
            {
                if (_leverOverridden)
                {
                    part.localRotation = _leverRest;
                    if (d.LeverPinApart)
                    {
                        part.localPosition = _leverRestPos;
                    }
                    _leverOverridden = false;
                }
                return;
            }
            if (!_leverOverridden)
            {
                _leverRest = part.localRotation;
                _leverRestPos = part.localPosition;
                _leverOverridden = true;
            }
            Vector3 axisWorld = Rig.DirToWorld(d.LeverAxis);
            Vector3 axisLocal = part.parent != null ? part.parent.InverseTransformDirection(axisWorld) : axisWorld;
            part.localRotation = Quaternion.AngleAxis(d.LeverAngle * share, axisLocal) * _leverRest;
            if (d.LeverPinApart)
            {
                // Its place turned about the pin with it (as a crane's, SwingAboutPin).
                Transform parent = part.parent;
                Vector3 restWorld = parent != null ? parent.TransformPoint(_leverRestPos) : _leverRestPos;
                Vector3 pinWorld = Rig.ToWorld(d.LeverPivot);
                Vector3 world = pinWorld + Quaternion.AngleAxis(d.LeverAngle * share, axisWorld) * (restWorld - pinWorld);
                part.localPosition = parent != null ? parent.InverseTransformPoint(world) : world;
            }
        }

        private void Swing(Transform part, Vector3 axis, float angle, ref Quaternion rest, ref bool overridden)
        {
            if (part == null)
            {
                return;
            }
            if (HingeOpenness <= 0.001f)
            {
                if (overridden)
                {
                    part.localRotation = rest;
                    overridden = false;
                }
                return;
            }
            if (!overridden)
            {
                rest = part.localRotation;
                overridden = true;
            }
            Vector3 axisWorld = Rig.DirToWorld(axis);
            Vector3 axisLocal = part.parent != null ? part.parent.InverseTransformDirection(axisWorld) : axisWorld;
            part.localRotation = Quaternion.AngleAxis(angle * HingeOpenness, axisLocal) * rest;
        }

        /// <summary>
        /// A break action's chamber shells: drawn where a chamber holds a shell, hidden where it is empty, and carried with the
        /// barrels as they open. The DOUBLE-BARREL's hang from the gun's root: they were always drawn, and stayed in the air
        /// where the shut chambers were when the barrels swung down (user, 2026-10-22). Left to the flat reload outside manual
        /// reloading.
        /// </summary>
        private void ApplyChamberShells(WeaponRigData d)
        {
            Transform[] shells = Rig.ChamberShells;
            if (shells.Length == 0)
            {
                return;
            }
            if (ChamberFull.Length != shells.Length)
            {
                ChamberFull = new bool[shells.Length];
            }
            if (Ammo == null || !Ammo.Participates || VRConfig.ReloadNow != ReloadMode.Manual || Weapon != null && Weapon.reloading)
            {
                RestoreChamberShells();
                return;
            }
            // As many chambers hold a shell as there are live and fired ones in the gun: the ones the reload filled first.
            int want = Mathf.Min(shells.Length, Ammo.MagRounds + Ammo.SpentCases);
            int full = 0;
            foreach (bool f in ChamberFull)
            {
                full += f ? 1 : 0;
            }
            for (int i = 0; i < ChamberFull.Length && full < want; i++)
            {
                if (!ChamberFull[i])
                {
                    ChamberFull[i] = true;
                    full++;
                }
            }
            for (int i = ChamberFull.Length - 1; i >= 0 && full > want; i--)
            {
                if (ChamberFull[i])
                {
                    ChamberFull[i] = false;
                    full--;
                }
            }
            if (!_chambersApplied)
            {
                _chamberLocalPos = new Vector3[shells.Length];
                _chamberLocalRot = new Quaternion[shells.Length];
                for (int i = 0; i < shells.Length; i++)
                {
                    if (shells[i] != null)
                    {
                        _chamberLocalPos[i] = shells[i].localPosition;
                        _chamberLocalRot[i] = shells[i].localRotation;
                    }
                }
                _chambersApplied = true;
            }
            Vector3 tiny = Vector3.one * 1e-4f;
            for (int i = 0; i < shells.Length; i++)
            {
                Transform t = shells[i];
                if (t == null)
                {
                    continue; // a mod may swap or destroy its pieces at runtime
                }
                Vector3 scale = ChamberFull[i] ? Rig.ChamberShellScales[i] : tiny;
                if (t.localScale != scale)
                {
                    t.localScale = scale;
                }
                if (ChamberFull[i] && Rig.Hinge != null && !t.IsChildOf(Rig.Hinge) && i < d.ChamberShellRest.Count)
                {
                    Rig.GunBodyPose.Multiply(d.HingeRotated(d.ChamberShellRest[i], HingeOpenness)).ApplyTo(t);
                }
            }
        }

        /// <summary>A single round's name (a chamber round modelled on the bolt), as the analyzer's RoundName.</summary>
        private static readonly System.Text.RegularExpressions.Regex BoltRoundName = new System.Text.RegularExpressions.Regex(
            @"\b(bullets?|rounds?|cartridges?|casings?|shells?|ammo)\b|子弹|弹头|弹壳", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // (弹壳 and casing as the analyzer's: the BRN180s' case on the bolt rode back drawn with nothing chambered; gun pass 2)

        private List<Renderer> _boltRounds;
        private bool _boltRoundsHidden;

        /// <summary>
        /// A round modelled on the slide or bolt (the K13's '416F QJ/shell 556 ammo nato'): drawn only while a round is chambered. Always
        /// drawn, it rode back with the bolt locked open on an empty gun and stood behind the fresh magazine, on top of it (the user,
        /// 2026-11-28 and 2026-12-01: "the bullet behind the mag is still occuring", the K13 scope variants when empty).
        /// </summary>
        private void ApplyBoltRounds(WeaponRigData d)
        {
            if (_boltRounds == null)
            {
                _boltRounds = new List<Renderer>();
                foreach (Transform part in new[] { Rig.Slide, Rig.Bolt })
                {
                    if (part == null)
                    {
                        continue;
                    }
                    foreach (Renderer r in part.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && !_boltRounds.Contains(r) && !IsMagazinePart(r.transform) && NamedRound(r.transform, part))
                        {
                            _boltRounds.Add(r);
                        }
                    }
                }
                if (_boltRounds.Count > 0)
                {
                    Log.InfoOnce("boltround:" + d.Key, $"{d.Key}: {_boltRounds.Count} round(s) modelled on its slide or bolt ('{_boltRounds[0].name}'): drawn only while a round is chambered.");
                }
            }
            if (_boltRounds.Count == 0)
            {
                return;
            }
            AmmoState ammo = ActiveAmmo ?? Ammo;
            bool manual = ammo != null && ammo.Participates && VRConfig.ReloadNow == ReloadMode.Manual && (Weapon == null || !Weapon.reloading);
            // Also while the press check shows the round in the chamber (Casings.ShowChamber): with its own round riding back on
            // the carrier there were two (user, 2026-12-03, K13: "a 2nd bullet that spawns inside").
            bool hide = manual && (!ammo.Chambered || ChamberShownByMod) && d.Action != ActionType.BreakOpen;
            if (hide == _boltRoundsHidden)
            {
                return;
            }
            _boltRoundsHidden = hide;
            foreach (Renderer r in _boltRounds)
            {
                if (r != null)
                {
                    r.forceRenderingOff = hide;
                }
            }
        }

        /// <summary>The press check's round is drawn in the chamber by the mod (Casings.ShowChamber): the gun's own round on its
        /// slide or bolt steps aside for it.</summary>
        internal bool ChamberShownByMod;

        private List<Renderer> _magRounds;
        private bool _magRoundsHidden;

        /// <summary>
        /// The rounds a mod models in the gun's seated magazine (the K13's '556 ammo nato' pieces): drawn only while it holds rounds. Always
        /// drawn, an empty magazine still showed its top rounds (the user, 2026-12-01: realism, "the bullet stays in and goes out when fired").
        /// </summary>
        private void ApplyMagazineRounds(WeaponRigData d)
        {
            if (_magRounds == null)
            {
                _magRounds = new List<Renderer>();
                var parts = new List<Transform>(Rig.MagazineParts);
                if (Rig.Magazine != null)
                {
                    parts.Add(Rig.Magazine);
                }
                foreach (Transform part in parts)
                {
                    if (part == null)
                    {
                        continue;
                    }
                    foreach (Renderer r in part.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r != null && !_magRounds.Contains(r) && r.transform != part && NamedRound(r.transform, part))
                        {
                            _magRounds.Add(r);
                        }
                    }
                }
            }
            if (_magRounds.Count == 0 || Ammo == null || !Ammo.UsesDetachableMag)
            {
                return;
            }
            bool manual = Ammo.Participates && VRConfig.ReloadNow == ReloadMode.Manual && (Weapon == null || !Weapon.reloading);
            bool hide = manual && Ammo.MagInserted && Ammo.MagRounds <= 0;
            if (hide == _magRoundsHidden)
            {
                return;
            }
            _magRoundsHidden = hide;
            foreach (Renderer r in _magRounds)
            {
                if (r != null)
                {
                    r.forceRenderingOff = hide;
                }
            }
        }

        /// <summary>Whether this part or one of its parents up to <paramref name="top"/> is named as a single round.</summary>
        private static bool NamedRound(Transform t, Transform top)
        {
            for (Transform p = t; p != null && p != top; p = p.parent)
            {
                if (BoltRoundName.IsMatch(p.name))
                {
                    return true;
                }
            }
            return false;
        }

        private bool IsMagazinePart(Transform t)
        {
            foreach (Transform m in Rig.MagazineParts)
            {
                if (m != null && t.IsChildOf(m))
                {
                    return true;
                }
            }
            return Rig.Magazine != null && t.IsChildOf(Rig.Magazine);
        }

        private void RestoreBoltRounds()
        {
            if (_magRounds != null && _magRoundsHidden)
            {
                foreach (Renderer r in _magRounds)
                {
                    if (r != null)
                    {
                        r.forceRenderingOff = false;
                    }
                }
            }
            _magRoundsHidden = false;
            if (_boltRounds != null && _boltRoundsHidden)
            {
                foreach (Renderer r in _boltRounds)
                {
                    if (r != null)
                    {
                        r.forceRenderingOff = false;
                    }
                }
            }
            _boltRoundsHidden = false;
        }

        /// <summary>The chamber shells back as the gun had them: let go, or reloaded by the flat animation.</summary>
        private void RestoreChamberShells()
        {
            if (!_chambersApplied)
            {
                return;
            }
            Transform[] shells = Rig.ChamberShells;
            for (int i = 0; i < shells.Length; i++)
            {
                if (shells[i] != null)
                {
                    shells[i].localScale = Rig.ChamberShellScales[i];
                    shells[i].localPosition = _chamberLocalPos[i];
                    shells[i].localRotation = _chamberLocalRot[i];
                }
            }
            _chambersApplied = false;
        }

        /// <summary>The slide's companions (a knob beside it in the model) moved by the slide's travel, each from its own rest.</summary>
        private void MoveCompanions(Vector3 travelGun)
        {
            Transform[] parts = Rig.SlideCompanions;
            for (int i = 0; i < parts.Length && i < Rig.Data.SlideCompanionRest.Count; i++)
            {
                MovePart(parts[i], Rig.Data.SlideCompanionRest[i], travelGun);
            }
        }

        /// <summary>The handle's companions (its knob beside it in the model) moved by the handle's travel, each from its own rest.</summary>
        private void MoveHandleCompanions(Vector3 travelGun)
        {
            Transform[] parts = Rig.HandleCompanions;
            for (int i = 0; i < parts.Length && i < Rig.Data.HandleCompanionRest.Count; i++)
            {
                MovePart(parts[i], Rig.Data.HandleCompanionRest[i], travelGun);
            }
        }

        private void MovePart(Transform part, Vector3 restLocal, Vector3 travelGun)
        {
            if (part == null)
            {
                return;
            }
            Vector3 worldTravel = Rig.DirToWorld(travelGun);
            Transform parent = part.parent;
            Vector3 target = restLocal + (parent != null ? parent.InverseTransformVector(worldTravel) : worldTravel);
            if (part.localPosition != target) // a slide or handle at rest holds the same value every frame
            {
                part.localPosition = target;
            }
        }

        /// <summary>One piece of the magazine as it is drawn sitting full in the gun's loaded pose (<see cref="ShowMagazineLoaded"/>).</summary>
        private struct LoadedPiece
        {
            public Transform T;
            public Vector3 Position, Scale;
            public Quaternion Rotation;
            public bool Active;
        }

        private LoadedPiece[] _magLoaded;
        private Renderer[] _magLoadedRenderers;
        private bool[] _magLoadedEnabled;

        /// <summary>
        /// A magazine with rounds in a gun its animator holds in the empty pose: its pieces drawn as they are with it full in the
        /// loaded pose. Many mods' empty pose hides the magazine's rounds (and the bolt back is the same pose), so a full magazine
        /// pushed gently into a gun locked open on empty showed empty until the bolt went forward (a see-through magazine's rounds,
        /// the BRN180 EO's; user, 2026-11-03: "the full mag glitches, becomes empty and then full again when inside the gun").
        /// The pieces under the magazine's parts are taken once while it sits full in the loaded rest pose, and laid over the
        /// animator's pose only while the empty pose is drawn with rounds in (the bolt, another part, stays back).
        /// </summary>
        private void ShowMagazineLoaded()
        {
            AmmoState ammo = Ammo;
            Weapon w = Weapon;
            if (Rig.MagazineParts.Length == 0 || ammo == null || !ammo.Participates || !ammo.UsesDetachableMag || !ammo.MagInserted
                || w == null || w.reloading || !ReferenceEquals(ActiveRig, Rig) || !w.HasActiveAnimator() || w.animator.layerCount == 0)
            {
                return;
            }
            Animator a = w.animator;
            int now = a.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (_magLoaded == null)
            {
                if (_loadedRestState != 0 && now == _loadedRestState && now != _emptyState && !a.IsInTransition(0) && !ammo.SlideLocked
                    && ammo.MagRounds >= Mathf.Max(1, ammo.Capacity - 1) && Time.unscaledTime - _lastShotAt > 0.6f && SettledLoaded)
                {
                    TakeMagazineLoaded();
                }
                return;
            }
            if (_emptyState == 0 || now != _emptyState || ammo.MagRounds <= 0)
            {
                return;
            }
            foreach (LoadedPiece p in _magLoaded)
            {
                if (p.T == null)
                {
                    continue;
                }
                if (p.T.gameObject.activeSelf != p.Active)
                {
                    p.T.gameObject.SetActive(p.Active);
                }
                p.T.localPosition = p.Position;
                p.T.localRotation = p.Rotation;
                p.T.localScale = p.Scale;
            }
            for (int i = 0; i < _magLoadedRenderers.Length; i++)
            {
                Renderer r = _magLoadedRenderers[i];
                if (r != null && r.enabled != _magLoadedEnabled[i])
                {
                    r.enabled = _magLoadedEnabled[i];
                }
            }
            if (!_magLoadedSaid)
            {
                // (Once a draw: built every frame for as long as the gun stays in its empty pose, the key and the line were garbage each frame
                // before InfoOnce threw them away; per-frame scout, 2026-11-08.)
                _magLoadedSaid = true;
                Log.InfoOnce("magloaded:" + Rig.Data.Key, $"{Rig.Data.Key}: a magazine with rounds in a gun in its empty pose: drawn as it sits full ({_magLoaded.Length} piece(s)).");
            }
        }

        private bool _magLoadedSaid;

        /// <summary>The magazine's pieces (under its parts, not the parts themselves: those the seat and the reload place) as drawn now.</summary>
        private void TakeMagazineLoaded()
        {
            var pieces = new List<LoadedPiece>();
            var renderers = new List<Renderer>();
            foreach (Transform part in Rig.MagazineParts)
            {
                if (part == null)
                {
                    continue;
                }
                foreach (Transform t in part.GetComponentsInChildren<Transform>(true))
                {
                    if (t != part)
                    {
                        pieces.Add(new LoadedPiece { T = t, Position = t.localPosition, Rotation = t.localRotation, Scale = t.localScale, Active = t.gameObject.activeSelf });
                    }
                }
                renderers.AddRange(part.GetComponentsInChildren<Renderer>(true));
            }
            _magLoaded = pieces.ToArray();
            _magLoadedRenderers = renderers.ToArray();
            _magLoadedEnabled = new bool[_magLoadedRenderers.Length];
            for (int i = 0; i < _magLoadedRenderers.Length; i++)
            {
                _magLoadedEnabled[i] = _magLoadedRenderers[i].enabled;
            }
        }

        /// <summary>How far a bolt action's handle is turned up (0 shut, 1 up: ReloadInteractions' lift).</summary>
        internal float BoltTurn;
        private Quaternion _slideTurnRest = Quaternion.identity, _handleTurnRest = Quaternion.identity;
        private bool _turnRestTaken, _boltTurned;

        /// <summary>
        /// A bolt action's bolt and handle turned about the bore by <see cref="BoltTurn"/> (idea 9): put back where they are drawn this
        /// frame, then swung about the bore's axis, so the handle comes up and over as the real one does. Their turn at rest is taken
        /// the first time (as the animation has them), and given back when it is down again.
        /// </summary>
        private void ApplyBoltTurn(WeaponRigData d, float slideShare, float handle)
        {
            if (d.LeverTurns)
            {
                return; // (a lever is turned by TurnLever on the same part: the bolt lift wrote its rotation too; review)
            }
            float angle = Reload != null ? BoltTurn * ReloadInteractions.BoltLiftAngle * Reload.BoltLiftSign : 0f;
            bool turned = Mathf.Abs(angle) > 0.05f;
            if (!turned && !_boltTurned)
            {
                return;
            }
            Transform slide = Rig.Slide, knob = Rig.Handle;
            if (!_turnRestTaken)
            {
                _turnRestTaken = true;
                _slideTurnRest = slide != null ? slide.localRotation : Quaternion.identity;
                _handleTurnRest = knob != null ? knob.localRotation : Quaternion.identity;
            }
            Vector3 pivot = Rig.ToWorld(d.MuzzlePoint), axis = Rig.DirToWorld(d.AimAxis);
            if (slide != null && !(knob != null && slide.IsChildOf(knob) && slide != knob))
            {
                MovePart(slide, d.SlideRestLocal, d.SlideTravel * slideShare);
                slide.localRotation = _slideTurnRest;
                if (turned)
                {
                    slide.RotateAround(pivot, axis, angle);
                }
            }
            if (knob != null && knob != slide && !(slide != null && knob.IsChildOf(slide)))
            {
                MovePart(knob, d.HandleRestLocal, d.HandleTravel * Mathf.Clamp01(handle));
                knob.localRotation = _handleTurnRest;
                if (turned)
                {
                    knob.RotateAround(pivot, axis, angle);
                }
            }
            _boltTurned = turned;
        }

        /// <summary>The release: a bolt left turned up goes back to its turn at rest (only its place was given back; parts scout, 2026-11-26).</summary>
        private void UnturnBolt()
        {
            if (!_turnRestTaken)
            {
                return;
            }
            if (Rig.Slide != null)
            {
                Rig.Slide.localRotation = _slideTurnRest;
            }
            if (Rig.Handle != null)
            {
                Rig.Handle.localRotation = _handleTurnRest;
            }
            _boltTurned = false;
            _turnRestTaken = false;
        }

        /// <summary>The gun's skinned meshes and the copies of them without the magazine, while the magazine is out.</summary>
        private readonly List<(SkinnedMeshRenderer smr, Mesh whole, Mesh cut)> _magCuts = new List<(SkinnedMeshRenderer, Mesh, Mesh)>();
        private bool _magCutsFound;

        /// <summary>Each magazine-out copy of a gun mesh to the gun's own: a magazine copied from the gun takes its triangles there.</summary>
        private static readonly Dictionary<Mesh, Mesh> WholeOfCut = new Dictionary<Mesh, Mesh>();

        /// <summary>The gun's own mesh for one swapped for a magazine-out copy (<see cref="CutSkinnedMagazine"/>), else the mesh itself.</summary>
        internal static Mesh WholeMesh(Mesh m) => m != null && WholeOfCut.TryGetValue(m, out Mesh whole) && whole != null ? whole : m;

        /// <summary>
        /// A skinned magazine is hidden by folding its bones to nothing, and on the ARS guns (MP9, HK416, Glock 19) that left a
        /// magazine drawn in the gun: part of it is weighted to the gun's body bone ('Body 1': 1581 vertices in the seated
        /// magazine's place with it out, the deep check), and vertices weighted partly to a folded bone were pulled half way
        /// into a misshapen block. The user's ARS MP9 (2026-11-14): "the mag will go out but its not the same mag its a thick mag
        /// that becomes visible and invisible again". While it is out the gun's mesh is swapped for a copy without the
        /// triangles that touch a magazine bone or lie wholly in the seated magazine's box (the box as measured, not grown: the
        /// grip's walls round a magazine in the grip stay). Found once per hold, with the magazine seated.
        /// </summary>
        private void CutSkinnedMagazine(bool cut)
        {
            if (!cut)
            {
                foreach ((SkinnedMeshRenderer smr, Mesh whole, Mesh _) in _magCuts)
                {
                    if (smr != null && whole != null)
                    {
                        smr.sharedMesh = whole;
                    }
                }
                return;
            }
            if (!Rig.Data.MagazineIsSkinned || Rig.GunBody == null || Weapon == null)
            {
                return;
            }
            if (!_magCutsFound)
            {
                _magCutsFound = true;
                try
                {
                    FindMagazineCuts();
                }
                catch (System.Exception e)
                {
                    Log.WarnOnce("magcut:" + Rig.Data.Key, $"{Rig.Data.Key}: the skinned magazine could not be cut out of the gun's mesh: {e.Message}");
                }
            }
            foreach ((SkinnedMeshRenderer smr, Mesh _, Mesh cutMesh) in _magCuts)
            {
                if (smr != null && cutMesh != null)
                {
                    smr.sharedMesh = cutMesh;
                }
            }
        }

        private void FindMagazineCuts()
        {
            var magBones = new HashSet<Transform>();
            foreach (Transform part in Rig.MagazineParts)
            {
                if (part != null)
                {
                    foreach (Transform t in part.GetComponentsInChildren<Transform>(true))
                    {
                        magBones.Add(t);
                    }
                }
            }
            RigidPose seat = Rig.GunBodyPose.Multiply(Rig.Data.MagSeat);
            Bounds box = Rig.Data.MagBounds;
            box.Expand(-0.002f); // (a wall touching the magazine's face stays)
            var arms = new HashSet<Renderer>(Rig.ArmRenderers);
            int removed = 0;
            foreach (SkinnedMeshRenderer smr in Weapon.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                Mesh shared = smr.sharedMesh;
                if (arms.Contains(smr) || shared == null || !shared.isReadable || smr.bones == null)
                {
                    continue;
                }
                Transform[] bones = smr.bones;
                var isMag = new bool[bones.Length];
                bool anyMag = false;
                for (int b = 0; b < bones.Length; b++)
                {
                    isMag[b] = bones[b] != null && magBones.Contains(bones[b]);
                    anyMag |= isMag[b];
                }
                if (!anyMag)
                {
                    continue; // (not this mesh's magazine)
                }
                BoneWeight[] w = shared.boneWeights;
                var baked = new Mesh();
                Vector3[] v;
                try
                {
                    smr.BakeMesh(baked);
                    v = baked.vertices;
                }
                finally
                {
                    Object.Destroy(baked);
                }
                if (v.Length != shared.vertexCount || w.Length != v.Length)
                {
                    continue;
                }
                var drop = new bool[v.Length];
                var inBox = new bool[v.Length];
                Vector3 at = smr.transform.position;
                Quaternion rot = smr.transform.rotation;
                for (int i = 0; i < v.Length; i++)
                {
                    BoneWeight bw = w[i];
                    drop[i] = Touches(isMag, bw.boneIndex0, bw.weight0) || Touches(isMag, bw.boneIndex1, bw.weight1)
                              || Touches(isMag, bw.boneIndex2, bw.weight2) || Touches(isMag, bw.boneIndex3, bw.weight3);
                    inBox[i] = Runtime.BoundsMath.Contains(box, seat.InverseTransformPoint(at + rot * v[i]));
                }
                Mesh cutMesh = Object.Instantiate(shared);
                cutMesh.name = shared.name + " (magazine out)";
                int before = 0, after = 0;
                for (int sub = 0; sub < shared.subMeshCount; sub++)
                {
                    int[] tris = shared.GetTriangles(sub);
                    var keep = new List<int>(tris.Length);
                    for (int t = 0; t + 2 < tris.Length; t += 3)
                    {
                        int a = tris[t], b = tris[t + 1], c = tris[t + 2];
                        bool gone = drop[a] || drop[b] || drop[c] || inBox[a] && inBox[b] && inBox[c];
                        if (!gone)
                        {
                            keep.Add(a);
                            keep.Add(b);
                            keep.Add(c);
                        }
                    }
                    before += tris.Length / 3;
                    after += keep.Count / 3;
                    cutMesh.SetTriangles(keep, sub, false);
                }
                if (after == before)
                {
                    Object.Destroy(cutMesh);
                    continue;
                }
                removed += before - after;
                _magCuts.Add((smr, shared, cutMesh));
                WholeOfCut[cutMesh] = shared;
            }
            if (removed > 0)
            {
                Log.InfoOnce("magcut:" + Rig.Data.Key, $"{Rig.Data.Key}: the skinned magazine is cut out of the gun's mesh while it is out ({removed} triangle(s) in {_magCuts.Count} mesh(es)).");
            }
        }

        private static bool Touches(bool[] isMag, int bone, float weight) => weight > 0.01f && bone >= 0 && bone < isMag.Length && isMag[bone];

        /// <summary>The cut meshes back to the gun's own and destroyed (the gun is let go).</summary>
        private void ForgetMagazineCuts()
        {
            CutSkinnedMagazine(false);
            foreach ((SkinnedMeshRenderer _, Mesh _, Mesh cutMesh) in _magCuts)
            {
                if (cutMesh != null)
                {
                    WholeOfCut.Remove(cutMesh);
                    Object.Destroy(cutMesh);
                }
            }
            _magCuts.Clear();
            _magCutsFound = false;
        }

        private void RestoreMagazine()
        {
            CutSkinnedMagazine(false);
            for (int i = 0; i < Rig.MagazineParts.Length; i++)
            {
                if (Rig.MagazineParts[i] != null)
                {
                    Rig.MagazineParts[i].localScale = _magOriginalScales[i];
                }
            }
            _magHidden = false;
        }
    }
}
