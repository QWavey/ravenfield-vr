using System.Collections.Generic;
using UnityEngine;

namespace RavenfieldVR.Util
{
    /// <summary>
    /// A thing the clean-up takes from the ground (a magazine, a gun) goes by shrinking over a quarter of a second: taken away in one
    /// frame, it blinked out before the player's eyes. Not seen by any camera, it goes at once.
    /// </summary>
    internal sealed class ShrinkAway : MonoBehaviour
    {
        private const float Seconds = 0.25f;
        private float _gone;
        private Vector3 _size;
        private IList<Mesh> _meshes;

        /// <summary>Takes <paramref name="thing"/> away, and <paramref name="meshes"/>, its alone, with it. The caller forgets it now.</summary>
        internal static void Take(GameObject thing, IList<Mesh> meshes = null)
        {
            bool seen = false;
            if (thing != null && thing.activeInHierarchy)
            {
                foreach (Renderer r in thing.GetComponentsInChildren<Renderer>())
                {
                    seen |= r.isVisible;
                }
            }
            if (!seen)
            {
                Free(meshes);
                if (thing != null)
                {
                    Destroy(thing);
                }
                return;
            }
            foreach (Collider c in thing.GetComponentsInChildren<Collider>())
            {
                c.enabled = false; // (nothing takes hold of it or lies on it any more)
            }
            foreach (Rigidbody b in thing.GetComponentsInChildren<Rigidbody>())
            {
                b.isKinematic = true;
            }
            ShrinkAway away = thing.AddComponent<ShrinkAway>();
            away._size = thing.transform.localScale;
            away._meshes = meshes;
        }

        private void Update()
        {
            _gone += Time.unscaledDeltaTime / Seconds;
            if (_gone >= 1f)
            {
                Destroy(gameObject);
                return;
            }
            transform.localScale = _size * (1f - _gone * _gone);
        }

        private void OnDestroy() => Free(_meshes);

        private static void Free(IList<Mesh> meshes)
        {
            if (meshes != null)
            {
                foreach (Mesh m in meshes)
                {
                    Destroy(m);
                }
            }
        }
    }
}
