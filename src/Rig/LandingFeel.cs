using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Rig
{
    /// <summary>
    /// The player's feet coming down on the ground: felt in both hands by how fast he fell, from a jump on. The game plays its step for it
    /// and hurts him from a 7 m fall; in between, in a headset, a drop off a roof ended in nothing (journeys, 2026-12-22).
    /// </summary>
    internal static class LandingFeel
    {
        /// <summary>Slower than this (m/s) is a step down, not felt; at the second speed it is felt in full (a fall of about 7 m).</summary>
        private const float Felt = 3f, Full = 12f;
        /// <summary>In the air for less than this (s) is no fall: the ground lost for a frame or two on a slope.</summary>
        private const float Fall = 0.1f;
        private static bool _air;
        private static float _fastest, _airTime;

        /// <summary>How long, how low and how strong a landing at this speed is felt (seconds, Hz, 0..1); nothing for a step down.</summary>
        internal static Vector3 Pulse(float speed)
        {
            if (!(speed > Felt))
            {
                return Vector3.zero;
            }
            float hard = Mathf.InverseLerp(Felt, Full, speed);
            return new Vector3(Mathf.Lerp(0.02f, 0.09f, hard), Mathf.Lerp(120f, 60f, hard), Mathf.Lerp(0.2f, 0.9f, hard));
        }

        /// <summary>Once a frame.</summary>
        internal static void Update(VRRig rig)
        {
            FpsActorController player = GameContext.Player;
            Actor me = player != null ? player.actor : null;
            if (_air && _airTime >= Fall && me != null && !me.dead && me.IsSwimming() && rig != null)
            {
                Feel(rig, Pulse(_fastest * 0.75f)); // (into deep water: softer than the ground, and it was nothing at all)
            }
            if (rig == null || rig.Mode != RigMode.OnFoot || me == null || me.dead || me.IsSeated() || me.fallenOver || me.IsSwimming() || me.IsOnLadder()
                || me.parachuteDeployed || player.controller == null || HandClimb.Climbing) // (a parachute's landing has its own: VehicleFeel)
            {
                _air = false;
                _fastest = _airTime = 0f;
                return;
            }
            if (Time.deltaTime < 1e-5f)
            {
                return; // (paused, or the world stopped: nothing falls)
            }
            if (!player.controller.OnGround())
            {
                // (By the speed the game moves him at. Taken from his height a frame it was up to twice too fast: the body moves in the
                // physics step alone, 50 a second, and a headset's frame holds one step or none. From the second frame: on the
                // ground that speed is the push that keeps him on it.)
                _fastest = _air ? Mathf.Max(_fastest, HandClimb.FallSpeed(player)) : 0f;
                _airTime = _air ? _airTime + Time.deltaTime : 0f;
                _air = true;
                return;
            }
            if (!_air)
            {
                return;
            }
            _air = false;
            Vector3 pulse = _airTime >= Fall ? Pulse(_fastest) : Vector3.zero;
            _fastest = _airTime = 0f;
            Feel(rig, pulse);
        }

        private static void Feel(VRRig rig, Vector3 pulse)
        {
            if (pulse.z <= 0f)
            {
                return;
            }
            foreach (VRHand hand in rig.Hands)
            {
                if (hand != null && hand.Tracked)
                {
                    hand.HapticTell(pulse.x, pulse.y, pulse.z); // (its strength says how hard: on Touch every one from 3 to 5.6 m/s was the same)
                }
            }
        }
    }
}
