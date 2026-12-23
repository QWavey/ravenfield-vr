using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Rig
{
    /// <summary>
    /// The game's ladders hand over hand: on one (the Use trigger gets on, as before), a hand squeezed at its rungs holds there and the body
    /// goes up as the hand comes down, two hands sharing the pull. The stick carried him up with both hands in the air beside him, and still does
    /// while no hand holds. Pulled past its top he steps off onto the roof, past its foot onto the ground. It goes in through the
    /// game's own ladder input, so its climbing animation (what the others see) and its limits stay. With <see cref="VRConfig.ClimbByHand"/>.
    /// </summary>
    internal static class LadderClimb
    {
        /// <summary>The game's ladder speed at full input (m/s, Actor.Update) and the most one frame moves the body (m: a tracking jump is no climb).</summary>
        private const float GameSpeed = 3f, MaxStep = 0.3f;
        /// <summary>How far past an end (m) the hands pull before he steps off there.</summary>
        private const float StepOff = 0.12f;

        private static readonly object Owner = new object();
        private static readonly bool[] Holding = new bool[2];
        private static readonly float[] Rung = new float[2]; // up the ladder where the hand closed (m, by the controller)
        private static readonly Vector3[] Grip = new Vector3[2]; // where the glove is drawn (world)
        private static Ladder _ladder;
        private static float _want;
        private static int _inputFrame = -1;

        internal static bool Climbing => Holding[0] || Holding[1];

        /// <summary>Once a frame, after the weapons: a squeeze a holster took is not a rung.</summary>
        internal static void Update(VRRig rig)
        {
            Actor me = GameContext.PlayerActor;
            bool can = rig != null && rig.Mode == RigMode.Anchored && me != null && !me.dead && me.IsOnLadder() && VRConfig.ClimbByHand.Value
                       && !GameContext.GameMenuOpen && !GameManager.IsPaused();
            if (!can || !ReferenceEquals(me.ladder, _ladder))
            {
                LetGo(rig);
                _ladder = can ? me.ladder : null;
                if (!can)
                {
                    return;
                }
            }
            Vector3 up = _ladder.transform.up;
            float sum = 0f;
            int pulling = 0;
            for (int i = 0; i < 2; i++)
            {
                VRHand hand = rig.Hands[i];
                if (hand == null)
                {
                    Holding[i] = false;
                    continue;
                }
                // (The hand against the rig, which the ladder carries: the same frame's both, so the body's own move is not in it.)
                float reach = Vector3.Dot(hand.Raw.position - rig.Root.position, up);
                if (Holding[i] && (!hand.GrabHeld || hand.Role != HandRole.Free))
                {
                    Holding[i] = false;
                    CockpitPin.Set(Owner, hand, null);
                }
                else if (!Holding[i] && hand.Tracked && hand.GrabPressed && hand.Role == HandRole.Free && hand.Held == null
                         && VRInput.GetHeldUnclaimed(DigitalAction.Grab, hand.Side) && AtRungs(rig, hand.Palm.position))
                {
                    VRInput.Consume(DigitalAction.Grab, hand.Side);
                    Holding[i] = true;
                    Rung[i] = me.ladderHeight + reach;
                    Grip[i] = HandClimb.TouchesLevel(hand.Palm.position, out Vector3 onSurface) ? onSurface : hand.Palm.position;
                    hand.Haptic(0.04f, 120f, 0.45f);
                    Log.InfoOnce("ladder-climb", "Ladder: a hand took a rung; the body goes against it.");
                }
                if (Holding[i])
                {
                    CockpitPin.Set(Owner, hand, Grip[i]);
                    if (hand.Tracked) // (out of view it holds on where it is, and pulls nothing)
                    {
                        sum += Rung[i] - reach;
                        pulling++;
                    }
                }
            }
            _want = pulling > 0 ? sum / pulling : me.ladderHeight;
            if (float.IsNaN(_want) || float.IsInfinity(_want))
            {
                _want = me.ladderHeight;
            }
            bool overTop = _want > _ladder.height + StepOff && me.ladderHeight > _ladder.height - 0.05f;
            bool underFoot = _want < -StepOff && me.ladderHeight < 0.05f;
            if (Climbing && (overTop || underFoot))
            {
                LetGo(rig);
                _ladder = null;
                me.ExitLadder(forceOff: false);
                foreach (VRHand hand in rig.Hands)
                {
                    if (hand != null && hand.Tracked)
                    {
                        hand.Haptic(0.05f, 90f, 0.5f);
                    }
                }
            }
        }

        private static void LetGo(VRRig rig)
        {
            for (int i = 0; i < 2; i++)
            {
                if (Holding[i] && rig != null)
                {
                    CockpitPin.Set(Owner, rig.Hands[i], null);
                }
                Holding[i] = false;
            }
        }

        /// <summary>The palm in front of the climber, where the rungs are: within reach of the ladder's line, not behind him or down at his boots.</summary>
        private static bool AtRungs(VRRig rig, Vector3 palm)
        {
            Transform t = _ladder.transform;
            Vector3 off = palm - _ladder.GetClosestPositionTo(palm);
            float ahead = Vector3.Dot(off, t.forward), aside = Mathf.Abs(Vector3.Dot(off, t.right)), above = Vector3.Dot(off, t.up);
            return ahead > -0.1f && ahead < 0.95f && aside < 0.65f && above < 1.6f && above > -0.4f
                   && (rig.Head == null || palm.y > rig.Head.position.y - 1.05f);
        }

        /// <summary>The game's ladder input that brings the body where the hands have pulled it: exact at its first reading of the frame, which moves him; as an animation's speed after.</summary>
        internal static float Input(Actor me)
        {
            float dt = Time.deltaTime;
            if (dt < 1e-5f)
            {
                return 0f;
            }
            float input = Mathf.Clamp(_want - me.ladderHeight, -MaxStep, MaxStep) / (GameSpeed * dt);
            if (_inputFrame == Time.frameCount)
            {
                return _shown;
            }
            _inputFrame = Time.frameCount;
            _shown = Mathf.Clamp(input, -1.2f, 1.2f);
            return input;
        }

        private static float _shown;
    }

    [HarmonyPatch(typeof(FpsActorController), nameof(FpsActorController.LadderInput))]
    internal static class LadderInputPatch
    {
        private static void Postfix(FpsActorController __instance, ref float __result)
        {
            if (VRManager.Active && LadderClimb.Climbing && __instance.actor != null && __instance.actor == GameContext.PlayerActor)
            {
                __result = LadderClimb.Input(__instance.actor);
            }
        }
    }
}
