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
        private static bool _air;
        private static float _fastest, _lastY;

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
            if (rig == null || rig.Mode != RigMode.OnFoot || me == null || me.dead || me.IsSeated() || me.fallenOver || me.IsSwimming() || me.IsOnLadder()
                || player.controller == null || HandClimb.Climbing)
            {
                _air = false;
                _fastest = 0f;
                return;
            }
            float y = player.controller.transform.position.y, dt = Time.deltaTime;
            if (dt < 1e-5f)
            {
                return; // (paused, or the world stopped: nothing falls)
            }
            float down = Mathf.Min((_lastY - y) / dt, 60f);
            _lastY = y;
            if (!player.controller.OnGround())
            {
                // (From the second frame in the air: the first may hold a jump in place, a spawn or a lift.)
                _fastest = _air ? Mathf.Max(_fastest, down) : 0f;
                _air = true;
                return;
            }
            if (!_air)
            {
                return;
            }
            _air = false;
            Vector3 pulse = Pulse(_fastest);
            _fastest = 0f;
            if (pulse.z <= 0f)
            {
                return;
            }
            foreach (VRHand hand in rig.Hands)
            {
                if (hand != null && hand.Tracked)
                {
                    hand.Haptic(pulse.x, pulse.y, pulse.z);
                }
            }
        }
    }
}
