using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Util;
using UnityEngine;
using FirstPersonController = UnityStandardAssets.Characters.FirstPerson.FirstPersonController;

namespace RavenfieldVR.Rig
{
    /// <summary>
    /// Climbing by hand, as Boneworks does it (the user, 2026-11-23: "maybe we are missing something. Features or things in
    /// boneworks"): a free hand squeezed against the level itself (a wall, a ledge, a roof's edge, a rock; never a soldier, a
    /// vehicle or anything with a physics body) holds on there. While it holds, the body moves against the hand: pull down and
    /// the player rises, push and he moves away; two hands on together share the pull. The game's own movement step (walking,
    /// gravity) is held off while a hand holds, so the player hangs; let go and he keeps the pull's speed, so a heave over a
    /// ledge carries him onto it. The hand is drawn closed where it took hold (CockpitPin). Setting <see cref="VRConfig.ClimbByHand"/>.
    /// Runs after the weapons each frame: a squeeze another system took (a holster, a pouch, a gun, a door, a soldier) is not a climb.
    /// </summary>
    internal static class HandClimb
    {
        /// <summary>How near (m) the palm must be to the level's surface to take hold of it.</summary>
        private const float Reach = 0.07f;
        /// <summary>The most the body is moved in one frame (a tracking jump is not a climb).</summary>
        private const float MaxStep = 0.35f;
        /// <summary>The fastest a let-go carries on (m/s).</summary>
        private const float MaxFling = 5f;

        private static readonly object Owner = new object();
        private static readonly bool[] Holding = new bool[2];
        private static readonly Vector3[] Anchor = new Vector3[2];     // where the hand took hold (world)
        private static readonly Vector3[] Grip = new Vector3[2];       // where the glove closes (world, on the surface)
        private static readonly Vector3[] LastRel = new Vector3[2];    // the hand against the body last frame, for the let-go speed
        private static Vector3 _pullVelocity;
        /// <summary>VRRig.TurnedTotal as the holds last turned with it.</summary>
        private static double _turnSeen;
        private static readonly Collider[] Hits = new Collider[48];
        /// <summary>The soldier the hands hold on for: another one (a takeover, a new life with no dead frame) ends the hold.</summary>
        private static Actor _holder;
        /// <summary>When each hand's squeeze on the level began (-1: none): it holds on only after <see cref="TakeHoldAfter"/>, if nothing
        /// else took the hand meanwhile (a gun or magazine in reach, a holster, getting into a vehicle; scout).</summary>
        private static readonly float[] SqueezeAt = { -1f, -1f };
        private const float TakeHoldAfter = 0.12f; // (0.2 s let the body drop before the hand held; what else takes a squeeze does within a few frames)

        /// <summary>Whether a hand holds on to the level now: the game's movement step is held off (<see cref="ClimbHoldsMovementPatch"/>).</summary>
        internal static bool Climbing => Holding[0] || Holding[1];
        private static readonly float[] RecheckAt = new float[2];

        /// <summary>Once a frame, after the weapons.</summary>
        internal static void Update(VRRig rig)
        {
            FpsActorController player = GameContext.Player;
            bool can = rig != null && rig.Mode == RigMode.OnFoot && player != null && player.actor != null && !player.actor.dead
                       && !player.actor.IsSeated() && player.controller != null && player.IsMovementEnabled() && VRConfig.ClimbByHand.Value
                       && !GameContext.GameMenuOpen && !GameManager.IsPaused();
            if (player == null || player.actor == null || player.actor.dead || player.actor.IsSeated())
            {
                Carry = Vector3.zero; // (a fling's slide ends with a death or a seat: it slid the body on for a second; climb scout)
            }
            if (can && Climbing && SteelInput.GetButtonDown(SteelInput.KeyBinds.Jump))
            {
                JumpOff(rig, player);
                return;
            }
            for (int i = 0; i < 2; i++)
            {
                VRHand hand = rig != null ? rig.Hands[i] : null;
                if (hand == null)
                {
                    // (No rig, no hand: a hold kept here kept the body out of the game's movement, no gravity, hanging; climb scout.)
                    Holding[i] = false;
                    continue;
                }
                bool sameSoldier = player != null && ReferenceEquals(player.actor, _holder);
                if (Holding[i] && (!can || !sameSoldier || !hand.Tracked || !hand.GrabHeld || hand.Role != HandRole.Free))
                {
                    // (A swing only on a real let-go: tracked and the grip opened. A controller lost behind the body mid-pull, a death or a
                    // takeover flung the body at the last pull's speed; scout.)
                    LetGo(i, hand, player, can && sameSoldier && hand.Tracked && !hand.GrabHeld);
                    continue;
                }
                if (Holding[i])
                {
                    // The level still there under the hand, looked at four times a second: a hold on something gone (blown away, moved)
                    // hung the body from the air (climb scout, 2026-11-24).
                    if (Time.unscaledTime >= RecheckAt[i])
                    {
                        RecheckAt[i] = Time.unscaledTime + 0.25f;
                        if (!TouchesLevel(Grip[i], out _))
                        {
                            hand.Haptic(0.04f, 80f, 0.3f); // (the level gave way under the hand: one short buzz, as the hold breaks; Tasks 431)
                            LetGo(i, hand, player, false);
                        }
                    }
                    continue;
                }
                if (!can || !hand.Tracked || !hand.GrabHeld || hand.Role != HandRole.Free || hand.Held != null)
                {
                    SqueezeAt[i] = -1f;
                    continue;
                }
                if (hand.GrabPressed)
                {
                    SqueezeAt[i] = Time.unscaledTime; // (not consumed: a pickup in reach may still take this squeeze)
                }
                if (SqueezeAt[i] < 0f || Time.unscaledTime - SqueezeAt[i] < TakeHoldAfter)
                {
                    continue;
                }
                SqueezeAt[i] = -1f;
                if (TouchesLevel(hand.Palm.position, out Vector3 onSurface))
                {
                    if (!Climbing)
                    {
                        _holder = player.actor;
                    }
                    Holding[i] = true;
                    Carry = Vector3.zero; // (a new hold ends the last fling's slide: kept, a tracking loss on this hold slid on along it; climb scout)
                    RecheckAt[i] = Time.unscaledTime + 0.25f;
                    float pending = (float)(VRRig.TurnedTotal - _turnSeen);
                    if (Holding[1 - i] && Mathf.Abs(pending) > 1e-3f && rig.Head != null)
                    {
                        // (A turn in this very frame, with the other hand holding on: it turns that hold with the rest; dropped, that hand
                        // pulled the body 30 cm aside. The new hold is taken as it is.)
                        Quaternion turn = Quaternion.AngleAxis(pending, Vector3.up);
                        Vector3 about = rig.Head.position, body = player.transform.position;
                        Anchor[1 - i] = about + turn * (Anchor[1 - i] - about);
                        LastRel[1 - i] = about + turn * (LastRel[1 - i] + body - about) - body;
                    }
                    Anchor[i] = hand.Raw.position;
                    _turnSeen = VRRig.TurnedTotal; // (turns from here on: not those made before it took hold)
                    Grip[i] = onSurface;
                    LastRel[i] = hand.Raw.position - player.transform.position;
                    hand.Haptic(0.05f, 120f, 0.5f);
                    if (!Climbing || !Holding[1 - i])
                    {
                        FreezeFall(player);
                    }
                    Log.InfoOnce("climb", "Climbing: a hand took hold of the level; the body moves against it.");
                }
            }
            if (!Climbing || player == null || player.controller == null)
            {
                _turnSeen = VRRig.TurnedTotal; // (turns while not climbing are not the holds': taken as one swing when it went on; scout)
                return;
            }
            // Turned since the last frame (a snap or smooth turn, about the head): the holds turn with the player, as the hands do. Left in
            // the world, a 30 degree snap swung the hands 20 cm from them and the body was pulled after them in a frame, and let go then,
            // flung at up to 5 m/s (rig scout, 2026-12-01).
            float turned = (float)(VRRig.TurnedTotal - _turnSeen);
            _turnSeen = VRRig.TurnedTotal;
            if (Mathf.Abs(turned) > 1e-3f && rig.Head != null)
            {
                Quaternion q = Quaternion.AngleAxis(turned, Vector3.up);
                Vector3 pivot = rig.Head.position;
                for (int i = 0; i < 2; i++)
                {
                    if (Holding[i])
                    {
                        Anchor[i] = pivot + q * (Anchor[i] - pivot);
                        // (Round the head as the hand went, not round the body's origin: the difference read as hand speed on the turn's
                        // frame, and a let-go soon after flung the body up to 5 m/s; climb scout, 2026-12-02.)
                        Vector3 body = player.transform.position;
                        LastRel[i] = pivot + q * (LastRel[i] + body - pivot) - body;
                    }
                }
            }
            // The body moved so each holding hand is back where it took hold: the mean of their pulls.
            Vector3 pull = Vector3.zero, handSpeed = Vector3.zero;
            int n = 0;
            // (Real time: the hands move in it, in slow motion too. On game time the easing lagged 1/scale too long, a held-still hand
            // still swung the body on letting go, and the speed was in game units; slow-motion scout, 2026-11-23.)
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 1e-4f, 0.05f);
            for (int i = 0; i < 2; i++)
            {
                if (!Holding[i])
                {
                    continue;
                }
                VRHand hand = rig.Hands[i];
                pull += Anchor[i] - hand.Raw.position;
                Vector3 rel = hand.Raw.position - player.transform.position;
                handSpeed += (rel - LastRel[i]) / dt;
                LastRel[i] = rel;
                CockpitPin.Set(Owner, hand, Grip[i]);
                n++;
            }
            if (n == 0)
            {
                return;
            }
            pull /= n;
            if (float.IsNaN(pull.sqrMagnitude) || float.IsInfinity(pull.sqrMagnitude) || float.IsNaN(handSpeed.sqrMagnitude) || float.IsInfinity(handSpeed.sqrMagnitude))
            {
                return; // (a broken tracking sample: no NaN into the body's Move or the fling's speed, held for good; climb scout)
            }
            // (The body's speed is the opposite of the hands' against it, their mean, eased once a frame: a frame's jitter is not a swing.)
            _pullVelocity = Vector3.Lerp(_pullVelocity, -handSpeed / n, 1f - Mathf.Exp(-12f * dt));
            if (pull.sqrMagnitude > MaxStep * MaxStep)
            {
                pull = pull.normalized * MaxStep;
            }
            Vector3 before = player.transform.position;
            player.controller.Move(pull);
            Vector3 moved = player.transform.position - before;
            SmoothPlayerMovement spm = player.smoothPlayerMovement;
            if (spm != null)
            {
                // (Kept out of the game's fixed-step smoothing, as the room-scale steps are: the view follows the pull 1:1.)
                spm.lastFixedWorldPos += moved;
                spm.nextFixedWorldPos += moved;
            }
        }

        /// <summary>A hand lets go: the pin goes, and with no hand left holding the body carries on at the pull's speed.</summary>
        private static void LetGo(int i, VRHand hand, FpsActorController player, bool fling)
        {
            Holding[i] = false;
            CockpitPin.Set(Owner, hand, null);
            if (!Climbing && fling && player != null && player.controller != null)
            {
                // The swing in real m/s (at most MaxFling), into the game's units: it moves by its velocity times its own step, which
                // slow motion shortens.
                float scale = Mathf.Max(Time.timeScale, 0.05f);
                Vector3 v = Vector3.ClampMagnitude(_pullVelocity, MaxFling) / scale;
                // Up and down in the controller's own velocity (gravity takes it from there); sideways it is overwritten by the stick
                // at the controller's next step, so carried on by ClimbHoldsMovementPatch's postfix, fading (scout).
                MoveVelocity(player.controller) = new Vector3(0f, v.y, 0f);
                Carry = new Vector3(v.x, 0f, v.z);
                hand.Haptic(0.03f, 90f, 0.3f);
            }
            if (!Climbing)
            {
                _pullVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// Jump pressed while hanging: both hands let go and he pushes off, up as a jump from the ground and a little the way he looks. The
        /// game's own jump needs ground, and the press was lost without a word (journeys, 2026-12-22).
        /// </summary>
        private static void JumpOff(VRRig rig, FpsActorController player)
        {
            for (int i = 0; i < 2; i++)
            {
                VRHand hand = rig.Hands[i];
                SqueezeAt[i] = -1f; // (still closed, they do not take hold again until opened)
                if (hand == null || !Holding[i])
                {
                    continue;
                }
                LetGo(i, hand, player, false);
                hand.Haptic(0.05f, 90f, 0.6f);
            }
            Vector3 ahead = rig.Head != null ? Vector3.ProjectOnPlane(rig.Head.forward, Vector3.up).normalized : Vector3.zero;
            MoveVelocity(player.controller) = new Vector3(0f, player.controller.m_JumpSpeed, 0f);
            Carry = ahead * (1.5f / Mathf.Max(Time.timeScale, 0.05f)); // (as far in slow motion, as a let-go's swing)
        }

        /// <summary>The sideways part of a let-go swing (game m/s), moved each physics step and fading (<see cref="ClimbHoldsMovementPatch"/>).</summary>
        internal static Vector3 Carry;

        /// <summary>Everything let go of (the rig going, a death, a seat): the pins too.</summary>
        internal static void Reset(VRRig rig)
        {
            for (int i = 0; i < 2; i++)
            {
                if (Holding[i] && rig != null && rig.Hands[i] != null)
                {
                    CockpitPin.Set(Owner, rig.Hands[i], null);
                }
                Holding[i] = false;
                SqueezeAt[i] = -1f;
            }
            _pullVelocity = Vector3.zero;
            _holder = null;
            Carry = Vector3.zero;
        }

        private static readonly AccessTools.FieldRef<FirstPersonController, Vector3> MoveVelocity =
            AccessTools.FieldRefAccess<FirstPersonController, Vector3>("m_MoveVelocity");

        /// <summary>How fast the player's body falls by the game's own reckoning (m/s; 0 on its way up).</summary>
        internal static float FallSpeed(FpsActorController player) =>
            player != null && player.controller != null ? Mathf.Max(0f, -MoveVelocity(player.controller).y) : 0f;

        /// <summary>Taking hold: the fall's speed so far stopped (hanging on, the body does not drop on at it).</summary>
        private static void FreezeFall(FpsActorController player)
        {
            if (player != null && player.controller != null)
            {
                MoveVelocity(player.controller) = Vector3.zero;
            }
        }

        /// <summary>
        /// The palm on the level itself: the nearest point of a solid collider within reach that has no physics body and belongs to
        /// no soldier and no vehicle (a magazine, a prop, a gun, a ragdoll, a vehicle's hull are not climbed).
        /// </summary>
        internal static bool TouchesLevel(Vector3 palm, out Vector3 onSurface)
        {
            onSurface = palm;
            int n = Physics.OverlapSphereNonAlloc(palm, Reach, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int k = 0; k < n; k++)
            {
                if (Hits[k] != null && Hits[k].GetComponentInParent<Vehicle>() != null)
                {
                    return false; // (a hand on a vehicle is getting in or holding on to it, never a climb up the wall beside it; scout)
                }
            }
            float best = float.MaxValue;
            bool found = false;
            for (int k = 0; k < n; k++)
            {
                Collider c = Hits[k];
                if (c == null || c.isTrigger || c.attachedRigidbody != null || c is CharacterController
                    || c.GetComponentInParent<Actor>() != null || c.GetComponentInParent<Vehicle>() != null
                    || VRRig.Instance != null && c.transform.IsChildOf(VRRig.Instance.Root))
                {
                    continue;
                }
                // (ClosestPoint works on boxes, spheres, capsules and convex meshes only: on terrain or a concave mesh the glove closes
                // where the palm is, which touches it.)
                bool simple = c is BoxCollider || c is SphereCollider || c is CapsuleCollider || c is MeshCollider mc && mc.convex;
                Vector3 p = simple ? c.ClosestPoint(palm) : palm;
                float d = (p - palm).sqrMagnitude;
                if (d < best)
                {
                    best = d;
                    onSurface = p;
                    found = true;
                }
            }
            return found;
        }
    }

    /// <summary>While a hand holds on to the level, the game's movement step (walking, gravity, jumping) is held off: the player hangs.</summary>
    [HarmonyPatch(typeof(FirstPersonController), "FixedUpdate")]
    internal static class ClimbHoldsMovementPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(FirstPersonController __instance)
        {
            if (!HandClimb.Climbing || !VRManager.Active)
            {
                return true;
            }
            FpsActorController player = GameContext.Player;
            return player == null || !ReferenceEquals(player.controller, __instance);
        }

        /// <summary>A let-go swing's sideways part, carried on each physics step and fading (fast once on the ground, slowly in the air).</summary>
        private static void Postfix(FirstPersonController __instance)
        {
            if (HandClimb.Climbing || HandClimb.Carry.sqrMagnitude < 1e-4f || !VRManager.Active)
            {
                return;
            }
            FpsActorController player = GameContext.Player;
            if (player == null || !ReferenceEquals(player.controller, __instance) || !__instance.movementEnabled)
            {
                HandClimb.Carry = Vector3.zero;
                return;
            }
            float dt = Time.fixedDeltaTime;
            __instance.Move(HandClimb.Carry * dt);
            HandClimb.Carry *= Mathf.Exp(-(__instance.OnGround() ? 12f : 1.5f) * dt / Mathf.Max(Time.timeScale, 0.05f));
        }
    }
}
