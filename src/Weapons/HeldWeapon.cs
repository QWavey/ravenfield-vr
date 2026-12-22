using System.Collections.Generic;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// The weapon currently in the dominant hand. Keeps the game's animated weapon object but re-anchors it
    /// every frame (after animation) so its gun body sits in the hand; adds two-handed steering, recoil,
    /// sight-to-eye aiming, arm-mesh hiding and the slide / magazine visual overrides used by reloading.
    /// </summary>
    public sealed partial class HeldWeapon
    {
        public readonly Weapon Weapon;
        public readonly WeaponRig Rig;
        public readonly AmmoState Ammo;
        private readonly WeaponSystem _system;
        public readonly ReloadInteractions Reload;
        private VRScope _scope;
        /// <summary>The sight mode <see cref="_scope"/> was built for.</summary>
        private int _scopeMode;

        /// <summary>Autotest: the weapon has a lens of the mod's (a second camera when aimed through).</summary>
        internal bool HasLensScope => _scope != null;
        /// <summary>Lenses for the magnified sight modes (a flip-in magnifier), by mode; shown while that mode is selected.</summary>
        private readonly VRScope[] _modeScopes;
        private readonly AmmoCounter _counter;
        /// <summary>The flip-in magnifier, switched by the free hand's grip and slide rather than the Magnifier button.</summary>
        private readonly MagnifierFlip _magnifierFlip;

        /// <summary>The weapon's own sounds for manual actions (procedural fallback).</summary>
        public readonly WeaponSoundPlayer Sounds;

        // Two-handed grip.
        public bool TwoHanded { get; private set; }
        private float _twoHandBlend;

        // Recoil spring (gun-frame offsets).
        private Vector3 _recoilPos, _recoilPosVel;
        private Vector2 _recoilRot, _recoilRotVel;

        // Handling by weapon class: how much harder it kicks in one hand, how far it sags and how slowly it follows
        // the wrist when nothing supports the front.
        private readonly float _oneHandRecoil;
        private readonly float _sagDegrees;
        private readonly float _followRate;
        private Quaternion _carriedRot;
        /// <summary>The frame a snap turn was last carried into what trails the hand.</summary>
        private int _snapCarried = -1;
        private bool _carriedInit;
        /// <summary>How much of the droop and trail applies now (0 supported or shouldered .. 1 held in one hand).</summary>
        private float _sagWeight = -1f;

        /// <summary>
        /// The front of the gun is supported: steering with both hands, or the off hand on the handguard / cupping a
        /// pistol grip even when two-handed steering is switched off.
        /// </summary>
        public bool Supported => TwoHanded || _system.Rig.Off.Role == HandRole.Foregrip;

        /// <summary>The butt of the stock (gun-body space), or null for a gun without a stock behind the grip.</summary>
        private readonly Vector3? _stockButt;

        /// <summary>The butt of the stock (gun-body space), or null for a gun without a stock behind the grip.</summary>
        internal Vector3? StockButt => _stockButt;

        /// <summary>
        /// The stock is set in the shoulder pocket (Boneworks lets the stock bear on the body): the shoulder takes part of the
        /// kick and holds the gun up.
        /// </summary>
        public bool Shouldered
        {
            get
            {
                if (!_stockButt.HasValue || Rig.GunBody == null)
                {
                    return false;
                }
                // In within 12 cm of the pocket, out past 15: a stock held at the edge does not flick in and out. Measured where
                // the player holds the stock (the tracked hands' pose), not where the droop, the weight's lag and the recoil
                // draw it: on the drawn pose the droop this switches lifted or lowered the butt across the pocket's edge, the
                // stock left the shoulder, the droop came back, the butt went back in, and a launcher (its tube's end some
                // 50 cm behind the grip, moved about 7 cm by an 8 degree droop, more than the 3 cm band) rocked in a still
                // hand without being fired (Tasks 203).
                Vector3 butt = _buttFromHandSet ? _buttFromHand : Rig.ToWorld(_stockButt.Value);
                float distance = Vector3.Distance(butt, _system.Zones.DomShoulder);
                _shouldered = distance < (_shouldered ? 0.15f : 0.12f);
                return _shouldered;
            }
        }

        private bool _shouldered;
        /// <summary>The stock's butt where the tracked hands hold it this frame (before droop, weight lag and recoil).</summary>
        private Vector3 _buttFromHand;
        private bool _buttFromHandSet;

        // Visual overrides.
        public float SlideOffset;
        /// <summary>0 closed .. 1 fully open, for break-open barrels, a revolver crane or a feed cover.</summary>
        public float HingeOpenness;
        private Quaternion _hingeRestLocal, _catchRestLocal;
        private bool _hingeOverridden, _catchOverridden;

        /// <summary>
        /// Which of a break action's chambers hold a shell, live or fired (<see cref="WeaponRigData.ChamberShellPaths"/>): its
        /// shell is drawn there. Kept in step with the ammunition (the live shells and the fired ones not yet out); the reload
        /// says which chamber a shell went into.
        /// </summary>
        public bool[] ChamberFull = new bool[0];
        private bool _chambersApplied;
        private Vector3[] _chamberLocalPos;
        private Quaternion[] _chamberLocalRot;
        private Vector3[] _magOriginalScales;
        private bool _magHidden;
        /// <summary>The seated magazine waits until then (unscaled): a box still gliding onto its seat is drawn by its copy.</summary>
        internal float MagazineShowAfter = -1f;
        private BoltPiece _boltPiece;

        /// <summary>
        /// Where the hand takes the slide, bolt or handle (gun-body space): the analysis' rack point, put on the drawn
        /// model's surface once it is measured when that point was only estimated.
        /// </summary>
        public Vector3 RackPointGun { get; private set; }
        private bool _rackSnapped;
        private readonly ArmIK _armIK;
        /// <summary>The weapon's own right / left arm bones as ArmIK resolves them (root, upper, lower, hand); null: no chain.</summary>
        private readonly Transform[] _armRightBones, _armLeftBones;

        /// <summary>
        /// The arm meshes named as ammunition (<see cref="WeaponAnalyzer.NamedAsAmmunition"/>): the reload's fresh magazine on the
        /// flat view's hand. Kept hidden with Weapon's arms, where the arms are otherwise left to the gun's animation: shown by it,
        /// it came with the arm onto the controller beside the magazine the hand takes, or hung where the flat hand reloads.
        /// </summary>
        private readonly Renderer[] _ammoArms = new Renderer[0];

        private static Transform[] ResolveArm(Transform root, ArmChain chain) => chain == null ? null
            : new[] { WeaponRig.Resolve(root, chain.Root), WeaponRig.Resolve(root, chain.Upper), WeaponRig.Resolve(root, chain.Lower), WeaponRig.Resolve(root, chain.Hand) };

        /// <summary>That arm is drawn by ArmIK (the same test as its Arm.Valid: all four bones found).</summary>
        private static bool ArmDrawn(Transform[] bones) => bones != null && bones[0] != null && bones[1] != null && bones[2] != null && bones[3] != null;
        /// <summary>The weapon's own right and left hands (bones still animated under the hidden arm meshes).</summary>
        private readonly ModHand _gripHand, _supportHand;

        public bool Aiming { get; private set; }

        public RigidPose GripWorld { get; private set; }

        /// <summary>
        /// Where the hand puts the gun body this frame, before anything in the world holds it back (a wall, the ground): what a gun
        /// passed to the other hand is held at against it (WeaponSystem), so a gun passed while pressed to a wall does not stay off.
        /// </summary>
        public RigidPose HandGunBody { get; private set; }

        /// <summary>The weapon that currently fires: the parent, or an active under-barrel/sub weapon.</summary>
        public Weapon ActiveWeapon { get; private set; }
        public WeaponRig ActiveRig { get; private set; }
        public AmmoState ActiveAmmo { get; private set; }

        public HeldWeapon(WeaponSystem system, Weapon weapon, WeaponRig rig, AmmoState ammo)
        {
            _system = system;
            Weapon = weapon;
            Rig = rig;
            Ammo = ammo;
            ActiveWeapon = weapon;
            ActiveRig = rig;
            ActiveAmmo = ammo;
            // Each step timed on its own in a profiled run: drawing a weapon took 5-17 ms on average, up to 31 (2026-10-24).
            string part = null;
            void Step(string next)
            {
                if (part != null)
                {
                    Core.PerfProbe.End(part);
                }
                part = next != null && Core.PerfProbe.Part(next) ? next : null;
            }
            try
            {
                Step("draw: sounds, reload");
                Sounds = new WeaponSoundPlayer(rig, system.Sounds);
                Reload = new ReloadInteractions(system, this);
                _magnifierFlip = new MagnifierFlip(system, this);
                _magOriginalScales = rig.MagazinePartScales;
                Step("draw: scope");
                AdoptOwnScopeCamera(weapon, rig);
                if (!VRConfig.VRScopes.Value)
                {
                    VRScope.ReleaseSpares(); // (lenses turned off in the config: the kept textures, up to ~200 MB at 2048, go too; scope scout)
                }
                if (VRConfig.VRScopes.Value && VRScope.Wanted(weapon, rig))
                {
                    // (For the magnified mode when the gun is drawn in another: the lens waits hidden until that mode is taken.)
                    _scopeMode = weapon.GetAimFov() < 40f || !weapon.HasAnyAltSightModes() ? weapon.GetSightModeIndex() : VRScope.MagnifiedMode(weapon);
                    _scope = LensFor(system.Rig, rig, _scopeMode);
                    // (Which guns get it, for a report of a lens over a real scope: the flat game showed its 2D scope picture on these. Built only
                    // the first time: the picture's description walks its images and renderers, on every scoped draw before; lens scout, 2026-11-08.)
                    if (!Log.Logged("mainlens:" + rig.Data.Key))
                    {
                        Log.InfoOnce("mainlens:" + rig.Data.Key, $"{rig.Data.Key}: the mod's lens drawn for its scope (the flat game's 2D scope picture), "
                                                                 + $"{(rig.Data.HasScopeModel ? "on the scope model's ocular" : "at eye relief, no scope found in the model")}; "
                                                                 + $"its 2D picture: {VRScope.DescribeOverlay(weapon)}.");
                    }
                }
                else if (VRConfig.VRScopes.Value && rig.Data.Sights != null && weapon.renderTextureCamera == null)
                {
                    _modeScopes = new VRScope[rig.Data.Sights.Length];
                }
                Step("draw: counter");
                _counter = new AmmoCounter(rig);
                Step("draw: lenses, muzzle, materials");
                FindScopeLenses(weapon);
                LiftBlackLauncherParts(weapon, rig);
                GiveMuzzle(weapon, rig);
                int repaired = Util.MaterialFix.ApplyAll(weapon.gameObject);
                if (repaired > 0)
                {
                    Log.InfoOnce("matfix:" + rig.Data.Key, $"{weapon.name}: repaired {repaired} renderer(s) with shaders this graphics API cannot draw.");
                }
                // A throwable is held by its middle before its stand-in is made from the grip: made first, the first hold of each
                // kind had its stand-in about the animation's palm, off the grenade (gameplay workflow, 2026-10-24).
                Step("draw: stand-in");
                _isKit = IsKit(weapon);
                if (rig.Data.Action == ActionType.Throwable && !_isKit)
                {
                    CentreGrenadeGrip(rig, weapon);
                }
                _gunCollider = GunCollider.Create(rig);
                Step("draw: renderers, casings, stock");
                // Renderers that draw only a shadow (helper boxes a mod's reload animation uses, shadow proxies of a flat
                // view model) put a dark blob on the ground under the player in VR, where the weapon is drawn in the world.
                // Not drawn at all while held: switched from ShadowsOnly to Off they drew their mesh, which ShadowsOnly
                // keeps invisible (gameplay workflow, 2026-10-24).
                foreach (Renderer r in weapon.GetComponentsInChildren<Renderer>(true))
                {
                    if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly && !r.forceRenderingOff)
                    {
                        r.forceRenderingOff = true;
                        _shadowOnly.Add(r);
                    }
                }
                HideSeparateThirdPersonModel(rig, weapon, _shadowOnly);
                // The flat game's casing particles give way to real cases (Casings), here and on its sub weapons.
                Casings.HideFlat(weapon, _hiddenCasings);
                _specKnown = GunPhysics.TryGet(rig.Data.Key, out _spec);
                Handling(rig.Data, weapon, out _oneHandRecoil, out _sagDegrees, out _followRate);
                FireSelector.ShowLever(weapon);
                Inertia(rig.Data, weapon, out _inertiaOmega, out _inertiaLever);
                // (Not when it is passed from hand to hand: it was never put down, and dipped 5 cm and 6 degrees; aiming scout.)
                if (_inertiaOmega > 0f && _inertiaOmega < 14f && !system.PassHoldNow(weapon).HasValue)
                {
                    // Picked up, a heavy weapon (a machine gun, a launcher) comes up into the hand over about half a second.
                    _lagPos = Vector3.down * 0.05f;
                    _lagPitch = 6f;
                }
                _weaponClass = ClassOf(rig, weapon);
                if (!rig.Data.Handgun && rig.Data.Action != ActionType.Melee && rig.Data.Action != ActionType.Throwable)
                {
                    // The rearmost part of the drawn gun, 12 cm or more behind the grip, is a stock's butt.
                    Bounds b = GunCollider.VisibleBounds(rig, out bool measured);
                    float rear = float.MaxValue;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                        rear = Mathf.Min(rear, Vector3.Dot(c - rig.Data.GripPoint, rig.Data.AimAxis));
                    }
                    if (measured && rear < -0.12f)
                    {
                        _stockButt = rig.Data.GripPoint + rig.Data.AimAxis * rear + rig.Data.Up * 0.03f;
                    }
                }
                Step("draw: arms, hands, handle");
                if (VRConfig.HandsNow == HandsMode.WeaponArms && (rig.Data.ArmRight != null || rig.Data.ArmLeft != null) && rig.ArmRenderers.Length > 0)
                {
                    _armIK = new ArmIK(system, this);
                    _armRightBones = ResolveArm(weapon.transform, rig.Data.ArmRight);
                    _armLeftBones = ResolveArm(weapon.transform, rig.Data.ArmLeft);
                    _ammoArms = System.Array.FindAll(rig.ArmRenderers, r => r != null && WeaponAnalyzer.NamedAsAmmunition(r.name));
                }
                _gripHand = ModHand.Find(weapon.transform, rig.Data.ArmRight);
                _supportHand = ModHand.Find(weapon.transform, rig.Data.ArmLeft);
                ActionType action = rig.Data.Action;
                RackPointGun = rig.Data.RackPoint;
                // Task 299: a made handle (a piece cut out of the receiver, or an added latch) is never put beside the gun's own handle
                // part (HandlePath): the hand takes that part and the mod moves it. The reload analysis set CarveHandle first (its
                // stroke rule runs before the named-handle rule), then named the model's handle, and a piece of receiver was cut out
                // beside the handle that already moved.
                bool ownHandle = rig.Data.HandlePath != null;
                if (rig.Data.SlidePath == null && rig.Data.HandlePath == null && (action == ActionType.SelfLoading || action == ActionType.Manual || action == ActionType.ShellFed)
                    || !ownHandle && (rig.Data.CarveHandle || rig.Data.AddedHandle))
                {
                    // No part of this model moves when the action is worked (or only a carrier inside the receiver does): give
                    // it a handle that does. Not when the model's own handle is the one that moves (its own part is the handle, found
                    // by ArOwnHandleNoSlide): a knob added beside it was the second pull-back handle (user, 2026-10-18, task 269).
                    try
                    {
                        _boltPiece = BoltPiece.Create(rig);
                    }
                    catch (System.Exception e)
                    {
                        Log.WarnOnce("boltpiece:" + rig.Data.Key, $"Could not build a moving handle for {rig.Data.Key}: {e.Message}");
                    }
                }
                Step(null);
            }
            catch (System.Exception)
            {
                Step(null);
                // What was built before the step that threw (lifecycle hunt, 2026-10-24): the attach's catch has no
                // weapon to Release, so a scope's camera and render texture, the round counter and the moving handle (no
                // parent) stayed, and the gun's shadow-only renderers and casing particles stayed switched off.
                UndoPartialBuild();
                throw;
            }
        }

        /// <summary>Undoes what a constructor that threw had built and changed; each step on its own.</summary>
        private void UndoPartialBuild()
        {
            void Step(string what, System.Action undo)
            {
                try
                {
                    undo();
                }
                catch (System.Exception e)
                {
                    Log.Exception("Undoing a failed weapon setup (" + what + ")", e);
                }
            }
            Step("stand-in", () => _gunCollider?.Destroy());
            Step("scope", () => _scope?.Destroy());
            Step("round counter", () => _counter?.Destroy());
            Step("moving handle", () => _boltPiece?.Destroy());
            Step("sounds", () => Sounds?.Destroy());
            Step("renderers", () =>
            {
                foreach (Renderer r in _shadowOnly)
                {
                    if (r != null)
                    {
                        r.forceRenderingOff = false;
                    }
                }
                _shadowOnly.Clear();
                Casings.ShowFlat(_hiddenCasings);
            });
        }

        public bool IsPistolGrip => Rig.Data.IsPistol;

        /// <summary>What kind of weapon this is, for the hands' poses.</summary>
        private readonly WeaponClass _weaponClass;

        internal static WeaponClass ClassOf(WeaponRig rig, Weapon weapon)
        {
            WeaponRigData d = rig.Data;
            switch (d.Action)
            {
                case ActionType.Throwable:
                    return WeaponClass.Throwable;
                case ActionType.Melee:
                    return GunCollider.VisibleBounds(rig, out _).size.magnitude > 0.55f ? WeaponClass.LongMelee : WeaponClass.Knife;
            }
            if (GunPhysics.Shouldered(d.Key))
            {
                return WeaponClass.Launcher; // (a Javelin's tube ends near its grip, so it measured as a pistol: ten kilos handled like a pocket gun)
            }
            if (d.IsPistol)
            {
                return WeaponClass.Pistol;
            }
            if (d.IsMachineGun)
            {
                return WeaponClass.MachineGun;
            }
            return IsLauncher(d, weapon) ? WeaponClass.Launcher : WeaponClass.Rifle;
        }

        private static readonly System.Text.RegularExpressions.Regex LauncherName = new System.Text.RegularExpressions.Regex(
            @"rocket|missile|launcher|rpg|panzer|bazooka|at-?4|smaw|javelin|stinger|carl|law|grenade|thumper|m79|(^|[^a-z])gl($|[^a-z])", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// A launcher: one round, a long tube, and a round that explodes (a rocket, missile or grenade) or a launcher's name.
        /// Any one-round long gun was one, and a single-shot rifle got a launcher's hold and kick (255.I5-2).
        /// </summary>
        internal static bool IsLauncher(WeaponRigData d, Weapon w)
        {
            if (GunPhysics.Shouldered(d.Key))
            {
                return true;
            }
            if (d.Action != ActionType.SingleShot || w == null || w.configuration == null || w.configuration.ammo > 1
                || Mathf.Abs(d.LengthFromGrip) <= 0.4f)
            {
                return false;
            }
            GameObject prefab = w.configuration.projectilePrefab;
            Projectile p = prefab != null ? prefab.GetComponent<Projectile>() : null;
            return p == null || p is ExplodingProjectile || p is GrenadeProjectile || LauncherName.IsMatch(w.name);
        }

        /// <summary>Parts a sight mode moves (a flip magnifier), kept where the selected mode puts them, aimed or not.</summary>
        private Transform[] _sightParts;
        private RigidPose[] _sightPartsRest;
        /// <summary>The mode the parts swing to, how far the swing is (0..1), where each part started it and where it is drawn now (gun space).</summary>
        private int _sightTarget = -1;
        private float _sightSwing = 1f;
        private RigidPose[] _sightFrom, _sightNow;

        private void ApplySightParts()
        {
            RigidPose[][] poses = Rig.Data.SightPartPoses;
            if (poses == null || Weapon == null)
            {
                return;
            }
            if (_sightParts == null)
            {
                _sightParts = new Transform[poses.Length];
                _sightPartsRest = new RigidPose[poses.Length];
                _sightFrom = new RigidPose[poses.Length];
                _sightNow = new RigidPose[poses.Length];
                for (int p = 0; p < poses.Length; p++)
                {
                    _sightParts[p] = WeaponRig.Resolve(Weapon.transform, Rig.Data.SightPartPaths[p]);
                    if (_sightParts[p] != null)
                    {
                        _sightPartsRest[p] = new RigidPose(_sightParts[p].localPosition, _sightParts[p].localRotation);
                    }
                }
            }
            int modes = poses[0].Length;
            int target = Mathf.Clamp(Weapon.GetSightModeIndex(), 0, modes - 1);
            if (_sightTarget < 0)
            {
                _sightTarget = target;
                _sightSwing = 1f;
            }
            else if (target != _sightTarget)
            {
                // Swung straight from where each part is drawn now (even mid-swing) to the new mode's place: stepping
                // through the modes in between swung a three-mode sight through its middle mode on the way back to the first.
                for (int p = 0; p < _sightParts.Length; p++)
                {
                    _sightFrom[p] = _sightNow[p];
                }
                _sightTarget = target;
                _sightSwing = 0f;
            }
            // Over about a sixth of a second, as a hand flips it, easing in and out (it started and stopped at full speed).
            _sightSwing = Mathf.MoveTowards(_sightSwing, 1f, Time.unscaledDeltaTime * 6f);
            float e = _sightSwing * _sightSwing * (3f - 2f * _sightSwing);
            RigidPose gun = Rig.GunBodyPose;
            for (int p = 0; p < _sightParts.Length; p++)
            {
                Transform t = _sightParts[p];
                if (t == null)
                {
                    continue;
                }
                RigidPose to = poses[p][_sightTarget];
                RigidPose local = e >= 1f ? to
                    : new RigidPose(Vector3.Lerp(_sightFrom[p].position, to.position, e), Quaternion.Slerp(_sightFrom[p].rotation, to.rotation, e));
                _sightNow[p] = local;
                gun.Multiply(local).ApplyTo(t);
            }
        }

        /// <summary>The gun model's own belt (see <see cref="WeaponRigData.BeltPartPaths"/>), with the scales it had.</summary>
        private Transform[] _beltParts;
        private Vector3[] _beltScales;
        /// <summary>What draws the model's belt: most are skinned, and a skinned mesh goes by its bones, whatever its own scale says.</summary>
        private Renderer[] _beltRenderers;
        private bool[] _beltRenderersOff;
        private bool _beltHidden;

        /// <summary>How many belt parts the model has (0: the mod's own strip shows a laid belt).</summary>
        internal int BeltPartCount => Rig.Data.BeltPartPaths.Count;

        /// <summary>The model's belt waits until then (unscaled) after a belt laid by hand: the hand's strip eases onto the tray first.</summary>
        internal float BeltShowAfter = -1f;

        /// <summary>
        /// Where the model's own belt feeds (the gun's frame): its link nearest the bore, ahead of the grip, measured once as the
        /// parts are first taken (before they are hidden). The belt is laid by bringing its end there; the guess from the cover's
        /// hinge put that point 7 cm back and above the PKM's feed (sweep round 2). Null for a model without a belt.
        /// </summary>
        internal Vector3? BeltFeedGun { get; private set; }

        private Vector3? BeltFeed()
        {
            WeaponRigData d = Rig.Data;
            Vector3? best = null;
            float bestOff = float.MaxValue;
            foreach (Transform part in _beltParts)
            {
                if (part == null || part.lossyScale.sqrMagnitude < 1e-6f)
                {
                    continue;
                }
                foreach (Renderer r in part.GetComponentsInChildren<Renderer>(true))
                {
                    // Only what shows, near the gun (a renderer switched off, or a link parked away, is no feed; review).
                    if (r is ParticleSystemRenderer || !r.enabled || !r.gameObject.activeInHierarchy || r.bounds.size.sqrMagnitude < 1e-8f)
                    {
                        continue;
                    }
                    Vector3 p = Rig.ToGun(r.bounds.center);
                    if ((p - d.GripPoint).sqrMagnitude > 1.5f * 1.5f)
                    {
                        continue;
                    }
                    float off = Vector3.ProjectOnPlane(p - d.MuzzlePoint, d.AimAxis).magnitude;
                    if (Vector3.Dot(p - d.GripPoint, d.AimAxis) > 0.02f && off < bestOff && off < 0.15f)
                    {
                        bestOff = off;
                        best = p;
                    }
                }
            }
            if (best.HasValue)
            {
                Log.InfoOnce("beltfeed:" + d.Key, $"{d.Key}: the belt is laid at its model belt's feed, {Vector3.Dot(best.Value - d.GripPoint, d.AimAxis) * 100f:0} cm ahead "
                                                + $"of the grip, {bestOff * 100f:0.0} cm off the bore.");
            }
            return best;
        }

        /// <summary>The model's belt shows only while a box is in and its belt lies on the feed tray.</summary>
        private void ApplyBeltParts(AmmoState ammo)
        {
            if (Rig.Data.BeltPartPaths.Count == 0 || ammo == null || !ammo.HasCover)
            {
                return;
            }
            if (_beltParts == null)
            {
                _beltParts = new Transform[Rig.Data.BeltPartPaths.Count];
                _beltScales = new Vector3[_beltParts.Length];
                for (int i = 0; i < _beltParts.Length; i++)
                {
                    _beltParts[i] = WeaponRig.Resolve(Weapon.transform, Rig.Data.BeltPartPaths[i]);
                    _beltScales[i] = _beltParts[i] != null ? _beltParts[i].localScale : Vector3.one;
                }
                var renderers = new List<Renderer>();
                foreach (Transform part in _beltParts)
                {
                    if (part != null)
                    {
                        renderers.AddRange(part.GetComponentsInChildren<Renderer>(true));
                    }
                }
                _beltRenderers = renderers.ToArray();
                BeltFeedGun = BeltFeed();
            }
            // (A box fired empty has no belt left to show. With belts not laid by hand nothing else draws one, so a box put in under the open
            // cover shows its belt at once, as a full gun's stays when the cover is opened.)
            bool hide = !ammo.MagInserted || !ammo.BeltLaid && VRConfig.BeltByHand.Value || ammo.MagRounds <= 0 || Time.unscaledTime < BeltShowAfter;
            // Written each frame while hidden: clips animate these parts' scale too (all of the MG3's do), and written once it was undone
            // by the next frame's pose.
            if (hide == _beltHidden && !hide)
            {
                return;
            }
            bool changed = hide != _beltHidden;
            _beltHidden = hide;
            for (int i = 0; i < _beltParts.Length; i++)
            {
                if (_beltParts[i] != null)
                {
                    Vector3 want = hide ? Vector3.one * 1e-4f : _beltScales[i];
                    if (_beltParts[i].localScale != want) // (only when a clip undid it: written every frame it dirtied every link; perf scout)
                    {
                        _beltParts[i].localScale = want;
                    }
                }
            }
            if (changed)
            {
                ShowBeltRenderers(!hide);
            }
        }

        /// <summary>The belt's renderers shown or not; shown again as they were (one that draws only a shadow is kept off: see _shadowOnly).</summary>
        private void ShowBeltRenderers(bool show)
        {
            if (!show)
            {
                _beltRenderersOff = new bool[_beltRenderers.Length];
            }
            for (int i = 0; i < _beltRenderers.Length; i++)
            {
                Renderer r = _beltRenderers[i];
                if (r == null)
                {
                    continue;
                }
                if (!show)
                {
                    _beltRenderersOff[i] = r.forceRenderingOff;
                }
                r.forceRenderingOff = !show || _beltRenderersOff != null && _beltRenderersOff[i];
            }
        }

        /// <summary>
        /// A weapon whose mod left its muzzle list empty used up the round and played the shot, but nothing left the barrel
        /// (the game only fires from listed muzzles): it gets one at the muzzle the analysis found.
        /// </summary>
        private static void GiveMuzzle(Weapon weapon, WeaponRig rig)
        {
            Weapon.Configuration c = weapon.configuration;
            if (c == null || c.muzzles != null && c.muzzles.Length > 0 && c.muzzles[0] != null || rig.GunBody == null
                || rig.Data.Action == ActionType.Melee || rig.Data.Action == ActionType.Throwable)
            {
                return;
            }
            var muzzle = new GameObject("RavenfieldVR Muzzle").transform;
            rig.AttachInGunSpace(muzzle, rig.Data.MuzzlePoint, Quaternion.LookRotation(rig.Data.AimAxis, rig.Data.Up));
            c.muzzles = new[] { muzzle };
            Log.InfoOnce("muzzle:" + rig.Data.Key, $"{rig.Data.Key}: its mod lists no muzzle, so it shot nothing: given one at the analysed muzzle.");
        }

        /// <summary>Renderers that show the weapon's own scope camera's picture (the lens of a magnifier or scope).</summary>
        private readonly List<Renderer> _scopeLenses = new List<Renderer>();
        private readonly Dictionary<Renderer, int> _lensOffSaid = new Dictionary<Renderer, int>();
        private readonly HashSet<Renderer> _lensWasOff = new HashSet<Renderer>();

        /// <summary>
        /// A scope camera of the gun's own that the game did not take as its render-texture camera: the game looks for one on the
        /// weapon's prefab among active objects only, and a scope model switched on later (the M417A2's rigged Razer Vortex) keeps
        /// its working picture but is not known as the gun's. The mod then drew its own lens on the scope's eyepiece, a second
        /// picture with the flat game's reticle in front of the working one (user, 2026-11-03: "On the M417A2 theres a Vanilla
        /// scope placed infront the original scope ... the original scope works"). Taken as the gun's (no lens of the mod's then,
        /// and its own lenses gated as any scope camera's): one drawing into a picture, not under the flat game's scope overlay
        /// (switched off in VR, its camera would draw nothing), not the mod's.
        /// </summary>
        private static void AdoptOwnScopeCamera(Weapon weapon, WeaponRig rig)
        {
            if (weapon == null || weapon.renderTextureCamera != null || weapon.IsMountedWeapon())
            {
                return;
            }
            GameObject overlay = weapon.configuration != null ? weapon.configuration.scopeAimObject : null;
            foreach (Camera c in weapon.GetComponentsInChildren<Camera>(true))
            {
                if (c == null || c.targetTexture == null || c.name == "Scope Camera"
                    || overlay != null && (c.transform == overlay.transform || c.transform.IsChildOf(overlay.transform)))
                {
                    continue;
                }
                weapon.renderTextureCamera = c;
                Log.InfoOnce("ownscopecam:" + rig.Data.Key, $"{rig.Data.Key}: its scope camera '{c.name}' (not known to the game) draws its scope's picture: "
                                                           + "taken as the gun's, no lens of the mod's on it.");
                return;
            }
        }

        private void FindScopeLenses(Weapon weapon)
        {
            Camera cam = weapon.renderTextureCamera;
            RenderTexture rt = cam != null ? cam.targetTexture : null;
            if (rt == null)
            {
                return;
            }
            foreach (Renderer r in weapon.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null)
                    {
                        continue;
                    }
                    bool shows = false;
                    foreach (string prop in m.GetTexturePropertyNames())
                    {
                        shows |= m.GetTexture(prop) == rt;
                    }
                    if (shows && !_scopeLenses.Contains(r))
                    {
                        _scopeLenses.Add(r);
                    }
                }
            }
            // What is drawn on the lens goes with it (the HK416-B's magnifier: a portal over its picture, black seen off-axis).
            int lenses = _scopeLenses.Count;
            for (int i = 0; i < lenses; i++)
            {
                foreach (Renderer child in _scopeLenses[i].GetComponentsInChildren<Renderer>(true))
                {
                    // A laser's dot or beam hung under the lens is not part of its picture: it keeps its own visibility. Listed with
                    // the lens, it would be hidden whenever the magnifier is flipped out or not aimed through.
                    if (_scopeLenses.Contains(child) || child is ParticleSystemRenderer || child is LineRenderer || child is TrailRenderer
                        || PoseSampler.IsLaserModule(child.transform, _scopeLenses[i].transform))
                    {
                        continue;
                    }
                    _scopeLenses.Add(child);
                }
            }
            foreach (Renderer r in _scopeLenses)
            {
                if (r != null && !r.enabled)
                {
                    _lensWasOff.Add(r);
                }
            }
            if (_scopeLenses.Count > 0 && Rig.Data.Sights != null && Rig.Data.Sights.Length > 1)
            {
                Log.InfoOnce("scopelens:" + Rig.Data.Key, $"{Rig.Data.Key}: its scope picture ({_scopeLenses.Count} lens renderer(s)) is shown only in sight modes that look through it.");
            }
            if (_scopeLenses.Count > 0)
            {
                RaiseScopeTexture(rt, Rig.Data.Key);
            }
        }

        /// <summary>
        /// The gun's own scope picture drawn at least at the scope picture setting (Weapons/ScopeResolution, the mod's own lens's,
        /// 768 by default), its shape kept: mods draw theirs at what a flat screen's corner needs (the RPG-7V's 500 px, the HK416-B's
        /// 512), and a lens held at the eye in VR spreads that over a third of the view (user, 2026-11-03: "their scopes are low
        /// resolution"). The picture itself is made bigger (it is the gun's own, shared by its lenses: nothing else to repoint).
        /// </summary>
        private static void RaiseScopeTexture(RenderTexture rt, string key)
        {
            int want = VRConfig.ScopeResolution.Value, shortSide = Mathf.Min(rt.width, rt.height);
            if (shortSide <= 0 || shortSide >= want)
            {
                return;
            }
            float k = want / (float)shortSide;
            int w = Mathf.Min(2048, Mathf.RoundToInt(rt.width * k)), h = Mathf.Min(2048, Mathf.RoundToInt(rt.height * k));
            if (w <= rt.width && h <= rt.height)
            {
                return; // (at the 2048 cap already: over 2048 asked, it was made again at every draw; held-weapon scout)
            }
            bool created = rt.IsCreated();
            if (created)
            {
                rt.Release(); // (its size can only change while released)
            }
            int wasW = rt.width, wasH = rt.height;
            rt.width = w;
            rt.height = h;
            if (created)
            {
                rt.Create();
            }
            Log.InfoOnce("scopetex:" + key, $"{key}: its own scope picture drawn at {w}x{h} (it was {wasW}x{wasH}; the scope picture setting is {want}).");
        }

        /// <summary>A launcher's untextured pure black material's stand-in, a dark gunmetal (one per material).</summary>
        private static readonly Dictionary<Material, Material> LiftedBlack = new Dictionary<Material, Material>();

        /// <summary>
        /// A launcher's parts drawn in an untextured, pure black material (the HYDRA's grip housing, "Dark Metal" at 0,0,0; the
        /// AT-1K's controller) read in the headset as a black hole under the tube, no shape to it (user, 2026-11-03: "one rocket
        /// launcher (not the rpg7 family) still has something black under them"): drawn in a dark gunmetal of the same shader
        /// instead, so the part keeps its light and shade. The held weapon's own renderers only; a material with a texture,
        /// any colour at all or a glow is left as it is.
        /// </summary>
        private static void LiftBlackLauncherParts(Weapon weapon, WeaponRig rig)
        {
            GameObject prefab = weapon != null && weapon.configuration != null ? weapon.configuration.projectilePrefab : null;
            bool explosive = prefab != null && prefab.GetComponent<Projectile>() is ExplodingProjectile;
            if (weapon == null || !IsLauncher(rig.Data, weapon) && !(explosive && rig.Data.Action == ActionType.SingleShot))
            {
                return;
            }
            int lifted = 0;
            foreach (Renderer r in weapon.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer)
                {
                    continue;
                }
                Material[] mats = r.sharedMaterials;
                Material[] result = mats;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = mats[i];
                    if (!PureBlackUntextured(m))
                    {
                        continue;
                    }
                    if (!LiftedBlack.TryGetValue(m, out Material lift) || lift == null)
                    {
                        lift = new Material(m) { name = m.name + " (lifted)", color = new Color(0.12f, 0.12f, 0.13f, m.color.a) };
                        LiftedBlack[m] = lift;
                    }
                    if (ReferenceEquals(result, mats))
                    {
                        result = (Material[])mats.Clone();
                    }
                    result[i] = lift;
                    lifted++;
                }
                if (!ReferenceEquals(result, mats))
                {
                    r.sharedMaterials = result;
                }
            }
            if (lifted > 0)
            {
                Log.InfoOnce("liftblack:" + rig.Data.Key, $"{rig.Data.Key}: {lifted} pure black untextured material slot(s) drawn in a dark gunmetal (a black hole in the headset).");
            }
        }

        private static bool PureBlackUntextured(Material m)
        {
            if (m == null || !m.HasProperty("_Color") || m.HasProperty("_MainTex") && m.GetTexture("_MainTex") != null)
            {
                return false;
            }
            Color c = m.color;
            if (Mathf.Max(c.r, Mathf.Max(c.g, c.b)) > 0.02f)
            {
                return false;
            }
            if (m.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmissionColor"))
            {
                Color e = m.GetColor("_EmissionColor");
                if (Mathf.Max(e.r, Mathf.Max(e.g, e.b)) > 0.02f)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// A magnifier with its own scope camera, flipped out of the line of sight (an HK416's G33 below its EOTech): its
        /// lens showed a black disc right where the eye looks over it (a portal drawn on the lens is black seen off-axis,
        /// and a camera that flips with it films the inside of the mount). Shown only while the selected sight mode's line
        /// runs through the camera and through the lens itself; otherwise the lens is clear glass. The HK416-B's camera
        /// does not move with the magnifier, so the camera alone said "in use" in both modes.
        /// </summary>
        private void UpdateScopeLenses()
        {
            if (_scopeLenses.Count == 0 || Weapon == null)
            {
                return;
            }
            Camera cam = Weapon.renderTextureCamera;
            if (Rig.Data.Sights != null && Rig.Data.Sights.Length >= 2)
            {
                SightLine sight = CurrentSight;
                // (Or a few centimetres off it looking the same way: the CZ Bren 2 BR Assault's scope camera sits off its line, and its
                // lens never showed: "the scope there doesnt work", the user, 2026-11-14. A camera flipped out with a magnifier looks
                // aside and stays off.)
                // (The camera's distance off the sight line is worked out once a frame, not up to three times. Tasks 433)
                bool cameraOnLine = cam == null || sight == null;
                if (!cameraOnLine)
                {
                    float camOff = OffSightLine(sight, cam.transform.position);
                    cameraOnLine = camOff < 0.015f
                                   || camOff < 0.06f
                                   && Vector3.Dot(cam.transform.forward, Rig.DirToWorld(sight.EyeDirection).normalized) > 0.95f;
                }
                foreach (Renderer r in _scopeLenses)
                {
                    if (r == null)
                    {
                        continue;
                    }
                    bool inUse = cameraOnLine && (sight == null || LensOnLine(sight, r));
                    if (!inUse && sight != null && cam != null && (!_lensOffSaid.TryGetValue(r, out int saidMode) || saidMode != Weapon.GetSightModeIndex()))
                    {
                        _lensOffSaid[r] = Weapon.GetSightModeIndex(); // (once per lens and mode: the line's strings were made every frame)
                        Log.InfoOnce($"lensoff:{Rig.Data.Key}:{Weapon.GetSightModeIndex()}:{r.name}", $"{Rig.Data.Key}: sight mode {Weapon.GetSightModeIndex()}: lens '{r.name}' hidden "
                            + $"(scope camera {OffSightLine(sight, cam.transform.position) * 100f:0.0} cm off the line, looking "
                            + $"{Vector3.Angle(cam.transform.forward, Rig.DirToWorld(sight.EyeDirection)):0} deg off it; the lens {OffSightLine(sight, r.bounds.center) * 100f:0.0} cm off).");
                    }
                    if (r.enabled != inUse)
                    {
                        r.enabled = inUse;
                    }
                }
            }
            GateScopeCamera(cam);
        }

        /// <summary>
        /// The game's own scope camera (a weapon's render-texture camera) draws only while one of its lenses is shown, and without
        /// shadows unless the scope shadows setting asks for them, as the mod's own lens (VRScope): it drew the whole scene again
        /// every frame with its shadow cascades, the lens hidden in the other sight mode as well (perf scouts, 2026-10-27: the
        /// mod's lens measured 3.4 ms a frame that way, 2.8 of it the shadows). A lens we cannot see the state of keeps it on.
        /// </summary>
        private void GateScopeCamera(Camera cam)
        {
            if (cam == null)
            {
                return;
            }
            bool shown = false;
            foreach (Renderer r in _scopeLenses)
            {
                if (r != null && r.enabled && r.gameObject.activeInHierarchy)
                {
                    shown = true;
                    break;
                }
            }
            Transform head = RavenfieldVR.Rig.VRRig.Instance != null ? RavenfieldVR.Rig.VRRig.Instance.Head : null;
            if (shown && !Aiming && head != null)
            {
                // Only while it can be looked through: aimed, or the head at the scope looking along it, as the mod's own lens (VRScope.
                // BeforeRender). A single-sight scoped gun's lens is always shown, and its camera drew the whole scene a second time every
                // frame at the hip (wave 31). With some slack once near (the edge flipped it each frame), and the camera's own place, not
                // the lens's: the scope's length lies between.
                bool near = Vector3.Distance(head.position, cam.transform.position) < (_gameScopeNear ? 0.5f : 0.45f)
                            && Vector3.Dot(head.forward, cam.transform.forward) > (_gameScopeNear ? 0.4f : 0.5f);
                _gameScopeNear = near;
                shown = near;
            }
            if (cam.enabled != shown)
            {
                if (!ReferenceEquals(_scopeCameraGated, cam))
                {
                    _scopeCameraWas = cam.enabled;
                }
                cam.enabled = shown;
                _scopeCameraGated = cam;
            }
            if (shown)
            {
                VRScope.LensDrawnAt = Time.unscaledTime; // (the game's own scope picture: magnified too, everything drawn; TinyObjects)
            }
            if (_scopeNoShadows == null || _scopeNoShadows.gameObject != cam.gameObject)
            {
                _scopeNoShadows = cam.GetComponent<VRScope.ScopeNoShadows>() ?? cam.gameObject.AddComponent<VRScope.ScopeNoShadows>();
            }
            bool noShadows = !VRConfig.ScopeShadows.Value;
            if (_scopeNoShadows.enabled != noShadows)
            {
                _scopeNoShadows.enabled = noShadows;
            }
        }

        private Camera _scopeCameraGated;
        /// <summary>The head was near the game's scope camera, looking along it, the frame before (<see cref="GateScopeCamera"/>'s slack).</summary>
        private bool _gameScopeNear;
        /// <summary>The gated camera as the game had it, put back at the release (forced on, one the game had off stayed on).</summary>
        private bool _scopeCameraWas;
        private VRScope.ScopeNoShadows _scopeNoShadows;

        private float OffSightLine(SightLine sight, Vector3 world) =>
            Vector3.ProjectOnPlane(Rig.ToGun(world) - sight.EyePoint, sight.EyeDirection).magnitude;

        /// <summary>The sight line passes through this lens (its centre within 1.5 cm, or within most of its radius).</summary>
        private bool LensOnLine(SightLine sight, Renderer lens)
        {
            Bounds b = lens.bounds; // a disabled renderer keeps its bounds
            float radius = Mathf.Max(b.extents.x, Mathf.Max(b.extents.y, b.extents.z));
            // (2.5 cm at least: the CZ Bren 2's ELCAN glasses sit 1.7 cm off its line and its scope showed nothing in its first sight
            // mode, "the scope there doesnt work" (the user, 2026-11-14; the lensoff line of the test of 20:11). A flipped-out magnifier is
            // much further off.)
            return OffSightLine(sight, b.center) < Mathf.Max(0.025f, radius * 0.6f);
        }

        /// <summary>Self-test: the scope lenses (shown or hidden) and how far the scope camera is off the selected sight line.</summary>
        internal string ScopeLensState()
        {
            if (_scopeLenses.Count == 0)
            {
                return "no lens showing a scope camera";
            }
            Camera cam = Weapon != null ? Weapon.renderTextureCamera : null;
            SightLine sight = CurrentSight;
            string off = cam != null && sight != null ? $"{OffSightLine(sight, cam.transform.position) * 100f:0.0} cm" : "unknown";
            string lensOff = sight != null && _scopeLenses.Count > 0 && _scopeLenses[0] != null
                ? $", lens {OffSightLine(sight, _scopeLenses[0].bounds.center) * 100f:0.0} cm off it"
                : "";
            int shown = 0;
            foreach (Renderer r in _scopeLenses)
            {
                shown += r != null && r.enabled ? 1 : 0;
            }
            return $"lens {shown}/{_scopeLenses.Count} shown ({string.Join(", ", _scopeLenses.ConvertAll(r => r != null ? r.name : "-"))}), scope camera {off} off the sight line{lensOff}, sights known {(Rig.Data.Sights != null ? Rig.Data.Sights.Length : 0)}";
        }

        /// <summary>Self-test: how many of the flat reload's spare magazines are drawn now (0 while held).</summary>
        internal int SparePartsShown()
        {
            int n = 0;
            foreach (Transform t in Rig.SpareParts)
            {
                n += t != null && t.lossyScale.sqrMagnitude > 1e-6f ? 1 : 0;
            }
            return n;
        }

        /// <summary>Self-test: how far (mm) the parts a sight mode moves are from where the selected mode puts them; -1 without such parts.</summary>
        internal float SightPartsOffMm()
        {
            RigidPose[][] poses = Rig.Data.SightPartPoses;
            if (poses == null || _sightParts == null)
            {
                return -1f;
            }
            int mode = Mathf.Clamp(Weapon.GetSightModeIndex(), 0, poses[0].Length - 1);
            float worst = 0f;
            for (int p = 0; p < _sightParts.Length; p++)
            {
                if (_sightParts[p] != null)
                {
                    worst = Mathf.Max(worst, Vector3.Distance(_sightParts[p].position, Rig.GunBodyPose.TransformPoint(poses[p][mode].position)));
                }
            }
            return worst * 1000f;
        }

        private void RestoreSightParts()
        {
            if (_sightParts == null)
            {
                return;
            }
            for (int p = 0; p < _sightParts.Length; p++)
            {
                if (_sightParts[p] != null)
                {
                    _sightParts[p].localPosition = _sightPartsRest[p].position;
                    _sightParts[p].localRotation = _sightPartsRest[p].rotation;
                }
            }
        }

        /// <summary>
        /// The rig the reload works on while a sub weapon is active. A fire-mode variant (semi/auto as a second weapon of
        /// the same model) has no magazine of its own in the analysis: it feeds from the parent's magazine and well, so it
        /// uses the parent's geometry (its own ammo). Under-barrel launchers and other different actions keep their own.
        /// </summary>
        private WeaponRig SubWeaponRig(Weapon sub)
        {
            WeaponRig own = _system.RigFor(sub);
            WeaponRigData d = own.Data;
            bool noMagazine = d.MagazinePath == null && d.SlidePath == null;
            // Or its magazine or slide is the parent's own part (a variant on the same model whose analysis found them: the CZ Bren 2
            // BR's "Bren Semi"): a second rig over the same parts, with its own estimated hands and grab zones (Tasks 197).
            bool sharesParts = own.Magazine != null && own.Magazine == Rig.Magazine || own.Slide != null && own.Slide == Rig.Slide;
            bool sameAction = d.Action == Rig.Data.Action;
            if ((noMagazine || sharesParts) && sameAction && Rig.Data.MagazinePath != null)
            {
                Log.InfoOnce("subrig:" + d.Key, $"{d.Key}: fire-mode variant of {Rig.Data.Key}, reloads with its magazine{(sharesParts ? " (its parts are the parent's)" : "")}.");
                return Rig;
            }
            return own;
        }

        // ---- weight: inertia (Tasks 208 / 204) -------------------------------------------------------

        /// <summary>How quickly the weapon follows the hand's accelerations (rad/s; 0: at once). Heavier is slower.</summary>
        private readonly float _inertiaOmega;
        /// <summary>Degrees the muzzle dips per m/s² the hand accelerates upward (a long, heavy muzzle lags behind the grip).</summary>
        private readonly float _inertiaLever;
        private Vector3 _lagPos, _lagVel, _handAcc;
        private const int VelHist = 16;
        private readonly Vector3[] _velHist = new Vector3[VelHist];
        private readonly float[] _velHistT = new float[VelHist];
        private int _velHistHead, _velHistCount;
        private float _lagPitch, _lagPitchVel;
        private bool _lagInit;

        /// <summary>Self-test: how far the drawn grip lags the hand now (metres) and the muzzle dips (degrees).</summary>
        internal Vector3 InertiaLag => _lagPos;
        /// <summary>Where the recoil and the nudges have the drawn gun off the hand this frame (world).</summary>
        internal Vector3 RecoilShift => _recoilWorld;
        private Vector3 _recoilWorld;
        internal float InertiaPitch => _lagPitch;

        private static void Inertia(WeaponRigData d, Weapon w, out float omega, out float lever)
        {
            if (Feel(d, w, out GunPhysics.Handling own))
            {
                omega = own.Omega; lever = own.Lever; // (this gun's own weight and balance; the kinds below with the setting off)
                return;
            }
            float length = Mathf.Abs(Vector3.Dot(d.MuzzlePoint - d.GripPoint, d.AimAxis));
            if (d.IsPistol)
            {
                omega = 0f; lever = 0f; // a pistol stays snappy
            }
            else if (d.IsMachineGun)
            {
                omega = 11f; lever = 0.7f;
            }
            else if (IsLauncher(d, w))
            {
                omega = 12f; lever = 0.6f; // launchers
            }
            else if (d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen || d.Action == ActionType.Manual && w.configuration.projectilesPerShot > 1)
            {
                omega = 18f; lever = 0.4f; // shotguns
            }
            else if (length < 0.32f)
            {
                omega = 26f; lever = 0.2f; // SMGs, PDWs
            }
            else
            {
                omega = 20f; lever = 0.35f; // rifles, DMRs, snipers
            }
        }

        /// <summary>
        /// The weapon has mass: it lags the hand when the hand speeds up or stops, settles with a little overshoot, and a long
        /// heavy one's muzzle dips when the hand jerks up. Driven by the hand's acceleration only, so a steady hand (aiming,
        /// a steady sweep) has the weapon exactly in it. Held with both hands or against the shoulder it is much stiffer;
        /// pistols do not lag at all.
        /// </summary>
        private void StepInertia(VRHand main, float dt)
        {
            if (!VRConfig.WeaponWeight.Value || _inertiaOmega <= 0f)
            {
                _lagPos = _lagVel = Vector3.zero;
                _lagPitch = _lagPitchVel = 0f;
                _lagInit = false;
                return;
            }
            if (!main.Tracked)
            {
                // Eased out, not dropped: zeroed in one frame, a heavy gun still lagging behind the hand jumped onto it the
                // moment tracking was lost (gameplay workflow, 2026-10-24). Its history starts again when tracking is back.
                float ease = Mathf.Exp(-12f * dt);
                _lagPos *= ease;
                _lagPitch *= ease;
                _lagVel = Vector3.zero;
                _lagPitchVel = 0f;
                _lagInit = false;
                return;
            }
            Vector3 v = main.BodyRelativeVelocity;
            float now = Time.unscaledTime;
            if (!_lagInit)
            {
                _velHistCount = 0;
                _handAcc = Vector3.zero;
                _lagInit = true;
            }
            // The change of the hand's velocity over about 50 ms, in real time: from one frame to the next, the few cm/s the
            // controller's velocity jitters were several m/s^2 and shook a launcher held still (255.I5-4, Tasks 203); over the
            // clamped step a long frame overstated it (255.B1-3).
            _velHistHead = (_velHistHead + 1) % VelHist;
            _velHist[_velHistHead] = v;
            _velHistT[_velHistHead] = now;
            _velHistCount = Mathf.Min(_velHistCount + 1, VelHist);
            int back = -1;
            for (int k = 1; k < _velHistCount; k++)
            {
                back = (_velHistHead - k + VelHist) % VelHist;
                if (now - _velHistT[back] >= 0.05f)
                {
                    break;
                }
            }
            Vector3 raw = back >= 0 && now - _velHistT[back] > 1e-4f ? (v - _velHist[back]) / (now - _velHistT[back]) : Vector3.zero;
            raw = Vector3.ClampMagnitude(raw, 40f); // a tracking jump is no acceleration
            // The controller's reported velocity jitters a few cm/s from frame to frame: differenced, that is several m/s^2
            // of acceleration nobody made, and the lag spring shook a heavy launcher held still (Tasks 203, "RPGs shake in
            // the hand without being fired"). A soft dead band under 1.2 m/s^2 and a slower smoothing: a real lift is
            // still felt, the tremor of the tracking is not.
            float rawMag = raw.magnitude;
            raw = rawMag > 1.2f ? raw * ((rawMag - 1.2f) / rawMag) : Vector3.zero;
            _handAcc = Vector3.Lerp(_handAcc, raw, 1f - Mathf.Exp(-12f * dt));
            bool supported = Supported || Shouldered;
            float omega = _inertiaOmega / Mathf.Sqrt(WeightShare()) * (supported ? 2.2f : 1f);
            // A launcher's weight settles without bobbing: at 0.55 the spring overshot and the tube rocked at about 2 Hz with
            // every small move of the hand (user, 2026-10-16: "rpgs still have alot of shaking").
            bool launcher = _weaponClass == WeaponClass.Launcher;
            float zeta = launcher ? (supported ? 1f : 0.9f) : supported ? 0.8f : 0.55f;
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.006f), 1, 8);
            float h = dt / steps;
            Vector3 drive = LiftDrive(_handAcc);
            for (int i = 0; i < steps; i++)
            {
                Vector3 a = -omega * omega * _lagPos - 2f * zeta * omega * _lagVel - drive;
                _lagVel += a * h;
                _lagPos += _lagVel * h;
                float wr = omega * 1.2f;
                // The forcing times the spring's stiffness, so the dip settles at the lever's degrees per m/s^2 (without it
                // the dip was a few thousandths of a degree: the muzzle never lagged a quick lift).
                float ap = -wr * wr * _lagPitch - 2f * zeta * wr * _lagPitchVel + wr * wr * _inertiaLever * (supported ? 0.3f : 1f) * drive.y;
                _lagPitchVel += ap * h;
                _lagPitch += _lagPitchVel * h;
            }
            if (_lagPos.sqrMagnitude > 0.08f * 0.08f)
            {
                _lagPos = _lagPos.normalized * 0.08f;
                _lagVel = Vector3.ProjectOnPlane(_lagVel, _lagPos);
            }
            _lagPitch = Mathf.Clamp(_lagPitch, -10f, 10f);
        }

        /// <summary>
        /// The hand's acceleration as the gun's weight feels it (Boneworks' per-direction limits): a lift works against gravity, so a
        /// heavy gun lags a quick lift more; lowered, gravity helps it along and it lags less. Sideways and forward as they are.
        /// </summary>
        internal static Vector3 LiftDrive(Vector3 handAcc)
        {
            handAcc.y *= handAcc.y > 0f ? LiftLag : LowerLag;
            return handAcc;
        }

        /// <summary>How much more a lift is lagged than a sideways move (and a lowering less): <see cref="LiftDrive"/>.</summary>
        internal const float LiftLag = 1.3f, LowerLag = 0.7f;

        /// <summary>
        /// Per class: one-handed recoil multiplier (two-handed is the baseline), droop in degrees and how fast the gun
        /// follows the wrist (1/s) when held in one hand. Pistols are made for one hand; long and heavy guns are not.
        /// </summary>
        internal static void Handling(WeaponRigData d, Weapon w, out float oneHandRecoil, out float sag, out float follow)
        {
            if (Feel(d, w, out GunPhysics.Handling own))
            {
                oneHandRecoil = own.OneHand; sag = own.Sag; follow = own.Follow; // (this gun's own; the kinds below with the setting off)
                return;
            }
            float length = Mathf.Abs(Vector3.Dot(d.MuzzlePoint - d.GripPoint, d.AimAxis));
            if (d.IsPistol)
            {
                oneHandRecoil = 1.15f; sag = 0f; follow = 60f;
            }
            else if (d.IsMachineGun)
            {
                oneHandRecoil = 2.6f; sag = 11f; follow = 7f;
            }
            else if (IsLauncher(d, w))
            {
                oneHandRecoil = 1.6f; sag = 8f; follow = 8f; // launchers
            }
            else if (d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen || d.Action == ActionType.Manual && w.configuration.projectilesPerShot > 1)
            {
                oneHandRecoil = 2.2f; sag = 6f; follow = 12f; // shotguns
            }
            else if (length < 0.32f)
            {
                oneHandRecoil = 1.5f; sag = 3f; follow = 22f; // SMGs, PDWs
            }
            else
            {
                oneHandRecoil = 1.9f; sag = 5f; follow = 14f; // rifles, DMRs, snipers
            }
        }

        /// <summary>
        /// How this gun handles by its own weight and balance (GunPhysics): the real gun's from the table, for a gun it does not have
        /// guessed from its length. False with the setting off and for launchers the table has not: those keep their kind's numbers
        /// (tuned by hand: they shook, 2026-10-16).
        /// </summary>
        private static bool Feel(WeaponRigData d, Weapon w, out GunPhysics.Handling feel)
        {
            feel = default;
            if (!GunPhysics.On || d.Action == ActionType.Melee || d.Action == ActionType.Throwable)
            {
                return false;
            }
            bool known = GunPhysics.TryGet(d.Key, out GunSpec s);
            if (IsLauncher(d, w))
            {
                if (!known)
                {
                    return false;
                }
                // The kind's tuned numbers, moved a little by what this one weighs against a loaded RPG-7-size tube.
                float weight = Mathf.Clamp(s.Loaded / 7f, 0.35f, 2.2f);
                float root = Mathf.Sqrt(weight);
                feel = new GunPhysics.Handling
                {
                    OneHand = 1.6f,
                    Sag = Mathf.Clamp(8f * root, 5f, 11f),
                    Follow = Mathf.Clamp(8f / root, 6f, 12f),
                    Omega = Mathf.Clamp(12f / root, 9f, 17f),
                    Lever = Mathf.Clamp(0.6f * root, 0.4f, 0.8f)
                };
                return true;
            }
            float mass, balance;
            if (known)
            {
                mass = s.Loaded;
                balance = s.Balance;
            }
            else
            {
                bool shotgun = d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen
                               || d.Action == ActionType.Manual && w != null && w.configuration != null && w.configuration.projectilesPerShot > 1;
                if (d.IsPistol)
                {
                    mass = GunPhysics.PistolMass;
                    balance = 0.03f;
                }
                else
                {
                    GunPhysics.Guess(Mathf.Abs(Vector3.Dot(d.MuzzlePoint - d.GripPoint, d.AimAxis)), d.IsMachineGun, shotgun, out mass, out balance);
                }
            }
            feel = GunPhysics.Feel(mass, balance, d.IsPistol);
            return true;
        }

        /// <summary>This gun's real figures (<see cref="_specKnown"/>: the table has it).</summary>
        private readonly GunSpec _spec;
        private readonly bool _specKnown;

        /// <summary>
        /// What the gun weighs now against loaded: lighter with its magazine out and as its rounds go (a machine gun's belt is a third
        /// of it), so it swings quicker, droops less and kicks harder near empty. 1 for a gun with no figures.
        /// </summary>
        private float WeightShare()
        {
            if (!_specKnown || Ammo == null || !Ammo.UsesDetachableMag)
            {
                return 1f;
            }
            return GunPhysics.WeightShare(_spec, Ammo.MagInserted, Ammo.MagRounds / (float)Mathf.Max(1, Ammo.Capacity));
        }

        // ---------------------------------------------------------------------------------------------

        private readonly GunCollider _gunCollider;
        /// <summary>How far the drawn gun has gone over to where the world holds it (0 at the hand .. 1 at the stand-in).</summary>
        private float _blockBlend;
        private RigidPose _blockedPose;

        /// <summary>Self-test: the drawn gun is held back by the world this frame.</summary>
        internal bool HeldBackByWorld => _blockBlend > 0.5f;

        private bool _wasBlocked;
        /// <summary>Where the weapon's root was drawn last (world), for the next Update's checks (see Update).</summary>
        private RigidPose _renderedRoot;
        private bool _renderedRootSet;
        private float _contactKnockAt = -1f;
        /// <summary>Self-test: knocks felt when the held gun met the world.</summary>
        internal static int ContactKnocks { get; private set; }
        /// <summary>Shadow-only renderers switched off while the weapon is held (given back on release).</summary>
        private readonly List<Renderer> _shadowOnly = new List<Renderer>();

        /// <summary>
        /// A separate third-person model carried in the first-person gun (the ARS guns' 'Body_TP': a whole second MP9 drawn 1.78 m behind
        /// the muzzle, behind the player's head, swinging with the reload animation) is not drawn while held: the flat view never showed
        /// it, in VR it hung in the world (2026-11-14). Not where it is the gun (the Bot Friendly guns), nor where a part the rig uses is
        /// under it. Its renderers go into <paramref name="hidden"/>, given back on release. In either hand (the free hand's too; scout).
        /// </summary>
        internal static void HideSeparateThirdPersonModel(WeaponRig rig, Weapon weapon, List<Renderer> hidden)
        {
            Transform tpModel = weapon != null ? weapon.thirdPersonTransform : null;
            if (rig == null || tpModel == null || tpModel == weapon.transform || rig.GunBody == null || rig.GunBody == tpModel || rig.GunBody.IsChildOf(tpModel)
                || tpModel.IsChildOf(rig.GunBody)
                || System.Linq.Enumerable.Any(new[] { rig.Slide, rig.Magazine, rig.Handle, rig.Bolt, rig.Trigger }, p => p != null && p.IsChildOf(tpModel)))
            {
                return;
            }
            foreach (Renderer r in tpModel.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.forceRenderingOff && !(r is ParticleSystemRenderer))
                {
                    r.forceRenderingOff = true;
                    hidden.Add(r);
                }
            }
        }
        /// <summary>The weapon's casing particles, hidden while held (real cases fly instead).</summary>
        private readonly List<ParticleSystemRenderer> _hiddenCasings = new List<ParticleSystemRenderer>();

        /// <summary>The shadow-only parts the free hand hid, taken with the gun it hands over (it drew them already off: never known here).</summary>
        internal void TakeShadowOnly(List<Renderer> hidden)
        {
            _shadowOnly.AddRange(hidden);
            hidden.Clear();
        }

        /// <summary>A gun handed over from the free hand: what that hand hid is put back when this hold ends.</summary>
        internal void TakeHiddenCasings(List<ParticleSystemRenderer> hidden)
        {
            _hiddenCasings.AddRange(hidden);
            hidden.Clear();
        }

        public void Update()
        {
            if (_lastTapAt >= 0f && Time.unscaledTime >= _lastTapAt)
            {
                _lastTapAt = -1f;
                _system.Rig.Dominant.HapticTell(0.02f, 220f, 0.35f); // (the last-rounds tell's tap: one round left; waves 53, 54)
            }
            if (!_warmthRead)
            {
                _warmthRead = true;
                if (Weapon != null && Warmths.TryGetValue(Weapon, out KeyValuePair<float, float> kept))
                {
                    _warmth = BarrelCool(kept.Key, Time.unscaledTime - kept.Value); // (cooled by the time it was away)
                }
            }
            if (_warmth > 0f || Weapon != null && Weapon.isOverheating)
            {
                // (Real time, as the ticks' own spacing is, held in a pause: game time cooled it ten times slower in slow motion; wave 53.)
                _warmth = BarrelCool(_warmth, GameManager.IsPaused() ? 0f : Time.unscaledDeltaTime);
                if (Weapon != null)
                {
                    if (Warmths.Count > 64)
                    {
                        Warmths.Clear(); // (guns of past matches)
                    }
                    Warmths[Weapon] = new KeyValuePair<float, float>(_warmth, Time.unscaledTime);
                }
                // (Ticks only once the firing has stopped half a second, and not in a pause; off with the setting.)
                if (VRConfig.BarrelTicks.Value && !GameManager.IsPaused() && Time.unscaledTime - Mathf.Max(_lastShotAt, _warmedAt) > 0.5f
                    && BarrelTickDue(_warmth, Time.unscaledTime - _barrelTickAt, Weapon != null && Weapon.isOverheating, out float tickAmp))
                {
                    _barrelTickAt = Time.unscaledTime;
                    _system.Rig.Dominant.HapticTell(0.02f, 160f, tickAmp);
                }
            }
            // Here as well as in SnapHands: that runs only while the gun hand is tracked, and a re-grab made meanwhile took the
            // last hold's pose (hold review, 2026-10-20 night).
            if (_system.Rig.Off.Role != HandRole.Foregrip)
            {
                _supportHoldStarted = false;
            }
            // (Only while the gun hand is tracked: untracked, BeforeRender does not place it again and the gun stood still in the world
            // behind a walking player; per-frame scout, 2026-12-02.)
            if (_renderedRootSet && Weapon != null && Weapon.transform.parent != null && _system.Rig.Dominant.HasPose)
            {
                // The weapon hangs under the game's player, which moved since the weapon was drawn (walking 4 cm a frame,
                // running 8): the hands are still where they were drawn, so the grabs, the magazine's rail and the rack
                // compared a hand against a gun carried on by the step, and while walking or running magazines fell off
                // their rail and grabs missed (user, 2026-10-16: "when walking or running the hands glitch and it's almost
                // impossible to reload"). Back where it was drawn for this frame's checks; BeforeRender places it again.
                _renderedRoot.ApplyTo(Weapon.transform);
            }
            _gunCollider?.Update();
            VRHand main = _system.Rig.Dominant;
            if (main.Held is MagazineProp inHand && inHand.HeldBy == main)
            {
                // The game drew a weapon into a hand holding a magazine (a seat left, a respawn, the weapon button): the
                // magazine is let go. Taking the hand over left it hanging in the air for the rest of the map.
                inHand.Drop(main.ThrowVelocity(), main.AngularVelocity);
            }
            else if (main.Held is Casings.Case)
            {
                HandLoading.LetGoOfRound(main); // (a round in that hand, the same: it went on following the fist inside the drawn gun; scout)
            }
            main.Role = HandRole.Weapon;
            if (main.Model != null)
            {
                main.Model.WeaponGripCurls = Rig.Data.GripCurls;
                main.Model.WeaponGripThumbBase = Rig.Data.GripThumbBase;
                main.Model.WeaponGripThumbCurl = Rig.Data.GripThumbCurl;
                main.Model.WeaponIsPistol = Rig.Data.IsPistol;
                main.Model.WeaponClass = _weaponClass;
            }
            // Not while that hand holds the second weapon: it set the pistol's class for its hand, and this wrote the main gun's
            // over it every frame (an HK416's rifle grip on the free hand's P320; second-weapon hunt, 2026-10-20 night).
            if (_system.Rig.Off.Model != null && (_system.Second == null || _system.Second.Hand != _system.Rig.Off))
            {
                _system.Rig.Off.Model.WeaponSupportCurls = Rig.Data.SupportCurls;
                _system.Rig.Off.Model.WeaponClass = _weaponClass;
            }
            Weapon active = Weapon.GetActiveSubWeapon() ?? Weapon;
            if (active != ActiveWeapon)
            {
                WeaponRig nextRig = active == Weapon ? Rig : SubWeaponRig(active);
                // A fire-mode variant on this model shares its magazine and gun body: the hand on the seated magazine stays on it
                // through the switch (let go there, the glove left the magazine with the grip still closed; round-3 scout). A
                // launcher's own rig lets it go.
                Reload.Release(keepSeatedHold: ReferenceEquals(nextRig, Rig));
                _magnifierFlip.Release();
                ActiveWeapon = active;
                ActiveRig = nextRig;
                ActiveAmmo = active == Weapon ? Ammo : _system.StateFor(active, create: true);
                if (active != Weapon && ReferenceEquals(ActiveRig, Rig) && ActiveAmmo != null && !ReferenceEquals(ActiveAmmo, Ammo))
                {
                    ActiveAmmo.MagazineOf = Ammo; // a fire-mode variant on this model: this gun's magazine is its magazine
                }
                // The game's own count of the one switched to, told now: the two share a magazine in the mod's count, but each
                // has a count of its own in the game, written only while it is the one in use. Fired empty, then reloaded by
                // hand as the other, the first still stood at 0 there: switched back, the counter read 30 and the trigger did
                // nothing, with no click (the game's own "no ammo" comes before the mod's gate; scout, 2026-11-11).
                if (ActiveAmmo != null)
                {
                    ActiveAmmo.Sync();
                }
            }
            UpdateAim();
            _magnifierFlip.Update();
            Reload.Update();
            HoldSlideLockPose();
            LeaveEmptyPose();
            TurnEmittersForward();
        }

        private Transform[] _emitters;
        private readonly HashSet<Transform> _emittersTurned = new HashSet<Transform>();

        /// <summary>
        /// A laser or flashlight that points back past the shooter is turned round to shine along the barrel: the MK18RII's
        /// light and laser lit up the ground behind the player (user, 2026-10-16), its emitters facing about 180 degrees from
        /// the bore. Checked every frame before the game's lasers cast their rays (a script may set them again); one tilted
        /// on purpose (under 120 degrees off) is left alone.
        /// </summary>
        private void TurnEmittersForward()
        {
            if (_emitters == null)
            {
                var found = new List<Transform>();
                foreach (LaserSight l in Weapon.GetComponentsInChildren<LaserSight>(true))
                {
                    found.Add(l.transform);
                }
                foreach (Light l in Weapon.GetComponentsInChildren<Light>(true))
                {
                    if (l.type == LightType.Spot && !found.Contains(l.transform))
                    {
                        found.Add(l.transform);
                    }
                }
                _emitters = found.ToArray();
            }
            if (_emitters.Length == 0 || Rig.GunBody == null)
            {
                return;
            }
            Vector3 aim = Rig.AimWorld;
            foreach (Transform e in _emitters)
            {
                if (e == null || !e.gameObject.activeInHierarchy || Vector3.Angle(e.forward, aim) <= 120f)
                {
                    continue;
                }
                e.localRotation *= Quaternion.Euler(0f, 180f, 0f);
                if (_emittersTurned.Add(e))
                {
                    Log.Info($"{Weapon.name}: '{e.name}' shone backwards, past the shooter; turned round to shine along the barrel.");
                }
            }
        }

        /// <summary>The animator's state (layer 0) last seen at rest with a round loaded, and the one it sat in empty.</summary>
        private int _loadedRestState, _emptyState;

        /// <summary>Self-test: the animator's state now against the loaded rest and empty poses it learned, and the game's round count.</summary>
        internal string AnimatorStateText
        {
            get
            {
                Weapon w = ActiveWeapon;
                if (w == null || !w.HasActiveAnimator() || w.animator.layerCount == 0)
                {
                    return "no animator";
                }
                Animator a = w.animator;
                int now = a.GetCurrentAnimatorStateInfo(0).fullPathHash;
                string which = now == _loadedRestState ? "the loaded rest pose" : now == _emptyState ? "THE EMPTY POSE" : $"state {now:X8}";
                return $"animator in {which}{(a.IsInTransition(0) ? " (in a transition)" : "")}, game rounds {w.ammo}";
            }
        }
        /// <summary>
        /// The loaded and empty poses per weapon type, kept past a holster: a gun drawn empty never learned its loaded pose in
        /// that holding, and the next frames stored the empty pose as the loaded one (255.B1-1).
        /// </summary>
        private static readonly Dictionary<WeaponRigData, (int loaded, int empty)> AnimatorPoses = new Dictionary<WeaponRigData, (int loaded, int empty)>();
        /// <summary>When the game's round count last went from none to some (-1: not waiting to check the pose).</summary>
        private float _refilledAt = -1f;
        private bool _wasEmpty;
        private float _lastShotAt = -10f;

        /// <summary>The animator state <see cref="Settled"/> last saw, since when, on which frame (the watch is frame to frame), and for which.</summary>
        private int _settleState;
        private float _settleSince = -1f;
        private int _settleFrame = -10;
        private bool _settleLoaded;

        /// <summary>
        /// The gun is drawn and sits at rest with a round in: drawn out (the game's unholster over), not reloading, the slide home, a
        /// round counted by the game, half a second after a shot, and its animator in one state, not its empty pose nor a transition,
        /// for a third of a second (watched frame to frame; with no animator, a second of the hold). Copied before that, at the first
        /// frame of a draw, a mod whose animation switches its magazine's rounds on showed them off, and every magazine from the pouch
        /// looked empty in the hand though it went in full (user, 2026-11-03: "when i take a mag and look at them they are empty but
        /// when i ... just insert they are full").
        /// </summary>
        internal bool SettledLoaded => Settled(true);

        /// <summary>The gloves are on the weapon's own grip poses now (each leaves at a wider line than it came on at).</summary>
        private bool _gripPinned, _supportPinned;

        /// <summary>
        /// The gun is drawn and sits shot dry: nothing counted by the game (no round chambered, the magazine empty), not reloading, half a
        /// second after the last shot, its animator in one state for a third of a second, not a transition (its empty pose, as it shows an
        /// empty magazine: MagazineProp.KeepEmptyMagazine).
        /// </summary>
        internal bool SettledEmpty => Settled(false);

        private bool Settled(bool loaded)
        {
            Weapon w = ActiveWeapon;
            if (w == null || !w.unholstered || w.reloading || (loaded ? w.ammo <= 0 || SlideOffset > 0.002f : w.ammo > 0) || Time.unscaledTime - _lastShotAt < 0.6f)
            {
                _settleSince = -1f;
                return false;
            }
            int now = w.HasActiveAnimator() && w.animator.layerCount > 0 ? w.animator.GetCurrentAnimatorStateInfo(0).fullPathHash : 0;
            // (The empty pose only when it is one of its own: a gun whose animator rests the same loaded and empty learned its rest as the
            // empty pose once shot dry, and never counted as settled loaded again.)
            bool emptyPose = loaded && now == _emptyState && _loadedRestState != 0 && _loadedRestState != _emptyState;
            bool moving = now != 0 && (w.animator.IsInTransition(0) || emptyPose);
            if (moving || now != _settleState || loaded != _settleLoaded || _settleSince < 0f || Time.frameCount - _settleFrame > 1)
            {
                _settleState = now;
                _settleLoaded = loaded;
                _settleSince = moving ? -1f : Time.unscaledTime;
            }
            _settleFrame = Time.frameCount;
            return _settleSince >= 0f && Time.unscaledTime - _settleSince >= (now != 0 ? 0.33f : 1f);
        }

        /// <summary>
        /// Many pistols' animators go to an empty pose (slide back) when the last round is fired and leave it only through
        /// the game's reload animation, which a hand reload never plays: racked or released, the slide stayed back until the
        /// first shot (FNX-45 family; user, 2026-10-16). A third of a second after the count goes from none to some, an
        /// animator still in the pose it held empty is sent to the one it last rested in loaded. Guns whose animator leaves
        /// that pose by itself, or never had one, are left alone (the states differ, or they are the same).
        /// A magazine seated in the gun is sent at once: the gun's own magazine is drawn in the frame it seats, and the third of a
        /// second in the empty pose (which hides a magazine's rounds on many mods) showed it empty between the full one in the hand
        /// and the full one after (a see-through magazine's rounds, the BRN180 EO's; user, 2026-11-03: "put the full mag in but the
        /// full mag glitches, becomes empty and then full again when inside the gun").
        /// </summary>
        private void LeaveEmptyPose()
        {
            Weapon w = ActiveWeapon;
            AmmoState ammo = ActiveAmmo;
            if (w == null || ammo == null || !ammo.Participates || !ammo.UsesChamber || !w.HasActiveAnimator() || w.animator.layerCount == 0)
            {
                return;
            }
            Animator a = w.animator;
            if (a.IsInTransition(0) || w.reloading || Reload.IsRacking)
            {
                return;
            }
            WeaponRigData key = ActiveRig != null ? ActiveRig.Data : Rig.Data;
            if (_loadedRestState == 0 && AnimatorPoses.TryGetValue(key, out (int loaded, int empty) known))
            {
                _loadedRestState = known.loaded;
                _emptyState = _emptyState != 0 ? _emptyState : known.empty;
            }
            int now = a.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (w.ammo <= 0)
            {
                if (Time.unscaledTime - _lastShotAt > 0.4f / Mathf.Max(0.05f, Time.timeScale)) // (in game time: the animator runs at the world's pace; wave 41)
                {
                    _emptyState = now;
                    AnimatorPoses[key] = (_loadedRestState, now);
                }
                _wasEmpty = true;
                _refilledAt = -1f;
                return;
            }
            if (_wasEmpty)
            {
                _wasEmpty = false;
                _refilledAt = Time.unscaledTime;
            }
            if (_refilledAt >= 0f)
            {
                if (ammo.SlideLocked)
                {
                    // (Kept until the slide is released or racked: sent to the loaded pose while it is locked, HoldSlideLockPose held
                    // the animator's "loaded ammo" at 0, it went straight back to the empty pose, and with the refill used up nothing
                    // sent it out again at the release: on guns whose animator leaves that pose only by the fire clip the slide stayed
                    // back until the first shot; the user, 2026-11-24: "sometimes it even stays back till the first shot after reloading".)
                    return;
                }
                bool magazineShown = ammo.UsesDetachableMag && ammo.MagInserted;
                if (!magazineShown && Time.unscaledTime - _refilledAt < 0.3f)
                {
                    return;
                }
                _refilledAt = -1f;
                if (now == _emptyState && _loadedRestState != 0 && _loadedRestState != now && a.HasState(0, _loadedRestState))
                {
                    // (Before the animator's update this frame: at once, the magazine's rounds shown as it is drawn.)
                    a.CrossFadeInFixedTime(_loadedRestState, magazineShown ? 0f : 0.08f, 0);
                    Log.InfoOnce($"empty-pose:{Rig.Data.Key}", $"{Rig.Data.Key}: the animator stayed in its empty pose with a round loaded; sent back to its loaded rest pose.");
                }
                return;
            }
            // Never the pose it held empty (a gun drawn empty is still in it for a moment after its first round is in).
            // (0.6 s of game time: in slow motion the shot's slide-back state was still playing at 0.6 real seconds and was learned as the rest; wave 41.)
            if (Time.unscaledTime - _lastShotAt > 0.6f / Mathf.Max(0.05f, Time.timeScale) && now != _emptyState && !ammo.SlideLocked) // (the animator is told 0 with the slide locked: its slide-back pose learned as the loaded one left it back after a refill)
            {
                _loadedRestState = now;
                AnimatorPoses[key] = (now, _emptyState);
            }
        }

        /// <summary>Self-test experiment: -rfvr-noslidepose leaves the animator's "loaded ammo" to the game.</summary>
        private static readonly bool NoSlidePose = System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a.Equals("-rfvr-noslidepose", System.StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Many pistols show the slide locked back from the animator's "loaded ammo" being 0. A fresh magazine in a gun with
        /// its slide locked made the game count the rounds as loaded, and the animator ran the slide forward while the gun
        /// still said RACK (and needed racking). Held at 0 until the slide is released or racked; every frame, because the
        /// release does not always change the round count (and so never told the animator).
        /// </summary>
        private void HoldSlideLockPose()
        {
            if (NoSlidePose)
            {
                return;
            }
            Weapon w = ActiveWeapon;
            AmmoState ammo = ActiveAmmo;
            if (w == null || ammo == null || !ammo.Participates || !w.notifyAnimatorAmmo || !w.HasActiveAnimator())
            {
                return;
            }
            // A belt gun's animator draws its belt by this number: the PKM's takes the belt's last ten rounds off one by one and only
            // puts them back above ten. The gun's count stays at 0 with the bolt locked back, so after running empty the new box's belt was
            // never drawn (user, 2026-11-04: "the magbelt is still gone after the mg was empty and inserting"): told what is in the box,
            // whatever the bolt says.
            // And none while the belt is not on the tray: the MK46's and QJB201's rounds are drawn only by this number (no belt part to hide,
            // the clips park or scale them away), so a fresh box's belt lay there already beside the one in the hand,
            // and the old one stayed when the cover was lifted (reports 274, 312; decoded from the clips, 2026-11-05).
            bool belt = ammo.HasCover && ammo.MagInserted && VRConfig.ReloadNow == ReloadMode.Manual;
            bool onTray = ammo.BeltLaid || !VRConfig.BeltByHand.Value;
            int shown = AmmoState.AnimatorRoundsHome(belt, onTray ? ammo.MagRounds : 0, onTray && ammo.Chambered, ammo.SlideLocked, w.ammo, ammo.HomeOnEmpty);
            if (w.animator.GetInteger(Weapon.LOADED_AMMO_PARAMETER_HASH) != shown)
            {
                w.animator.SetInteger(Weapon.LOADED_AMMO_PARAMETER_HASH, shown);
            }
        }

        /// <summary>
        /// Whether the free hand flips this weapon's magnifier (its part was found and it has a Magnifier key). The aim
        /// button then leaves that magnifier to the hand; a weapon without a found part keeps the button.
        /// </summary>
        public bool MagnifierByHand(Weapon weapon) => _magnifierFlip.HandlesWeapon(weapon);

        /// <summary>Autotest: the free hand's magnifier grip on this gun.</summary>
        internal MagnifierFlip MagnifierGrip => _magnifierFlip;

        /// <summary>The sight the weapon uses right now (its selected sight mode), or null for its only sight.</summary>
        public SightLine CurrentSight
        {
            get
            {
                SightLine[] sights = Rig.Data.Sights;
                if (sights == null || Weapon == null)
                {
                    return null;
                }
                int mode = Weapon.GetSightModeIndex();
                return mode >= 0 && mode < sights.Length ? sights[mode] : sights[0];
            }
        }

        /// <summary>Self-test: how far the nearer eye is from the sight's line (m; MaxValue: no eye within its reach) and the head's angle to it.</summary>
        internal float AimMiss { get; private set; } = float.MaxValue;
        internal float AimAngle { get; private set; }

        /// <summary>
        /// The eye on another of the gun's sights than the selected one: that sight's mode is taken (the game's own NextSightMode, round
        /// to it). A scoped machine gun's mode was its iron sight, which the scope stands over, so looking through the scope was no aim:
        /// its picture stayed off and the aim's hand pose never played (the user, 2026-12-01: "on MGs the scope doesnt work and the aim
        /// hand animation doesnt play"). Modes on one line (a magnifier in or out) take or miss the eye together, so they never flip.
        /// </summary>
        private bool TakeSightLookedThrough(Transform head, Vector3 eyeL, Vector3 eyeR)
        {
            if (Core.AutoTest.Requested)
            {
                return false; // (the self-test sweeps the sight modes itself: its scripted eye passing other sights undid its switches; test review)
            }
            SightLine[] sights = Rig.Data.Sights;
            Weapon w = Weapon != null ? Weapon.GetActiveSubWeapon() ?? Weapon : null; // (as the game switches: the active sub weapon's, its parent's when shared)
            if (sights == null || sights.Length < 2 || w == null || !w.HasAnyAltSightModes())
            {
                return false;
            }
            int now = w.GetSightModeIndex();
            if (now != _sightModeSeen)
            {
                // The mode changed and not by this: the player's own sight button. Left alone for 3 s (else it went straight back to
                // the sight the eye was nearer; review, 2026-12-01).
                if (_sightModeSeen != int.MinValue && !_sightSetByUs)
                {
                    _sightTakenAt = Time.unscaledTime + 2.5f;
                }
                _sightModeSeen = now;
                _sightSetByUs = false;
            }
            if (Time.unscaledTime < _sightTakenAt + 0.5f)
            {
                return false;
            }
            float selectedMiss = AimMiss; // (the selected sight's, measured just before)
            for (int i = 0; i < sights.Length; i++)
            {
                if (i == now || sights[i] == null)
                {
                    continue;
                }
                Vector3 eyePoint = Rig.ToWorld(sights[i].EyePoint);
                Vector3 dir = Rig.DirToWorld(sights[i].EyeDirection);
                float best = float.MaxValue;
                foreach (Vector3 e in Eyes(eyeL, eyeR))
                {
                    Vector3 rel = e - eyePoint;
                    float along = Vector3.Dot(rel, dir);
                    if (along >= -0.6f && along <= 0.15f)
                    {
                        best = Mathf.Min(best, (rel - dir * along).magnitude);
                    }
                }
                // (Clearly nearer than the selected sight's line, a centimetre: lines close together, a magnifier's or a canted dot's
                // beside an iron sight, are not taken from each other.)
                if (best < 0.045f && best < selectedMiss - 0.01f && Vector3.Angle(head.forward, dir) < 25f)
                {
                    for (int step = 0; step < sights.Length && w.GetSightModeIndex() != i; step++)
                    {
                        w.NextSightMode();
                    }
                    // (And its aim's field of view, as the game's own switch does: left at the old mode's, the scope's zoom stayed the iron's.)
                    if (LocalPlayer.controller != null)
                    {
                        LocalPlayer.controller.ChangeAimFieldOfView(w.GetAimFov());
                    }
                    _sightTakenAt = Time.unscaledTime;
                    _sightSetByUs = true;
                    _sightModeSeen = w.GetSightModeIndex();
                    Log.InfoOnce("sighttaken:" + Rig.Data.Key, $"{Rig.Data.Key}: the eye on its sight {i} (mode {now} selected): that sight's mode taken.");
                    return w.GetSightModeIndex() == i;
                }
            }
            return false;
        }

        private float _sightTakenAt = -10f;
        private int _sightModeSeen = int.MinValue;
        private bool _sightSetByUs;
        private float _nearAimSince = -1f;
        private float _gameAimMissSince = -1f;

        /// <summary>The missed-aim and game-aim lines said for this held gun (a flag: a key built each frame to ask the log was garbage each frame).</summary>
        private bool _missedAimSaid, _gameAimSaid;

        /// <summary>
        /// Once a gun: the mod aims but the game has not taken the aim for half a second (its own aim pose and scope follow the game's): logged
        /// with why the game may refuse it (a reload flag left set, CanBeAimed false). For the MGs whose aim pose never played (2026-12-01).
        /// </summary>
        private void WatchGameAim(bool aim)
        {
            Weapon w = Weapon != null ? Weapon.GetActiveSubWeapon() ?? Weapon : null;
            if (!aim || w == null || w.aiming || _gameAimSaid)
            {
                _gameAimMissSince = -1f;
                return;
            }
            if (_gameAimMissSince < 0f)
            {
                _gameAimMissSince = Time.unscaledTime;
            }
            else if (Time.unscaledTime - _gameAimMissSince > 0.5f)
            {
                _gameAimSaid = true;
                Log.InfoOnce("gameaim:" + Rig.Data.Key, $"{Rig.Data.Key}: aimed through its sight but the game has not taken the aim: reloading {w.reloading}, can be aimed {w.CanBeAimed()}, "
                    + $"its actor aiming {(w.user != null ? w.user.IsAiming().ToString() : "no actor")}.");
            }
        }

        /// <summary>
        /// Once a gun: the head held behind the gun looking along it (within 18 cm of the bore, 20 degrees of it) for half a second with no
        /// aim taken is logged with how far the eye was from the sight, for the guns whose aim never comes (the user's MGs, 2026-12-01).
        /// </summary>
        private void WatchMissedAim(Transform head, bool aim)
        {
            if (aim || _missedAimSaid)
            {
                _nearAimSince = -1f;
                return;
            }
            Vector3 axis = Rig.AimWorld, muzzle = Rig.ToWorld(Rig.Data.MuzzlePoint);
            Vector3 rel = head.position - muzzle;
            bool behind = -Vector3.Dot(rel, axis) > 0.2f && Vector3.ProjectOnPlane(rel, axis).magnitude < 0.18f && Vector3.Angle(head.forward, axis) < 20f;
            if (!behind)
            {
                _nearAimSince = -1f;
                return;
            }
            if (_nearAimSince < 0f)
            {
                _nearAimSince = Time.unscaledTime;
            }
            else if (Time.unscaledTime - _nearAimSince > 0.5f)
            {
                _missedAimSaid = true;
                Weapon w = Weapon;
                Log.InfoOnce("missedaim:" + Rig.Data.Key, $"{Rig.Data.Key}: the head held behind the gun along its barrel, no aim taken: the eye {(AimMiss < 1f ? $"{AimMiss * 100f:0.0} cm" : "far")} off the sight line "
                    + $"(4.5 at most), {AimAngle:0} deg off it (25 at most); {(Rig.Data.HasEyePoint ? "an eye point" : "no eye point: the bore line")}, {(Rig.Data.Sights != null ? Rig.Data.Sights.Length : 0)} sight(s), mode {(w != null ? w.GetSightModeIndex() : -1)}.");
            }
        }

        private void UpdateAim()
        {
            Transform head = _system.Rig.Head;
            WeaponRigData d = Rig.Data;
            Vector3 eyeL = head.position - head.right * 0.032f;
            Vector3 eyeR = head.position + head.right * 0.032f;
            bool aim;
            if (d.HasEyePoint)
            {
                // Either eye on the sight line, anywhere from a cheek weld to arms-length behind the sights. With several
                // sights (a magnifier flipped in, a canted dot) the selected one's line.
                SightLine sight = CurrentSight;
                Vector3 eyePoint = Rig.ToWorld(sight != null ? sight.EyePoint : d.EyePoint);
                Vector3 dir = Rig.DirToWorld(sight != null ? sight.EyeDirection : d.EyeDirection);
                float best = float.MaxValue;
                foreach (Vector3 e in Eyes(eyeL, eyeR))
                {
                    Vector3 rel = e - eyePoint;
                    float along = Vector3.Dot(rel, dir);
                    if (along < -0.6f || along > 0.15f)
                    {
                        continue;
                    }
                    best = Mathf.Min(best, (rel - dir * along).magnitude);
                }
                float angle = Vector3.Angle(head.forward, dir);
                aim = Aiming ? best < 0.07f && angle < 35f : best < 0.045f && angle < 25f;
                AimMiss = best;
                AimAngle = angle;
                if (!aim && TakeSightLookedThrough(head, eyeL, eyeR))
                {
                    aim = true; // (its picture and the game's aim follow from the next frame on, with the mode switched)
                }
            }
            else
            {
                Vector3 muzzle = Rig.ToWorld(d.MuzzlePoint);
                Vector3 axis = Rig.AimWorld;
                float best = float.MaxValue;
                foreach (Vector3 e in Eyes(eyeL, eyeR))
                {
                    Vector3 rel = e - muzzle;
                    float behind = -Vector3.Dot(rel, axis);
                    if (behind < 0.1f || behind > 0.8f)
                    {
                        continue;
                    }
                    best = Mathf.Min(best, Vector3.ProjectOnPlane(rel, axis).magnitude);
                }
                float angle = Vector3.Angle(head.forward, axis);
                aim = Aiming ? best < 0.09f && angle < 35f : best < 0.06f && angle < 25f;
            }
            if (aim && !Aiming)
            {
                _system.Rig.Dominant.Haptic(0.012f, 160f, 0.18f); // the sight taken: a light tick (85-agent review)
            }
            Aiming = aim;
            WatchMissedAim(head, aim);
            WatchGameAim(aim);
        }

        private readonly Vector3[] _eyes = new Vector3[2];

        private Vector3[] Eyes(Vector3 left, Vector3 right)
        {
            _eyes[0] = left;
            _eyes[1] = right;
            return _eyes;
        }

        public void FlashCounter(string message) => _counter.Flash(message);

        /// <summary>Called by the off-hand grab logic.</summary>
        public void SetTwoHanded(bool on) => TwoHanded = on;

        /// <summary>
        /// The last-rounds tell (invention, 2026-12-08, with feel the fill): each shot's thump in the hand thins as the magazine runs low,
        /// from 30% of it down to 60% of its strength, and the shot that leaves one round gives a second short tap after it. Felt without a
        /// look or a counter. Not for a gun of under five rounds (a shotgun's few, a launcher's one).
        /// </summary>
        internal static void LastRounds(int left, int capacity, out float scale, out bool lastTap)
        {
            scale = 1f;
            lastTap = false;
            if (capacity < 5 || left < 0)
            {
                return;
            }
            lastTap = left == 1;
            scale = Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(left / (capacity * 0.3f)));
        }

        /// <summary>When the last-rounds tell's second tap comes (-1: none due).</summary>
        private float _lastTapAt = -1f;

        // ---- barrel ticks (invention, 2026-12-08, wave 52) --------------------------------------------------------------------------
        // Each shot warms the gun; when the firing stops, the hand feels the barrel tick as it cools, closer together and stronger the
        // hotter it got, fading over some 15 s. Overheated (the game's own state), fast and hard: felt as too hot to fire, no text needed.

        /// <summary>The warmth after one more shot (0 to 1: about nine shots from cold to hot).</summary>
        internal static float BarrelShot(float warmth) => Mathf.Min(1f, Mathf.Max(0f, warmth) + 0.12f);

        /// <summary>One shot's warmth into this gun's barrel (the akimbo pair's second pistol: the one gun to the game).</summary>
        internal void WarmBarrel()
        {
            if (VRConfig.BarrelTicks.Value)
            {
                _warmth = BarrelShot(_warmth);
                _warmedAt = Time.unscaledTime; // (its own time: the first pistol's slide states read _lastShotAt)
            }
        }

        private float _warmedAt = -10f;

        /// <summary>The warmth after <paramref name="dt"/> seconds of cooling (game time: held in a pause), none below 2%.</summary>
        internal static float BarrelCool(float warmth, float dt)
        {
            float w = warmth * Mathf.Exp(-Mathf.Max(0f, dt) / 12f);
            return w < 0.02f || float.IsNaN(w) ? 0f : w;
        }

        /// <summary>A cooling tick due <paramref name="sinceTick"/> s after the last one, and its strength; none for a gun under 25% warm.</summary>
        internal static bool BarrelTickDue(float warmth, float sinceTick, bool overheated, out float amplitude)
        {
            float w = overheated ? 1f : warmth;
            amplitude = 0.15f + 0.35f * w; // (played with VRHand.HapticTell: spread above the floor on Touch; waves 53, 54)
            if (!overheated && w < 0.25f)
            {
                return false;
            }
            return sinceTick >= (overheated ? 0.2f : Mathf.Lerp(0.9f, 0.3f, w));
        }

        private float _warmth, _barrelTickAt = -10f;
        private bool _warmthRead;

        /// <summary>
        /// Each gun's warmth and when it was last set (real time), kept past a holster or a pass to the other hand: a new HeldWeapon started
        /// cold while the barrel was still hot (wave 53). Cooled by the time away when drawn again.
        /// </summary>
        private static readonly Dictionary<Weapon, KeyValuePair<float, float>> Warmths = new Dictionary<Weapon, KeyValuePair<float, float>>();

        /// <param name="fired">The weapon that fired: this one or its under-barrel / sub weapon (which kicks as itself).</param>
        public void OnShot(Weapon fired)
        {
            _lastShotAt = Time.unscaledTime;
            // A sub weapon kicks as itself: its own rig, class and one-handed multiplier, not the parent's (an under-barrel
            // launcher on a rifle got the rifle's gentle floor and climb; a fire-mode variant shares the parent rig and so
            // reads the same as it did).
            Weapon sub = fired != null && fired != Weapon ? fired : null;
            WeaponRig firedRig = sub != null ? SubWeaponRig(sub) : Rig;
            WeaponRigData fd = firedRig.Data;
            WeaponClass kind = sub != null ? ClassOf(firedRig, sub) : _weaponClass;
            float oneHand = _oneHandRecoil;
            if (sub != null)
            {
                Handling(fd, sub, out oneHand, out _, out _);
            }
            Weapon.Configuration c = (fired != null ? fired : Weapon).configuration;
            float strength = VRConfig.RecoilStrength.Value;
            if (Shouldered)
            {
                strength *= kind == WeaponClass.Launcher ? 0.9f : 0.75f; // the shoulder takes part of it (little of a launcher's)
            }
            if (Supported)
            {
                // The support hand takes its share, a long gun's foregrip and a pistol cupped in two hands alike: the setting's
                // (a pistol's fixed 0.6, the setting's old default, kept 40% off at 0 and at 1; round-5 scout). The same at the default 0.4.
                strength *= 1f - VRConfig.TwoHandRecoilReduction.Value;
                strength *= SpreadKick(HandSpread());
            }
            else
            {
                strength *= fd.Handgun ? oneHand : oneHand * (1f - VRConfig.TwoHandRecoilReduction.Value);
            }
            _recoilRested = sub == null && Rested(fd, kind);
            if (_recoilRested)
            {
                strength = Mathf.Min(strength, VRConfig.RecoilStrength.Value) * RestedKick;
                if (!fd.SaidRested)
                {
                    fd.SaidRested = true;
                    Log.InfoOnce("rested:" + fd.Key, $"{fd.Key}: fired laid on something solid, the kick halved ({(fd.BipodFoot.sqrMagnitude > 0f ? "on its bipod" : "under the support hand")}).");
                }
            }
            if (sub == null && !Supported && Braced())
            {
                strength *= BracedKick;
                if (!fd.SaidBraced && (fd.SaidBraced = true))
                Log.InfoOnce("braced:" + fd.Key, $"{fd.Key}: fired from a seat with the free hand braced on the vehicle, the kick {BracedKick * 100f:0}%.");
            }
            float kick = ShotKick(c, fd, kind, out float climbShare);
            if (sub == null && kind != WeaponClass.Launcher)
            {
                kick *= Mathf.Pow(WeightShare(), -0.4f); // (the last rounds of a belt from a lighter gun: as GunPhysics.Kick's weight)
            }
            float random = Mathf.Clamp(c.randomKick, 0f, 5f);
            // Critically damped spring peak = v0 / (omega * e), omega ~ 12 (StepRecoil): ~0.9 m/s per kick unit gives ~2.7 cm
            // back, ~180 deg/s per kick unit ~5.4 degrees of muzzle climb per shot, before the hand factors (a rifle in two
            // hands about 3.5 degrees and 2 cm, in one hand about 9; a pistol in one hand about 10). The stiffer spring and
            // smaller impulses before made it a 1-degree flick hardly anyone saw in the headset (Tasks 238). A pistol's kick is
            // more flip than push, a heavy rifle's more push than flip.
            _recoilPosVel += new Vector3(0f, 0.1f * kick, -0.9f * kick * Mathf.Max(0.3f, 2f - climbShare)) * strength;
            // A suppressor's weight out at the muzzle holds its flip down a little (c.loud off: the game's suppressed guns).
            // (Where the gun's own figures are known, its suppressor's weight is in its climb already: GunPhysics.Climb.)
            float muzzleWeight = c.loud || sub == null && _specKnown && _spec.Device == MuzzleDevice.Suppressor ? 1f : SuppressedClimb;
            _recoilRotVel += new Vector2(-(180f * kick * climbShare * muzzleWeight + Random.Range(0f, 40f * random)), Random.Range(-25f, 25f) * random) * strength;
            PeakShotImpulse = Mathf.Max(PeakShotImpulse, 180f * kick * climbShare * muzzleWeight * strength);
            _burstClimb = AddBurstClimb(_burstClimb, kick * climbShare * muzzleWeight * strength, Random.Range(-1f, 1f) * random * strength);
            // A little twist about the bore with each shot (H3VR's rotation kicks have roll too): a pistol in one hand most, held in
            // two hands or a shoulder much less.
            _recoilRollVel += Random.Range(-1f, 1f) * RollKick * kick * strength * (Supported || Shouldered ? 0.4f : 1f);

            // (Softer with the kick taken: braced or rested, the hand's thump was as full as ever while the gun moved less; scout.)
            float amp = Mathf.Clamp01((0.35f + kick * 0.15f) * Mathf.Clamp(strength / Mathf.Max(0.01f, VRConfig.RecoilStrength.Value), 0.5f, 1f));
            Weapon shotBy = fired != null ? fired : Weapon;
            if (kind != WeaponClass.Launcher && shotBy != null && shotBy.configuration != null)
            {
                if (VRConfig.BarrelTicks.Value)
                {
                    _warmth = BarrelShot(_warmth); // (barrel ticks: the burst warms it)
                }
                // (A pair's first pistol by its own rounds: the game's count is both pistols'; wave 53.)
                bool pairFirst = shotBy == Weapon && Ammo != null && Ammo.Partner != null;
                LastRounds(pairFirst ? Ammo.Loaded : shotBy.ammo, pairFirst ? Ammo.Capacity + 1 : shotBy.configuration.ammo, out float tell, out bool lastTap);
                amp *= tell; // (the thump thins as the magazine runs low: the last-rounds tell)
                if (lastTap)
                {
                    _lastTapAt = Time.unscaledTime + 0.07f; // (one round left: a second short tap after this shot's)
                }
            }
            _system.Rig.Dominant.Haptic(kind == WeaponClass.Launcher ? 0.18f : 0.03f + kick * 0.01f, kind == WeaponClass.Launcher ? 90f : 180f, amp);
            if (kind == WeaponClass.Launcher && !TwoHanded)
            {
                _system.Rig.Off.Haptic(0.12f, 90f, amp * 0.6f); // the whole launcher thumps, whichever hand is on it
            }
            _system.Rig.ShakeView(kick * (c.loud ? 1f : 0.6f) * Mathf.Clamp01(VRConfig.RecoilStrength.Value)); // a suppressed gun jolts less (Tasks 211); none with recoil off (settings scout)
            if (TwoHanded)
            {
                _system.Rig.Off.Haptic(0.03f, 160f, amp * 0.7f);
            }
            _triggerResetDue = !c.auto;
            Reload.OnShot();
            _magnifierFlip.OnShot();
            // The action throws the case out with the shot: a self-loading gun (or any gun with assisted reloading, whose
            // fire animation works the bolt), or one with no ammo to count (an infinite-ammo gatling still throws cases;
            // its flat casing particles are hidden like every other gun's).
            if (ActiveAmmo != null && ActiveAmmo.Participates ? ActiveAmmo.CyclesItself : ActiveRig.Data.Action == ActionType.NoAmmo)
            {
                Casings.Eject(this);
            }
        }

        /// <summary>What a gun laid on something solid still kicks, of a shouldered gun's.</summary>
        private const float RestedKick = 0.5f;

        /// <summary>A shot braced: the free hand holding on to the vehicle the player sits in (its frame, a door, a handle).</summary>
        private const float BracedKick = 0.7f;

        private static readonly Collider[] BraceHits = new Collider[16];

        /// <summary>
        /// The brace grip (invention 4 of 2026-11-14, from real gunnery's bracing against the hull): seated in a vehicle, the free
        /// hand closed within 6 cm of that vehicle's own colliders takes part of the kick, as a passenger in a helicopter's door holds
        /// on and fires. Asked at a shot only.
        /// </summary>
        private bool Braced()
        {
            Actor me = Util.GameContext.PlayerActor;
            Vehicle v = me != null && me.IsSeated() && me.seat != null ? me.seat.vehicle : null;
            VRHand off = _system.Rig.Off;
            if (v == null || off == null || !off.Tracked || off.Role != HandRole.Free || off.Held != null || !off.GrabHeld)
            {
                return false;
            }
            // (Not the bodies' layers, the player's own or the gun's stand-in: seated, his own hitboxes may hang under the vehicle.)
            int n = Physics.OverlapSphereNonAlloc(off.PalmCentre, 0.06f, BraceHits, ~PropPhysics.BodyMask, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                Collider c = BraceHits[i];
                if (c != null && !PropPhysics.IsPlayerCollider(c) && !GunCollider.IsStandIn(c)
                    && (c.attachedRigidbody != null && c.attachedRigidbody == v.rigidbody || c.transform.IsChildOf(v.transform)))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// A long gun laid on something solid: its bipod's feet, or the gun under the support hand, just above a level surface, the gun itself
        /// about level. A machine gun on a ledge or fired lying down kicked as hard as one held in the air. One short ray, at a shot.
        /// </summary>
        internal bool Rested(WeaponRigData d, WeaponClass kind)
        {
            if (d.Handgun || kind == WeaponClass.Launcher || AutoTest.Requested || Rig.DirToWorld(d.Up).y < 0.7f)
            {
                return false;
            }
            bool bipod = d.BipodFoot.sqrMagnitude > 0f;
            Vector3 foot = bipod ? d.BipodFoot : d.HasSupportPoint ? d.SupportPoint : Vector3.Lerp(d.GripPoint, d.MuzzlePoint, 0.5f);
            return PropPhysics.SurfaceUnder(Rig.ToWorld(foot) + Vector3.up * 0.03f, bipod ? 0.19f : 0.13f); // (a bipod's foot is read folded where a mod's key unfolds it: legs of 15 cm)
        }

        private static readonly Dictionary<GameObject, Projectile> Projectiles = new Dictionary<GameObject, Projectile>();

        /// <summary>A projectile prefab's Projectile, looked up once a prefab (it was asked at every shot; perf scout).</summary>
        internal static Projectile ProjectileOf(GameObject prefab)
        {
            if (prefab == null)
            {
                return null;
            }
            if (!Projectiles.TryGetValue(prefab, out Projectile p) || p == null && Projectiles.Count > 256)
            {
                if (Projectiles.Count > 256)
                {
                    Projectiles.Clear(); // (prefabs of content unloaded since: started anew)
                }
                p = prefab.GetComponent<Projectile>();
                Projectiles[prefab] = p;
            }
            return p;
        }

        /// <summary>
        /// How hard one shot kicks, in kick units (1: about 1.4 cm back and 3.4 degrees of climb before the hand factors):
        /// the most of the flat game's kick, the round's own push (its damage, muzzle speed and pellets stand in for calibre
        /// and load) and a floor for the kind of gun. Many mods leave the flat kick near nothing and shake the view with the
        /// fire animation instead, which VR does not play: their pistols and sniper rifles hardly moved in the hand.
        /// <paramref name="climbShare"/>: how much of it is muzzle flip (1 as before; a pistol more, a bolt rifle less).
        /// </summary>
        internal static float ShotKick(Weapon.Configuration c, WeaponRigData d, WeaponClass kind, out float climbShare)
        {
            float flat = Mathf.Clamp(c.kickback, 0f, 10f);
            float round = 0f;
            Projectile p = ProjectileOf(c.projectilePrefab);
            if (p != null && p.configuration != null)
            {
                float pellets = Mathf.Pow(Mathf.Max(1, c.projectilesPerShot), 0.7f);
                float power = Mathf.Clamp(p.configuration.damage * pellets / 60f, 0.25f, 3.5f);
                round = power * Mathf.Clamp(Mathf.Sqrt(Mathf.Max(p.configuration.speed, 1f) / 500f), 0.6f, 1.5f);
            }
            bool shotgun = c.projectilesPerShot > 1 && (d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen || d.Action == ActionType.Manual);
            bool boltRifle = d.CyclesByHand && !shotgun && kind == WeaponClass.Rifle;
            float floor;
            switch (kind)
            {
                case WeaponClass.Pistol: floor = 0.9f; climbShare = 1.8f; break; // flips up in the hand
                case WeaponClass.MachineGun: floor = 0.7f; climbShare = 0.9f; break;
                // A launcher throws the tube up and back hard (user, 2026-10-16: "actually add more recoil when shot").
                case WeaponClass.Launcher: floor = 2.6f; climbShare = 1f; break;
                default:
                    floor = shotgun ? 1.6f : boltRifle ? 1.5f : 0.7f;
                    climbShare = boltRifle ? 0.85f : 1f;
                    break;
            }
            float kick = Mathf.Max(flat, round, floor);
            if (kind == WeaponClass.Launcher)
            {
                kick *= 1.4f;
            }
            else if (GunPhysics.TryGet(d.Key, out GunSpec s) && s.Impulse > 0f)
            {
                // This gun's real kick, its round's push against its weight: the floors above stand in for guns nothing is known of.
                bool pistol = kind == WeaponClass.Pistol;
                climbShare *= GunPhysics.Climb(s.Bore, s.Length, s.Balance, pistol, s.Device);
                return Mathf.Clamp(GunPhysics.Blend(GunPhysics.Kick(s.Impulse, s.Loaded, pistol, s.Device), Mathf.Max(flat, round), s.Sure), 0.3f, 10f);
            }
            return Mathf.Clamp(kick, 0.5f, 10f);
        }

        /// <summary>
        /// A push on the gun from the hands working it (world velocity in m/s, muzzle dip in deg/s): racking tugs it toward
        /// the pull, a slide slamming home or a magazine seating jolts it. The recoil spring takes it and settles it back.
        /// Light guns move more than heavy ones.
        /// </summary>
        internal void Nudge(Vector3 velocityWorld, float dip = 0f)
        {
            if (Time.timeScale <= 0f)
            {
                return; // (paused with slowed hands the springs stand still: nudges summed and came out as one jolt on unpause; scout)
            }
            float mass = _specKnown && _spec.Loaded > 0f ? Mathf.Clamp(Mathf.Pow(GunPhysics.RifleMass / (_spec.Loaded * WeightShare()), 0.45f), 0.5f, 1.5f)
                : Rig.Data.Handgun ? 1.3f : Rig.Data.IsMachineGun ? 0.6f : 1f;
            Vector3 local = Runtime.RigidPose.Conjugate(GripWorld.rotation) * velocityWorld;
            _recoilPosVel += Vector3.ClampMagnitude(local * mass, 0.5f);
            _recoilRotVel.x += dip * mass;
        }

        /// <summary>Self-test: the furthest the gun was moved off the hand (metres) since <see cref="ResetKick"/>.</summary>
        internal float PeakShift { get; private set; }

        private Quaternion _steadyRot;
        private bool _steadyInit;
        private float _steadyWeight;
        private Quaternion _steadyPrevRaw;
        private float _steadyHandSpeed;
        private Vector3 _steadyOmega;
        /// <summary>The steadying setting of the current (or last) aim: the scope's through a magnifier, the aim's on iron sights.</summary>
        private float _steadyStrength;

        /// <summary>Self-test: how far (degrees) the steadied aim is behind the hand now.</summary>
        internal float SteadyLag { get; private set; }

        /// <summary>
        /// Aiming through a magnifying sight, or down iron sights or a red dot (AimSteadying, 2026-10-19), the hands' small shake is steadied (Tasks 230): at 4x a tremor of a tenth of a
        /// degree shook the picture by most of a degree. A one-euro style filter on the gun's turn: slow motion (a tremor) is
        /// smoothed, the more the stronger the zoom; a deliberate swing is followed at once; the gun never trails the hand by
        /// more than 5 degrees. Eased in and out with the aim; recoil is added after it, not smoothed.
        /// </summary>
        private Quaternion SteadyThroughScope(Quaternion gunRot, float dt)
        {
            float zoom = Aiming && Weapon != null ? 60f / Mathf.Max(1f, Weapon.GetAimFov()) : 1f;
            // Through a magnifier the scope setting; aimed down iron sights or a red dot (no magnification) the aim setting
            // (2026-10-19, user: "scope stabilisation when aiming because the guns shake very much (when not shooting) because
            // of my hands"; unsteadied, a 1 cm tremor of the off hand turned the barrel about 2.4 deg). The same filter: a
            // shake at 1x is cut above about 1.7 Hz, a swing opens it up to 8 Hz.
            float strength = zoom > 1.8f ? VRConfig.ScopeSteadying.Value : Aiming ? VRConfig.AimSteadying.Value : 0f;
            // The ramp is an on/off level in and out with the aim; the setting scales it at the end (2026-10-19). It used to be
            // the setting itself, eased again by the smoothstep below: 25% then gave about 16% of the filter, not a quarter.
            float want = strength > 0f && Aiming ? 1f : 0f;
            if (_weaponClass == WeaponClass.Launcher && VRConfig.ScopeSteadying.Value > 0f)
            {
                // A launcher is steadied whenever it is held, as through a 3x sight: a metre of tube on the shoulder showed
                // every tremor of the hands (user, 2026-10-16). A swing is still followed at once; recoil is not smoothed.
                zoom = Mathf.Max(zoom, 3f);
                strength = VRConfig.ScopeSteadying.Value;
                want = 1f;
            }
            if (want > 0f)
            {
                // Kept while it eases out after the aim, so the ease-out is smooth; eased itself: a sight switched at the eye changed it at once,
                // and the gun and its next shot stepped by the filter's lag in one frame.
                _steadyStrength = _steadyWeight > 0f ? Mathf.MoveTowards(_steadyStrength, strength, dt * 3f) : strength;
            }
            _steadyWeight = Mathf.MoveTowards(_steadyWeight, want, dt * 5f);
            // A snap turn turns the whole rig, the gun with it, in one frame: started again there, not followed as a swing (the
            // 5-degree cap held the aim up to 5 degrees behind for a tenth of a second; support hunt, 2026-10-20).
            if (!_steadyInit || _steadyWeight <= 0f || RavenfieldVR.Rig.VRRig.LastSnapFrame == Time.frameCount)
            {
                _steadyRot = gunRot;
                _steadyPrevRaw = gunRot;
                _steadyOmega = Vector3.zero;
                _steadyHandSpeed = 0f;
                _steadyInit = true;
                SteadyLag = 0f;
                return gunRot;
            }
            // The hand's own turn, frame to frame, low-passed at about 2 Hz (Tasks 230 and 249.11, 2026-10-18). The speed was
            // the filter's lag over the frame time: a slow drift settled at 2.2 Hz on a 45 Hz headset and 2.9 Hz on a 90 Hz
            // one, not the 1.6 Hz floor, so the steadying depended on the refresh rate. Now the cutoff follows the hand's
            // speed and does not flicker with the frame time.
            // The turn is low-passed as a signed vector and only then its size is taken (2026-10-19). Its size each frame was
            // the shake's mean turn rate: a degree at 10 Hz read as about 40 deg/s, so the shake itself opened the cutoff and
            // the bigger the shake, the less it was steadied. Signed, the two halves of a shake cancel; a steady swing reads
            // the same as before.
            Quaternion turn = gunRot * Runtime.RigidPose.Conjugate(_steadyPrevRaw);
            turn.ToAngleAxis(out float turnDeg, out Vector3 turnAxis);
            if (turnDeg > 180f)
            {
                turnDeg -= 360f; // the shorter way round
            }
            // A NaN axis would stick in the filter for the whole aim, so it reads as no turn (GunCollider and PoseSampler guard
            // the same call the same way).
            Vector3 omega = Mathf.Abs(turnDeg) > 1e-5f && !float.IsNaN(turnAxis.x) && !float.IsInfinity(turnAxis.x)
                ? turnAxis * (turnDeg / Mathf.Max(dt, 1e-4f))
                : Vector3.zero;
            _steadyPrevRaw = gunRot;
            _steadyOmega += (omega - _steadyOmega) * (1f - Mathf.Exp(-2f * Mathf.PI * 2f * dt));
            _steadyHandSpeed = _steadyOmega.magnitude;
            // Cutoff frequency: 1 Hz for a tremor at 4x (lower at higher zoom), up to 8 Hz for a swing.
            // The zoom lowers the tremor's end only (2026-10-19, task 290): it divided the whole range, so at 12x a swing's ceiling
            // was 3.3 Hz and a pan at 30 deg/s trailed 2.5 deg (1.2 now); the shake is cut as before (0.65 Hz at 12x).
            float cutoff = Mathf.Lerp(1.6f / Mathf.Sqrt(Mathf.Clamp(zoom, 1.8f, 12f) / 2f), 8f, Mathf.InverseLerp(4f, 60f, _steadyHandSpeed));
            float alpha = 1f - Mathf.Exp(-2f * Mathf.PI * cutoff * dt);
            _steadyRot = Quaternion.Slerp(_steadyRot, gunRot, alpha);
            if (Quaternion.Angle(_steadyRot, gunRot) > 5f)
            {
                _steadyRot = Quaternion.RotateTowards(gunRot, _steadyRot, 5f);
            }
            // The setting is applied once, after the ease: at 1 the steadying is the full filter, as before; 0.25 is a quarter.
            float w = _steadyWeight * _steadyWeight * (3f - 2f * _steadyWeight) * _steadyStrength;
            Quaternion result = Quaternion.Slerp(gunRot, _steadyRot, w);
            SteadyLag = Quaternion.Angle(result, gunRot);
            return result;
        }

        /// <summary>
        /// The recoil spring's stiffness (critically damped) by how the gun is held: 90 one-handed long gun, 150 one hand otherwise (as
        /// before), 210 with the second hand on it, 200 shouldered in one hand and 260 with both, 320 laid on something solid. Higher settles sooner.
        /// </summary>
        internal static float RecoveryStiffness(bool oneHandLong, bool supported, bool shouldered, bool rested)
        {
            if (rested)
            {
                return 320f;
            }
            if (shouldered)
            {
                return supported ? 260f : 200f;
            }
            if (supported)
            {
                return 210f;
            }
            return oneHandLong ? 90f : 150f;
        }

        /// <summary>
        /// What a burst leaves of the climb (degrees: x up as the kick, negative; y aside): each shot's kick is back in a quarter second,
        /// but a little of it stays and adds up over quick shots, as hands that cannot quite bring it back (H3VR's full auto walks up).
        /// It bleeds off at a fifth of the kick's own recovery rate: held well (both hands, the shoulder, rested) a burst stays
        /// on target, a long gun in one hand climbs off it.
        /// </summary>
        private Vector2 _burstClimb;

        /// <summary>How quickly (1/s) the burst's climb bleeds off at a recoil spring's stiffness: 1.5/s one-handed long gun, 5.3/s rested.</summary>
        internal static float BurstRecovery(float stiffness) => stiffness / 60f;

        /// <summary>The burst's climb after one more shot of kick <paramref name="climb"/> and sideways <paramref name="aside"/> (-1..1 times the gun's random kick): up to <see cref="BurstClimbMax"/> degrees, each shot adding less near it.</summary>
        internal static Vector2 AddBurstClimb(Vector2 burst, float climb, float aside)
        {
            float room = Mathf.Clamp01(1f + burst.x / BurstClimbMax); // (burst.x is negative: up)
            burst.x = Mathf.Max(burst.x - BurstClimbPerKick * climb * room, -BurstClimbMax);
            burst.y = Mathf.Clamp(burst.y + 0.25f * aside * room, -BurstClimbMax * 0.4f, BurstClimbMax * 0.4f);
            return burst;
        }

        /// <summary>Degrees of lasting climb per unit of kick (a rifle in two hands about 0.4 a shot), and the most a burst climbs.</summary>
        internal const float BurstClimbPerKick = 0.7f, BurstClimbMax = 9f;

        /// <summary>
        /// How far apart the hands hold a supported long gun (m, grip to support palm): 0 for a pistol or one hand. The further, the
        /// longer the lever the support hand steadies it with (H3VR and real rifles: a hand out on the handguard against one at the
        /// magazine well).
        /// </summary>
        private float HandSpread() =>
            Supported && !Rig.Data.Handgun ? Vector3.Distance(_system.Rig.Off.Palm.position, GripWorld.position) : 0f;

        /// <summary>The kick's share by the hands' spread: 1.1 with them 12 cm apart or less, 0.9 at 40 cm or more, 1 (as before) at 0 (not two-handed).</summary>
        internal static float SpreadKick(float spread) =>
            spread <= 0f ? 1f : Mathf.Lerp(1.1f, 0.9f, Mathf.InverseLerp(0.12f, 0.4f, spread));

        /// <summary>
        /// The arm tiring under a long gun held out in one hand (0 fresh, 1 tired): it builds over <see cref="FatigueBuild"/> seconds of
        /// such holding and is gone in <see cref="FatigueRest"/> once a second hand, the shoulder or a lowered gun takes the weight.
        /// Tired, the droop is up to <see cref="FatigueSag"/> more and the muzzle wavers up to <see cref="FatigueTremor"/> degrees.
        /// </summary>
        /// <remarks>Kept from -0.2 (rested: the first 4 s held out cost nothing) to 1; only its part above 0 shows.</remarks>
        private float _fatigue = -0.2f;

        /// <summary>When <see cref="_fatigue"/> was last stepped (unscaled time).</summary>
        private float _fatigueAt;

        /// <summary>The gun was held out the last frame <see cref="_fatigue"/> was stepped.</summary>
        private bool _fatigueHolding;

        internal const float FatigueBuild = 20f, FatigueRest = 3f, FatigueSag = 0.6f, FatigueTremor = 0.6f;

        /// <summary>The arm's tiredness after <paramref name="dt"/> more seconds, holding a long gun out in one hand or not (the first 4 s cost nothing).</summary>
        internal static float StepFatigue(float fatigue, bool holdingOut, float dt) =>
            holdingOut ? Mathf.Min(1f, fatigue + dt / FatigueBuild) : Mathf.Max(-0.2f, fatigue - dt * 1.2f / FatigueRest);

        /// <summary>How tired the arm shows: 0 to 1.</summary>
        private float Tired => Mathf.Max(0f, _fatigue);

        /// <summary>A suppressed gun's climb against the same gun's unsuppressed (the weight at its muzzle).</summary>
        internal const float SuppressedClimb = 0.85f;

        /// <summary>How many steps a recoil spring takes over <paramref name="dt"/>: 8 ms each at most (8 steps at most, the frame's 50 ms cap).</summary>
        internal static int SpringSteps(float dt) => Mathf.Clamp(Mathf.CeilToInt(dt / 0.008f), 1, 8);

        /// <summary>
        /// One critically damped spring (stiffness <paramref name="k"/>) over <paramref name="dt"/>, stepped as StepRecoil steps the
        /// kick's: for the offline checks that it settles and does not grow in a long frame.
        /// </summary>
        internal static void SpringStep(ref float x, ref float v, float k, float dt)
        {
            int steps = SpringSteps(dt);
            float h = dt / steps, c = 2f * Mathf.Sqrt(k);
            for (int i = 0; i < steps; i++)
            {
                v += (-k * x - c * v) * h;
                x += v * h;
            }
        }

        /// <summary>The furthest (m) the kick pushes the gun off the hand, however long the burst.</summary>
        internal const float RecoilPushMax = 0.06f;

        /// <summary>The kick's twist about the bore (degrees) and its speed: a spring of its own, as stiff as the climb's.</summary>
        private float _recoilRoll, _recoilRollVel;

        /// <summary>The twist's speed (deg/s) per unit of kick at most, either way: about 1.5 degrees on a pistol in one hand.</summary>
        internal const float RollKick = 50f;

        /// <summary>Where the drawn grip was last frame against the hand (m), for <see cref="WatchOffHand"/>.</summary>
        private Vector3 _lastGripOff;
        private float _offHandSaidAt = -10f;
        private int _offHandFrames;
        private int _offHandSaid;

        /// <summary>
        /// A drawn gun that jumps away from the hand (more than 4 cm in a frame, ending more than 6 cm off it) is logged with what moved
        /// it: the user, 2026-11-28: "some guns when held and moved around sometimes glitch out of the hand, double barrels I think".
        /// At most every 2 s, 20 a session.
        /// </summary>
        private void WatchOffHand(Vector3 handPos, Vector3 gripDrawn, bool passing)
        {
            Vector3 off = gripDrawn - handPos;
            float jump = (off - _lastGripOff).magnitude;
            _lastGripOff = off;
            if (_offHandFrames < 30)
            {
                _offHandFrames++; // (not in its first half second: from zero, a heavy gun's draw-time sag read as a jump; first-frame scout)
                return;
            }
            if (jump < 0.04f || off.magnitude < 0.06f || _offHandSaid >= 20 || Time.unscaledTime - _offHandSaidAt < 2f || Time.timeScale <= 0f)
            {
                return;
            }
            _offHandSaidAt = Time.unscaledTime;
            _offHandSaid++;
            Log.Info($"{Rig.Data.Key}: the drawn gun jumped {jump * 100f:0.0} cm off the hand ({off.magnitude * 100f:0.0} cm now): weight lag {_lagPos.magnitude * 100f:0.0} cm, "
                     + $"recoil {_recoilWorld.magnitude * 100f:0.0} cm, world block {_blockBlend:0.00}, "
                     + $"{(_blockBlend > 0.05f ? $"(by {_gunCollider?.ContactName ?? "?"}), " : "")}two-hand steer {_twoHandBlend:0.00}, droop {_sagWeight:0.00}, tired {Tired:0.00}{(passing ? ", held where passed" : "")}, hinge {HingeOpenness:0.00}, "
                     + $"support {_system.Rig.Off.Role}, speed {_system.Rig.Dominant.BodyRelativeVelocity.magnitude:0.0} m/s.");
        }

        /// <summary>How much of a shouldered gun's climb turns about the stock's butt rather than the grip (1 = the butt stays put).</summary>
        internal const float ShoulderPivotShare = 0.75f;

        /// <summary>The last shot was fired laid on something solid (its kick halved): its recovery is the rested one until it settles.</summary>
        private bool _recoilRested;

        private void StepRecoil(float dt)
        {
            // Critically damped springs: snappy kick, quick settle. A long gun in one hand comes back down more slowly (and
            // climbs more: the kick is stronger one-handed, see _oneHandRecoil).
            // The stiffness by how it is held (RecoveryStiffness): the kick stays in view long enough to be seen and felt, and comes back in about
            // a quarter second.
            // Recovery by how it is held (H3VR's grip-state recovery: none, foregrip, two hands; docs/research/h3vr-gun-feel.md): one
            // hand on a long gun slowest, a pistol in one hand as before, a second hand on it quicker, a stock in the shoulder quicker
            // still, laid on something solid quickest. The push back settles a little before the muzzle's climb (the hands take it).
            bool oneHandLong = VRConfig.WeaponWeight.Value && !Rig.Data.Handgun && !Supported && !Shouldered;
            float stiffness = RecoveryStiffness(oneHandLong, Supported, Shouldered, _recoilRested);
            if (Supported && !Rig.Data.Handgun)
            {
                stiffness *= 2f - SpreadKick(HandSpread()); // hands far apart bring it back quicker too
            }
            float posStiffness = stiffness * 1.25f;
            // In steps of 8 ms at most (SpringStep): the stiffer springs (up to 400) in one 50 ms step of a hitch grew instead of
            // settling (review, 2026-11-28; the old 150 just stayed stable). Each axis on its own, critically damped.
            SpringStep(ref _recoilPos.x, ref _recoilPosVel.x, posStiffness, dt);
            SpringStep(ref _recoilPos.y, ref _recoilPosVel.y, posStiffness, dt);
            SpringStep(ref _recoilPos.z, ref _recoilPosVel.z, posStiffness, dt);
            SpringStep(ref _recoilRot.x, ref _recoilRotVel.x, stiffness, dt);
            SpringStep(ref _recoilRot.y, ref _recoilRotVel.y, stiffness, dt);
            SpringStep(ref _recoilRoll, ref _recoilRollVel, stiffness, dt);
            if (Mathf.Abs(_recoilRoll) > 8f)
            {
                _recoilRoll = Mathf.Sign(_recoilRoll) * 8f;
                _recoilRollVel = Mathf.Sign(_recoilRoll) == Mathf.Sign(_recoilRollVel) ? 0f : _recoilRollVel; // (the way out spent, as the climb's)
            }
            _burstClimb *= Mathf.Exp(-BurstRecovery(stiffness) * dt);
            if (_recoilRested && _recoilRot.sqrMagnitude < 0.01f && _recoilRotVel.sqrMagnitude < 1f && _recoilPos.sqrMagnitude < 1e-6f)
            {
                _recoilRested = false; // settled: what nudges it next (a rack, a magazine) settles as the hold is now
            }
            // At the limits the way out is spent too: left in, a big kick sat pinned there about a tenth of a second until it had bled off,
            // and came back from a flat top rather than a curve (motion scout, 2026-11-04).
            // (6 cm at most: one-handed long bursts piled up to 12 and the gun stood 14 cm off the hand, the apc45 in the log of 2026-12-01.)
            if (_recoilPos.sqrMagnitude > RecoilPushMax * RecoilPushMax)
            {
                Vector3 way = _recoilPos.normalized;
                _recoilPos = way * RecoilPushMax;
                _recoilPosVel -= way * Mathf.Max(0f, Vector3.Dot(_recoilPosVel, way));
            }
            if (_recoilRot.sqrMagnitude > 25f * 25f)
            {
                Vector2 way = _recoilRot.normalized;
                _recoilRot = way * 25f;
                _recoilRotVel -= way * Mathf.Max(0f, Vector2.Dot(_recoilRotVel, way));
            }
            float climbNow = Mathf.Abs(_recoilRot.x);
            if (climbNow > PeakKick)
            {
                _peakAt = Time.unscaledTime;
                SettleSeconds = -1f;
            }
            else if (SettleSeconds < 0f && PeakKick > 0.2f && climbNow < PeakKick * 0.1f)
            {
                SettleSeconds = Time.unscaledTime - _peakAt; // back within a tenth of its climb
            }
            PeakKick = Mathf.Max(PeakKick, climbNow);
            PeakBack = Mathf.Max(PeakBack, -_recoilPos.z);
            PeakShift = Mathf.Max(PeakShift, _recoilPos.magnitude);
        }

        /// <summary>Self-test: the largest muzzle climb (degrees) and push back (metres) since <see cref="ResetKick"/>.</summary>
        internal float PeakKick { get; private set; }
        internal float PeakBack { get; private set; }
        internal void ResetKick()
        {
            PeakKick = PeakBack = PeakShotImpulse = PeakShift = 0f;
            SettleSeconds = -1f;
            _burstClimb = Vector2.zero; // (each measured shot on its own: a burst's lasting climb is not carried into the next)
        }

        /// <summary>Self-test: seconds from the climb's peak back to a tenth of it since <see cref="ResetKick"/> (-1: not back yet). How quickly the hold brings it back.</summary>
        internal float SettleSeconds { get; private set; } = -1f;
        private float _peakAt;

        /// <summary>Self-test: the strongest muzzle-climb impulse one shot gave (deg/s) since <see cref="ResetKick"/>, whenever it fired.</summary>
        internal float PeakShotImpulse { get; private set; }

        // ---------------------------------------------------------------------------------------------

        public void BeforeRender()
        {
            VRHand main = _system.Rig.Dominant;
            VRHand off = _system.Rig.Off;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            // (At the world's pace with slowed hands, as all they hold: at real speed the kick sprang back while the world crawled; scout.)
            StepRecoil(VRConfig.SlowedHands ? dt * Time.timeScale : dt); // also while untracked, so shots in a tracking gap do not bank up into one big jolt
            if (!main.HasPose)
            {
                // Never tracked yet: the game's pose stays, but the magazine, slide and hinge still show their real
                // state, and time-driven mechanics (a magazine leaving the well) must not freeze mid-air.
                Reload.StepParts();
                ApplyPartOverrides();
                Reload.BeforeRender();
                Sounds.Update(); // a mechanical sound's slice still fades out at its end (it stopped there at full level: a click)
                _counter?.BeforeRender(ActiveAmmo); // (its number and its flash's time go on: they froze until tracking came back; HUD scout)
                _scope?.BeforeRender(false, allowNear: false); // (the lens's camera off with no hand to aim: it kept rendering a second scene; scope scout)
                if (_modeScopes != null)
                {
                    foreach (VRScope modeLens in _modeScopes)
                    {
                        modeLens?.BeforeRender(false, allowNear: false); // (a magnifier mode's lens too: its camera went on drawing; wave 31)
                    }
                }
                return;
            }
            // A support hand that loses tracking (hidden behind the gun from the headset's cameras) still holds: the two-hand aim eases
            // out over a third of a second, not a tenth, which swung the barrel by the whole steer in a blink (support hunt, 2026-10-20).
            _twoHandBlend = Mathf.MoveTowards(_twoHandBlend, TwoHanded && off.Tracked ? 1f : 0f, dt * (!TwoHanded ? 6f : !off.Tracked ? 3f : 6f)); // (taken too over a sixth of a second: in a tenth the grab swung as the let-go did; aiming scout. Let go: back to the wrist's line over a sixth of a second; in a tenth, 10 to 25 degrees swung at up to 300 deg/s)

            WeaponRigData d = Rig.Data;
            RigidPose hand = HoldFrame(main, d);
            // Passed to this hand where it held it (WeaponSystem.PassHoldNow): the grip where it was against this hand, not in it.
            RigidPose? passHold = _system.PassHoldNow(Weapon);
            if (passHold.HasValue)
            {
                hand = hand.Multiply(passHold.Value);
                _twoHandBlend = 0f; // (the two-handed steer eases in once it is held by its grip again, not all at once)
            }
            var gripInGun = GripFrame(d);
            Quaternion gunRot = (hand.rotation * Runtime.RigidPose.Conjugate(gripInGun.rotation));

            // (Not while held where the hand took it: steered about the grip behind that hand, the gun left it.)
            if (_twoHandBlend > 0f && d.HasSupportPoint && !d.IsPistol && !passHold.HasValue)
            {
                Vector3 dirGun = (d.SupportPoint - d.GripPoint).normalized;
                Vector3 dirWorld = off.PalmCentre - hand.position; // palm centre to palm centre, as the support point is
                if (dirWorld.sqrMagnitude > 1e-6f && dirGun.sqrMagnitude > 0.5f)
                {
                    // Up from the gun hand's palm (the thumb's side), as worldFrame takes it from the hand: a palm saved
                    // rolled on the gun rolled the gun by that much when the off hand took the handguard (sandbox review).
                    Quaternion gunFrameBase = Quaternion.LookRotation(dirGun, gripInGun.rotation * Vector3.up);
                    Quaternion worldFrame = OpenVRMath.SafeLookRotation(dirWorld.normalized, hand.Up);
                    Quaternion twoHand = worldFrame * Runtime.RigidPose.Conjugate(gunFrameBase);
                    // Eased in and out: taking or letting go of the handguard no longer starts and stops the turn at full speed.
                    float e = _twoHandBlend * _twoHandBlend * (3f - 2f * _twoHandBlend);
                    // Only from a hand ahead of the grip, along the barrel the gun hand holds: drawn back past the grip (the hold
                    // lets go only at 60 cm of stretch), the support hand swung the barrel round at the player and flipped it. And
                    // faded in from 3 to 8 cm apart instead of off below 5 cm at once: choked up, the aim jumped by the whole steer
                    // in one frame (support hunt, 2026-10-20).
                    float ahead = Vector3.Dot(dirWorld.normalized, gunRot * dirGun);
                    e *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.2f, 0.3f, ahead))
                         * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.03f, 0.08f, dirWorld.magnitude))
                         // (And faded out as the line between the palms comes along the gun palm's up: there the roll is not defined and
                         // the gun rolled half a turn crossing it; two-hand scout, 2026-12-01.)
                         * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.8f, 0.97f, Mathf.Abs(Vector3.Dot(dirWorld.normalized, hand.Up)))));
                    gunRot = Quaternion.Slerp(gunRot, twoHand, e);
                }
            }
            if (_stockButt.HasValue)
            {
                // Where the player puts the stock, for the shoulder check below (the gun body on the grip at the hand).
                _buttFromHand = hand.position + gunRot * (_stockButt.Value - d.GripPoint);
                _buttFromHandSet = true;
            }

            // Weight: unsupported long guns droop and trail the wrist a little; supported they follow it exactly. The droop
            // comes and goes over a quarter of a second: switched on and off at once, setting the stock in the shoulder or
            // taking the handguard snapped the gun up by the whole droop (up to 11 degrees), and a stock held at the edge
            // of the shoulder pocket made it flick.
            // A snap turn turns the rig, the hand and the gun in one frame: what trails the hand in the world (the droop's turn,
            // the weight's lag) is turned with it. Left where it was, a long gun in one hand went on pointing the old way and
            // swung the snap's whole angle after the hand over a quarter second (half a second for a machine gun), 8 cm beside
            // the hand at most (scout, 2026-11-11; the steadied aim already starts again there).
            if (RavenfieldVR.Rig.VRRig.LastSnapFrame == Time.frameCount && _snapCarried != Time.frameCount)
            {
                _snapCarried = Time.frameCount;
                Transform rigRoot = RavenfieldVR.Rig.VRRig.Instance != null ? RavenfieldVR.Rig.VRRig.Instance.Root : null;
                Quaternion snap = Quaternion.AngleAxis(RavenfieldVR.Rig.VRRig.LastSnapDegrees, rigRoot != null ? rigRoot.up : Vector3.up);
                _carriedRot = snap * _carriedRot;
                _lagPos = snap * _lagPos;
                _lagVel = snap * _lagVel;
            }
            float sagWant = VRConfig.WeaponWeight.Value && !Supported && !Shouldered && _sagDegrees > 0f && !passHold.HasValue ? 1f : 0f;
            _sagWeight = _sagWeight < 0f ? sagWant : Mathf.MoveTowards(_sagWeight, sagWant, dt * 4f); // drawn: as it should be at once
            // (Held out: not lowered, the muzzle more than about 37 degrees below level, where the arm hangs. Put away or dropped,
            // the arm rests for as long as it was.)
            float sinceTired = Time.unscaledTime - _fatigueAt;
            _fatigueAt = Time.unscaledTime;
            // (Not in a pause: the match stands still, and so does the arm, neither tiring nor resting; it rested over a pause before,
            // against this very rule; slow-motion scout, 2026-12-01.)
            if (Time.timeScale > 0f)
            {
                if (sinceTired > 0.2f)
                {
                    // A hitch of under a second goes on as the arm was; longer, the gun was put away and the arm rested (review, 2026-11-28).
                    _fatigue = StepFatigue(_fatigue, sinceTired < 1f && _fatigueHolding, sinceTired);
                }
                else
                {
                    _fatigueHolding = sagWant > 0f && VRConfig.ArmFatigue.Value && Vector3.Dot(gunRot * d.AimAxis, Vector3.up) > -0.6f;
                    _fatigue = StepFatigue(_fatigue, _fatigueHolding, dt);
                }
            }
            if (_sagWeight > 0f)
            {
                float w = _sagWeight * _sagWeight * (3f - 2f * _sagWeight);
                Vector3 pitchAxis = gunRot * Vector3.Cross(d.Up, d.AimAxis).normalized;
                Quaternion target = Quaternion.AngleAxis(_sagDegrees * Mathf.Sqrt(WeightShare()) * w * (1f + FatigueSag * Tired), pitchAxis) * gunRot;
                if (Tired > 0.01f)
                {
                    // A tiring arm wavers: slow, a fraction of a degree, up and down more than aside.
                    float t = Time.unscaledTime * 1.3f, amp = FatigueTremor * Tired * w;
                    target = Quaternion.AngleAxis((Mathf.PerlinNoise(t, 3.7f) - 0.5f) * 2f * amp, pitchAxis)
                             * Quaternion.AngleAxis((Mathf.PerlinNoise(8.1f, t) - 0.5f) * 1.4f * amp, gunRot * d.Up) * target;
                }
                if (!_carriedInit)
                {
                    _carriedRot = target;
                    _carriedInit = true;
                }
                _carriedRot = Quaternion.Slerp(_carriedRot, target, 1f - Mathf.Exp(-_followRate * dt));
                gunRot = Quaternion.Slerp(target, _carriedRot, w); // the trail fades with the droop
            }
            else
            {
                _carriedRot = gunRot;
                _carriedInit = true;
            }

            StepInertia(main, dt);
            if (main.Model != null && _lagPos.sqrMagnitude > 1e-8f)
            {
                main.Model.FollowOffset = _lagPos; // the hand stays on the grip of the lagging gun
                main.Model.FollowFrame = Time.frameCount;
            }
            if (Mathf.Abs(_lagPitch) > 1e-3f)
            {
                Vector3 pitchAxis = gunRot * Vector3.Cross(d.Up, d.AimAxis).normalized;
                gunRot = Quaternion.AngleAxis(_lagPitch, pitchAxis) * gunRot;
            }

            gunRot = SteadyThroughScope(gunRot, dt);

            // Recoil rotates the gun about its grip and pushes it back along the barrel: in the bore's frame (the palm's
            // frame is the same unless a sandbox pose turned the hand on the gun; then the kick followed the fingers).
            Vector2 kicked = Vector2.ClampMagnitude(_recoilRot + _burstClimb, 25f); // (the kick's own 25 degrees for the sum too: with a burst on top it reached 34; settings scout)
            Quaternion recoil = Quaternion.Euler(kicked.x, kicked.y, _recoilRoll);
            Quaternion boreInGun = Quaternion.LookRotation(d.AimAxis, d.Up);
            Quaternion boreFrame = gunRot * boreInGun * recoil;
            Quaternion unkicked = gunRot;
            gunRot = boreFrame * Runtime.RigidPose.Conjugate(boreInGun);
            Quaternion aimFrame = gunRot * gripInGun.rotation;
            _recoilWorld = boreFrame * _recoilPos;
            if (_stockButt.HasValue && kicked.sqrMagnitude > 1e-4f && Shouldered)
            {
                // In the shoulder the gun climbs about the stock's butt, not the grip (H3VR's shouldered rifle): the butt stays in the
                // pocket and the grip and hand rise with the muzzle. Mostly, not wholly: the shoulder gives a little.
                Vector3 arm = _stockButt.Value - d.GripPoint;
                _recoilWorld += (unkicked * arm - gunRot * arm) * ShoulderPivotShare;
            }
            else if (kicked.sqrMagnitude > 1e-4f)
            {
                // Not in a shoulder, the hand's wrist is the pivot: a few centimetres behind and below the grip, so the gun rises a
                // little with its flip as a pistol does in a real hand. Less with a second hand on it (the arms make a frame).
                Vector3 arm = -d.AimAxis * 0.05f - d.Up * 0.04f;
                _recoilWorld += (unkicked * arm - gunRot * arm) * (Supported ? 0.35f : 0.7f);
            }
            Vector3 gripWorld = hand.position + _lagPos + _recoilWorld;
            var desiredGunBody = new RigidPose(gripWorld - gunRot * d.GripPoint, gunRot);
            HandGunBody = desiredGunBody;

            // The world holds the gun back (a wall, a crate, the ground, a sandbag it rests on): it is drawn where its physics
            // stand-in is stopped, not inside the obstacle where the hand is; the glove on the weapon's own grip pose stays
            // on it. The stand-in always chases the hand, so the gun comes back to the hand as soon as it is free.
            if (_gunCollider != null)
            {
                _gunCollider.SetHandPose(desiredGunBody);
                RigidPose held = default;
                bool blocked = VRConfig.WorldCollision.Value && _gunCollider.TryBlockedPose(out held);
                if (blocked)
                {
                    _blockedPose = held;
                }
                if (blocked && !_wasBlocked && Time.unscaledTime - _contactKnockAt > 0.25f)
                {
                    // The gun meeting a wall, a crate or the ground is felt, not only seen: a short knock, harder the faster
                    // the hand came in (at most four a second).
                    _contactKnockAt = Time.unscaledTime;
                    float amp = Mathf.Clamp01(0.2f + main.BodyRelativeVelocity.magnitude * 0.35f); // (the hand's own speed: in a car at 25 m/s every touch knocked full; seat weapons scout)
                    main.Haptic(0.02f, 90f, amp);
                    if (TwoHanded)
                    {
                        off.Haptic(0.02f, 90f, amp * 0.6f);
                    }
                    ContactKnocks++;
                }
                _wasBlocked = blocked;
                // (Out over a twentieth of a second, as in: at a tenth, the gun was drawn toward the last held-back pose, up to 30 cm off the
                // hand, for a moment after the hand was free; collision scout, 2026-12-01.)
                _blockBlend = Mathf.MoveTowards(_blockBlend, blocked ? 1f : 0f, dt * (blocked ? 25f : 20f));
                if (_blockBlend > 0f)
                {
                    float e = _blockBlend * _blockBlend * (3f - 2f * _blockBlend);
                    desiredGunBody = new RigidPose(Vector3.Lerp(desiredGunBody.position, _blockedPose.position, e),
                        Quaternion.Slerp(desiredGunBody.rotation, _blockedPose.rotation, e));
                    gripWorld = desiredGunBody.TransformPoint(d.GripPoint);
                    aimFrame = desiredGunBody.rotation * gripInGun.rotation;
                }
            }
            GripWorld = new RigidPose(gripWorld, aimFrame);
            WatchOffHand(hand.position, gripWorld, passHold.HasValue);

            // Anchor: put the root where it has to be for the (animated) gun body to land on desiredGunBody.
            Transform root = Weapon.transform;
            RigidPose rootNow = RigidPose.Of(root);
            RigidPose gunInRoot = rootNow.Inverse().Multiply(RigidPose.Of(Rig.GunBody));
            desiredGunBody.Multiply(gunInRoot.Inverse()).ApplyTo(root);
            _renderedRoot = RigidPose.Of(root);
            _renderedRootSet = true;

            bool part = Core.PerfProbe.Part("held: parts and hands"); // (timed apart in a profiled run)
            // Each of the three on its own too: a 40 ms frame in it, once, about a second into a draw, named none of them (2026-10-25).
            bool step = part && Core.PerfProbe.Part("held: parts and hands: parts");
            Reload.StepParts();
            if (step)
            {
                Core.PerfProbe.End("held: parts and hands: parts");
            }
            step = part && Core.PerfProbe.Part("held: parts and hands: overrides");
            ApplyPartOverrides();
            if (step)
            {
                Core.PerfProbe.End("held: parts and hands: overrides");
            }
            step = part && Core.PerfProbe.Part("held: parts and hands: hands");
            SnapHands(main, off);
            if (step)
            {
                Core.PerfProbe.End("held: parts and hands: hands");
            }
            if (part)
            {
                Core.PerfProbe.End("held: parts and hands");
            }
            // The reload first (it sets this frame's keep-out and held palm for the gloves), then the arm: solved before it,
            // the arm went to last frame's glove placement (255.I2-7).
            part = Core.PerfProbe.Part("held: reload");
            Reload.BeforeRender();
            if (part)
            {
                Core.PerfProbe.End("held: reload");
            }
            if (_armIK != null && _armIK.Active)
            {
                foreach (Renderer r in _ammoArms)
                {
                    if (r != null && r.enabled)
                    {
                        r.enabled = false;
                        _armsOff.Add(r);
                    }
                }
                _armIK.Solve();
                // Only the glove whose arm the weapon draws gives way to it (the model's right arm is the gun arm): a model
                // with one arm chain hid both gloves, and the other hand was invisible for the whole hold.
                if (main.Model != null)
                {
                    main.Model.Suppressed = ArmDrawn(_armRightBones);
                }
                if (off.Model != null)
                {
                    off.Model.Suppressed = ArmDrawn(_armLeftBones);
                }
            }
            else
            {
                HideArms();
            }

            Sounds.Update();
            if (_scope != null)
            {
                int scopeMode = Weapon.GetSightModeIndex();
                // Another magnified mode: its lens on its own line. And back from one to a mode without a line of its own: built for the
                // line it left, the lens kept that mode's magnification (lens scout, 2026-11-08).
                // (Only into a magnified mode: to the red dot or the irons the lens is hidden, and each switch built a lens (a camera, a mesh, its
                // materials) for nothing; scope scout, 2026-12-02. The mode left stays set, so the way back builds the right one.)
                bool magnifiedNow = Rig.Data.Sights == null || Rig.Data.Sights.Length < 2 || Weapon.GetAimFov() < 40f;
                if (magnifiedNow && scopeMode != _scopeMode && (HasOwnLine(Rig, scopeMode) || HasOwnLine(Rig, _scopeMode)))
                {
                    _scope.Destroy();
                    _scope = null; // (a rebuild that throws leaves no destroyed lens to draw: it threw every frame, the rest of this pass skipped)
                    _scopeMode = scopeMode;
                    _scope = LensFor(_system.Rig, Rig, scopeMode);
                }
                // With several sight modes the lens shows only in a magnified one: switched to the red dot or the irons, its
                // dark disc stayed over them for as long as the weapon was held.
                bool magnified = magnifiedNow;
                _scope?.SetShown(magnified); // (none if its rebuild could not make one)
                if (magnified)
                {
                    _scope?.BeforeRender(Aiming);
                }
            }
            UpdateScopeLenses();
            UpdateModeScopes();
            _counter.BeforeRender(ActiveAmmo);
            DrawDebugZones();
        }

        private static bool HasOwnLine(WeaponRig rig, int mode) =>
            rig.Data.Sights != null && mode >= 0 && mode < rig.Data.Sights.Length && rig.Data.Sights[mode].Magnified;

        /// <summary>
        /// The lens for the sight mode in use: on that mode's own line where it has one. Drawn with its magnifier selected, a gun's lens was built
        /// on the first sight's eye point and dimmed as the eye sat on the magnifier's line; drawn in red dot, the same magnifier was right (scopes scout, 2026-11-06).
        /// </summary>
        private static VRScope LensFor(VRRig vrRig, WeaponRig rig, int mode) =>
            SafeLens(rig, () => HasOwnLine(rig, mode) ? new VRScope(vrRig, rig, rig.Data.Sights[mode]) : new VRScope(vrRig, rig));

        /// <summary>
        /// A lens, or none if it cannot be made (its picture's texture refused on a card short of memory at 2048): thrown out of the
        /// draw, the whole gun lost the mod's handling for the session, not only its lens (optics scout, 2026-11-12). Its iron sights stay.
        /// </summary>
        private static VRScope SafeLens(WeaponRig rig, System.Func<VRScope> make)
        {
            if (LensFailed.Contains(rig.Data.Key))
            {
                return null;
            }
            try
            {
                return make();
            }
            catch (System.Exception e)
            {
                LensFailed.Add(rig.Data.Key);
                Log.WarnOnce("lens-failed:" + rig.Data.Key, $"{rig.Data.Key}: its scope lens could not be made, the gun is used without it: {e.Message}");
                return null;
            }
        }

        private static readonly System.Collections.Generic.HashSet<string> LensFailed = new System.Collections.Generic.HashSet<string>();

        private int _modeOptic = -1;

        /// <summary>The mod's lens for one sight mode (its own method: a lambda in the loop made a closure every frame for each mode; scout).</summary>
        private VRScope MakeModeLens(SightLine line) => SafeLens(Rig, () => new VRScope(_system.Rig, Rig, line)); // whether the model has an optic for its narrower sight modes (-1: not looked yet)

        private void UpdateModeScopes()
        {
            if (_modeScopes == null)
            {
                return;
            }
            int mode = Weapon.GetSightModeIndex();
            if (_modeOptic < 0)
            {
                // A narrower mode with no optic of its own in the model is only the flat game's zoom: its lens was a second disc
                // floating in front of the red dot, a visor that was not there (user, 2026-10-20 night: "some guns have a 2nd
                // visor ... happens on the patriot"; the PATRIOT TAC's Spec Ops mode). Only a gun whose model has one gets a
                // lens: parts the sight mode moves in (a magnifier flipping behind the dot) or a magnifier named in the model.
                // (Not a scope model alone: added in Tasks 365 for a 1x-4x scope, it put the mod's lens, with its duplex reticle, over the real scope of
                // every gun with a scope tube and a narrower mode, which is only the flat game's zoom on a gun that never had a 2D scope; user,
                // 2026-11-08: "some guns still get a vanilla scope over tehir real one".)
                // (A part moving with the mode counts only when it is a magnifier: the M417A2's real scope has parts that move with its
                // modes, and the mod's lens with its duplex was drawn in front of that scope, a second, "vanilla" one; the user,
                // 2026-11-14: "the scope is doubled ... remove the vanilla scope".)
                bool movingMagnifier = false;
                foreach (int[] path in Rig.Data.SightPartPaths)
                {
                    Transform part = WeaponRig.Resolve(Weapon.transform, path);
                    movingMagnifier |= part != null && MagnifierFlip.NamedAsMagnifier(part.name);
                }
                _modeOptic = movingMagnifier || _magnifierFlip.Part != null ? 1 : 0;
                // (Nor over a sight that draws its own reticle, as the main lens: a mode's lens put the duplex over it, the vanilla-looking
                // picture over the real one the main lens stopped drawing in Tasks 367; lens scout, 2026-11-08.)
                if (_modeOptic == 1 && VRScope.HasOwnReticle(Weapon, Rig))
                {
                    _modeOptic = 0;
                    Log.InfoOnce("modelens-own:" + Rig.Data.Key, $"{Rig.Data.Key}: its sight draws its own reticle: no lens of the mod's for its narrower sight mode.");
                }
                else if (_modeOptic == 0)
                {
                    Log.InfoOnce("modelens-none:" + Rig.Data.Key, $"{Rig.Data.Key}: its narrower sight mode has no optic in the model (no part moves with the mode, no magnifier): no lens of the mod's is drawn for it.");
                }
            }
            for (int i = 0; i < _modeScopes.Length; i++)
            {
                SightLine line = Rig.Data.Sights[i];
                bool wanted = i == mode && line.Magnified && _modeOptic == 1;
                if (wanted && _modeScopes[i] == null && !LensFailed.Contains(Rig.Data.Key)) // (failed once: not asked again each frame, a closure each time; scout)
                {
                    _modeScopes[i] = MakeModeLens(line);
                    if (_modeScopes[i] == null)
                    {
                        continue;
                    }
                    Log.InfoOnce($"modelens:{Rig.Data.Key}:{i}", $"{Rig.Data.Key}: the mod's lens drawn for sight mode {i} ({line.Fov:0} degrees), "
                                                                + $"{(Rig.Data.SightPartPaths.Count > 0 ? "parts move with the mode" : "a magnifier in the model")}.");
                }
                if (_modeScopes[i] != null)
                {
                    _modeScopes[i].SetShown(wanted);
                    if (wanted)
                    {
                        _modeScopes[i].BeforeRender(Aiming);
                    }
                }
            }
        }

        /// <summary>
        /// A kit carried like a bag (it throws an ammo box or medipack): no glove is shown on it; the bag hangs from the
        /// hand the way the game shows it.
        /// </summary>
        private readonly bool _isKit;
        /// <summary>Throwables already put in the fist by their middle (once per analysis).</summary>
        private static readonly HashSet<WeaponRigData> GrenadeInFist = new HashSet<WeaponRigData>();
        /// <summary>Hand-sized throwables held by their middle, with their half thickness (m).</summary>
        private static readonly Dictionary<WeaponRigData, float> InFistHollow = new Dictionary<WeaponRigData, float>();

        /// <summary>The grip's frame in the gun body: at the grip point, turned as the hand holds it (its saved turn, else along the bore).</summary>
        internal static RigidPose GripFrame(WeaponRigData d) =>
            new RigidPose(d.GripPoint, d.HasGripRotation ? d.GripRotation : Quaternion.LookRotation(d.AimAxis, d.Up));

        /// <summary>
        /// Where a hand holds a weapon by: its palm centre (a grip's), or for a hand-sized throwable held by its middle the fist's
        /// hollow. On the palm centre, which is on the palm's surface, half a grenade was in the palm (14 of 72 glove points in a
        /// frag, the palm pushed 4 cm off it; improve round, 2026-10-21). The hollow is where the curled fingers close round it.
        /// </summary>
        internal static RigidPose HoldFrame(VRHand hand, WeaponRigData d)
        {
            RigidPose frame = hand.GunFrame;
            if (d == null || !InFistHollow.TryGetValue(d, out float half))
            {
                return frame;
            }
            // From the hollow (on the palm's skin) out along the palm's normal by the skin it covers plus its own half thickness, as a
            // magazine rests on the palm (MagazineProp.HoldPose): at the hollow itself half of it was still in the palm.
            float zHold = VRHand.FistHollow.z, yHold = VRHand.FistHollow.y;
            float rest = RavenfieldVR.Rig.HandModel.PalmSurfaceFromGrip(zHold - half, zHold + half, yHold - half, yHold + half) + half;
            Vector3 held = hand.Palm.position + hand.Palm.rotation * new Vector3(-hand.Mirror, 0f, 0f) * rest;
            return new RigidPose(frame.position + (held - hand.PalmCentre), frame.rotation);
        }

        /// <summary>
        /// A grenade sits in the fist: its drawn middle where a grip goes. Held by where the throw animation's palm was, it hung
        /// against the side of the glove, in the air (user, 2026-10-16). Hand-sized things only; once per type (the data is
        /// shared). For the gun hand's draw and the free hand's.
        /// </summary>
        internal static void CentreGrenadeGrip(WeaponRig rig, Weapon weapon)
        {
            if (rig == null || weapon == null || GrenadeInFist.Contains(rig.Data))
            {
                return;
            }
            // Without its pin or ring, which pulled the middle toward the top.
            Bounds gb = GunCollider.VisibleBounds(rig, out bool gMeasured, ThrowableHandler.FindModPin(weapon.transform));
            if (!gMeasured)
            {
                return; // tried again on the next draw (255.I5-1)
            }
            GrenadeInFist.Add(rig.Data);
            if (Mathf.Max(gb.size.x, Mathf.Max(gb.size.y, gb.size.z)) < 0.2f)
            {
                InFistHollow[rig.Data] = Mathf.Clamp(Mathf.Min(gb.extents.x, Mathf.Min(gb.extents.y, gb.extents.z)), 0.01f, 0.06f);
            }
            if (Mathf.Max(gb.size.x, Mathf.Max(gb.size.y, gb.size.z)) < 0.2f && Vector3.Distance(gb.center, rig.Data.GripPoint) > 0.01f)
            {
                Log.Info($"{rig.Data.Key}: held by its middle, in the fist ({Vector3.Distance(gb.center, rig.Data.GripPoint) * 100f:0.0} cm from the animation's palm).");
                rig.Data.GripPoint = gb.center;
            }
        }

        /// <summary>Self-test: this weapon is carried like a bag (no glove on it).</summary>
        internal bool IsKitForTest => _isKit;

        private static bool IsKit(Weapon weapon)
        {
            GameObject projectile = weapon.configuration != null ? weapon.configuration.projectilePrefab : null;
            if (projectile != null && (projectile.GetComponentInChildren<Ammobox>(true) != null || projectile.GetComponentInChildren<Medipack>(true) != null
                                       || projectile.GetComponentInChildren<ResupplyCrate>(true) != null))
            {
                return true;
            }
            // The name only for something that fires no bullets: a gun named 'Medic SMG' or 'AK kit' lost its glove (hidden
            // and frozen for the whole hold).
            if (projectile != null && projectile.GetComponentInChildren<Projectile>(true) != null && weapon.configuration.ammo > 1)
            {
                return false;
            }
            if (weapon is MeleeWeapon || weapon is SquadLeaderKit)
            {
                // A blade is held in the glove: a 'Medic Knife' (no projectile) matched the name below. So is a squad leader's kit, a tool
                // in the hand: the 'Strategy Kit' matched 'kit' and was held as a bag, the glove hidden for the whole hold (gun pass 2).
                return false;
            }
            // (And a sentry gun's or turret's deployment box, 部署箱 in every one of that family's names: a 1 m crate was held in a grenade's
            // fist with the glove on it; gun pass 2.)
            return System.Text.RegularExpressions.Regex.IsMatch(weapon.name, @"\b(bag|kit|medkit|medic|ammo ?box|first ?aid)\b|部署箱", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }

        /// <summary>The snap-off notes are said (once per hold: SnapHands runs every frame).</summary>
        private bool _saidGripSnapOff, _saidSupportSnapOff;

        // The support hand's hold, taken where it gripped and kept there until let go (user, 2026-10-20 night: "if a player grips,
        // dont make him able to move his hand anywhere else unless he let go of the gun"; task 324): the glove followed the hand
        // along the handguard every frame, and a gun with no support pose of its own left the glove on the tracked hand.
        private bool _supportHoldStarted;
        private float _supportSlideHeld = float.NaN; // along the aim from the weapon's support pose (m), taken at the grab
        private RigidPose _supportGrabInGun; // the glove at the grab, in the gun body's frame
        private bool _supportGrabOnGun; // the grab was on the handguard (within 5 cm of its line)

        private void SnapHands(VRHand main, VRHand off)
        {
            if (main.Model != null)
            {
                main.Model.HiddenByHeld = _isKit;
            }
            System.Func<Vector3, bool> solid = HandSolid();
            if (main.Model != null)
            {
                if (main.Role == HandRole.Weapon || main.Role == HandRole.Throwable)
                {
                    main.Model.Solid = solid;
                    main.Model.SolidAnchor = Rig.GunBody;
                    // Solved again as a racked slide moves (a finger or thumb that lay on it stayed where it was).
                    main.Model.SolidVersion = (_magSolidShown ? 1 : 0) + 2 * Mathf.RoundToInt(SlideOffset * 500f);
                }
                else if (main.Model.Solid == _solid)
                {
                    main.Model.Solid = null; // only what this weapon set: a magazine in that hand keeps its own
                }
            }
            if (off.Model != null)
            {
                System.Func<Vector3, bool> part = off.Role == HandRole.Slide ? RackSolid(main) : null;
                if (part != null)
                {
                    off.Model.Solid = part;
                    off.Model.SolidAnchor = WorkedPart;
                    // The gun round the part moves against it as it slides: solved again every 2 mm of travel.
                    off.Model.SolidVersion = Mathf.RoundToInt(SlideOffset * 500f);
                }
                else if (off.Model.Solid != null && (off.Model.Solid == _partSolid || off.Model.Solid == _rackSolid))
                {
                    off.Model.Solid = null;
                }
                if (off.Role == HandRole.Foregrip && solid != null && Rig.Data.IsPistol && main.Model != null)
                {
                    // Cupping a pistol: the support hand closes on the gun and on the gun hand's fingers round its grip.
                    // The gun hand's model is read through a field so the solid lambda captures only this, not a fresh
                    // closure object every frame this branch runs.
                    _supportGunHand = main.Model;
                    off.Model.Solid = _supportSolid ?? (_supportSolid = p => _solid(p) || !LegacySupportSolid && _supportGunHand.NearSkin(p, GunVolume.Grow));
                    off.Model.SolidAnchor = Rig.GunBody;
                    // Solved again when the gun hand's skin moves against the gun (or the seated magazine comes or goes), not
                    // every frame: all five fingers were solved again each frame with nothing moved (about 0.2 ms; Tasks 248).
                    off.Model.SolidVersion = unchecked(main.Model.SkinKey(Rig.GunBody) * 2 + (_magSolidShown ? 1 : 0));
                }
                else if (off.Role == HandRole.Foregrip)
                {
                    off.Model.Solid = solid;
                    off.Model.SolidAnchor = Rig.GunBody;
                    off.Model.SolidVersion = _magSolidShown ? 1 : 0;
                }
                else if (off.Model.Solid == _solid || off.Model.Solid != null && off.Model.Solid == _supportSolid)
                {
                    off.Model.Solid = null;
                }
            }
            if (main.Model != null)
            {
                // Only while the weapon's own hand is on its grip: an animation that takes it away (an assisted reload,
                // an inspect) must not pull the glove off the tracked hand.
                // (The hand pose asked once a frame: a weapon with none asked twice, every frame, for the note below.)
                RigidPose grip = default;
                // (Not while it is held where the hand took it, off the grip: the glove stays on the hand, closing on the gun there.)
                bool posed = _gripHand != null && main.Role == HandRole.Weapon && !_system.HeldWhereTaken(Weapon) && _gripHand.TryPose(Rig.Weapon.transform, out grip);
                // (On at 6 cm, off again only at 8: with the animation's hand bone hovering at the line the glove glided onto the
                // grip pose and off it several times a second; scout, 2026-11-11.)
                float gripLine = _gripPinned ? 0.08f : 0.06f;
                bool onGrip = posed && (grip.position - Rig.ToWorld(Rig.Data.GripPoint)).sqrMagnitude < gripLine * gripLine;
                _gripPinned = onGrip;
                // (A gun passed to this hand and held where it took it: the glove stays where it held the handguard, WeaponSystem.PassGloveInGun.)
                RigidPose? keptGlove = Rig.GunBody != null ? _system.PassGloveInGun(Weapon) : null;
                main.Model.SnapPose = onGrip
                    ? main.Side == Hand.Right ? grip : MirrorAcrossGun(grip) // the rig's gun hand is a right hand
                    : keptGlove.HasValue ? Rig.GunBodyPose.Multiply(keptGlove.Value) : (RigidPose?)null;
                if (!_saidGripSnapOff && posed && !onGrip)
                {
                    _saidGripSnapOff = true; // once a hold: this runs every frame, and the strings and the pose were made every frame
                    // Said once: the glove then is not put on the grip pose (the RPG-7's hands "float while gripped", user,
                    // headset, 2026-10-18 evening; task 276).
                    Log.InfoOnce("gripsnapoff:" + Rig.Data.Key, $"{Rig.Data.Key}: the gun hand is not put on the weapon's own grip pose: its hand bone is {Vector3.Distance(grip.position, Rig.ToWorld(Rig.Data.GripPoint)) * 100f:0.0} cm from the grip point (6 cm at most).");
                }
            }
            if (off.Role != HandRole.Foregrip)
            {
                _supportHoldStarted = false; // (before the model test: a hold ended there kept its start and the next grip its stale pose; held scout)
            }
            if (off.Model == null)
            {
                return;
            }
            if (off.Role == HandRole.Foregrip && !_supportHoldStarted && Rig.GunBody != null)
            {
                _supportHoldStarted = true;
                _supportSlideHeld = float.NaN;
                _supportGrabInGun = Rig.GunBodyPose.Inverse().Multiply(off.Model.TrackedGlovePose);
                // Held where it gripped only when it gripped on the gun: a grab is taken up to 12 cm off the handguard, and that
                // pose pinned the glove in the air beside the gun (hold review).
                Vector3 palm = off.PalmCentre;
                _supportGrabOnGun = Reload == null || Vector3.Distance(palm, Reload.HandguardPoint(palm)) < 0.05f;
            }
            if (_system.Second != null && _system.Second.Hand == off)
            {
                return; // that glove is on the second weapon's own grip pose (cleared here every frame, it grasped 4.3 cm off its grip)
            }
            if (off.Role == HandRole.Body)
            {
                return; // nor while it holds a soldier: its glove is on him where it took hold (BodyGrab), cleared here every frame
            }
            float supportLine = _supportPinned ? 0.16f : 0.12f; // (on at 12 cm, off at 16: as the gun hand's)
            RigidPose support = default;
            bool supportOn = _supportHand != null && off.Role == HandRole.Foregrip && _supportHand.TryPose(Rig.Weapon.transform, out support)
                             && (support.position - Rig.ToWorld(Rig.Data.SupportPoint)).sqrMagnitude < supportLine * supportLine;
            _supportPinned = supportOn;
            if (supportOn)
            {
                if (off.Side == Hand.Right)
                {
                    support = MirrorAcrossGun(support); // the rig's support hand is a left hand
                }
                if (!Rig.Data.IsPistol && !SupportHeldInPlace())
                {
                    // Along the handguard to where the hand gripped, within the stretch between grip and muzzle: taken once, at
                    // the grab, and kept for the hold (it followed the hand along the barrel every frame; task 324).
                    Vector3 axis = Rig.AimWorld;
                    if (float.IsNaN(_supportSlideHeld))
                    {
                        float slide = Vector3.Dot(off.PalmCentre - support.position, axis);
                        float min = Vector3.Dot(Rig.ToWorld(Rig.Data.GripPoint) - support.position, axis) + 0.08f;
                        // The gun's length along the aim (the drawn barrel's front where the muzzle sits inside it, Tasks 266): the
                        // same projection as the muzzle point for every other gun.
                        float max = Vector3.Dot(Rig.ToWorld(Rig.Data.GripPoint + Rig.Data.AimAxis * Rig.Data.LengthFromGrip) - support.position, axis) - 0.04f;
                        _supportSlideHeld = Mathf.Clamp(slide, Mathf.Min(min, 0f), Mathf.Max(max, 0f));
                    }
                    support.position += axis * _supportSlideHeld;
                }
                off.Model.SnapPose = support;
            }
            else
            {
                if (!_saidSupportSnapOff && _supportHand != null && off.Role == HandRole.Foregrip && _supportHand.TryPose(Rig.Weapon.transform, out RigidPose off12))
                {
                    _saidSupportSnapOff = true;
                    Log.InfoOnce("supportsnapoff:" + Rig.Data.Key, $"{Rig.Data.Key}: the support hand is not put on the weapon's own support pose: its hand bone is {Vector3.Distance(off12.position, Rig.ToWorld(Rig.Data.SupportPoint)) * 100f:0.0} cm from the support point (12 cm at most; task 276); it stays where it gripped.");
                }
                // No pose of the weapon's own to take: the glove stays on the gun where it gripped (it followed the tracked hand
                // anywhere while holding; task 324).
                // Not a pistol's cup: that glove settles onto the cup by its grasp anchor (pinned, it froze where the hand grabbed,
                // up to 12 cm off the cup; hold review). Nor a grab made off the gun.
                off.Model.SnapPose = off.Role == HandRole.Foregrip && _supportHoldStarted && Rig.GunBody != null && !Rig.Data.IsPistol && _supportGrabOnGun
                    ? Rig.GunBodyPose.Multiply(_supportGrabInGun)
                    : (RigidPose?)null;
            }
        }

        private int _supportInPlace = -1;

        /// <summary>
        /// The support hand holds something that does not run along the barrel: the magazine (a PPSh's drum, a Thompson's), or
        /// a launcher's own front grip. It stays where the weapon's own pose puts it instead of sliding along the handguard to
        /// where the hand is (user, headset, 2026-10-18 evening: "ppshs can be held by the magazine but the hand can still move
        /// forward; same with the rocket launcher"). Worked out once per hold.
        /// </summary>
        internal bool SupportHeldInPlace()
        {
            if (_supportInPlace < 0)
            {
                WeaponRigData d = Rig.Data;
                bool onMag = false;
                if (d.MagBounds.size.sqrMagnitude > 1e-6f)
                {
                    Vector3 local = Runtime.RigidPose.Conjugate(d.MagSeat.rotation) * (d.SupportPoint - d.MagSeat.position);
                    Bounds b = d.MagBounds;
                    b.Expand(0.04f); // (2 cm all round: the palm's centre sits on the magazine's face, not inside it)
                    onMag = b.Contains(local);
                }
                _supportInPlace = onMag || IsLauncher(d, Weapon) ? 1 : 0;
                if (_supportInPlace == 1)
                {
                    Log.InfoOnce("supportinplace:" + d.Key, $"{d.Key}: the support hand stays where it holds the gun ({(onMag ? "on the magazine" : "on the launcher's grip")}), it does not slide along the barrel.");
                }
            }
            return _supportInPlace == 1;
        }

        /// <summary>Self-test: where the gun hand's glove, its snap pose and the weapon's own hand bones are, in the grip's aim frame (cm).</summary>
        internal string HandReport(VRHand main)
        {
            RigidPose g = GripWorld;
            Quaternion inv = Runtime.RigidPose.Conjugate(g.rotation);
            Vector3 F(Vector3 w) => inv * (w - g.position);
            string P(Vector3 w)
            {
                Vector3 v = F(w) * 100f;
                return $"({v.x:0.0} {v.y:0.0} {v.z:0.0})";
            }
            string D(Vector3 d)
            {
                Vector3 v = inv * d;
                return $"({v.x:0.00} {v.y:0.00} {v.z:0.00})";
            }
            var sb = new System.Text.StringBuilder();
            sb.Append("grip point ").Append(P(Rig.ToWorld(Rig.Data.GripPoint)));
            HandModel model = main.Model;
            if (model != null)
            {
                if (model.SnapPose.HasValue)
                {
                    RigidPose s = model.SnapPose.Value;
                    sb.Append("; snap ").Append(P(s.position)).Append(" fingers ").Append(D(s.Forward)).Append(" thumb ").Append(D(s.rotation * Vector3.up));
                }
                else
                {
                    sb.Append("; no snap");
                }
                Transform r = model.Root;
                sb.Append("; glove ").Append(P(r.position)).Append(" fingers ").Append(D(r.forward)).Append(" thumb ").Append(D(r.up));
                sb.Append("; ").Append(model.Describe());
            }
            sb.Append(_gripHand != null ? "; weapon's hand: " + _gripHand.Describe(F) : "; no weapon hand");
            sb.Append(_volume == null ? "; no solid" : $"; solid {(_volume.Ready ? "ready" : "measuring")}, {_volume.Texels} texels, {_volume.RenderMs:0} ms on the main thread, {_volume.BuildMs:0} ms in all");
            return sb.ToString();
        }

        /// <summary>
        /// A hand pose reflected across the gun's vertical middle plane (through the bore): the weapon's right-hand pose
        /// for a left glove and the other way round.
        /// </summary>
        private RigidPose MirrorAcrossGun(RigidPose p) => MirrorAcrossGun(Rig, p);

        /// <summary>The same for any weapon's rig (the free hand's second weapon).</summary>
        internal static RigidPose MirrorAcrossGun(WeaponRig rig, RigidPose p)
        {
            Vector3 right = rig.DirToWorld(OpenVRMath.SafeLookRotation(rig.Data.AimAxis, rig.Data.Up) * Vector3.right);
            Vector3 centre = rig.ToWorld(rig.Data.MuzzlePoint);
            Vector3 position = p.position - 2f * Vector3.Dot(p.position - centre, right) * right;
            Vector3 forward = Vector3.Reflect(p.rotation * Vector3.forward, right);
            Vector3 up = Vector3.Reflect(p.rotation * Vector3.up, right);
            return new RigidPose(position, OpenVRMath.SafeLookRotation(forward, up));
        }

        private GameObject[] _debug;
        private readonly Vector3[] _debugPoints = new Vector3[5]; // (one array, not one a frame while the option is on)

        /// <summary>Debug.ShowGrabZones: spheres on the grip, foregrip, rack point, magazine well and sight eye point.</summary>
        private void DrawDebugZones()
        {
            if (!VRConfig.ShowGrabZones.Value)
            {
                DestroyDebug();
                return;
            }
            WeaponRigData d = Rig.Data;
            WeaponRigData a = ActiveRig.Data;
            Vector3[] points = _debugPoints;
            points[0] = Rig.ToWorld(d.GripPoint);
            points[1] = Rig.ToWorld(d.SupportPoint);
            points[2] = ActiveRig.ToWorld((ReferenceEquals(ActiveRig, Rig) ? RackPointGun : a.RackPoint) + a.SlideTravel.normalized * SlideOffset);
            points[3] = ActiveRig.ToWorld(a.MagSeat.position);
            points[4] = d.HasEyePoint ? Rig.ToWorld(d.EyePoint) : Rig.ToWorld(d.MuzzlePoint);
            if (_debug == null)
            {
                Color[] colors =
                {
                    new Color(0.9f, 0.9f, 0.9f, 0.35f), new Color(0.3f, 0.8f, 0.4f, 0.35f), new Color(0.95f, 0.6f, 0.2f, 0.4f),
                    new Color(0.3f, 0.6f, 1f, 0.4f), new Color(1f, 0.3f, 0.3f, 0.35f)
                };
                _debug = new GameObject[points.Length];
                for (int i = 0; i < points.Length; i++)
                {
                    _debug[i] = BodyZones.DebugSphere(colors[i], i == 2 || i == 1 ? VRConfig.GrabRadius.Value : 0.02f);
                }
            }
            for (int i = 0; i < points.Length; i++)
            {
                _debug[i].transform.position = points[i];
            }
        }

        private void DestroyDebug()
        {
            if (_debug == null)
            {
                return;
            }
            foreach (GameObject g in _debug)
            {
                Object.Destroy(g);
            }
            _debug = null;
        }

        private void SetHandModelsSuppressed(bool suppressed)
        {
            foreach (VRHand h in _system.Rig.Hands)
            {
                if (h.Model != null)
                {
                    h.Model.Suppressed = suppressed;
                }
            }
        }

        /// <summary>The arm meshes this hold switched off, the only ones its end switches on again (it switched on every arm mesh, a piece
        /// the model keeps off and an ammunition-named arm too; hands scout, 2026-11-18).</summary>
        private readonly HashSet<Renderer> _armsOff = new HashSet<Renderer>();

        private void HideArms()
        {
            foreach (Renderer r in Rig.ArmRenderers)
            {
                if (r != null && r.enabled)
                {
                    r.enabled = false;
                    _armsOff.Add(r);
                }
            }
        }

        /// <summary>Undo every visual change before the weapon is holstered, dropped or VR stops.</summary>
        public void Release()
        {
            _releasedHold = true; // (a slide measurement still on the GPU adds no knob to a gun that is put away)
            // The physics stand-in first: whatever throws below, it must not be left at the gun's last pose, where dropped weapons
            // and magazines would bounce off an invisible gun-shaped box (it is DontDestroyOnLoad).
            _gunCollider?.Destroy();
            // The lenses and the round counter too (their objects have no parent): last, a step below that threw left them behind
            // (lifecycle hunt, 2026-10-20).
            _scope?.Destroy();
            // The game's scope camera as the game had it (switched off by the lens gate: the weapon held again or by anyone else).
            if (_scopeCameraGated != null)
            {
                _scopeCameraGated.enabled = _scopeCameraWas;
                _scopeCameraGated = null;
            }
            if (_scopeNoShadows != null)
            {
                _scopeNoShadows.enabled = false;
            }
            if (_modeScopes != null)
            {
                foreach (VRScope s in _modeScopes)
                {
                    s?.Destroy();
                }
            }
            // (The cut-out handle first, in its own guard: after the steps below that can throw, a throw left the receiver cut for good; scout.)
            Log.Guard("Release.BoltPiece", () => _boltPiece?.Destroy());
            _boltPiece = null;
            _counter.Destroy();
            // The hands next: whatever fails below, no glove may stay closed on a weapon that is gone.
            // (The gloves shown again first: below, after steps that can throw, a throw left both hidden until the next gun; release scout.)
            Log.Guard("Release.Gloves", () => SetHandModelsSuppressed(false));
            if (_system.Rig.Dominant.Model != null)
            {
                _system.Rig.Dominant.Model.Solid = null;
                _system.Rig.Dominant.Model.SnapPose = null;
                _system.Rig.Dominant.Model.HiddenByHeld = false;
            }
            // (Not the second weapon's hand: its glove is on that weapon. Nor a hand holding a soldier: its glove and fingers are on him,
            // set by the body grab once at the take; cleared here, the fingers stopped closing on the bone while he was still held.)
            if (_system.Rig.Off.Model != null && (_system.Second == null || _system.Second.Hand != _system.Rig.Off) && _system.Rig.Off.Role != HandRole.Body)
            {
                _system.Rig.Off.Model.Solid = null;
                _system.Rig.Off.Model.SnapPose = null;
            }
            Log.Guard("Release: magnifier", _magnifierFlip.Release); // (unguarded, a throw here skipped the hands' and renderers' clean-up below; scout)
            try
            {
                Reload.Release();
            }
            catch (System.Exception e)
            {
                // The rest of the cleanup (parts, hands, renderers) must still run.
                Log.Exception("Releasing reload state", e);
            }
            Sounds.Destroy(); // before the steps below that can throw: a failed release left its audio object on the gun
            if (_magHidden)
            {
                Log.Guard("Release: magazine shown again", RestoreMagazine);
            }
            Log.Guard("Release: magazine cuts", ForgetMagazineCuts);
            if (Rig.Slide != null)
            {
                Rig.Slide.localPosition = Rig.Data.SlideRestLocal;
            }
            MoveCompanions(Vector3.zero);
            if (Rig.Handle != null)
            {
                Rig.Handle.localPosition = Rig.Data.HandleRestLocal;
            }
            MoveHandleCompanions(Vector3.zero);
            Log.Guard("Release: bolt turn", UnturnBolt);
            if (Rig.Bolt != null)
            {
                Rig.Bolt.localPosition = Rig.Data.BoltRestLocal; // a bolt left locked back stayed back (255.B1-2, B7-1)
                _boltMoved = false;
            }
            if (_hingeOverridden && Rig.Hinge != null)
            {
                Rig.Hinge.localRotation = _hingeRestLocal;
                _hingeOverridden = false;
            }
            if (_hingePosKept && Rig.Hinge != null)
            {
                Rig.Hinge.localPosition = _hingeRestPos; // (a crane swung about its pin, its place too)
                _hingePosKept = false;
            }
            if (_leverOverridden && Rig.Slide != null)
            {
                Rig.Slide.localRotation = _leverRest; // (a lever left turned, as the hinge)
                if (Rig.Data.LeverPinApart)
                {
                    Rig.Slide.localPosition = _leverRestPos;
                }
                _leverOverridden = false;
            }
            if (_catchOverridden && Rig.HingeCatch != null)
            {
                Rig.HingeCatch.localRotation = _catchRestLocal;
                _catchOverridden = false;
            }
            if (_triggerTaken && Rig.Trigger != null)
            {
                Rig.Trigger.localRotation = _triggerRest;
                Rig.Trigger.localPosition = _triggerRestPos;
                _triggerTaken = false;
            }
            HingeOpenness = 0f;
            RestoreChamberShells();
            RestoreBoltRounds();
            RestoreSightParts();
            foreach (Renderer r in _scopeLenses)
            {
                if (r != null)
                {
                    r.enabled = !_lensWasOff.Contains(r); // (as it was: one the game kept off was switched on at every release; scout)
                }
            }
            _scopeLenses.Clear();
            _lensWasOff.Clear();
            Rig.ShowSpareParts();
            if (_beltHidden && _beltParts != null)
            {
                for (int i = 0; i < _beltParts.Length; i++)
                {
                    if (_beltParts[i] != null)
                    {
                        _beltParts[i].localScale = _beltScales[i];
                    }
                }
                ShowBeltRenderers(true);
                _beltHidden = false;
            }
            foreach (Renderer r in _shadowOnly)
            {
                if (r != null)
                {
                    r.forceRenderingOff = false;
                }
            }
            _shadowOnly.Clear();
            Casings.ShowFlat(_hiddenCasings);
            SetHandModelsSuppressed(false);
            if (_system.Rig.Dominant.Model != null)
            {
                _system.Rig.Dominant.Model.WeaponGripCurls = null;
                _system.Rig.Dominant.Model.WeaponGripThumbBase = -1f;
                _system.Rig.Dominant.Model.WeaponGripThumbCurl = -1f;
                _system.Rig.Dominant.Model.WeaponIsPistol = false;
                _system.Rig.Dominant.Model.WeaponClass = WeaponClass.None;
                _system.Rig.Dominant.Model.SnapPose = null;
                _system.Rig.Dominant.Model.Solid = null;
                _system.Rig.Dominant.Model.HiddenByHeld = false;
            }
            if (_system.Rig.Off.Model != null && (_system.Second == null || _system.Second.Hand != _system.Rig.Off))
            {
                // Not a hand holding the second weapon: its shape and grip class are that weapon's (wiped by a switch of the gun,
                // a pistol in the free hand was then held as a rifle; second-weapon hunt, 2026-10-21). Nor the glove and fingers of a
                // hand holding a soldier: the body grab's (round-3 scout, 2026-10-28).
                _system.Rig.Off.Model.WeaponSupportCurls = null;
                _system.Rig.Off.Model.WeaponClass = WeaponClass.None;
                if (_system.Rig.Off.Role != HandRole.Body)
                {
                    _system.Rig.Off.Model.SnapPose = null;
                    _system.Rig.Off.Model.Solid = null;
                }
            }
            foreach (Renderer r in _armsOff)
            {
                if (r != null && !Weapon.isHidden)
                {
                    r.enabled = true;
                }
            }
            _armsOff.Clear();
            DestroyDebug();
            TwoHanded = false;
            VRHand main = _system.Rig.Dominant;
            if (main.Role == HandRole.Weapon)
            {
                main.Role = HandRole.Free;
            }
            VRHand off = _system.Rig.Off;
            if (off.Role == HandRole.Foregrip || off.Role == HandRole.Slide)
            {
                off.Role = HandRole.Free;
                off.Held = null;
            }
        }
    }
}
