using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// A round loaded by hand goes in where it is seen going in, as in H3VR: a drawn copy of the round in the hand lines up on the magazine's
    /// feed lips (bullet forward, lying across the top), clicks under them, and is pressed down into the magazine, where its body hides it.
    /// Before, it vanished from the fingers 4.5 cm off the magazine (the user, 2026-12-05: "the real bullets going in the mag with animation
    /// like in h3vr"). The same for a round into an open chamber: it lines up over the ejection port and slides forward into the chamber.
    /// Drawn only (no collider, no body, nothing of the round's own runs on it); the count changes at once, the look follows. Its frame
    /// (the magazine or the gun) carries it while it moves: a hand moving the magazine moves the round on it.
    /// </summary>
    internal sealed class RoundPressIn : MonoBehaviour
    {
        /// <summary>From the fingers onto the lips: quick, as the hand brings it there anyway.</summary>
        private const float AlignSeconds = 0.07f;

        /// <summary>Under the lips and down into the magazine (or on into the chamber).</summary>
        private const float PressSeconds = 0.07f;

        private Transform _frame;

        /// <summary>The presses on their way (a handful at most): what the chamber's drawn round waits for.</summary>
        private static readonly System.Collections.Generic.List<RoundPressIn> Active = new System.Collections.Generic.List<RoundPressIn>();

        /// <summary>
        /// A round still on its way into <paramref name="frame"/>: the round Casings.ShowChamber draws in an open chamber waits for it (both
        /// showed at once for the press's 0.14 s, one going in and one lying there already).
        /// </summary>
        internal static bool Busy(Transform frame)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                if (Active[i] != null && ReferenceEquals(Active[i]._frame, frame))
                {
                    return true;
                }
            }
            return false;
        }
        // Kept in the frame's space: the start, the place on the lips and the place pressed in, the round's middle each time.
        private Vector3 _start, _onLips, _pressed;
        private Quaternion _startTurn, _lipsTurn;
        // The round's own middle and its turn onto the made frame (+Z along it, bullet forward), as Casings holds it.
        private Vector3 _centreLocal;
        private Quaternion _turn;
        private float _t;
        private bool _clicked;
        private Action _onClick, _onDone;

        /// <summary>
        /// A drawn copy of <paramref name="round"/> carried by <paramref name="frame"/>: onto <paramref name="lipsWorld"/> (its middle there, its
        /// bullet along <paramref name="frontWorld"/>, its top toward <paramref name="upWorld"/>), then to <paramref name="pressedWorld"/>.
        /// <paramref name="onClick"/> runs as it goes under the lips (the click), <paramref name="onDone"/> when it is gone (or cut short).
        /// Null when nothing could be drawn: the caller does the click and the rest at once.
        /// </summary>
        internal static RoundPressIn Start(Casings.Case round, Transform frame, Vector3 lipsWorld, Vector3 pressedWorld, Vector3 frontWorld, Vector3 upWorld,
            Action onClick, Action onDone)
        {
            if (round == null || round.Go == null || round.Collider == null || frame == null || !frame.gameObject.activeInHierarchy
                || frontWorld.sqrMagnitude < 1e-8f || upWorld.sqrMagnitude < 1e-8f)
            {
                return null;
            }
            Vector3 front = frontWorld.normalized;
            Vector3 up = Vector3.ProjectOnPlane(upWorld, front);
            if (up.sqrMagnitude < 1e-8f)
            {
                return null;
            }
            GameObject copy = Object.Instantiate(round.Go, round.Go.transform.position, round.Go.transform.rotation);
            copy.name = "RavenfieldVR Round Going In";
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(c);
            }
            foreach (Rigidbody b in copy.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.Destroy(b);
            }
            foreach (MonoBehaviour m in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.Destroy(m); // (only drawn: the round's tink sound does not run on the copy)
            }
            copy.SetActive(true);
            var press = copy.AddComponent<RoundPressIn>();
            press._frame = frame;
            press._centreLocal = round.Collider.center;
            press._turn = round.Turn;
            Quaternion frameInv = Quaternion.Inverse(frame.rotation);
            // Where it is now, as the made frame has it (the object's turn less its own Turn): kept against the frame.
            Quaternion madeNow = round.Go.transform.rotation * Quaternion.Inverse(round.Turn);
            press._start = frame.InverseTransformPoint(Casings.CentreOf(round));
            press._startTurn = frameInv * madeNow;
            press._onLips = frame.InverseTransformPoint(lipsWorld);
            press._lipsTurn = frameInv * Quaternion.LookRotation(front, up.normalized);
            press._pressed = frame.InverseTransformPoint(pressedWorld);
            press._onClick = onClick;
            press._onDone = onDone;
            press.Place(press._start, press._startTurn);
            Active.Add(press);
            return press;
        }

        /// <summary>The round's radius and length (m, world) as its collider has them: for the places it goes to.</summary>
        internal static void Size(Casings.Case round, out float radius, out float length)
        {
            radius = 0.005f;
            length = 0.03f;
            if (round == null || round.Go == null || round.Collider == null)
            {
                return;
            }
            Vector3 s = round.Go.transform.lossyScale;
            CapsuleCollider c = round.Collider;
            float along = Mathf.Abs(c.direction == 0 ? s.x : c.direction == 1 ? s.y : s.z);
            float across = c.direction == 0 ? Mathf.Max(Mathf.Abs(s.y), Mathf.Abs(s.z)) : c.direction == 1 ? Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.z))
                : Mathf.Max(Mathf.Abs(s.x), Mathf.Abs(s.y));
            radius = Mathf.Clamp(c.radius * across, 0.002f, 0.02f);
            length = Mathf.Clamp(c.height * along, 0.01f, 0.12f);
        }

        private void Place(Vector3 centreInFrame, Quaternion madeInFrame)
        {
            Quaternion rot = _frame.rotation * madeInFrame * _turn;
            Vector3 centre = _frame.TransformPoint(centreInFrame);
            transform.SetPositionAndRotation(centre - rot * Vector3.Scale(_centreLocal, transform.localScale), rot);
        }

        private void LateUpdate()
        {
            if (_frame == null || !_frame.gameObject.activeInHierarchy)
            {
                Finish(); // (the magazine let go into a well, put away or made again: the round is in it already)
                return;
            }
            if (!GameManager.IsPaused())
            {
                _t += Time.unscaledDeltaTime; // (held in a pause: its click and look land on resume, not in the frozen match; wave 41)
            }
            if (_t < AlignSeconds)
            {
                float u = _t / AlignSeconds;
                float eased = u * u * (3f - 2f * u);
                Place(Vector3.Lerp(_start, _onLips, eased), Quaternion.Slerp(_startTurn, _lipsTurn, eased));
                return;
            }
            if (!_clicked)
            {
                _clicked = true;
                _onClick?.Invoke();
            }
            float p = Mathf.Clamp01((_t - AlignSeconds) / PressSeconds);
            // (Fast under the lips, then slower as the spring takes it: eased out only.)
            float pressed = 1f - (1f - p) * (1f - p);
            Place(Vector3.Lerp(_onLips, _pressed, pressed), _lipsTurn);
            if (p >= 1f)
            {
                Finish();
            }
        }

        private void Finish()
        {
            if (!_clicked)
            {
                _clicked = true;
                _onClick?.Invoke();
            }
            Action done = _onDone;
            _onDone = null;
            done?.Invoke();
            Destroy(gameObject);
        }

        private void OnDestroy() => Active.Remove(this);

        private void OnDisable()
        {
            // (A scene change: the round is counted already; nothing more to play or make, the magazine's new look least of all; review.)
            _onClick = null;
            _onDone = null;
            Active.Remove(this); // (a disabled press never finishes: not kept as busy, the open chamber's round would never show; review 1.20.8)
        }
    }
}
