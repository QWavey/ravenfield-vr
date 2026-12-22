using System.Collections;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// Grenades and other throwables leave the hand with the hand's real velocity when the trigger is released.
    /// The game's throw animation is bypassed: the projectile is spawned through the weapon's own Shoot()
    /// (so ammo, cooldown, emotes and resupply logic stay intact) and its velocity is replaced afterwards.
    /// Fused grenades have a pin: pull it with the other hand (or press A), and nothing happens while you keep holding
    /// the grenade; the fuse starts when it leaves your hand, like a spoon flying off. Thrown with the pin still in it
    /// is a dud: it bounces and lies there, and picking it up puts the grenade back in your pouch.
    /// </summary>
    public sealed class ThrowableHandler
    {
        private const float PinGrabRadius = 0.07f;
        private const float PinPullDistance = 0.055f;
        /// <summary>The pulled ring brought this near the pin's hole goes back in (metres), once it was <see cref="PinBackAway"/> away.</summary>
        private const float PinBackRadius = 0.03f;
        private const float PinBackAway = 0.08f;

        private readonly WeaponSystem _sys;
        private bool _armed;
        private readonly List<Projectile> _spawned = new List<Projectile>();
        private ThrowableWeapon _listening;

        // Pin state for the grenade in hand.
        private ThrowableWeapon _pinFor;
        private WeaponRig _pinRig;
        private bool _usesPin;
        private bool _pinPulled;
        private bool _holdingPin;
        private Vector3 _pinGrabAt;
        private Transform _modPin;
        private Vector3 _modPinScale;
        private Vector3 _pinLocal;
        private Vector3 _pinAxisLocal;
        private GameObject _ring;
        private VRHand _ringHand;
        /// <summary>The pulled ring was taken well away from the pin since the pull: only then does bringing it back put it in.</summary>
        private bool _ringWentAway;
        /// <summary>Grenades put away with their pin pulled: drawn again, the pin is still out (it does not grow back).</summary>
        private readonly HashSet<ThrowableWeapon> _pulledPutAway = new HashSet<ThrowableWeapon>();

        /// <summary>The last throw's projectiles (the autotest reads a bag's speed off one).</summary>
        private readonly List<Projectile> _lastThrown = new List<Projectile>();

        /// <summary>Live projectiles the last throw spawned (the autotest checks a pinned throw spawns none).</summary>
        internal int LastLiveCount { get; private set; }

        /// <summary>Time of the last throw made by letting go of the grip (grip-to-hold), so letting go is not also a holster.</summary>
        internal float GripThrowAt { get; private set; } = -10f;

        public ThrowableHandler(WeaponSystem sys)
        {
            _sys = sys;
        }

        public void Update(HeldWeapon held)
        {
            var weapon = held.Weapon as ThrowableWeapon;
            if (weapon == null)
            {
                _armed = false;
                return;
            }
            if (_pinFor != weapon)
            {
                SetupPin(held, weapon);
            }
            VRGameInput.SuppressFire = true;
            VRHand hand = _sys.Rig.Dominant;
            hand.Role = HandRole.Throwable;
            if (_usesPin)
            {
                UpdatePin();
            }
            if (weapon is RemoteDetonatorWeapon detonator && VRInput.GetPressed(DigitalAction.SlideRelease, hand.Side) && !GameContextBlocksThrow())
            {
                VRInput.Consume(DigitalAction.SlideRelease, hand.Side);
                Detonate(detonator, hand);
            }
            if (VRInput.GetPressed(DigitalAction.Fire, hand.Side) && !GameContextBlocksThrow())
            {
                _armed = true;
                hand.Haptic(0.02f, 100f, 0.3f);
            }
            if (_armed && GameContextBlocksThrow())
            {
                _armed = false; // armed, then a menu opened: letting go in the menu must not throw it (85-agent review)
            }
            if (_armed && !hand.Tracked && !VRInput.GetHeld(DigitalAction.Fire, hand.Side))
            {
                // Let go while the hand was out of view: a tracking gap gives no release (the buttons are held through it), so it
                // stayed armed, and the next pull and release threw it (scout, 2026-11-11).
                _armed = false;
            }
            if (_armed && VRInput.GetReleased(DigitalAction.Fire, hand.Side))
            {
                _armed = false;
                // Not from a hand out of view: its own velocity reads zero then and the body's motion alone (walking) threw the grenade
                // from a palm riding on the rig (round 11); the free hand and the grip are not worked in a tracking gap either.
                Vector3 v = ThrowableHandler.ReleasedSwing(hand);
                bool thrown = v.magnitude > 1.1f;
                // Held to the speed cap: one tick as let go (this release is a single edge, so it fires once per throw). (Haptic idea)
                Vector3 bodyNow = hand.ThrowVelocity() - hand.BodyThrowVelocity();
                if (thrown && (v - bodyNow).magnitude > MaxReleaseSpeed - 0.05f) hand.Haptic(0.02f, 200f, 0.35f);
                if (hand.Tracked && (thrown || CanStrap(hand)) && Throw(weapon, hand, v, thrown))
                {
                    GripThrowAt = Time.unscaledTime; // the grip let go just after is not a second throw
                    if (!weapon.HasLoadedAmmo() && !weapon.HasSpareAmmo() && !(weapon is RemoteDetonatorWeapon))
                    {
                        // The last one: a grenade that was no more stayed in the fist, and the trigger only buzzed (the grip's throw puts it away below).
                        // (Not the C4's: in the hand it is the detonator of the charges thrown, set off with A.)
                        _sys.PutAwayAfterThrow();
                    }
                }
            }
            // Holding by the grip: opening the hand in a throwing motion lets the grenade go, as in other VR games (a slow
            // release puts it back on the chest instead).
            if (VRConfig.GripToHoldWeapon.Value && hand.Tracked && hand.GrabReleased && !GameContextBlocksThrow() && Time.unscaledTime - GripThrowAt > 0.5f)
            {
                // A throwing motion against the body (opening the hand while running is not a throw); the grenade then
                // leaves with the hand's full speed, running included. Backing away as you throw, that speed could cancel
                // out: the grenade then fell at your feet with its pin out, so it never leaves slower than the swing itself.
                Vector3 body = hand.BodyThrowVelocity() * VRConfig.ThrowVelocityMultiplier.Value;
                Vector3 v = ThrowableHandler.Released(hand);
                if (v.magnitude < body.magnitude * 0.7f)
                {
                    v = Vector3.ClampMagnitude(body, MaxReleaseSpeed); // (the swing alone, held to the release cap as the trigger's throw is: a tracking spike flew at 40 m/s; wave 51)
                }
                bool thrown = body.magnitude > 1.6f;
                if (thrown || CanStrap(hand))
                {
                    _armed = false;
                    if (Throw(weapon, hand, v, thrown))
                    {
                        // The hand that let go is empty, as in Boneworks: the next grenade waits in its holster. It stayed
                        // "held" in the open hand before (the let-go was spent on the throw), and could not be thrown or
                        // put away without gripping again. A throw the game refused is an ordinary let-go (it goes back).
                        GripThrowAt = Time.unscaledTime;
                        // (Not the C4's detonator: its charges are out and A sets them off from it, as the trigger's throw keeps it;
                        // gun pass 2.)
                        if (!(weapon is RemoteDetonatorWeapon))
                        {
                            _sys.PutAwayAfterThrow();
                        }
                    }
                }
            }
        }

        private static bool GameContextBlocksThrow() => VRGameInput.GunInputBlocked; // a menu, the laser on a panel, or the match paused

        /// <summary>
        /// A thrown thing on its way at the hand's speed, facing where it goes. An ammo bag or medic kit is a body of its own: its speed is
        /// set once as it is made (<c>RigidbodyProjectile.Awake</c>, the prefab's speed along the aim) and its velocity field is never read,
        /// so every bag flew off at that speed however it was tossed (scout on throwables, 2026-11-08). Its body takes the swing and the
        /// hand's spin. For both hands' throws.
        /// </summary>
        internal static void Launch(Projectile p, Vector3 velocity, Vector3 dir, Vector3 spin)
        {
            Net.NetGame.OnThrown(p, velocity); // (in a multiplayer game the others see it fly)
            p.velocity = velocity;
            p.transform.rotation = Quaternion.LookRotation(dir);
            if (p is RigidbodyProjectile)
            {
                Rigidbody body = p.GetComponent<Rigidbody>();
                if (body != null && !body.isKinematic)
                {
                    body.velocity = velocity;
                    body.angularVelocity = spin;
                    RealTimeFlight.Begin(body); // (in slow motion, real time until it touches something, as a magazine)
                    // Made at the palm, inside the hand's own gun stand-in and beside the player's body: let through as a magazine let go is
                    // (the autotest's toss at 3 m/s left at 2.3, 2026-11-08).
                    Collider[] pieces = p.GetComponentsInChildren<Collider>();
                    PropPhysics.IgnorePlayer(pieces);
                    foreach (Collider c in pieces)
                    {
                        GunCollider.Current?.OnPropDropped(c);
                    }
                }
            }
            else if (p is GrenadeProjectile grenade)
            {
                RealTimeGrenades.Begin(grenade); // (in slow motion it went at a fifth of the throw and dropped near the feet)
            }
            else
            {
                RealTimeProjectiles.Begin(p); // (a molotov, a C4 charge: the same)
            }
        }

        private static readonly AccessTools.FieldRef<RemoteDetonatorWeapon, List<RemoteDetonatedProjectile>> ChargesOf =
            AccessTools.FieldRefAccess<RemoteDetonatorWeapon, List<RemoteDetonatedProjectile>>("registeredProjectiles");

        /// <summary>Every charge a detonator has out set off at once (another PC's player set his off: his copies here). How many.</summary>
        internal static int DetonateAll(RemoteDetonatorWeapon detonator)
        {
            List<RemoteDetonatedProjectile> charges = detonator != null ? ChargesOf(detonator) : null;
            if (charges == null || charges.Count == 0)
            {
                return 0;
            }
            int count = 0;
            foreach (RemoteDetonatedProjectile c in charges.ToArray())
            {
                if (c != null)
                {
                    c.Detonate();
                    count++;
                }
            }
            charges.Clear();
            return count;
        }

        /// <summary>
        /// The C4's detonator: A sets off every charge it threw. The flat game sets them off with aim and fire (<c>RemoteDetonatorWeapon.Fire</c>
        /// while aiming); in VR the trigger only throws, so a charge thrown by hand never went off (scout on throwables, 2026-11-08). Its own
        /// way, the detonate animation and every charge after its delay; each charge at once on a detonator with no animator.
        /// </summary>
        private void Detonate(RemoteDetonatorWeapon detonator, VRHand hand)
        {
            List<RemoteDetonatedProjectile> charges = ChargesOf(detonator);
            int count = 0;
            if (charges != null)
            {
                foreach (RemoteDetonatedProjectile c in charges)
                {
                    count += c != null ? 1 : 0;
                }
            }
            if (count == 0)
            {
                _sys.FlashMessage("NO CHARGES");
                hand.Haptic(0.01f, 250f, 0.25f);
                return;
            }
            try
            {
                if (detonator.animator != null)
                {
                    detonator.Fire(hand.Palm.Forward, true, true);
                }
                else
                {
                    foreach (RemoteDetonatedProjectile c in charges.ToArray())
                    {
                        if (c != null)
                        {
                            c.Detonate();
                        }
                    }
                    charges.Clear();
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("C4 detonate", e);
                return;
            }
            hand.Haptic(0.05f, 60f, 0.7f);
            // (The others' copies of these charges go off too: they lay there for good; joined-player scout. With the game's delay of an animated
            // detonator: told at once, they went off before his own; wave 54.)
            Net.NetGame.OnDetonated(detonator.animator != null ? Mathf.Max(0f, detonator.detonateDelay) : 0f);
            Log.InfoOnce("detonate:" + detonator.name, $"{detonator.name}: A set off {count} charge(s){(detonator.animator == null ? " (no animator: each at once)" : "")}.");
        }

        /// <summary>
        /// A live grenade (its pin out, or one without a pin) let go on a body the other hand holds is strapped to it, however
        /// slowly it is let go (a slow let-go elsewhere puts it back on the chest): <see cref="StrappedGrenade"/>.
        /// </summary>
        private bool CanStrap(VRHand hand) => (!_usesPin || _pinPulled) && hand.BodyRelativeVelocity.magnitude < StrapMaxSpeed && _strapsOn
                                              && BodyGrab.StrapBone(hand.Palm.position, BodyGrab.StrapReach) != null;

        /// <summary>
        /// The held throwable throws a grenade (only a grenade is strapped): a bag, kit or charge let go slowly beside a held body was
        /// taken for a strap, spawned at the palm at the let-go's speed (next to nothing) and spent there (throw scout, 2026-11-03).
        /// </summary>
        private bool _strapsOn;

        /// <summary>A let-go slower than this beside a held body straps the grenade to it; faster is a throw (m/s).</summary>
        private const float StrapMaxSpeed = 2.5f;

        /// <returns>Something left the hand (a live grenade or a dud).</returns>
        /// <remarks>Thrown: the caller took the release for a throw, so it is not strapped to a body beside it, however its last frame read.</remarks>
        private bool Throw(ThrowableWeapon weapon, VRHand hand, Vector3 velocity, bool thrown)
        {
            LastLiveCount = 0;
            // The flat game's throw animation states never apply to a throw by hand (the game's own throw, started by a
            // stray fire input, waits for an animation event that may never come and blocked every throw after it).
            weapon.isPreparingToThrowProjectile = false;
            weapon.hasFiredSingleRoundThisTrigger = false;
            if (!weapon.CanFire() || !weapon.unholstered)
            {
                hand.Haptic(0.08f, 40f, 0.4f);
                return false;
            }
            if (_usesPin && !_pinPulled)
            {
                ThrowDud(weapon, hand, velocity);
                return true;
            }
            if (_listening != weapon)
            {
                // (Off the one before first: switching between two grenade kinds added a listener each time, and each throw of a kind
                // launched its projectile once per listener; throw scout, 2026-12-01.)
                if (_listening != null)
                {
                    _listening.onSpawnProjectiles.RemoveListener(OnSpawned);
                }
                weapon.onSpawnProjectiles.AddListener(OnSpawned);
                _listening = weapon;
            }
            Transform muzzle = weapon.CurrentMuzzle();
            Vector3 savedPos = muzzle.localPosition;
            Quaternion savedRot = muzzle.localRotation;
            Vector3 dir = velocity.sqrMagnitude > 1e-6f ? velocity.normalized : hand.Palm.Forward; // (let go dead still: no zero look rotation)
            muzzle.SetPositionAndRotation(hand.Palm.position + dir * 0.08f, Quaternion.LookRotation(dir));
            // Let go on a held body: strapped to its nearest bone, not thrown (user, 2026-10-24). Only a let-go, not a throw that
            // starts beside the body the other hand holds: slow against the player's own body, as CanStrap (the world velocity
            // counted walking, so a shield carried along at a walk never took a grenade).
            // (Not when the caller took it for a throw: by the throw's 0.1 s peak a swing, and the last frame's own speed, which a
            // release trails, under 2.5 m/s strapped the grenade to the soldier the other hand held; throw scout, 2026-11-03.)
            Actor carrier = null;
            Rigidbody strapTo = !thrown && hand.BodyRelativeVelocity.magnitude < StrapMaxSpeed ? BodyGrab.StrapBone(hand.Palm.position, BodyGrab.StrapReach, out carrier) : null;
            _spawned.Clear();
            try
            {
                weapon.Shoot(Vector3.zero, true);
            }
            finally
            {
                muzzle.localPosition = savedPos;
                muzzle.localRotation = savedRot;
            }
            _lastThrown.Clear();
            foreach (Projectile p in _spawned)
            {
                if (p == null)
                {
                    continue;
                }
                _lastThrown.Add(p);
                if (strapTo != null && p is GrenadeProjectile && TryStrap(p, strapTo, carrier, hand.Palm.position))
                {
                    // Strapped. Told to the other PCs as a grenade let go where it is (it lands at the soldier's feet there and goes off
                    // with its fuse: they saw nothing before; throw scout, 2026-11-11). Its blast is decided here, as for a throw.
                    Net.NetGame.OnThrown(p, Vector3.zero);
                }
                else
                {
                    Launch(p, velocity, dir, hand.AngularVelocity);
                }
                LastLiveCount++;
            }
            _spawned.Clear();
            if (_usesPin && LastLiveCount > 0)
            {
                _sys.Sounds.Play(MechSound.Spoon, hand.Palm.position, 0.8f);
            }
            hand.Haptic(0.04f, 90f, 0.6f);
            if (LastLiveCount > 0)
            {
                ResetPin(); // the next grenade comes out of the pouch with its pin in
            }
            // (Nothing thrown, a script took the throw: the grenade is still in the hand, its pin still pulled. Put back,
            // the next throw of that live grenade came out a dud.)
            return LastLiveCount > 0;
        }

        /// <summary>
        /// Strapped to the bone, or false when that threw (thrown as let go instead): thrown out of the loop, the grenade the game had
        /// already made kept the game's speed, the pin stayed pulled for the next one and the hand was not emptied (throw scout).
        /// </summary>
        private static bool TryStrap(Projectile p, Rigidbody bone, Actor carrier, Vector3 at)
        {
            try
            {
                StrappedGrenade.Strap(p, bone, carrier, at);
                return true;
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("grenade strap", e);
                // (Thrown as let go instead: a strap added before the throw kept snapping the flying grenade back onto the bone; scout.)
                StrappedGrenade half = p != null ? p.GetComponent<StrappedGrenade>() : null;
                if (half != null)
                {
                    half.enabled = false; // (Destroy waits for the frame's end; its LateUpdate would snap it once more)
                    Object.Destroy(half);
                }
                return false;
            }
        }

        /// <summary>Pin still in: the grenade leaves the hand as an inert, physical object.</summary>
        private void ThrowDud(ThrowableWeapon weapon, VRHand hand, Vector3 velocity)
        {
            GrenadeDud.Spawn(_pinRig, weapon, hand.Palm.position, hand.Palm.rotation, velocity, hand.AngularVelocity);
            weapon.ammo = weapon.ammo > 0 ? weapon.ammo - 1 : weapon.ammo; // (-1, without end, stays so: the game checks that too)
            weapon.InstantlyReload(); // the next one from the pouch, as after a real throw
            weapon.user?.EmoteToss();
            hand.Haptic(0.03f, 70f, 0.4f);
            ResetPin();
        }

        private void OnSpawned(Projectile[] projectiles)
        {
            if (projectiles != null)
            {
                _spawned.AddRange(projectiles);
            }
        }

        // ---- the pin -----------------------------------------------------------------------------------

        private static readonly Regex PinName = new Regex(@"\b(pin|ring|pullring|pinring|pull ring|safety pin)\b");
        // Not a stick grenade's "Handle" or an "Arming" lever: a real pin under one was taken for a finger bone. (GrenadeDud's arm-bone
        // test uses it too.)
        internal static readonly Regex ArmName = new Regex(@"hand(?!le|guard|rail)|arm(?!ature|or|our|ing|ed)|wrist|finger|palm|thumb|elbow|shoulder|clavicle", RegexOptions.IgnoreCase);
        private static readonly Regex NotAGrenade = new Regex(@"bag|kit|c4|charge|mine|claymore|beacon|molotov|cocktail|knife|axe|tomahawk", RegexOptions.IgnoreCase);

        /// <summary>
        /// The velocity a throwable leaves the hand with: the hand's own swing (against the body) times the throw multiplier, and
        /// the body's own motion (walking, a vehicle) as it is. The whole world velocity was multiplied: a grenade let go from a
        /// car at 60 m/s left at about 84 along the car's heading (throw hunt, 2026-10-20).
        /// </summary>
        internal static Vector3 Released(VRHand hand) =>
            Capped(hand, hand.ThrowVelocity() + hand.BodyThrowVelocity() * (VRConfig.ThrowVelocityMultiplier.Value - 1f));

        /// <summary>
        /// As <see cref="Released"/>, never slower than the swing itself: backing away as it is thrown, the walk cancelled the hand's speed, and a
        /// trigger let go in a throw did nothing (the grip's throw had this already).
        /// </summary>
        internal static Vector3 ReleasedSwing(VRHand hand)
        {
            Vector3 v = Released(hand), body = hand.BodyThrowVelocity() * VRConfig.ThrowVelocityMultiplier.Value;
            return v.magnitude < body.magnitude * 0.7f ? Vector3.ClampMagnitude(body, MaxReleaseSpeed) : Capped(hand, v);
        }

        /// <summary>The fastest a throw leaves the hand (m/s): a hard human throw's 25 by the throw setting, so one bad tracking frame in the
        /// swing's history does not send a grenade across the map (melee scout, 2026-11-24).</summary>
        private static float MaxReleaseSpeed => 25f * Mathf.Max(1f, VRConfig.ThrowVelocityMultiplier.Value);

        /// <summary>A release held to <see cref="MaxReleaseSpeed"/> against the body's own motion (a grenade from a fast car keeps the car's speed).</summary>
        private static Vector3 Capped(VRHand hand, Vector3 v)
        {
            // The body's own motion: the hand's world velocity less its swing against the body (BodyThrowVelocity is that swing:
            // taken as the body, a still hand in a 60 m/s car had the car's speed capped to 35; melee scout).
            Vector3 body = hand.ThrowVelocity() - hand.BodyThrowVelocity();
            return body + Vector3.ClampMagnitude(v - body, MaxReleaseSpeed);
        }

        /// <summary>Fused grenades get a pin; bags, kits, charges and other throwables do not.</summary>
        internal static bool HasPin(ThrowableWeapon weapon)
        {
            if (!VRConfig.GrenadePins.Value)
            {
                return false;
            }
            GameObject projectile = weapon.configuration.projectilePrefab;
            return projectile != null && projectile.GetComponent<GrenadeProjectile>() != null && !NotAGrenade.IsMatch(weapon.name);
        }

        private void SetupPin(HeldWeapon held, ThrowableWeapon weapon)
        {
            ResetVisuals();
            _pinFor = weapon;
            _pinRig = held.Rig;
            _usesPin = HasPin(weapon);
            GameObject projectile = weapon.configuration != null ? weapon.configuration.projectilePrefab : null;
            _strapsOn = projectile != null && projectile.GetComponent<GrenadeProjectile>() != null;
            _pinPulled = false;
            _holdingPin = false;
            _modPin = null;
            _pulledPutAway.RemoveWhere(w => w == null);
            bool alreadyPulled = _pulledPutAway.Remove(weapon);
            if (!_usesPin)
            {
                return;
            }
            WeaponRigData d = held.Rig.Data;
            _modPin = FindModPin(weapon.transform);
            if (_modPin != null)
            {
                _modPinScale = _modPin.localScale;
                _pinLocal = held.Rig.ToGun(PartCenter(_modPin));
            }
            else
            {
                // No pin part: a ring at the top of the grenade, on its side.
                Bounds b = GunCollider.VisibleBounds(held.Rig, out bool measured);
                float up = measured ? Mathf.Abs(Vector3.Dot(b.extents, Abs(d.Up))) : 0.05f;
                Vector3 side = Vector3.Cross(d.Up, d.AimAxis).normalized;
                _pinLocal = (measured ? b.center : d.GripPoint) + d.Up * (up * 0.85f) + side * 0.018f;
                if (!alreadyPulled)
                {
                    _ring = PinRing.Create();
                }
            }
            _pinAxisLocal = Vector3.Cross(d.Up, d.AimAxis).normalized;
            if (alreadyPulled)
            {
                // Put away with the pin out: it is still out (pulling it again for a fresh pin was a free reset).
                _pinPulled = true;
                if (_modPin != null)
                {
                    _modPin.localScale = Vector3.one * 1e-4f;
                }
            }
        }

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        internal static Transform FindModPin(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t == root)
                {
                    continue; // a grenade named "Ring Grenade" was its own pin: pulling it hid the whole grenade
                }
                string name = Regex.Replace(Regex.Replace(t.name, "(?<=[a-z])(?=[A-Z])", " "), "[^A-Za-z]+", " ").ToLowerInvariant();
                if (!PinName.IsMatch(name))
                {
                    continue;
                }
                // Finger bones ("ring_01_l") hang under the hand: anything below an arm bone is not a pin.
                bool underArm = false;
                for (Transform p = t; p != null && p != root; p = p.parent)
                {
                    if (ArmName.IsMatch(p.name))
                    {
                        underArm = true;
                        break;
                    }
                }
                if (!underArm)
                {
                    return t;
                }
            }
            return null;
        }

        internal static Vector3 PartCenter(Transform t)
        {
            Renderer r = t.GetComponentInChildren<Renderer>(true);
            return r != null && !(r is SkinnedMeshRenderer) ? r.bounds.center : t.position;
        }

        private Vector3 PinWorld => _pinRig != null && _pinRig.GunBody != null
            ? (_modPin != null && !_pinPulled ? PartCenter(_modPin) : _pinRig.ToWorld(_pinLocal))
            : Vector3.zero;

        private void UpdatePin()
        {
            VRHand off = _sys.Rig.Off;
            if (GameManager.IsPaused())
            {
                if (_holdingPin)
                {
                    // A pause (the dashboard, the headset off) ends the pin grab, as MagnifierFlip ends its hold: a hand moved
                    // while paused must not pull the pin on the first frame back (pause audit, 2026-10-21).
                    _holdingPin = false;
                    off.Role = HandRole.Free;
                }
                return; // the pin is not pulled in a paused match (input hunt, 2026-10-21)
            }
            VRHand dom = _sys.Rig.Dominant;
            if (!_pinPulled)
            {
                // (Where the pin is, last: only on the frame the other hand grips. A modelled pin's centre searches its renderer.)
                if (!_holdingPin && off.Tracked && off.Role == HandRole.Free && off.GrabPressed && _pinRig != null && _pinRig.GunBody != null
                    && Vector3.Distance(off.Palm.position, PinWorld) < PinGrabRadius && !GameContextBlocksThrow())
                {
                    VRInput.Consume(DigitalAction.Grab, off.Side);
                    _holdingPin = true;
                    // The pull is measured from where the grip closed, not the pin, and against the grenade (its own frame): in the
                    // world, walking, turning or a snap turn with the grip on the ring moved the palm 5.5 cm and pulled the pin with
                    // no tug (pause audit's pin findings, bug hunt 2026-10-22).
                    _pinGrabAt = _pinRig.ToGun(off.Palm.position);
                    off.Role = HandRole.Pin;
                    off.Haptic(0.015f, 160f, 0.3f);
                }
                if (_holdingPin)
                {
                    if (!off.GrabHeld || !off.Tracked || _pinRig == null || _pinRig.GunBody == null)
                    {
                        // Let go before it came out; or the hand lost tracking (its pose stays where it last was: a jump back
                        // read as a tug), or the grenade went with its body.
                        if (!off.GrabHeld && off.Tracked && _pinRig != null && _pinRig.GunBody != null)
                        {
                            // A light tick as the grip opens before the pin came out: the grab did not take, so the hand feels the reset. (Tasks 431)
                            off.Haptic(0.01f, 120f, 0.2f);
                        }
                        _holdingPin = false;
                        off.Role = HandRole.Free;
                    }
                    else if (Vector3.Distance(_pinRig.ToGun(off.Palm.position), _pinGrabAt) > PinPullDistance)
                    {
                        // An actual tug of the hand, so a grip that closed 5.5-7 cm from the pin does not pop it the same frame.
                        PullPin(off);
                    }
                }
                if (!_pinPulled && VRInput.GetPressed(DigitalAction.SlideRelease, dom.Side) && !GameContextBlocksThrow())
                {
                    VRInput.Consume(DigitalAction.SlideRelease, dom.Side);
                    // One-handed: the thumb flicks the ring off. (With the other hand already on it, the ring is in that hand: pulled to nowhere,
                    // the hand stayed in the pin's pose, good for nothing else until the grenade had gone.)
                    PullPin(_holdingPin ? off : null);
                }
            }
            else if (_ringHand != null && _ringHand.Tracked && _ringHand.GrabHeld && _pinRig != null && _pinRig.GunBody != null)
            {
                // The ring in the other hand pushed back into its hole: the pin is in again and the grenade safe (H3VR, Boneworks: a pulled
                // grenade not thrown is made safe so; feature-gap scout, 2026-12-05). Before, only a fresh grenade had its pin back.
                RigidPose palm = _ringHand.Palm;
                float d = Vector3.Distance(palm.position + palm.Forward * 0.035f, _pinRig.ToWorld(_pinLocal));
                if (d > PinBackAway)
                {
                    _ringWentAway = true;
                }
                else if (_ringWentAway && d < PinBackRadius && !GameContextBlocksThrow())
                {
                    PinBackIn();
                }
            }
            if (_ringHand != null && (!_ringHand.GrabHeld || !_ringHand.Tracked))
            {
                DropRing(_ringHand.ThrowVelocity());
            }
        }

        /// <summary>The pulled pin pushed back in by the hand holding its ring: the grenade is as before the pull.</summary>
        private void PinBackIn()
        {
            VRHand hand = _ringHand;
            Vector3 at = _pinRig.ToWorld(_pinLocal);
            _ringHand = null;
            if (hand.Role == HandRole.Pin)
            {
                hand.Role = HandRole.Free;
            }
            _pinPulled = false;
            _holdingPin = false;
            _ringWentAway = false;
            if (_modPin != null)
            {
                // The grenade's own pin shows on it again; the piece that came away with the hand goes.
                if (_ring != null)
                {
                    Object.Destroy(_ring);
                    _ring = null;
                }
                _modPin.localScale = _modPinScale;
            }
            // (A made ring sits in the fuse again: BeforeRender places it there while the pin is in.)
            if (_pinFor != null)
            {
                _pulledPutAway.Remove(_pinFor);
            }
            _sys.Sounds.Play(MechSound.PinPull, at, 0.35f);
            hand.Haptic(0.03f, 160f, 0.45f);
            _sys.Rig.Dominant.Haptic(0.02f, 140f, 0.3f);
            Log.InfoOnce("pinback:" + (_pinRig.Data != null ? _pinRig.Data.Key : "?"), "A grenade's pin was pushed back in by hand: the grenade is safe again.");
        }

        /// <summary>Pin out: the grenade is ready, the fuse waits for the throw.</summary>
        internal void PullPin(VRHand into)
        {
            if (!_usesPin || _pinPulled)
            {
                return;
            }
            Vector3 at = PinWorld;
            _pinPulled = true;
            _holdingPin = false;
            _ringWentAway = false;
            if (_modPin != null)
            {
                // The piece that comes away is the grenade's own pin; the one on the grenade disappears with it.
                _ring = PinRing.CreateFrom(_modPin, at);
                _modPin.localScale = Vector3.one * 1e-4f;
            }
            if (_ring == null)
            {
                _ring = PinRing.Create();
            }
            _ring.transform.position = at;
            _sys.Sounds.Play(MechSound.PinPull, at, 0.7f);
            _sys.Rig.Dominant.Haptic(0.03f, 140f, 0.45f);
            if (into != null)
            {
                into.Role = HandRole.Pin;
                into.Haptic(0.04f, 180f, 0.6f);
                _ringHand = into;
            }
            else
            {
                DropRing(_sys.Rig.Dominant.Velocity + _sys.Rig.Dominant.Palm.Up * 1.2f);
            }
        }

        private void DropRing(Vector3 velocity)
        {
            if (_ringHand != null && _ringHand.Role == HandRole.Pin)
            {
                _ringHand.Role = HandRole.Free;
            }
            _ringHand = null;
            if (_ring == null)
            {
                return;
            }
            PinRing.Drop(_ring, velocity);
            _ring = null;
        }

        /// <summary>Called from BeforeRender: the ring sits in the fuse, or in the hand that pulled it.</summary>
        public void BeforeRender()
        {
            // The grenade's animator writes the pin part's transform every frame: keep it hidden once pulled.
            if (_modPin != null && _pinPulled)
            {
                _modPin.localScale = Vector3.one * 1e-4f;
            }
            if (_ring == null || _pinRig == null || _pinRig.GunBody == null)
            {
                return;
            }
            if (_ringHand != null)
            {
                RigidPose palm = _ringHand.Palm;
                _ring.transform.SetPositionAndRotation(palm.position + palm.Forward * 0.035f, palm.rotation);
            }
            else if (!_pinPulled)
            {
                _ring.transform.SetPositionAndRotation(_pinRig.ToWorld(_pinLocal),
                    _pinRig.GunBody.rotation * OpenVRMath.SafeLookRotation(_pinAxisLocal, _pinRig.Data.AimAxis));
            }
        }

        /// <summary>A fresh grenade in hand: pin back in.</summary>
        private void ResetPin()
        {
            if (_ringHand != null)
            {
                DropRing(_ringHand.Velocity);
            }
            else if (_ring != null && _pinPulled)
            {
                DropRing(Vector3.zero);
            }
            _pinPulled = false;
            _holdingPin = false;
            if (_modPin != null)
            {
                _modPin.localScale = _modPinScale;
            }
            else if (_usesPin && _ring == null)
            {
                _ring = PinRing.Create();
            }
            VRHand off = _sys.Rig.Off;
            if (off.Role == HandRole.Pin && _ringHand == null)
            {
                off.Role = HandRole.Free;
            }
        }

        private void ResetVisuals()
        {
            if (_ringHand != null)
            {
                DropRing(_ringHand.Velocity);
            }
            if (_ring != null)
            {
                Object.Destroy(_ring);
                _ring = null;
            }
            if (_modPin != null)
            {
                _modPin.localScale = _modPinScale;
            }
            VRHand off = _sys.Rig.Off;
            if (off.Role == HandRole.Pin)
            {
                off.Role = HandRole.Free;
            }
            _holdingPin = false;
        }

        /// <summary>
        /// Autotest: a throw with the pin in must not spawn a live grenade (a dud lands instead and picking it up refunds
        /// it); with the pin pulled the same throw must spawn one.
        /// </summary>
        internal IEnumerator SelfCheck(HeldWeapon held, System.Action<string> report)
        {
            var weapon = held.Weapon as ThrowableWeapon;
            if (weapon == null)
            {
                yield break;
            }
            if (_pinFor != weapon)
            {
                SetupPin(held, weapon);
            }
            if (!_usesPin)
            {
                report("throwable without a pin");
                yield return NoPinSelfCheck(weapon, report);
                yield break;
            }
            float until = Time.realtimeSinceStartup + 3f;
            while ((!weapon.unholstered || !weapon.CanFire()) && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            if (!weapon.unholstered || !weapon.CanFire())
            {
                // The game will not let it be thrown now (a call-in on cooldown, none left): nothing to test.
                report("pin check skipped: the game does not let this one be thrown right now");
                yield break;
            }
            VRHand hand = _sys.Rig.Dominant;
            Transform head = _sys.Rig.Head;
            Vector3 lob = (Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized + Vector3.up).normalized * 16f;
            int before = weapon.ammo + weapon.spareAmmo;
            int duds = GrenadeDud.Count;
            Throw(weapon, hand, lob, true);
            bool dud = GrenadeDud.Count == duds + 1 && LastLiveCount == 0;
            bool refunded = GrenadeDud.RefundLast(weapon.user) && weapon.ammo + weapon.spareAmmo == before;
            report($"pin in: {(dud ? "dud, no live grenade" : "LIVE GRENADE WITH THE PIN IN")}, picked up again: {(refunded ? "refunded" : "NOT REFUNDED")}");
            until = Time.realtimeSinceStartup + 3f;
            while (!weapon.CanFire() && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            if (!weapon.CanFire())
            {
                report("pin pulled: skipped (the game does not let another one be thrown yet)");
                yield break;
            }
            PullPin(null);
            Throw(weapon, hand, lob, true);
            report($"pin pulled: {(LastLiveCount > 0 ? "live grenade thrown" : "NO GRENADE THROWN")}");
            // In slow motion (0.2) the same throw: with SlowMotionHands Normal it flies at the throw's speed in real time until it lands (it went
            // at a fifth of it and dropped near the feet; 2026-11-08).
            // (One to throw: after the dud and the live one the pouch can be out, and the check ended without a word; 2026-11-08.)
            if (weapon.ammo == 0 && !weapon.HasSpareAmmo())
            {
                weapon.ammo = 1;
            }
            else if (weapon.ammo == 0)
            {
                weapon.InstantlyReload();
            }
            until = Time.realtimeSinceStartup + 3f;
            while (!weapon.CanFire() && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            if (!weapon.CanFire() || VRConfig.SlowedHands || Time.timeScale < 0.999f)
            {
                report($"pin pulled, slow motion: skipped ({(VRConfig.SlowedHands ? "slowed hands" : Time.timeScale < 0.999f ? "already slowed" : "the game does not let one be thrown")})");
                yield break;
            }
            float scaleBefore = Time.timeScale;
            try
            {
                GameManager.SetTimeScale(0.2f);
                yield return null;
                PullPin(null);
                Throw(weapon, hand, lob, true);
                GrenadeProjectile g = null;
                foreach (Projectile p in _lastThrown)
                {
                    g = g ?? p as GrenadeProjectile;
                }
                if (g != null)
                {
                    Vector3 from = g.transform.position;
                    float t0 = Time.realtimeSinceStartup;
                    yield return new WaitForSecondsRealtime(0.2f);
                    float dt = Time.realtimeSinceStartup - t0, went = Vector3.Distance(g.transform.position, from);
                    float real = lob.magnitude * dt;
                    report($"pin pulled, slow motion (0.2): {went:0.0} m in its first {dt:0.00} s of real time (thrown at {lob.magnitude:0} m/s: {real:0.0} m)"
                           + (went < real * 0.5f ? " (NOT IN REAL TIME: it went at the slowed world's pace)" : ""));
                }
            }
            finally
            {
                GameManager.SetTimeScale(scaleBefore > 0f ? scaleBefore : 1f);
            }
        }

        /// <summary>
        /// Autotest for what has no pin (2026-11-08): a bag thrown at 3 m/s must leave at 3 m/s (its body's speed was the prefab's, whatever the
        /// toss); a C4 charge thrown, then A pressed on the detonator in the hand, must go off (no charge thrown in VR ever went off).
        /// </summary>
        private IEnumerator NoPinSelfCheck(ThrowableWeapon weapon, System.Action<string> report)
        {
            float until = Time.realtimeSinceStartup + 3f;
            while ((!weapon.unholstered || !weapon.CanFire()) && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }
            if (!weapon.CanFire())
            {
                yield break;
            }
            VRHand hand = _sys.Rig.Dominant;
            Vector3 flat = Vector3.ProjectOnPlane(_sys.Rig.Head.forward, Vector3.up).normalized;
            Vector3 toss = (flat + Vector3.up * 0.4f).normalized * 3f;
            Throw(weapon, hand, toss, true);
            Projectile first = null;
            foreach (Projectile p in _lastThrown)
            {
                first = first ?? p;
            }
            if (first is RigidbodyProjectile)
            {
                yield return new WaitForFixedUpdate();
                Rigidbody body = first != null ? first.GetComponent<Rigidbody>() : null;
                float speed = body != null ? body.velocity.magnitude : -1f;
                report($"bag tossed at 3.0 m/s: {(body == null ? "NO BODY ON IT" : Mathf.Abs(speed - 3f) < 0.6f ? $"left at {speed:0.0} m/s" : $"NOT THE TOSS: left at {speed:0.0} m/s")}");
            }
            if (weapon is RemoteDetonatorWeapon detonator)
            {
                List<RemoteDetonatedProjectile> charges = ChargesOf(detonator);
                int thrown = 0;
                foreach (RemoteDetonatedProjectile c in charges ?? new List<RemoteDetonatedProjectile>())
                {
                    thrown += c != null ? 1 : 0;
                }
                yield return new WaitForSecondsRealtime(1.5f); // (landed and stuck)
                Input.VRInput.SimulatePress(DigitalAction.SlideRelease, hand.Side);
                yield return new WaitForSecondsRealtime(1.2f); // (its detonate delay, 0.3 s on the vanilla C4)
                int left = 0;
                foreach (RemoteDetonatedProjectile c in charges ?? new List<RemoteDetonatedProjectile>())
                {
                    left += c != null && c.gameObject.activeInHierarchy ? 1 : 0;
                }
                report($"C4: {thrown} charge(s) out, A pressed: {(thrown == 0 ? "NO CHARGE THROWN" : left == 0 ? "set off" : $"NOT SET OFF ({left} still out)")}; "
                       + $"{(_sys.Held != null && _sys.Held.Weapon == weapon ? "the detonator still in the hand" : "the detonator put away")}");
            }
        }

        /// <summary>
        /// Autotest: the grenade in the hand let go where the hand is, its pin pulled first (the strap check: let go on a held
        /// body, it must be strapped to it). Returns how many live grenades left the hand.
        /// </summary>
        internal int TestLetGoLive(HeldWeapon held)
        {
            var weapon = held != null ? held.Weapon as ThrowableWeapon : null;
            if (weapon == null)
            {
                return 0;
            }
            if (_pinFor != weapon)
            {
                SetupPin(held, weapon);
            }
            if (_usesPin && !_pinPulled)
            {
                PullPin(null);
            }
            return Throw(weapon, _sys.Rig.Dominant, Vector3.zero, false) ? LastLiveCount : 0;
        }

        /// <summary>Death or a new map: the grenades drawn next are fresh ones, pins in.</summary>
        public void ForgetPulledPins()
        {
            _pulledPutAway.Clear();
            if (_ringHand != null)
            {
                // (Dead with the pulled ring in the free hand: the hand kept its Pin role and the ring through the death screen, and the new
                // life's free hand could take nothing until it let go; wave 54.)
                DropRing(_ringHand.Velocity);
            }
        }

        /// <summary>The free hand put a grenade away with its pin out: drawn again (either hand), it is still pulled.</summary>
        internal void PutAwayPulled(ThrowableWeapon weapon)
        {
            if (weapon != null)
            {
                _pulledPutAway.Add(weapon);
            }
        }

        /// <summary>Whether this grenade was put away with its pin out (the mark is taken: it is in a hand again).</summary>
        internal bool TakePulled(ThrowableWeapon weapon) => weapon != null && _pulledPutAway.Remove(weapon);

        public void Release()
        {
            _armed = false;
            if (_listening != null)
            {
                _listening.onSpawnProjectiles.RemoveListener(OnSpawned);
                _listening = null;
            }
            // Put away with the pin out: it stays out, and is still out when the grenade is drawn again.
            if (_pinPulled && _usesPin && _pinFor != null)
            {
                _pulledPutAway.Add(_pinFor);
            }
            ResetVisuals();
            _pinFor = null;
            _pinRig = null;
            _pinPulled = false;
            VRGameInput.SuppressFire = false;
        }
    }

    /// <summary>
    /// Physical melee: a fast enough sweep of the blade sphere-casts along the path the blade travelled this
    /// frame and applies the weapon's own damage, sounds and forces to whatever it cut through.
    /// </summary>
    public sealed class MeleeHandler
    {
        private readonly WeaponSystem _sys;
        private Vector3 _lastTip, _lastBase;
        /// <summary>The last tip in the rig's own frame: where it would be now had it only moved with the player.</summary>
        private Vector3 _lastTipInRig;
        private bool _hasLast;
        /// <summary>A blade that moved this far in one frame was carried (a teleport, a ladder, a seat), not swung.</summary>
        private const float MaxSweep = 1.5f;
        /// <summary>The game's own melee mask (MeleeWeapon.ShootMeleeRay): the hitbox layers, the default layer and layer 12.</summary>
        private const int GameMeleeMask = 70913;
        /// <summary>The game's first-person layer (the drawn weapon and arms), never a wall a blow stops at.</summary>
        private const int FirstPersonLayer = 18;
        /// <summary>The vehicles' layer, as the game's melee cast reads it (MeleeWeapon.SphereCast).</summary>
        private const int VehicleLayer = 12;
        /// <summary>No fist, gun or held thing hits below this (m/s), whatever the knife's own setting: a walk is no blow.</summary>
        private const float MinBlowSpeed = 2.2f;

        /// <summary>
        /// How fast a fist, a swung gun or a held thing must move against the body to hit (and the speed over which a hand
        /// reaching for a soldier punches instead of grabbing): the knife's setting, at least <see cref="MinBlowSpeed"/>.
        /// </summary>
        internal static float BlowSpeed => Mathf.Max(MinBlowSpeed, VRConfig.MeleeSwingSpeed.Value);
        private float _lastHit = -10f;
        // A knock on plain wall has its own clock: it held back the next swing's hit for 0.28 s (wave 54)
        private float _lastKnock = -10f;
        private float _bladeLength = -1f;
        private Vector3 _bladeDir = Vector3.forward;
        private Weapon _weapon;

        public MeleeHandler(WeaponSystem sys)
        {
            _sys = sys;
        }

        /// <summary>Samples the blade after placement; hits are resolved here (render time) so the sweep matches what you saw.</summary>
        public void BeforeRender(HeldWeapon held)
        {
            var melee = held.Weapon as MeleeWeapon;
            // The air horn is no blade: its blow is a blast on the trigger (Airhorn.ShootMeleeRay, a cone from its bell). Swung, it struck as a
            // club with the blast's damage, and its trigger did nothing (scout on special weapons, 2026-11-08).
            if (melee == null || melee is Airhorn)
            {
                _hasLast = false;
                return;
            }
            if (_weapon != melee)
            {
                _weapon = melee;
                MeasureBlade(held.Rig, out _bladeDir, out _bladeLength);
                _hasLast = false;
            }
            if (!_sys.Rig.Dominant.Tracked)
            {
                // Tracking lost: the frame it comes back the hand's jump to where it is is no swing (up to 1.4 m in a frame read
                // as a fast one and cut along the jump; throw hunt, 2026-10-20). That frame only takes the pose.
                _hasLast = false;
                return;
            }
            WeaponRig rig = held.Rig;
            Vector3 basePoint = rig.ToWorld(rig.Data.GripPoint + _bladeDir * Mathf.Min(0.08f, _bladeLength * 0.3f));
            Vector3 tip = rig.ToWorld(rig.Data.GripPoint + _bladeDir * _bladeLength);
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1f / 240f); // (a 2 ms frame read the hand's jitter as a swing; at 144 Hz a frame is 6.9 ms, untouched)
            Transform body = _sys.Rig.Root;
            if (_hasLast && !NoFrameTime)
            {
                // The swing is the blade's speed against the player's own body: running (about 6 m/s) or turning with the
                // stick with a knife held still counted as swinging it (2.6 m/s needed) and cut whatever you ran into.
                float speed = (tip - body.TransformPoint(_lastTipInRig)).magnitude / dt;
                float cooldown = Mathf.Max(0.28f, melee.configuration.cooldown * 0.8f);
                bool carried = (tip - _lastTip).sqrMagnitude > MaxSweep * MaxSweep; // the hit test would span the whole jump
                if (!carried && speed > VRConfig.MeleeSwingSpeed.Value && Time.unscaledTime - _lastHit > cooldown && !VRGameInput.GunInputBlocked)
                {
                    if (Swing(melee, _lastTip, tip, _lastBase, basePoint))
                    {
                        _lastHit = Time.unscaledTime; // (real time, as the swing's speed: in slow motion a game-time cooldown lasted five times as long)
                    }
                }
            }
            _lastTip = tip;
            _lastTipInRig = body.InverseTransformPoint(tip);
            _lastBase = basePoint;
            _hasLast = true;
        }

        /// <summary>
        /// The blade (or head) of a melee weapon, from the grip to the farthest point of its own shape. Swords, axes and
        /// wrenches are rarely built with the blade along the "aim" axis of the rig: a sabre held blade-up would otherwise
        /// test its hits at a point floating in front of the hand.
        /// </summary>
        internal static void MeasureBlade(WeaponRig rig, out Vector3 dirGun, out float length)
        {
            WeaponRigData d = rig.Data;
            Quaternion frame = OpenVRMath.SafeLookRotation(d.AimAxis, d.Up);
            dirGun = d.AimAxis;
            length = 0.25f;
            float best = 0f;
            foreach (ShapeFit.Piece piece in GunCollider.Fit(rig, frame, d.GripPoint))
            {
                foreach (Vector3 p in piece.Points)
                {
                    float dist = p.magnitude;
                    if (dist > best)
                    {
                        best = dist;
                        dirGun = frame * (p / Mathf.Max(dist, 1e-5f));
                    }
                }
            }
            if (best > 0.05f)
            {
                length = Mathf.Clamp(best, 0.12f, 1.8f);
            }
        }

        private bool Swing(MeleeWeapon melee, Vector3 fromTip, Vector3 toTip, Vector3 fromBase, Vector3 toBase)
        {
            Actor user = melee.user;
            if (user == null)
            {
                return false;
            }
            Vector3 sweep = toTip - fromTip;
            Vector3 dir = sweep.normalized;
            float radius = Mathf.Clamp(melee.radius * 0.5f, 0.06f, 0.3f);
            Vector3 midFrom = Vector3.Lerp(fromBase, fromTip, 0.5f);
            Vector3 midTo = Vector3.Lerp(toBase, toTip, 0.5f);
            // Nothing but the player in the blade's way (most fast frames of a swing through the air): no cast. The game's cast
            // needs the player's own hitboxes switched off around it, and switching colliders off and on is paid in the physics
            // scene: it ran on every fast frame of a swing that hit nothing (review, 2026-10-24).
            if (!PathHasTarget(user, new Ray(fromTip, dir), sweep.magnitude + 0.05f, radius)
                && !PathHasTarget(user, new Ray(midFrom, (midTo - midFrom).normalized), (midTo - midFrom).magnitude + 0.05f, radius))
            {
                return false;
            }
            bool disabled = user.DisableHitboxColliders();
            bool hitSomething = false;
            try
            {
                // Two casts: along the tip's path and along the middle of the blade.
                hitSomething = Cast(melee, new Ray(fromTip, dir), sweep.magnitude + 0.05f, radius, dir)
                               || Cast(melee, new Ray(midFrom, (midTo - midFrom).normalized), (midTo - midFrom).magnitude + 0.05f, radius, dir);
            }
            catch (System.Exception e)
            {
                // (As BashCast: the game's damage code, or a mod's hitbox, throwing inside it escaped the render step on every fast
                // frame of a swing.)
                Log.ExceptionOnce("knife swing", e);
            }
            finally
            {
                if (disabled)
                {
                    user.EnableHitboxColliders();
                }
            }
            if (hitSomething)
            {
                _sys.Rig.Dominant.Haptic(0.08f, 70f, 1f);
                user.PlaySwingAnimation();
            }
            return hitSomething;
        }

        private static readonly RaycastHit[] PathHits = new RaycastHit[16];

        /// <summary>
        /// Whether a blade's path (as <see cref="Cast"/> sweeps it, the game's own back-off included) touches anything but the
        /// player: another soldier, a wall, a vehicle, a loose body. The player's own hitboxes and body are left out by owner.
        /// </summary>
        private static bool PathHasTarget(Actor user, Ray ray, float distance, float radius)
        {
            float back = radius * 2f;
            int n = Physics.SphereCastNonAlloc(new Ray(ray.origin - ray.direction * back, ray.direction), radius, PathHits, distance + back, GameMeleeMask);
            for (int i = 0; i < n; i++)
            {
                Collider c = PathHits[i].collider;
                if (c == null || PropPhysics.IsPlayerCollider(c) || c.gameObject.layer == FirstPersonLayer)
                {
                    continue;
                }
                if (Hitbox.IsHitboxLayer(c.gameObject.layer))
                {
                    if (BodyGrab.HurtableOf(c) != user)
                    {
                        return true; // another's hitbox (the game's cast takes any but the user's)
                    }
                    continue;
                }
                // A vehicle, a loose thing or a breakable: the cast pushes, breaks or hits it. Static level geometry it does nothing
                // with: each fast frame past a wall switched the player's hitboxes off and on for two casts (scout, 2026-10-27).
                if (c.gameObject.layer == VehicleLayer || c.attachedRigidbody != null || c.GetComponentInParent<Destructible>() != null)
                {
                    return true;
                }
            }
            return n >= PathHits.Length; // (a full buffer: cast to be sure)
        }

        private static readonly RaycastHit[] WallHits = new RaycastHit[32]; // (32 as BashHits: 16 filled in a crowd and the wall behind was dropped; scout)

        /// <summary>
        /// The nearest wall on the blade's path that blocks a blow (<see cref="BlocksBlow"/>), as the game's cast measures it (from its
        /// backed-off start, only hits within the stroke). The game keeps only the nearest wall of all: when that one blocks nothing
        /// (a soldier's gear, the player's own body, a magazine in a hand), the real wall behind it was lost and the blade went through
        /// it to a soldier beyond. Cast again only then.
        /// </summary>
        private static RaycastHit NearestBlockingWall(Ray ray, float distance, float radius, RaycastHit nearest)
        {
            if (nearest.collider == null || BlocksBlow(nearest.collider))
            {
                return nearest;
            }
            var best = new RaycastHit { distance = float.MaxValue };
            float back = radius * 2f;
            Vector3 onto = ray.direction * distance;
            float onto2 = Mathf.Max(onto.sqrMagnitude, 1e-8f);
            int n = Physics.SphereCastNonAlloc(new Ray(ray.origin - ray.direction * back, ray.direction), radius, WallHits, distance + back, GameMeleeMask);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = WallHits[i];
                Collider c = h.collider;
                if (c == null || h.distance >= best.distance)
                {
                    continue;
                }
                int layer = c.gameObject.layer;
                float along = Vector3.Dot(h.point - ray.origin, onto) / onto2;
                if (along < 0f || along > 1f || Hitbox.IsHitboxLayer(layer) || layer == VehicleLayer || layer == FirstPersonLayer || !BlocksBlow(c))
                {
                    continue; // (as the game's cast: hitboxes and vehicles are not walls, layer 18 is nothing to it)
                }
                best = h;
            }
            return best;
        }

        private bool Cast(MeleeWeapon melee, Ray ray, float distance, float radius, Vector3 direction) // (instance: the wall knock below buzzes the hand, Tasks 431)
        {
            melee.SphereCast(ray, radius, distance, GameMeleeMask, out RaycastHit hitWall, out MeleeWeapon.RaycastHitHitbox hitEnemy,
                out MeleeWeapon.RaycastHitHitbox hitAlly, out RaycastHit hitVehicle);
            hitWall = NearestBlockingWall(ray, distance, radius, hitWall);
            // (A miss is no block whatever distance the game's cast leaves in it: at a default 0, nothing past the blade was ever hit; melee scout.)
            float wallAt = hitWall.collider != null && BlocksBlow(hitWall.collider) ? hitWall.distance : float.MaxValue;
            float vehicleAt = hitVehicle.collider != null ? hitVehicle.distance : float.MaxValue;
            float blocking = Mathf.Min(wallAt, vehicleAt);
            if (hitEnemy.hitInfo.collider != null && hitEnemy.hitInfo.distance < blocking)
            {
                melee.DamageHitbox(direction, hitEnemy);
                return true;
            }
            if (hitAlly.hitInfo.collider != null && hitAlly.hitInfo.distance < blocking)
            {
                melee.DamageHitbox(direction, hitAlly);
                return true;
            }
            if (hitVehicle.collider != null && hitVehicle.distance <= blocking) // (not through a wall, as the two above)
            {
                melee.HitVehicle(direction, hitVehicle);
                return true;
            }
            if (hitWall.collider != null && BlocksBlow(hitWall.collider))
            {
                Rigidbody body = hitWall.collider.attachedRigidbody;
                Destructible destructible = hitWall.collider.GetComponentInParent<Destructible>();
                if (body != null)
                {
                    melee.HitRigidbody(direction, body, hitWall);
                }
                if (destructible != null)
                {
                    melee.HitDestructible(direction, hitWall, destructible);
                }
                if (body == null && destructible == null && Time.unscaledTime - _lastKnock > 0.28f)
                {
                    // A blade stopped by plain wall gets one short dull knock, so the stop is felt rather than read as a miss; once per
                    // stop, not every frame of the swing (Tasks 431).
                    _sys.Rig.Dominant.Haptic(0.03f, 90f, 0.5f);
                    _lastKnock = Time.unscaledTime;
                }
                return body != null || destructible != null;
            }
            return false;
        }

        public void Release()
        {
            _hasLast = false;
            _weapon = null;
            _bashHas = false;
        }

        // ---- a gun swung into someone ---------------------------------------------------------------

        /// <summary>
        /// A frame with no time (reported as 0): no swing is measured on it, only the samples refreshed. Its speed divided by the
        /// floored dt read a 0.3 mm change as 3 m/s, a swing (throw/melee scout, 2026-10-23).
        /// </summary>
        private static bool NoFrameTime => Time.unscaledDeltaTime < 1e-4f;

        /// <summary>Points along the gun from its butt (0) to its muzzle (last), each swept from the last frame (world and body space).</summary>
        private const int MaxBashPoints = 12;
        private readonly Vector3[] _bashAt = new Vector3[MaxBashPoints], _bashInRig = new Vector3[MaxBashPoints];
        private int _bashCount;
        private bool _bashHas;
        private Weapon _bashWeapon;
        private string _bashName; // the weapon's name, read once: Object.name makes a new string each read, per point per fast frame
        private float _lastBash = -10f;
        private static readonly RaycastHit[] BashHits = new RaycastHit[32]; // (at 16, in a crowd of hitboxes a wall could fall off the unsorted list and a blow reach through it)

        /// <summary>
        /// A gun (not a melee weapon) swung into an enemy hits them, with its muzzle end or its butt: a muzzle strike or a
        /// butt stroke (user, 2026-10-16: "hitting enemies with weapons doesn't do damage"). Its speed against the player's
        /// own body, as a knife's (walking or turning is no swing); the harder and the heavier, the more damage. Once every
        /// half second at most.
        /// </summary>
        public void Bash(HeldWeapon held)
        {
            Weapon w = held.Weapon;
            Actor user = w != null ? w.user : null;
            WeaponRig rig = held.Rig;
            if (user == null || rig.GunBody == null || held.Rig.Data.Action == ActionType.Throwable)
            {
                _bashHas = false;
                return;
            }
            if (_bashWeapon != w)
            {
                _bashWeapon = w;
                _bashName = w.name;
                _bashHas = false;
            }
            if (!_sys.Rig.Dominant.Tracked)
            {
                _bashHas = false; // as the blade: the jump back into tracking is no bash
                return;
            }
            WeaponRigData d = rig.Data;
            Vector3 muzzle = rig.ToWorld(d.MuzzlePoint);
            // The butt: the stock's end on a long gun (where the drawn model ends: a rifle's stock runs 30 to 35 cm behind the grip,
            // and a butt stroke with its last 10 cm hit nothing at a fixed 20), the grip's heel on a handgun.
            Vector3 butt = rig.ToWorld(held.StockButt ?? (d.Handgun ? d.GripPoint - d.Up * 0.04f : d.GripPoint - d.AimAxis * 0.2f));
            Transform body = _sys.Rig.Root;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1f / 240f); // (a 2 ms frame read the hand's jitter as a swing; at 144 Hz a frame is 6.9 ms, untouched)
            // Points at most 10 cm apart (4 to 12), from the butt to the muzzle: four on a rifle were 27 cm apart, and a head or an arm
            // passing between their 12 cm sweeps took no hit (user, 2026-10-24: "I cannot punch them with parts of my weapons").
            int count = Mathf.Clamp(Mathf.CeilToInt(Vector3.Distance(butt, muzzle) / 0.1f) + 1, 4, MaxBashPoints);
            if (count != _bashCount)
            {
                _bashCount = count;
                _bashHas = false; // (the samples were of another spacing)
            }
            // Points along the gun, from its butt to its muzzle, each swept on its own: with the muzzle's tip and the butt alone,
            // a swing that landed with the middle of the gun (a handguard, a magazine, a receiver) hit nothing, and a pistol punch
            // needed its muzzle over 3.1 m/s (user, 2026-10-19 night: "when i punch things with objects such as weapons they dont
            // take damage", task 306). The knife's speed now (MeleeSwingSpeed, 2.6 m/s): a swing, not a walk or a turn.
            // (Not with the laser on one of the mod's panels either, as the trigger: review, 2026-10-20.)
            if (_bashHas && !NoFrameTime && Time.unscaledTime - _lastBash > 0.5f && Time.unscaledTime - _lastBlow > 0.5f && !VRGameInput.GunInputBlocked)
            {
                bool carried = (muzzle - _bashAt[count - 1]).sqrMagnitude > MaxSweep * MaxSweep;
                float need = BlowSpeed;
                int near = -1; // a soldier anywhere the gun swept this frame: asked once, at its first fast point
                for (int k = count - 1; k >= 0 && !carried; k--)
                {
                    Vector3 at = Vector3.Lerp(butt, muzzle, k / (float)(count - 1));
                    float stepped = (at - body.TransformPoint(_bashInRig[k])).magnitude;
                    if (stepped > 0.25f)
                    {
                        carried = true; // (a tracking jump, not a swing: 30 cm in a frame read as 72 m/s and a full blow; melee scout, 2026-12-01)
                        break;
                    }
                    float speed = stepped / dt;
                    if (speed <= need)
                    {
                        continue;
                    }
                    if (near < 0)
                    {
                        // One overlap round the whole gun, as wide as its farthest point moved (a straight gun's points move
                        // least to most from one end to the other), instead of up to 12 sweeps through the air on every fast
                        // frame of a swing that meets nobody (review, 2026-10-24).
                        float moved = Mathf.Max((muzzle - _bashAt[count - 1]).magnitude, (butt - _bashAt[0]).magnitude);
                        near = SoldierNear(user, butt, muzzle, moved + BashRadius * 3f) ? 1 : 0;
                    }
                    if (near == 0)
                    {
                        break;
                    }
                    if (BashCast(w, user, _bashAt[k], at, speed, d.Handgun ? 0.6f : d.IsMachineGun ? 1.4f : 1f, _bashName, d.Key))
                    {
                        _lastBash = Time.unscaledTime;
                        GameSounds.Blow(at, 0.7f, d.Handgun ? 1.08f : 0.95f);
                        _sys.Rig.Dominant.Haptic(0.1f, 60f, 1f);
                        if (held.TwoHanded)
                        {
                            _sys.Rig.Off.Haptic(0.08f, 60f, 0.8f);
                        }
                        held.Nudge(-(at - _bashAt[k]).normalized * 0.6f, 20f); // the blow jars the gun back
                        break;
                    }
                }
            }
            for (int k = 0; k < count; k++)
            {
                Vector3 at = Vector3.Lerp(butt, muzzle, k / (float)(count - 1));
                _bashAt[k] = at;
                _bashInRig[k] = body.InverseTransformPoint(at);
            }
            _bashHas = true;
        }

        // ---- a magazine or a grenade swung into someone --------------------------------------------------

        private readonly Vector3[] _blowAt = new Vector3[2], _blowInRig = new Vector3[2];
        private readonly object[] _blowHeld = new object[2];
        private float _lastBlow = -10f;
        private readonly float[] _lastBlowBy = { -10f, -10f };

        /// <summary>When each hand last landed a blow (game time): a fist that just hit does not then take hold of whom it hit (BodyGrab).</summary>
        internal static readonly float[] LastHandBlow = { -10f, -10f };
        // What each held thing is called in the log and its once-key, made once (built every fast frame, hit or not): PropKind's
        // order, then the grenade, then an empty fist.
        private static readonly string[] BlowLabels = { "a held magazine", "a held shell", "a held rocket", "a held grenade", "a fist" };
        private static readonly string[] BlowKeys = { "blow:magazine", "blow:shell", "blow:rocket", "blow:grenade", "blow:fist" };
        private const int GrenadeBlow = 3, FistBlow = 4;
        private static readonly object[] Fists = { new object(), new object() }; // what an empty fist "holds", one a hand

        /// <summary>
        /// What a hand holds besides a gun, swung into an enemy, hits them lightly: a magazine, shell or rocket in the hand, or
        /// a grenade held to throw ("hitting things with held objects does no damage": only guns and blades hit; user,
        /// 2026-10-19 night, task 306). The palm's path, swept as a gun's points are, at the same speed against the player's
        /// own body (a swing, not a walk or a turn); once every half second at most. The damage is credited to the gun in use.
        /// An empty hand closed into a fist punches the same way, every 0.3 s a hand, credited to the player alone.
        /// </summary>
        public void HandBlows(HeldWeapon held)
        {
            Actor user = Util.GameContext.PlayerActor;
            Weapon source = held != null && held.Weapon != null ? held.Weapon : user != null ? user.activeWeapon : null;
            // (No weapon needed for a fist: the damage is the player's own then.)
            bool canFist = user != null && !user.dead && Util.GameContext.PlayerOnFoot && !VRGameInput.GunInputBlocked;
            bool can = canFist && source != null;
            Transform body = _sys.Rig.Root;
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1f / 240f); // (a 2 ms frame read the hand's jitter as a swing; at 144 Hz a frame is 6.9 ms, untouched)
            for (int i = 0; i < 2; i++)
            {
                VRHand h = _sys.Rig.Hands[i];
                // An empty hand closed into a fist punches (user, 2026-10-24: "I cannot punch them with my hands if they are fists";
                // Boneworks' hands are physical, and their impacts are blunt attacks): a free hand with its grip closed.
                bool fist = canFist && h != null && h.Tracked && h.Role == HandRole.Free && h.Held == null && VRInput.GetGrip(h.Side) > 0.6f
                            && !BodyGrab.Reaching(i); // (a hand reaching to take hold of a soldier does not punch him on the way)
                object what = fist ? Fists[i]
                    : !can || h == null || !h.Tracked ? null
                    : h.Held is MagazineProp prop && prop.Go != null ? prop
                    : h == _sys.Rig.Dominant && held != null && held.Weapon != null && held.Rig.Data.Action == ActionType.Throwable ? (object)held.Weapon
                    : null;
                if (what == null)
                {
                    _blowHeld[i] = null;
                    continue;
                }
                Vector3 at = fist ? h.PalmCentre : h.Palm.position; // a fist strikes with its knuckles, round the fist's hollow
                if (RecordNotes && fist)
                {
                    float measured = (at - body.TransformPoint(_blowInRig[i])).magnitude / dt;
                    FistNote = $"same fist {ReferenceEquals(what, _blowHeld[i])}, {Time.unscaledTime - _lastBlowBy[i]:0.00} s since its blow, "
                               + $"{Time.unscaledTime - _lastBash:0.00} s since a bash, moved {(at - _blowAt[i]).magnitude * 100f:0} cm at {measured:0.0} m/s";
                }
                // Each hand on its own clock (a left-right combination), a fist sooner again than a swung magazine.
                if (ReferenceEquals(what, _blowHeld[i]) && !NoFrameTime && Time.unscaledTime - _lastBlowBy[i] > (fist ? 0.3f : 0.5f) && Time.unscaledTime - _lastBash > 0.5f
                    && (at - _blowAt[i]).sqrMagnitude < MaxSweep * MaxSweep)
                {
                    float speed = (at - body.TransformPoint(_blowInRig[i])).magnitude / dt;
                    // (Not swept with no soldier anywhere round the hand's path this frame, as the gun's bash: a sphere cast on every
                    // fast frame of every swing through the air.)
                    if (speed > BlowSpeed && SoldierNear(user, _blowAt[i], at, BashRadius * 3f))
                    {
                        int kind = fist ? FistBlow : what is MagazineProp m ? (int)m.Kind : GrenadeBlow;
                        float weight = fist ? 0.4f : what is MagazineProp ? 0.45f : 0.55f;
                        if (BashCast(fist ? null : source, user, _blowAt[i], at, speed, weight, BlowLabels[kind], BlowKeys[kind]))
                        {
                            _lastBlow = Time.unscaledTime;
                            _lastBlowBy[i] = Time.unscaledTime;
                            LastHandBlow[i] = Time.unscaledTime; // (real time: a grab's 0.6 s after a punch lasted 3 s in slow motion)
                            GameSounds.Blow(at, fist ? 0.4f : 0.55f, fist ? 0.75f : 0.9f);
                            h.Haptic(0.08f, 60f, 0.9f);
                        }
                    }
                }
                _blowHeld[i] = what;
                _blowAt[i] = at;
                _blowInRig[i] = body.InverseTransformPoint(at);
            }
        }

        // weight: a pistol 0.6 (about a knife's light blow), a rifle 1, a machine gun 1.4; a held magazine or grenade less.
        /// <summary>Autotest: notes on the last fist frame and the last sweep, kept while set (why a blow struck or not).</summary>
        internal static bool RecordNotes;
        internal static string FistNote = "", CastNote = "";

        /// <summary>The radius of a blow's sweep (a gun's points, a fist, a held thing).</summary>
        private const float BashRadius = 0.06f;
        private static readonly Collider[] NearBuffer = new Collider[32];

        /// <summary>
        /// Whether a soldier a blow could hurt (alive, of either team, not the player) has a collider within a capsule round a
        /// line: none, and no sweep along that line can hit one.
        /// </summary>
        private static bool SoldierNear(Actor user, Vector3 lineFrom, Vector3 lineTo, float radius)
        {
            int n = Physics.OverlapCapsuleNonAlloc(lineFrom, lineTo, radius, NearBuffer, Hitbox.ALL_HITBOX_LAYER_MASK, QueryTriggerInteraction.Collide);
            if (n >= NearBuffer.Length)
            {
                return true; // (a full buffer: sweep to be sure)
            }
            for (int i = 0; i < n; i++)
            {
                Collider c = NearBuffer[i];
                Hurtable h = c != null ? BodyGrab.HurtableOf(c) : null;
                if (h != null && h != user && !(h is Actor soldier && soldier.dead))
                {
                    return true; // (a friend too: the game's own knife and the player's bullets hurt his own side)
                }
            }
            return false;
        }

        /// <summary>
        /// Whether something a blow meets on its way stops it: a wall, a vehicle, a loose thing. Never the player's own body, hands
        /// or what they hold (the held gun's stand-in, a magazine in a hand), and never a soldier's own gear: a mod's soldier with
        /// colliders on his helmet, vest or pack, or a gun with colliders of its own, took no blow at all, fist, gun or knife
        /// (user, 2026-10-25: "I cannot punch enemies with things or my fists"; not one blow in the session's log).
        /// </summary>
        internal static bool BlocksBlow(Collider c)
        {
            if (c == null || c.gameObject.layer == FirstPersonLayer || PropPhysics.IsPlayerCollider(c))
            {
                return false;
            }
            Rigidbody body = c.attachedRigidbody;
            if (body != null && body.GetComponent<GunProxyBody>() != null)
            {
                return false;
            }
            if (c.GetComponentInParent<Actor>() != null)
            {
                return false; // (a soldier's: the soldier is what it hits)
            }
            VRRig rig = VRRig.Instance;
            if (rig != null)
            {
                foreach (VRHand h in rig.Hands)
                {
                    if (h != null && h.Held is MagazineProp prop && prop.Go != null && c.transform.IsChildOf(prop.Go.transform))
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        /// <summary>A collider as the log names it: its object, kind, layer and the root it is under.</summary>
        private static string Describe(Collider c) => c == null ? "nothing"
            : $"{c.name} ({c.GetType().Name}, layer {c.gameObject.layer}, under {c.transform.root.name}{(c.attachedRigidbody != null ? c.attachedRigidbody.isKinematic ? ", kinematic" : ", dynamic" : "")})";

        private static bool BashCast(Weapon w, Actor user, Vector3 from, Vector3 to, float speed, float weight, string label, string key)
        {
            Vector3 sweep = to - from;
            float length = sweep.magnitude;
            if (length < 1e-4f)
            {
                return false;
            }
            Vector3 dir = sweep / length;
            // The player's own hitboxes are skipped by their owner below, not switched off and on every fast frame (255.P7-1).
            try
            {
                const float radius = BashRadius;
                int n = Physics.SphereCastNonAlloc(new Ray(from - dir * radius, dir), radius, BashHits, length + radius * 2f, GameMeleeMask);
                Hurtable best = null;
                RaycastHit bestHit = default;
                float bestDistance = float.MaxValue, wall = float.MaxValue;
                Collider wallHit = null;
                for (int i = 0; i < n; i++)
                {
                    RaycastHit h = BashHits[i];
                    if (h.collider == null)
                    {
                        continue;
                    }
                    if (!Hitbox.IsHitboxLayer(h.collider.gameObject.layer))
                    {
                        // A wall or vehicle in the way stops the blow, as a knife's (an enemy behind a wall was hit; 255.B3-2).
                        if (h.distance < wall && BlocksBlow(h.collider))
                        {
                            wall = h.distance;
                            wallHit = h.collider;
                        }
                        continue;
                    }
                    if (h.distance >= bestDistance)
                    {
                        continue;
                    }
                    Hurtable target = BodyGrab.HurtableOf(h.collider);
                    if (target == null || target == user || target is Actor a && a.dead)
                    {
                        continue;
                    }
                    best = target;
                    bestHit = h;
                    bestDistance = h.distance;
                }
                if (RecordNotes)
                {
                    CastNote = $"{n} hit(s) over {length * 100f:0} cm, nearest soldier {(best != null ? best.name + $" at {bestDistance * 100f:0} cm" : "none")}, "
                               + $"nearest wall {(wallHit != null ? $"{Describe(wallHit)} at {wall * 100f:0} cm" : "none")}";
                }
                if (best != null && bestDistance > wall && !Log.Logged("blow-walled"))
                {
                    // (Once a session, for the log: what stopped a blow that was on its way to a soldier.)
                    Log.InfoOnce("blow-walled", $"{label}: a blow at {best.name} was stopped by {Describe(wallHit)} {(bestDistance - wall) * 100f:0} cm before him.");
                }
                if (best == null || bestDistance > wall)
                {
                    return false;
                }
                var info = new DamageInfo(DamageInfo.DamageSourceType.Melee, user, w)
                {
                    healthDamage = Mathf.Clamp(speed * 9f * weight, 20f, 90f),
                    balanceDamage = Mathf.Clamp(speed * 30f * weight, 60f, 250f),
                    point = bestHit.point.sqrMagnitude > 0f ? bestHit.point : to,
                    direction = dir,
                    impactForce = dir * (150f * weight * Mathf.Min(speed, 8f))
                };
                best.Damage(info);
                if (!Log.Logged("bash:" + key))
                {
                    Log.InfoOnce("bash:" + key, $"{label}: swung into {best.name} at {speed:0.0} m/s, {info.healthDamage:0} damage.");
                }
                return true;
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("gun bash", e);
                return false;
            }
        }
    }
}
