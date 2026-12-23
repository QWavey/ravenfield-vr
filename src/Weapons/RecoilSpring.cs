using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// A held gun's recoil: each shot pushes it back into the hand and flips its muzzle up, and critically damped springs bring it back, sooner
    /// the better it is held. The gun hand's (<see cref="HeldWeapon"/>), the free hand's (<see cref="SecondWeapon"/>) and the second pistol of a
    /// pair's (<see cref="AkimboPair"/>) alike: they were three copies, and the other two had other limits, no burst climb and no twist.
    /// </summary>
    internal sealed class RecoilSpring
    {
        /// <summary>The furthest the gun is pushed off the hand (m; 12 cm once, and a one-handed burst stood 14 cm off it: the apc45, 2026-12-01) and flipped (degrees).</summary>
        internal const float PushMax = 0.06f, ClimbMax = 25f, RollMax = 8f;

        /// <summary>
        /// The hold stiffens the further it is pushed, as an arm does: at its limit the spring is this much stiffer again (1 + this). A plain
        /// one let any automatic in one hand run into the limits within five shots and stay there: pinned at 25 degrees and 6 cm, no further
        /// shot moved it (every gun simulated: tools/export_checks/recoil_sim.py, 2026-12-23). A single shot in two hands is a few percent less.
        /// </summary>
        internal const float Stiffen = 3f;

        /// <summary>Degrees of lasting climb per unit of kick (a rifle in two hands about 0.4 a shot), and the most a burst climbs.</summary>
        internal const float BurstClimbPerKick = 0.7f, BurstClimbMax = 9f;

        /// <summary>The twist's speed (deg/s) per unit of kick at most, either way: about 1.5 degrees on a pistol in one hand.</summary>
        internal const float RollKick = 50f;

        private Vector3 _push, _pushVel; // (m, in the bore's frame: z back is negative)
        private Vector3 _climb, _climbVel; // (degrees: x up is negative, y aside)
        private float _roll, _rollVel;

        /// <summary>
        /// What a burst leaves of the climb (degrees: x up as the kick, negative; y aside): each shot's kick is back in a quarter second,
        /// but a little of it stays and adds up over quick shots, as hands that cannot quite bring it back (H3VR's full auto walks up).
        /// It bleeds off at a fifth of the kick's own recovery rate: held well (both hands, the shoulder, rested) a burst stays
        /// on target, a long gun in one hand climbs off it.
        /// </summary>
        private Vector2 _burst;

        /// <summary>How far the gun is off the hand (m, in the bore's frame).</summary>
        public Vector3 Push => _push;

        /// <summary>This shot's flip alone (degrees, up positive), without what the burst has left.</summary>
        public float Flip => Mathf.Abs(_climb.x);

        /// <summary>The gun's turn off the hand's line, in the bore's frame; <paramref name="climb"/>: its climb and side alone (degrees).</summary>
        public Quaternion Turn(out Vector2 climb)
        {
            climb = Vector2.ClampMagnitude((Vector2)_climb + _burst, ClimbMax); // (one limit for the sum: with a burst on top it reached 34)
            return Quaternion.Euler(climb.x, climb.y, _roll);
        }

        /// <summary>Settled: nothing of the last shot left to see.</summary>
        public bool Still => _climb.sqrMagnitude < 0.01f && _climbVel.sqrMagnitude < 1f && _push.sqrMagnitude < 1e-6f;

        /// <summary>
        /// A shot of this kick (HeldWeapon.ShotKick) and share of it that is climb, held as <paramref name="strength"/> says. Returns the climb's
        /// impulse (deg/s). A critically damped spring's peak is v0 / (omega * e), omega about 12: 0.9 m/s per kick unit gives about 2.7 cm
        /// back, 180 deg/s about 5.4 degrees of climb, before the hold (a rifle in two hands about 2.5 degrees and 1 cm, in one hand
        /// about 7; a pistol in one hand about 11). A pistol's kick is more flip than push, a heavy rifle's more push than flip.
        /// </summary>
        public float Shot(float kick, float climbShare, float muzzleWeight, float strength, float random, float twist)
        {
            _pushVel += new Vector3(0f, 0.1f * kick, -0.9f * kick * Mathf.Max(0.3f, 2f - climbShare)) * strength;
            float climb = kick * climbShare * muzzleWeight;
            _climbVel += new Vector3(-(180f * climb + Random.Range(0f, 40f * random)), Random.Range(-25f, 25f) * random, 0f) * strength;
            _burst = AddBurstClimb(_burst, climb * strength, Random.Range(-1f, 1f) * random * strength);
            _rollVel += Random.Range(-1f, 1f) * RollKick * kick * strength * twist;
            return 180f * climb * strength;
        }

        /// <summary>A knock of the hands at the gun (a rack, a magazine seated, the cylinder snapped shut): m/s, and degrees a second down.</summary>
        public void Nudge(Vector3 push, float dip)
        {
            _pushVel += push;
            _climbVel.x += dip;
        }

        /// <summary>The springs on by <paramref name="dt"/> at a hold's <paramref name="stiffness"/>. The push settles a little before the climb (the hands take it).</summary>
        public void Step(float stiffness, float dt)
        {
            Spring(ref _push, ref _pushVel, stiffness * 1.25f, PushMax, dt);
            Spring(ref _climb, ref _climbVel, stiffness, ClimbMax, dt);
            var twist = new Vector3(_roll, 0f, 0f);
            var twistVel = new Vector3(_rollVel, 0f, 0f);
            Spring(ref twist, ref twistVel, stiffness, RollMax, dt);
            _roll = twist.x;
            _rollVel = twistVel.x;
            _burst *= Mathf.Exp(-BurstRecovery(stiffness) * dt);
        }

        /// <summary>The hand is not tracked: let settle quickly (shots in the gap were stored, and all came out in one jolt with the pose; recoil scout, 2026-11-26).</summary>
        public void Ease(float dt)
        {
            float ease = Mathf.Exp(-20f * dt);
            _push *= ease;
            _pushVel *= ease;
            _climb *= ease;
            _climbVel *= ease;
            _roll *= ease;
            _rollVel *= ease;
            _burst *= ease;
        }

        /// <summary>Nothing of any shot left (the gun let go of: frozen meanwhile, it snapped at the next grip; wave 56).</summary>
        public void Clear()
        {
            _push = _pushVel = _climb = _climbVel = Vector3.zero;
            _roll = _rollVel = 0f;
            _burst = Vector2.zero;
        }

        /// <summary>What the last bursts left forgotten (a self-test measures each shot on its own).</summary>
        public void ClearBurst() => _burst = Vector2.zero;

        /// <summary>
        /// The recoil spring's stiffness (critically damped) by how the gun is held: 90 one-handed long gun, 150 one hand otherwise, 210 with the
        /// second hand on it, 200 shouldered in one hand and 260 with both, 320 laid on something solid. Higher settles sooner.
        /// </summary>
        internal static float Stiffness(bool oneHandLong, bool supported, bool shouldered, bool rested)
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

        /// <summary>How many steps a spring takes over <paramref name="dt"/>: 8 ms each at most (8 steps at most, the frame's 50 ms cap).</summary>
        internal static int Steps(float dt) => Mathf.Clamp(Mathf.CeilToInt(dt / 0.008f), 1, 8);

        /// <summary>
        /// One critically damped spring over <paramref name="dt"/>, stiffer the nearer to <paramref name="limit"/> it is (<see cref="Stiffen"/>). In
        /// steps of 8 ms at most: the stiffer ones in one 50 ms step of a hitch grew instead of settling (review, 2026-11-28).
        /// </summary>
        internal static void Spring(ref Vector3 x, ref Vector3 v, float k, float limit, float dt)
        {
            int steps = Steps(dt);
            float h = dt / steps;
            for (int i = 0; i < steps; i++)
            {
                float s = k * (1f + Stiffen * Mathf.Min(x.sqrMagnitude / (limit * limit), 1f));
                v += (-s * x - 2f * Mathf.Sqrt(s) * v) * h;
                x += v * h;
            }
            if (x.sqrMagnitude > limit * limit)
            {
                // At the limit the way out is spent too: left in, a kick sat pinned there until it had bled off, and came back from a flat top.
                Vector3 way = x.normalized;
                x = way * limit;
                v -= way * Mathf.Max(0f, Vector3.Dot(v, way));
            }
        }
    }
}
