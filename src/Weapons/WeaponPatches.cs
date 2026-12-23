using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>Hooks that let the VR ammo model and sight-to-eye aiming drive the game's weapons.</summary>
    internal static class WeaponHooks
    {
        /// <summary>
        /// A weapon the player carries, in VR. Seat-mounted guns (vehicle LMGs, turrets) are left to the game: they
        /// reload, aim and show their sights as designed.
        /// </summary>
        public static bool PlayerWeaponInVR(Weapon w) =>
            VRManager.Active && WeaponSystem.Instance != null && w != null && w.UserIsPlayer() && !w.IsMountedWeapon();
    }

    /// <summary>
    /// In VR you spawn with empty hands (SpawnEmptyHanded): the game draws your first weapon as you spawn, and the hand
    /// took it at once, so you started every life holding the primary whether you reached for it or not. It goes back to
    /// its holster before the hand takes it; reach for a holster to draw.
    /// </summary>
    [HarmonyPatch(typeof(Actor), nameof(Actor.SpawnAt))]
    internal static class ActorSpawnEmptyHandedPatch
    {
        /// <summary>
        /// The player spawned while alive (no dead frame for the weapon system to see: a takeover of a soldier kills him silently and spawns
        /// him in one call): what a death lets go of goes now (<see cref="WeaponSystem.LetGoForNewLife"/>).
        /// </summary>
        private static void Prefix(Actor __instance)
        {
            if (VRManager.Active && __instance != null && !__instance.aiControlled && ReferenceEquals(__instance, LocalPlayer.actor) && WeaponSystem.Instance != null)
            {
                Log.Guard("Actor.SpawnAt (VR, a new life)", () => WeaponSystem.Instance.LetGoForNewLife(true));
            }
        }

        private static void Postfix(Actor __instance)
        {
            if (!VRManager.Active || __instance == null || __instance.aiControlled || !VRConfig.SpawnEmptyHanded.Value
                || !VRConfig.HolsterSwitching.Value || !ReferenceEquals(__instance, LocalPlayer.actor))
            {
                return;
            }
            try
            {
                if (__instance.activeWeapon != null && !__instance.IsSeated())
                {
                    // The draw click (unholsterAudio) plays as SpawnAt draws the first weapon: silenced with its holster.
                    UnityEngine.AudioSource draw = __instance.activeWeapon.unholsterAudio;
                    if (draw != null)
                    {
                        draw.Stop();
                    }
                    __instance.HolsterActiveWeapon();
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("Actor.SpawnAt (VR, empty hands)", e); // the spawn goes on, weapon in hand
            }
        }
    }

    /// <summary>
    /// The game draws the last weapon by itself as a swimmer's chest leaves the water. In VR a gun is drawn by the hand: it came up in a
    /// hand that had not reached for anything (journeys, 2026-12-22). Only with weapons held by the grip and drawn from holsters.
    /// </summary>
    [HarmonyPatch(typeof(Actor), nameof(Actor.SwitchWeapon))]
    internal static class SurfacedEmptyHandedPatch
    {
        /// <summary>The player's chest was under water when it was last looked at (WeaponSystem, once a frame).</summary>
        internal static bool WasUnder;

        private static bool Prefix(Actor __instance)
        {
            if (!WasUnder || !VRManager.Active || __instance.immersedInWater || __instance.aiControlled || !ReferenceEquals(__instance, LocalPlayer.actor)
                || !VRConfig.HolsterSwitching.Value || !VRConfig.GripToHoldWeapon.Value)
            {
                return true;
            }
            WasUnder = false;
            return false;
        }
    }

    /// <summary>
    /// The game's laser sight, switched on for good (forceOn), reads its weapon's user without checking there is one: on a
    /// weapon without a user (a copy being measured, a weapon put down) it threw every frame (an MK18 RIII's). Such a
    /// laser stays off; so does one whose mod left out its beam or dot.
    /// </summary>
    [HarmonyPatch(typeof(LaserSight), "LateUpdate")]
    internal static class LaserSightWithoutUserPatch
    {
        private static bool Prefix(LaserSight __instance)
        {
            bool broken = __instance.beamTransform == null || __instance.dotObject == null;
            if (!broken && !(__instance.forceOn && __instance.weapon != null && __instance.weapon.user == null))
            {
                return true;
            }
            if (__instance.beamTransform != null)
            {
                __instance.beamTransform.localScale = new Vector3(1f, 1f, 0f);
            }
            if (__instance.dotObject != null && __instance.dotObject.activeSelf)
            {
                __instance.dotObject.SetActive(false);
            }
            return false;
        }
    }

    /// <summary>
    /// In VR the weapon is drawn by your hand, not by an animation: the draw clip (raising the gun, often working the
    /// bolt or slide on the way) is skipped by stepping the animator past it with its events muted. The game's own
    /// draw delay before the weapon can fire runs on a separate timer and stays as it is.
    /// The animator is stepped in short increments because the state machine takes one transition per update
    /// (trigger -> draw state, then draw -> idle on exit time), and once more on the next frame because an animator
    /// enabled this frame only initialises in the coming animation pass.
    /// </summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.Unholster))]
    internal static class WeaponUnholsterPatch
    {
        private const int Steps = 25;
        private const float StepSeconds = 0.1f;

        private static void Postfix(Weapon __instance)
        {
            if (!VRConfig.SkipDrawAnimation.Value || !WeaponHooks.PlayerWeaponInVR(__instance))
            {
                return;
            }
            Animator anim = __instance.animator;
            if (anim == null || anim.runtimeAnimatorController == null)
            {
                return;
            }
            try
            {
                if (anim.isActiveAndEnabled && anim.isInitialized)
                {
                    Step(anim);
                }
                if (VRManager.Instance != null)
                {
                    VRManager.Instance.StartCoroutine(StepNextFrame(__instance, anim));
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("Weapon.Unholster (VR)", e); // the draw goes on, with its animation
            }
        }

        private static IEnumerator StepNextFrame(Weapon weapon, Animator anim)
        {
            yield return null; // runs after this frame's Update calls, before its animation pass
            // The free hand's second weapon as well: it played its whole draw clip in the hand (its shape could not be measured
            // until the game's draw time ran out, and the glove stayed open beside it; user, 2026-10-21: "the 2nd object
            // sometimes isnt in the hand and floats in the air").
            SecondWeapon second = WeaponSystem.Instance != null ? WeaponSystem.Instance.Second : null;
            if (weapon != null && anim != null && anim.isActiveAndEnabled && weapon.user != null
                && (weapon.user.activeWeapon == weapon || second != null && second.Weapon == weapon))
            {
                try
                {
                    Step(anim);
                }
                catch (System.Exception e)
                {
                    Log.ExceptionOnce("Weapon.Unholster step (VR)", e); // (through the mod's log, as the postfix that starts it; patches scout)
                }
            }
        }

        private static void Step(Animator anim)
        {
            bool events = anim.fireEvents;
            try
            {
                anim.fireEvents = false;
                for (int i = 0; i < Steps; i++)
                {
                    anim.Update(StepSeconds);
                }
            }
            finally
            {
                anim.fireEvents = events;
            }
        }
    }

    /// <summary>
    /// A fire-mode switch the game makes by cycling a weapon's variants (semi / auto copies, sub weapons) holds the trigger
    /// back for the weapon's changeFireModeTime (0.3 s by default, more on some), the length of the flat game's selector
    /// animation. In VR that animation is not shown, and the wait was felt as a lag on every switch to auto or semi (user,
    /// 2026-10-21). The player's own switch is ready after a twentieth of a second.
    /// </summary>
    [HarmonyPatch(typeof(Weapon), nameof(Weapon.UnholsterSubWeapon))]
    internal static class WeaponFireModeSwitchPatch
    {
        private const float Ready = 0.05f;

        private static void Postfix(Weapon __instance, bool switchedFromSubWeapon)
        {
            // (Not a weapon whose fire-mode change is a reload: UnholsterDone finishes that reload, and early it refilled at once.)
            if (!switchedFromSubWeapon || !WeaponHooks.PlayerWeaponInVR(__instance) || __instance.configuration == null
                || __instance.configuration.changeFireModeTime <= Ready || __instance.configuration.changeFireModeIsReload)
            {
                return;
            }
            __instance.CancelInvoke("UnholsterDone");
            __instance.Invoke("UnholsterDone", Ready);
        }
    }

    [HarmonyPatch(typeof(Weapon), nameof(Weapon.CanFire))]
    internal static class WeaponCanFirePatch
    {
        private static void Postfix(Weapon __instance, ref bool __result)
        {
            if (!WeaponHooks.PlayerWeaponInVR(__instance))
            {
                return;
            }
            if (!__result)
            {
                // A launcher that needs a lock and has none: a click for the pull, as an empty gun's (nothing at all came of it).
                if (__instance.targetTracker != null && !__instance.targetTracker.CanFire() && __instance.HasLoadedAmmo() && !__instance.reloading)
                {
                    Log.Guard("No lock click", () => WeaponSystem.Instance.OnDryFire(__instance));
                }
                return;
            }
            try
            {
                if (AkimboPair.Governs(__instance))
                {
                    // Each pistol of an akimbo pair fires its own rounds (the game's count is both together, in any reload mode).
                    AmmoState first = WeaponSystem.Instance.StateFor(__instance, create: false);
                    bool can = AkimboPair.Current.NextIsB ? AkimboPair.Current.Ammo.CanFire : first == null || first.CanFire;
                    if (!can)
                    {
                        __result = false;
                        WeaponSystem.Instance.OnDryFire(__instance);
                    }
                    return;
                }
                if (VRConfig.ReloadNow != ReloadMode.Manual)
                {
                    return;
                }
                AmmoState state = WeaponSystem.Instance.StateFor(__instance, create: false);
                if (state != null && !state.CanFire)
                {
                    __result = false;
                    if (UnityEngine.Time.unscaledTime >= state.ActionMovingUntil)
                    {
                        WeaponSystem.Instance.OnDryFire(__instance); // (not mid-stroke: the trigger is blocked there, no hammer falls)
                    }
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("Weapon.CanFire (VR)", e); // never into the game's own trigger code
            }
        }
    }

    [HarmonyPatch(typeof(Weapon), nameof(Weapon.Shoot))]
    internal static class WeaponShootPatch
    {
        private static Weapon _firedBy;
        private static Transform _firedMuzzle;

        /// <summary>
        /// The muzzle <paramref name="w"/>'s last shot left from: Shoot fires the current muzzle and then moves on to the next
        /// barrel (NextMuzzle), so after it CurrentMuzzle names the barrel that has not fired yet. Null when not recorded.
        /// </summary>
        internal static Transform FiredMuzzleOf(Weapon w) => w != null && ReferenceEquals(w, _firedBy) ? _firedMuzzle : null;

        private static void Prefix(Weapon __instance)
        {
            if (!WeaponHooks.PlayerWeaponInVR(__instance))
            {
                return;
            }
            try
            {
                if (AkimboPair.Governs(__instance))
                {
                    __instance.currentMuzzleIndex = (byte)AkimboPair.Current.NextMuzzle; // (the pistol of the hand whose trigger fires)
                    __instance.UpdateAnimatorMuzzleIndex(); // (its fire animation on that pistol: the animator was told the index in the gun's update)
                }
                _firedBy = __instance;
                _firedMuzzle = __instance.CurrentMuzzle();
                AlongTheSights(__instance, _firedMuzzle);
            }
            catch (System.Exception e)
            {
                _firedBy = null;
                Log.ExceptionOnce("Weapon.Shoot prefix (VR)", e); // never into the game's own shot
            }
        }

        // The game fires along the muzzle part's own forward. That part hangs in the gun's animated model: with the animator left
        // in another pose than the rest the gun was analysed in (its "empty" pose with the slide back, a pose a reload left), the
        // part points elsewhere than the barrel the hand holds, and the shot leaves low or aside of the sights (user, 2026-11-10:
        // "the g17 has crazy bullet drop and doesnt shoot on ironsight anymore, same with some other guns sometimes"). A
        // one-barrelled gun whose muzzle part is 1 to 40 degrees off the gun's own aim line is turned onto that line for the shot
        // and put back after it. Said in the log once a gun, with the numbers, and for every gun its bullet's speed and drop once.
        private static Transform _turned;
        private static Quaternion _turnedBack;

        private static readonly System.Collections.Generic.HashSet<WeaponRigData> ShotLogged = new System.Collections.Generic.HashSet<WeaponRigData>();

        private static void AlongTheSights(Weapon w, Transform muzzle)
        {
            if (_turned != null)
            {
                _turned.rotation = _turnedBack; // (a shot that threw skipped the postfix: the muzzle stayed turned; patches scout)
            }
            _turned = null;
            HeldWeapon held = WeaponSystem.Instance != null ? WeaponSystem.Instance.Held : null;
            WeaponRig rig = held != null ? held.ActiveRig : null;
            if (rig == null || !ReferenceEquals(rig.Weapon, w))
            {
                // (Or the free hand's second weapon: its shots left along the crooked muzzle part, off its sights; dual scout, 2026-11-12.)
                SecondWeapon second = WeaponSystem.Instance != null ? WeaponSystem.Instance.Second : null;
                rig = second != null && ReferenceEquals(second.Weapon, w) ? second.Rig : rig;
            }
            if (muzzle == null || rig == null || !ReferenceEquals(rig.Weapon, w) || w.configuration == null || w is ThrowableWeapon || w is MeleeWeapon)
            {
                return;
            }
            Vector3 aim = rig.AimWorld;
            if (aim.sqrMagnitude < 0.5f)
            {
                return;
            }
            // An akimbo pair's free-hand pistol has no sights of its own here: it fires along its barrel, and measured against the gun hand's
            // aim line its log said it was off (sights scout, 2026-12-04).
            bool akimbo = AkimboPair.Governs(w);
            if (akimbo && muzzle != w.configuration.muzzles[AkimboPair.Current.MuzzleA])
            {
                return;
            }
            float off = Vector3.Angle(muzzle.forward, aim);
            Projectile bullet = HeldWeapon.ProjectileOf(w.configuration.projectilePrefab);
            bool firstOfRig = ShotLogged.Add(rig.Data); // (the keys built once per gun, not at every shot; patches scout)
            string shotKey = firstOfRig ? "shot:" + rig.Data.Key : null;
            if (firstOfRig && !Log.Logged(shotKey)) // (the line built only for the first shot: at every shot before, then thrown away; patches scout)
            Log.InfoOnce(shotKey, $"{rig.Data.Key}: first shot: its muzzle part '{muzzle.name}' (under '{(muzzle.parent != null ? muzzle.parent.name : "nothing")}') points {off:0.0} deg off the gun's aim line; "
                                              + $"its bullet {(bullet != null && bullet.configuration != null ? $"{bullet.configuration.speed:0} m/s, gravity x{bullet.configuration.gravityMultiplier:0.00}" : "unknown")}; {(w.configuration.muzzles != null ? w.configuration.muzzles.Length : 0)} muzzle(s).");
            // (Or the gun hand's pistol of an akimbo pair: with two muzzles it was never turned onto its sights; sights scout.)
            bool one = !w.configuration.fireFromAllMuzzles && w.configuration.muzzles != null && w.configuration.muzzles.Length == 1 || akimbo;
            if (!one || off < 1f || off > 40f)
            {
                if (off >= 1f && firstOfRig)
                {
                    Log.InfoOnce("shot-off-left:" + rig.Data.Key, $"{rig.Data.Key}: its muzzle part points {off:0.0} deg off the aim line and is left so ({(one ? "too far off to be a pose" : "several muzzles")}).");
                }
                return;
            }
            _turned = muzzle;
            _turnedBack = muzzle.rotation;
            muzzle.rotation = Quaternion.LookRotation(aim, muzzle.up);
            string pose = w.animator != null && w.animator.isActiveAndEnabled && w.animator.layerCount > 0 ? w.animator.GetCurrentAnimatorStateInfo(0).shortNameHash.ToString() : "no animator";
            Log.InfoOnce("shot-off:" + rig.Data.Key + ":" + Mathf.RoundToInt(off / 3f), $"{rig.Data.Key}: its muzzle part pointed {off:0.0} deg off the gun's aim line at a shot (animator state {pose}): the shot is sent along the aim line.");
        }

        private static void Postfix(Weapon __instance, bool __result)
        {
            if (_turned != null)
            {
                _turned.rotation = _turnedBack;
                _turned = null;
            }
            // A mounted gun held by its handles kicks in the hands that hold it, each shot (it was felt nowhere).
            if (__result && Rig.TurretGrip.Governs(__instance))
            {
                Rig.TurretGrip.Kick();
            }
            else if (__result && Rig.VehicleInterior.AimsGun)
            {
                Rig.VehicleInterior.Kick(__instance); // (a closed vehicle's gun: the hand on its button or wheels feels it)
            }
            else if (__result && VRManager.Active && !(__instance is ThrowableWeapon) && __instance.user != null && __instance.user == Util.GameContext.PlayerActor
                     && __instance.user.IsSeated() && !WeaponHooks.PlayerWeaponInVR(__instance))
            {
                Rig.VehicleFeel.OnSeatShot(__instance); // (a helicopter's rockets, a plane's guns: fired from the stick, felt nowhere)
            }
            // Not a grenade let go or a melee swing (both run Shoot too): they got a gunshot's kick, view jolt and buzz.
            if (__result && !(__instance is ThrowableWeapon) && !(__instance is MeleeWeapon) && WeaponHooks.PlayerWeaponInVR(__instance))
            {
                try
                {
                    WeaponSystem.Instance.OnPlayerShot(__instance);
                }
                catch (System.Exception e)
                {
                    // Recoil, ammo, cases: a mod error is logged once and the game's own shot goes on.
                    Log.ExceptionOnce("Weapon.Shoot (VR)", e);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Weapon), nameof(Weapon.Reload))]
    internal static class WeaponReloadPatch
    {
        private static bool Prefix(Weapon __instance)
        {
            // A mounted gun held by its handles reloads when its cocking handle is pulled (Rig.TurretGrip), not on its own.
            if (Rig.TurretGrip.HoldsReload(__instance) || Rig.VehicleInterior.HoldsReload(__instance))
            {
                return false; // (or a closed vehicle's cannon in Manual reload: its loader pushes a shell into the breech)
            }
            if (!WeaponHooks.PlayerWeaponInVR(__instance) || VRConfig.ReloadNow != ReloadMode.Manual)
            {
                return true;
            }
            try
            {
                AmmoState state = WeaponSystem.Instance.StateFor(__instance.GetActiveSubWeapon(), create: true);
                // Weapons without a manual model (infinite ammo, tools) keep the normal reload.
                return state == null || !state.Participates;
            }
            catch (System.Exception e)
            {
                // As the patches round it: a mod error (making the rig or the ammo state) must not throw out of the game's own
                // reload, which then did nothing at every press; it reloads the game's way instead (bug hunt, 2026-10-22).
                Log.ExceptionOnce("Weapon.Reload (VR)", e);
                return true;
            }
        }
    }

    [HarmonyPatch(typeof(Weapon), nameof(Weapon.ReloadDone))]
    internal static class WeaponReloadDonePatch
    {
        /// <summary>
        /// A gun reloaded by hand is not filled behind the hand: a mod's "unholster is reload" or "change fire mode is reload" reached the
        /// game's fill past <see cref="WeaponReloadPatch"/>, and with the state adopted after it a gun holstered with its magazine out came back
        /// with one in, the rounds off the reserve, the old magazine still in the hand (reload scout, 2026-11-06). The first draw has no
        /// state yet: filled as authored.
        /// </summary>
        private static bool Prefix(Weapon __instance, out bool __state)
        {
            __state = false;
            if (!WeaponHooks.PlayerWeaponInVR(__instance) || VRConfig.ReloadNow != ReloadMode.Manual)
            {
                return true;
            }
            try
            {
                AmmoState state = WeaponSystem.Instance.StateFor(__instance.GetActiveSubWeapon(), create: false);
                __state = state != null && state.Participates && !__instance.GetActiveSubWeapon().reloading; // (a reload begun before the switch to manual ends as it began)
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("Weapon.ReloadDone prefix (VR)", e);
            }
            return !__state;
        }

        private static void Postfix(Weapon __instance, bool __state)
        {
            if (!__state && WeaponHooks.PlayerWeaponInVR(__instance))
            {
                try
                {
                    WeaponSystem.Instance.StateFor(__instance.GetActiveSubWeapon(), create: false)?.AdoptWeaponAmmo();
                }
                catch (System.Exception e)
                {
                    Log.ExceptionOnce("Weapon.ReloadDone (VR)", e);
                }
            }
        }
    }

    /// <summary>The 2D scope overlay (and the renderer blackout that goes with it) has no place in VR.</summary>
    [HarmonyPatch(typeof(Weapon), "Update")]
    internal static class WeaponUpdatePatch
    {
        private static void Prefix(Weapon __instance)
        {
            // (A seat's gun too, now that a seat aims with the grip: its 2D scope came up as a frame fixed to the head, lined up with the head and
            // not with the gun the hand aims.)
            if (WeaponHooks.PlayerWeaponInVR(__instance)
                || VRManager.Active && WeaponSystem.Instance != null && __instance.IsMountedWeapon() && __instance.UserIsPlayer())
            {
                __instance.aimAmount = 0f;
                if (__instance.showScopeObject && __instance.nonScopeRenderers != null)
                {
                    foreach (Renderer r in __instance.nonScopeRenderers)
                    {
                        if (r != null)
                        {
                            r.enabled = true;
                        }
                    }
                    __instance.showScopeObject = false;
                }
                if (__instance.configuration != null && __instance.configuration.scopeAimObject != null && __instance.configuration.scopeAimObject.activeSelf)
                {
                    __instance.configuration.scopeAimObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// No sprint tuck in VR: Update sets the animator's "tuck" while the player sprints, the pose of a gun lowered across the
        /// chest that also holds back its firing animation. The hand holds the gun now and it fires while running (task 314).
        /// </summary>
        private static void Postfix(Weapon __instance)
        {
            if (__instance.animator != null && __instance.unholstered && WeaponHooks.PlayerWeaponInVR(__instance)
                && __instance.animator.isActiveAndEnabled && __instance.animator.runtimeAnimatorController != null)
            {
                __instance.animator.SetBool(Weapon.TUCK_PARAMETER_HASH, false);
            }
        }
    }

    /// <summary>Aiming down sights = bringing the sights to your eye.</summary>
    [HarmonyPatch(typeof(FpsActorController), nameof(FpsActorController.Aiming))]
    internal static class AimingPatch
    {
        private static void Postfix(FpsActorController __instance, ref bool __result)
        {
            if (!VRManager.Active || WeaponSystem.Instance == null || !VRGameInput.Enabled)
            {
                return;
            }
            Actor actor = __instance.actor;
            if (actor == null)
            {
                return; // (patches scout)
            }
            if (actor.IsSeated() && !actor.seat.CanUsePersonalWeapons())
            {
                // A seat's own gun aims with a free hand's grip held (no hand on the wheel, the stick or a body). Off for good, the aim the game's
                // seats read never came: a lock-on that wants the aim (`TargetTracker.requireAim`), a gun's zoom camera and a sight camera that
                // moves in on the aim stayed as at rest, with no button that could change it (seats scout, 2026-11-08).
                __result = SeatAimHeld(actor) && __instance.inputEnabled && !__instance.IsCursorFree() && !GameManager.gameOver;
                return;
            }
            bool eye = WeaponSystem.Instance.Held != null && WeaponSystem.Instance.Held.Aiming;
            __result = eye && __instance.inputEnabled && !__instance.IsCursorFree() && !__instance.IsKicking()
                       && !actor.IsSwimming() && !actor.parachuteDeployed && !GameManager.gameOver;
        }

        /// <summary>In a seat with a gun of its own: a hand that holds nothing (not the wheel, the stick or a soldier) has its grip held.</summary>
        private static bool SeatAimHeld(Actor actor)
        {
            if (!actor.seat.HasActiveWeaponNonHorn() || VRGameInput.PanelOpen && VRGameInput.PointerOverUI)
            {
                return false;
            }
            Rig.VRRig rig = Rig.VRRig.Instance;
            if (rig == null)
            {
                return false;
            }
            foreach (Rig.VRHand hand in rig.Hands)
            {
                if (hand != null && hand.Tracked && hand.Role == Rig.HandRole.Free && VRInput.GetHeld(DigitalAction.Grab, hand.Side))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Swimming follows the head (its pitch too) instead of the third-person camera. The game reads SwimInput only for a body in the water as a
    /// ragdoll (knocked over or ragdolled, `Actor` pushing its hip and head): a standing swimmer walks on the controller with its feet held at
    /// the water's depth, so this steers a ragdoll's swim; it does not make a standing body dive (water scout, 2026-11-08).
    /// </summary>
    [HarmonyPatch(typeof(FpsActorController), nameof(FpsActorController.SwimInput))]
    internal static class SwimInputPatch
    {
        private static void Postfix(ref Vector3 __result)
        {
            if (!VRManager.Active || !VRGameInput.Enabled || Rig.VRRig.Instance == null)
            {
                return;
            }
            Transform head = Rig.VRRig.Instance.Head;
            Vector2 stick = VRGameInput.MoveStick;
            __result = head.forward * stick.y + head.right * stick.x;
        }
    }

    /// <summary>
    /// The player's third-person body, the shadow you see in first person, turned the gun it holds to where the head looked:
    /// Actor.UpdateFacing aims the body's look-at (ik.aimPoint, which turns the spine and the arms that hold the gun) at
    /// FacingDirection, the head's camera, while the VR gun points wherever the hand holds it (user, 2026-10-18 evening: "the
    /// shadow from my player turns his weapon based where im looking and not where my gun is actualy pointing"; Task 275).
    /// While a gun is drawn in VR the look-at goes along its barrel (the aim axis of the gun that fires, the muzzle's forward;
    /// an under-barrel launcher while it is the active one) instead, with no prone offset: a prone shooter's eye is on the
    /// barrel. Bullets already leave along the muzzle, the view is the headset's, and the body's own turn (its legs, its
    /// steps) still follows the head, as the game turns it, within 50 degrees (less crouched or prone). On a ladder or in an
    /// obstacle climb the game keeps its own direction; with no gun drawn, or one with no barrel (a grenade, a blade or a
    /// tool; an infinite-ammo gun has one), and for bots and other actors, nothing changes.
    /// </summary>
    [HarmonyPatch(typeof(Actor), "UpdateFacing")]
    internal static class ThirdPersonAimPatch
    {
        private static readonly AccessTools.FieldRef<Actor, ActorIk> IkOf = AccessTools.FieldRefAccess<Actor, ActorIk>("ik");
        private static readonly AccessTools.FieldRef<Actor, TimedAction> ClimbOf = AccessTools.FieldRefAccess<Actor, TimedAction>("climbObstacleAnimationAction");
        private static readonly HashSet<WeaponRigData> Reported = new HashSet<WeaponRigData>();

        /// <summary>A content reload made new rigs: the old ones (kept here) go.</summary>
        internal static void ForgetReported() => Reported.Clear();

        private static void Postfix(Actor __instance)
        {
            if (!VRManager.Active || __instance == null || __instance.aiControlled || __instance.dead || !ReferenceEquals(__instance, LocalPlayer.actor)
                || Core.Showcase.Showcase.BodyLooksAhead) // (a showcase take with the gun down at the hip: the body bent double after it)
            {
                return;
            }
            try
            {
                WeaponSystem system = WeaponSystem.Instance;
                HeldWeapon held = system != null ? system.Held : null;
                if (held == null || held.Weapon == null || held.Weapon != __instance.activeWeapon || !system.Rig.Dominant.HasPose
                    || __instance.IsOnLadder() || !ClimbOf(__instance).TrueDone())
                {
                    return; // the game's own point, the head's facing, stays
                }
                // The gun that fires: an under-barrel launcher while it is the active one, else the held gun (the rig Casings
                // reads too). Bullets leave along its muzzle (Actor.UpdateWeapon fires with the muzzle direction), so the body
                // aims along its barrel.
                WeaponRig rig = held.ActiveRig;
                Weapon firing = held.ActiveWeapon;
                if (rig == null || rig.Data == null || firing == null)
                {
                    return; // (no rig made for it yet: an exception a frame before; patches scout)
                }
                // A grenade, a blade or a tool has no barrel to aim along: the body keeps looking where the head does. An
                // infinite-ammo gun is classed NoAmmo too, but it has a barrel (HeldWeapon measures it the same way: ammo == -1).
                ActionType action = rig.Data.Action;
                bool infinite = firing.configuration != null && firing.configuration.ammo == -1;
                if (action == ActionType.Throwable || action == ActionType.Melee || (action == ActionType.NoAmmo && !infinite))
                {
                    return;
                }
                ActorIk ik = IkOf(__instance);
                Vector3 barrel = rig.AimWorld;
                if (ik == null || barrel.sqrMagnitude < 0.5f)
                {
                    return;
                }
                barrel.Normalize();
                ik.aimPoint = __instance.transform.position + barrel * 100f; // the game's own 100 m point, along the barrel
                if (Reported.Add(rig.Data)) // once per weapon kind, not every frame
                {
                    Log.InfoOnce("body-aim:" + rig.Data.Key, $"{rig.Data.Key}: the third-person body aims along its barrel (at the first aim the head was {Vector3.Angle(barrel, __instance.controller.FacingDirection()):0} degrees off it).");
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("Actor.UpdateFacing (VR body aim)", e); // the body keeps the game's own aim
            }
        }
    }
}
