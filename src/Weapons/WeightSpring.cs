using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// A held gun's mass: it lags the hand when the hand speeds up or stops, settles with a little overshoot, and a long heavy one's
    /// muzzle dips when the hand jerks up. Driven by the hand's acceleration only, so a steady hand (aiming, a steady sweep) has the gun
    /// exactly in it. The gun hand's (<see cref="HeldWeapon"/>) and the free hand's (<see cref="SecondWeapon"/>) alike.
    /// </summary>
    internal sealed class WeightSpring
    {
        private const int History = 16;
        private readonly Vector3[] _velocity = new Vector3[History];
        private readonly float[] _at = new float[History];
        private int _head, _count;
        private Vector3 _pos, _vel, _acc;
        private float _pitch, _pitchVel;
        private bool _started;

        /// <summary>How far the gun is off the hand (m, world) and its muzzle off the hand's line (degrees, down positive).</summary>
        public Vector3 Offset => _pos;
        public float Pitch => _pitch;

        /// <summary>The gun in the hand at once: no weight.</summary>
        public void Clear()
        {
            _pos = _vel = Vector3.zero;
            _pitch = _pitchVel = 0f;
            _started = false;
        }

        /// <summary>It comes from there (a heavy gun drawn comes up under the hand).</summary>
        public void From(Vector3 offset, float pitch)
        {
            _pos = offset;
            _pitch = pitch;
        }

        /// <summary>The rig turned in one frame: what lags in the world turns with it.</summary>
        public void Turn(Quaternion by)
        {
            _pos = by * _pos;
            _vel = by * _vel;
        }

        /// <summary>
        /// The hand is not tracked. Eased out, not dropped: zeroed in one frame, a heavy gun still lagging behind the hand jumped onto it
        /// the moment tracking was lost (gameplay workflow, 2026-10-24). Its history starts again when tracking is back.
        /// </summary>
        public void Ease(float dt)
        {
            float ease = Mathf.Exp(-12f * dt);
            _pos *= ease;
            _pitch *= ease;
            _vel = Vector3.zero;
            _pitchVel = 0f;
            _started = false;
        }

        /// <summary>
        /// One frame: the hand's velocity against the body (m/s), the real time (s), the frame's length held to 50 ms, the spring's speed
        /// and damping, and how far the muzzle dips for a lift (degrees per m/s^2).
        /// </summary>
        public void Step(Vector3 handVelocity, float now, float dt, float omega, float zeta, float lever)
        {
            if (!_started)
            {
                _count = 0;
                _acc = Vector3.zero;
                _started = true;
            }
            // The change of the hand's velocity over about 50 ms, in real time: from one frame to the next, the few cm/s the
            // controller's velocity jitters were several m/s^2 and shook a launcher held still (255.I5-4, Tasks 203); over the
            // clamped step a long frame overstated it (255.B1-3).
            _head = (_head + 1) % History;
            _velocity[_head] = handVelocity;
            _at[_head] = now;
            _count = Mathf.Min(_count + 1, History);
            int back = -1;
            for (int k = 1; k < _count; k++)
            {
                back = (_head - k + History) % History;
                if (now - _at[back] >= 0.05f)
                {
                    break;
                }
            }
            Vector3 raw = back >= 0 && now - _at[back] > 1e-4f ? (handVelocity - _velocity[back]) / (now - _at[back]) : Vector3.zero;
            raw = Vector3.ClampMagnitude(raw, 40f); // a tracking jump is no acceleration
            // The controller's reported velocity jitters a few cm/s from frame to frame: differenced, that is several m/s^2
            // of acceleration nobody made, and the lag spring shook a heavy launcher held still (Tasks 203, "RPGs shake in
            // the hand without being fired"). A soft dead band under 1.2 m/s^2 and a slower smoothing: a real lift is
            // still felt, the tremor of the tracking is not.
            float size = raw.magnitude;
            raw = size > 1.2f ? raw * ((size - 1.2f) / size) : Vector3.zero;
            _acc = Vector3.Lerp(_acc, raw, 1f - Mathf.Exp(-12f * dt));
            int steps = Mathf.Clamp(Mathf.CeilToInt(dt / 0.006f), 1, 9); // (9: the longest frame, 50 ms, in steps of under 6)
            float h = dt / steps;
            Vector3 drive = HeldWeapon.LiftDrive(_acc);
            float wr = omega * 1.2f;
            for (int i = 0; i < steps; i++)
            {
                _vel += (-omega * omega * _pos - 2f * zeta * omega * _vel - drive) * h;
                _pos += _vel * h;
                // The forcing times the spring's stiffness, so the dip settles at the lever's degrees per m/s^2 (without it
                // the dip was a few thousandths of a degree: the muzzle never lagged a quick lift).
                _pitchVel += (-wr * wr * _pitch - 2f * zeta * wr * _pitchVel + wr * wr * lever * drive.y) * h;
                _pitch += _pitchVel * h;
            }
            if (_pos.sqrMagnitude > 0.08f * 0.08f)
            {
                _pos = _pos.normalized * 0.08f;
                _vel -= _pos * (Vector3.Dot(_vel, _pos) / _pos.sqrMagnitude);
            }
            _pitch = Mathf.Clamp(_pitch, -10f, 10f);
        }
    }
}
