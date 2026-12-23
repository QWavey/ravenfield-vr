using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Rig;
using UnityEngine;

namespace RavenfieldVR.Input
{
    /// <summary>
    /// Mounted guns, tank turrets and stabilised turrets normally turn from mouse deltas, which VR zeroes.
    /// In VR they steer toward where you look (or point, if configured), using the same proportional
    /// steering the game uses for AI gunners.
    /// </summary>
    internal static class TurretAim
    {
        public static Vector3? Direction()
        {
            if (!VRManager.Active || !VRGameInput.Enabled || VRRig.Instance == null)
            {
                return null;
            }
            VRRig rig = VRRig.Instance;
            // The hand that fires the mounted gun (the gun hand, after a pass), so the aim and the trigger are the same hand (2026-10-19).
            // (The pointer keeps its last pose through a tracking blip, so the aim stays with the hand then; it snapped to the head: wave 54.
            // A longer loss goes back to the head: the last pose was held for good, a controller put down aimed the turret; wave 55.)
            if (VRConfig.TurretAim.Value == TurretAimMode.Hand && rig.Dominant.HasPose
                && (rig.Dominant.Tracked || Time.unscaledTime - rig.Dominant.LastTrackedAt < 0.3f))
            {
                return rig.Dominant.Pointer.Forward;
            }
            return rig.Head.forward;
        }

        /// <summary>
        /// A frame's share of the turn, against 90 a second. All three kinds of turret add their input once a frame, with no time in it (the tank's and
        /// the stabilised one's too, in Update: read as a physics step's before): a tank's turned 2.7 times as fast at 120 Hz as at 45.
        /// </summary>
        internal static float FrameShare => Mathf.Clamp(Time.deltaTime * 90f, 0f, 3f);

        public static bool Steer(Weapon turret, Transform reference, float gain, float clamp, ref Vector2 result)
        {
            // Not while the laser is on one of the mod's panels either: the gun followed the head turned to read it, as the flat
            // game's mouse aim does not on a free cursor (the game's own input reads no aim in VR then; vehicle hunt, 2026-10-20).
            // Nor while a map's trigger has taken the player's input (a scripted scene): the game's own aim stops then, and the
            // mod's driving with it (VehicleInput.ShouldDrive), but the turret kept following the head (bug hunt, 2026-10-22).
            if (!VRManager.Active || turret.user == null || turret.user.aiControlled || IngameMenuUi.IsOpen() || GameManager.gameOver || VRGameInput.GunInputBlocked
                || turret.user.controller is FpsActorController player && !player.inputEnabled)
            {
                return true;
            }
            Vector3? dir;
            if (Rig.TurretGrip.Governs(turret))
            {
                // An open mounted gun goes by its handles: held, where they swing it; let go, it stays (no head aim; the user, 2026-11-15).
                dir = Rig.TurretGrip.Direction(turret);
                if (dir == null)
                {
                    result = Vector2.zero;
                    return false;
                }
            }
            else if (Rig.VehicleInterior.AimsThisGun(turret))
            {
                // A closed vehicle's gun: where its stick and handwheels set it, never the head (looking round inside moves nothing).
                dir = Rig.VehicleInterior.WheelAim;
                if (dir == null)
                {
                    result = Vector2.zero;
                    return false;
                }
            }
            else
            {
                dir = Direction();
            }
            if (dir == null)
            {
                return true;
            }
            if (reference == null)
            {
                reference = turret.transform; // an empty muzzle slot: the game fires from the turret itself then too
            }
            Vector3 local = reference.worldToLocalMatrix.MultiplyVector(dir.Value).normalized;
            // Steered by the angle still to turn (radians), not its sine: the same close to the target, but the sine falls
            // back to nothing as the target goes behind, so a turret asked to look round hardly turned.
            float yaw = Mathf.Atan2(local.x, local.z);
            float pitch = Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude);
            result = new Vector2(Mathf.Clamp(yaw * gain, -clamp, clamp), Mathf.Clamp(pitch * gain, -clamp, clamp));
            return false;
        }
    }

    [HarmonyPatch(typeof(MountedTurret), "GetInput")]
    internal static class MountedTurretAimPatch
    {
        private static bool Prefix(MountedTurret __instance, ref Vector2 __result)
        {
            bool game = TurretAim.Steer(__instance, __instance.CurrentMuzzle(), 5f, 10f, ref __result);
            if (!game)
            {
                __result *= TurretAim.FrameShare;
            }
            return game;
        }
    }

    [HarmonyPatch(typeof(TankTurret), "GetInput")]
    internal static class TankTurretAimPatch
    {
        private static bool Prefix(TankTurret __instance, ref Vector2 __result)
        {
            bool game = TurretAim.Steer(__instance, __instance.CurrentMuzzle(), 3f, 10f, ref __result);
            if (!game)
            {
                __result *= TurretAim.FrameShare;
            }
            return game;
        }
    }

    [HarmonyPatch(typeof(MountedStabilizedTurret), "GetInput")]
    internal static class StabilizedTurretAimPatch
    {
        private static bool Prefix(MountedStabilizedTurret __instance, ref Vector2 __result)
        {
            bool game = TurretAim.Steer(__instance, __instance.pitchTransform, 5f, 3f, ref __result);
            if (!game)
            {
                __result *= TurretAim.FrameShare;
            }
            return game;
        }
    }

    /// <summary>
    /// A weapon's own animation event asking its sound bank for a clip it does not have (three RPG-7V variants in the
    /// rocket film) threw IndexOutOfRangeException from the game's SoundBank: skipped, said once per bank.
    /// </summary>
    [HarmonyPatch(typeof(SoundBank), "PlaySoundBank")]
    internal static class SoundBankIndexGuardPatch
    {
        private static readonly System.Collections.Generic.HashSet<int> Reported = new System.Collections.Generic.HashSet<int>();

        private static bool Prefix(SoundBank __instance, ref int index)
        {
            int count = __instance.clips != null ? __instance.clips.Length : 0;
            if (index >= 0 && index < count)
            {
                return true;
            }
            // Asked one past its last (a mod counting its clips from 1: the mg3's "clip 2 of 2"), its last is played: skipped, that shot or
            // stroke was silent (sounds scout, 2026-12-01). Nothing at all, or below 0: skipped.
            bool last = count > 0 && index == count;
            if (Reported.Add(__instance.GetInstanceID()))
            {
                Log.Warn($"'{__instance.name}' asked its sound bank for clip {index} of {count}: {(last ? "its last played" : "skipped")}.");
            }
            if (last)
            {
                index = count - 1;
                return true;
            }
            return false;
        }
    }

    /// <summary>
    /// A deployed sentry gun's aim blend (the game's AimTransform) with its idle or aim transform missing threw a
    /// NullReferenceException every frame for as long as the turret stood (seven sentry kits in the weapons run): it is
    /// skipped then, the turret keeps its pose.
    /// </summary>
    [HarmonyPatch(typeof(AimTransform), "LateUpdate")]
    internal static class AimTransformGuardPatch
    {
        private static readonly System.Collections.Generic.HashSet<int> Reported = new System.Collections.Generic.HashSet<int>();

        private static bool Prefix(AimTransform __instance)
        {
            if (__instance.idleTransform != null && __instance.aimTransform != null)
            {
                return true;
            }
            if (Reported.Add(__instance.GetInstanceID())) // every frame for a standing turret: nothing built after the first
            {
                Log.Warn($"'{__instance.name}' blends its aim between transforms that are gone: left as it is.");
            }
            return false;
        }
    }
}
