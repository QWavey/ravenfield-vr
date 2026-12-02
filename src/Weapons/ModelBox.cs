using System.Collections.Generic;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// The box round a weapon model's own parts, for placing a copy of it (a holstered one, another player's carried one): its drawn
    /// renderers in a space, leaving out what is not the gun. A laser's beam (a line a metre long, millimetres thick) and a part set far
    /// off the rest (the ARS Glock 19's own third-person copy sits 73 cm from its first-person one) made the box a metre long, and the
    /// copy, placed by the box's middle, hung half a metre off its spot: over the head, in front (the user, 2026-12-02: "a gun in my
    /// inventory ... over my head a little bit more in the front ... when i turn they turn with me"). The sandbox's body view
    /// (tools/sandbox/app/bodyview.py) uses the same rules.
    /// </summary>
    internal static class ModelBox
    {
        /// <summary>A line, not a part: its longest side over 25 cm and both others under 1.5 cm (a laser's beam, a tracer).</summary>
        internal static bool IsBeam(Vector3 size)
        {
            float a = Mathf.Abs(size.x), b = Mathf.Abs(size.y), c = Mathf.Abs(size.z);
            float longest = Mathf.Max(a, Mathf.Max(b, c));
            float thick = a + b + c - longest - Mathf.Min(a, Mathf.Min(b, c)); // the middle side
            return longest > 0.25f && thick < 0.015f;
        }

        private static readonly List<Bounds> Parts = new List<Bounds>();
        private static readonly List<float> Scratch = new List<float>();

        /// <summary>
        /// The box round <paramref name="model"/>'s drawn parts in <paramref name="space"/>'s local frame (null: the world's; no particles, nothing switched off,
        /// nothing scaled to nothing, no beam, nothing far from the rest). False when no part is left.
        /// </summary>
        internal static bool Of(GameObject model, Transform space, out Bounds box, bool includeInactive = true)
        {
            Parts.Clear();
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(includeInactive))
            {
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || !r.enabled)
                {
                    continue;
                }
                Bounds wb = r.bounds;
                if (wb.size.sqrMagnitude < 1e-8f)
                {
                    continue; // (a part hidden by scale has a box of nothing at its waiting place)
                }
                var local = new Bounds(At(space, wb.center), Vector3.zero);
                local.Encapsulate(At(space, wb.min));
                local.Encapsulate(At(space, wb.max));
                if (IsBeam(local.size))
                {
                    continue;
                }
                Parts.Add(local);
            }
            return Combine(Parts, out box);
        }

        private static Vector3 At(Transform space, Vector3 world) => space != null ? space.InverseTransformPoint(world) : world;

        /// <summary>
        /// The parts' boxes together, leaving out a part whose middle is far from the parts' middle (the median of their middles): over
        /// 2.5 times the parts' usual distance from it and at least 50 cm. Pure: the same rule as the sandbox's.
        /// </summary>
        internal static bool Combine(List<Bounds> parts, out Bounds box)
        {
            box = default;
            if (parts.Count == 0)
            {
                return false;
            }
            Vector3 middle = new Vector3(Median(parts, 0), Median(parts, 1), Median(parts, 2));
            Scratch.Clear();
            foreach (Bounds b in parts)
            {
                Scratch.Add(Vector3.Distance(b.center, middle));
            }
            Scratch.Sort();
            float usual = Scratch[Scratch.Count / 2];
            float far = Mathf.Max(0.5f, 2.5f * usual);
            bool any = false;
            foreach (Bounds b in parts)
            {
                if (Vector3.Distance(b.center, middle) > far)
                {
                    continue;
                }
                if (!any)
                {
                    box = b;
                    any = true;
                }
                else
                {
                    box.Encapsulate(b);
                }
            }
            return any;
        }

        private static float Median(List<Bounds> parts, int axis)
        {
            Scratch.Clear();
            foreach (Bounds b in parts)
            {
                Scratch.Add(b.center[axis]);
            }
            Scratch.Sort();
            return Scratch[Scratch.Count / 2];
        }
    }
}
