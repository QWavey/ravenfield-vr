using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// A shell pushed home finishes going into the gun: a copy of what the hand held slides on along its way in, past the port, and
    /// goes. The held shell was taken away where its short way in ended, with a third of it still out of the port, so it seemed to
    /// vanish in the air beside the gun instead of going in as the reload's animation has it (the user, 2026-11-24: "shotgun shells
    /// are also in the air sometimes and not actually getting inserted ... make sure its cleanly and actually there like its in the
    /// animation"). Drawn only: no collider, no body, carried with the gun.
    /// </summary>
    internal sealed class ShellSlideIn : MonoBehaviour
    {
        private const float Seconds = 0.09f;
        private Vector3 _from, _to;
        private Quaternion _fromTurn, _toTurn;
        private float _t, _seconds = Seconds;
        private bool _turns;

        /// <summary>
        /// Stays where it slid to (the last shell loaded, its base in the loading port, as a real tube shows it) until it is pushed on
        /// (<see cref="PushOn"/>: the next shell going in) or taken (<see cref="Take"/>: the gun feeds it); the user, 2026-11-28: "i dont
        /// see the shell when putting in, cant we ... push the 2nd one in but the 2nd one inside the gun disappears then".
        /// </summary>
        private bool _parks;
        private Vector3 _way;

        /// <summary>A drawn copy of <paramref name="shell"/> slid <paramref name="distance"/> on along <paramref name="insertWorld"/> into <paramref name="gun"/>; with <paramref name="park"/> it stays there.</summary>
        internal static ShellSlideIn Start(GameObject shell, Transform gun, Vector3 insertWorld, float distance, bool park = false, float seconds = Seconds)
        {
            if (shell == null || gun == null || distance <= 0.002f)
            {
                return null;
            }
            ShellSlideIn slide = DrawnCopy(shell, gun);
            slide._way = gun.InverseTransformVector(insertWorld.normalized);
            slide._to = slide._from + slide._way * distance;
            slide._parks = park;
            slide._seconds = Mathf.Max(seconds, 0.01f);
            return slide != null && slide.gameObject != null && slide.gameObject.activeInHierarchy ? slide : null;
        }

        /// <summary>A parked shell pushed <paramref name="distance"/> (m) on into the tube by the next one, and gone there.</summary>
        internal void PushOn(float distance)
        {
            if (this == null)
            {
                return;
            }
            _from = transform.localPosition;
            _to = _from + _way * distance;
            _t = 0f;
            _seconds = Seconds * 1.5f;
            _turns = false;
            _parks = false;
        }

        /// <summary>A parked shell fed out of the tube (the gun worked): gone at once.</summary>
        internal void Take()
        {
            if (this != null)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>
        /// A magazine or box let in short of its seat glides the rest of the way onto it (<paramref name="seat"/>, world) and goes, the gun's
        /// own showing there: it popped from where the hand had it onto the seat in one frame (the user, 2026-11-24, machine guns: "when
        /// grabbed and put in there should be a transitioning animation because rn its just teleporting in").
        /// </summary>
        internal static bool Glide(GameObject mag, Transform gun, Runtime.RigidPose seat, float seconds = 0.1f)
        {
            if (mag == null || gun == null || !mag.activeInHierarchy || !gun.gameObject.activeInHierarchy || (mag.transform.position - seat.position).sqrMagnitude < 0.008f * 0.008f
                && Quaternion.Angle(mag.transform.rotation, seat.rotation) < 3f)
            {
                return false;
            }
            ShellSlideIn slide = DrawnCopy(mag, gun);
            slide._to = gun.InverseTransformPoint(seat.position);
            slide._fromTurn = slide.transform.localRotation;
            slide._toTurn = Quaternion.Inverse(gun.rotation) * seat.rotation;
            slide._turns = true;
            slide._seconds = Mathf.Max(seconds, 0.01f);
            return true;
        }

        private static ShellSlideIn DrawnCopy(GameObject shell, Transform gun)
        {
            GameObject copy = Object.Instantiate(shell, shell.transform.position, shell.transform.rotation);
            copy.name = "RavenfieldVR Shell Going In";
            foreach (Collider c in copy.GetComponentsInChildren<Collider>(true))
            {
                Object.Destroy(c);
            }
            foreach (Rigidbody b in copy.GetComponentsInChildren<Rigidbody>(true))
            {
                Object.Destroy(b);
            }
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
            {
                if (t != copy.transform && t.name == "RavenfieldVR Shells Beside")
                {
                    Object.Destroy(t.gameObject); // (the ones still in the hand stay there)
                }
            }
            foreach (MonoBehaviour m in copy.GetComponentsInChildren<MonoBehaviour>(true))
            {
                Object.Destroy(m); // (only drawn: nothing of the prop's own runs on the copy)
            }
            copy.transform.SetParent(gun, true);
            var slide = copy.AddComponent<ShellSlideIn>();
            slide._from = copy.transform.localPosition;
            if (!copy.activeInHierarchy)
            {
                Object.Destroy(copy); // (a hidden prop or gun: nothing to see go in, and a hidden copy never ran its LateUpdate to go; scout)
            }
            return slide;
        }

        private void LateUpdate()
        {
            // (Wall time, uncapped: the gun's own magazine shows again 0.1 s of wall time after the glide began, HeldWeapon.MagazineShowAfter;
            // capped at 50 ms a frame, on a slow frame the copy was still on its way when it showed, two magazines; scout.)
            _t += Time.unscaledDeltaTime;
            float u = Mathf.Clamp01(_t / _seconds);
            float eased = u * u * (3f - 2f * u); // (eases in and out: it comes to rest in the port, not stopped at full speed; Tasks 430)
            transform.localPosition = Vector3.Lerp(_from, _to, eased);
            if (_turns)
            {
                transform.localRotation = Quaternion.Slerp(_fromTurn, _toTurn, eased); // (the same ease as the slide: it settles with it; Tasks 430)
            }
            if (u >= 1f && !_parks)
            {
                Destroy(gameObject);
            }
        }

        /// <summary>The gun put away or dropped under it mid-way: the copy goes then (else it showed again with the gun drawn next).</summary>
        private void OnDisable()
        {
            Destroy(gameObject);
        }
    }
}
