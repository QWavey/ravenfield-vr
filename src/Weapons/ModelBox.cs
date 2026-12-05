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
        /// <summary>
        /// Not a part of a gun: a line (its longest side over 25 cm and its middle side under 1.5 cm: a laser's beam, a tracer) or a sheet
        /// (two sides over a metre: a scope's picture plane or a backdrop; the RPG-7's "7Plane" is 3.2 m square, the AT-1K's scope 1.6 m).
        /// </summary>
        internal static bool IsBeam(Vector3 size)
        {
            float a = Mathf.Abs(size.x), b = Mathf.Abs(size.y), c = Mathf.Abs(size.z);
            float longest = Mathf.Max(a, Mathf.Max(b, c));
            float thick = a + b + c - longest - Mathf.Min(a, Mathf.Min(b, c)); // the middle side
            return longest > 0.25f && thick < 0.015f || thick > 1f;
        }

        /// <summary>
        /// A long weapon's line tipped toward the level until its height fits in <paramref name="span"/> metres (it lies more across the
        /// back): which way it goes sideways and back is kept; <paramref name="across"/> when it went straight up or down. The sandbox's
        /// body view uses the same rule (fit_upright).
        /// </summary>
        internal static Vector3 FitUpright(Vector3 direction, float length, float span, Vector3 across)
        {
            Vector3 d = direction.normalized;
            if (length <= 1e-4f || span <= 0f || length * Mathf.Abs(d.y) <= span)
            {
                return direction;
            }
            float y = Mathf.Sign(d.y) * Mathf.Min(1f, span / length);
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            if (flat.sqrMagnitude < 1e-8f)
            {
                flat = new Vector3(across.x, 0f, across.z);
            }
            return (flat.normalized * Mathf.Sqrt(Mathf.Max(0f, 1f - y * y)) + Vector3.up * y).normalized;
        }

        private static readonly List<Bounds> Parts = new List<Bounds>();
        private static readonly List<Renderer> Owners = new List<Renderer>();
        private static readonly List<float> Scratch = new List<float>();

        /// <summary>
        /// The box round <paramref name="model"/>'s drawn parts in <paramref name="space"/>'s local frame (null: the world's; no particles, nothing switched off,
        /// nothing scaled to nothing, no beam, nothing far from the rest). False when no part is left.
        /// </summary>
        internal static bool Of(GameObject model, Transform space, out Bounds box, bool includeInactive = true, bool hideStrays = false)
        {
            Parts.Clear();
            Owners.Clear();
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
                // (All eight corners: in a turned space the two extremes' box was the diagonal's, not the part's; review.) The part's own box
                // where it has one (a mesh's, a skinned mesh's): the world box of a part turned against the model is fatter than the part,
                // and a tilted laser beam came out too thick to be told for a beam and stretched the box again (holster scout).
                Bounds own = wb;
                Transform frame = null;
                if (r is MeshRenderer)
                {
                    Mesh mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                    if (mesh != null)
                    {
                        own = mesh.bounds;
                        frame = r.transform;
                    }
                }
                else if (r is SkinnedMeshRenderer smr)
                {
                    own = smr.localBounds;
                    frame = smr.rootBone != null ? smr.rootBone : smr.transform;
                }
                var local = new Bounds(At(space, frame != null ? frame.TransformPoint(own.center) : own.center), Vector3.zero);
                for (int c = 0; c < 8; c++)
                {
                    Vector3 corner = new Vector3((c & 1) == 0 ? own.min.x : own.max.x, (c & 2) == 0 ? own.min.y : own.max.y, (c & 4) == 0 ? own.min.z : own.max.z);
                    local.Encapsulate(At(space, frame != null ? frame.TransformPoint(corner) : corner));
                }
                // (Or by its own box, scaled: a beam canted against the frame measured 0.87 x 0.5 x 0.01 here and was kept; wave 40.)
                if (IsBeam(local.size) || frame != null && IsBeam(Abs(Vector3.Scale(own.size, frame.lossyScale))))
                {
                    if (hideStrays)
                    {
                        r.enabled = false; // (a copy of ours: what is not the gun is not drawn on it either)
                    }
                    continue;
                }
                Parts.Add(local);
                Owners.Add(r);
            }
            bool any = Combine(Parts, out box);
            if (any && hideStrays)
            {
                for (int i = 0; i < Parts.Count; i++)
                {
                    Bounds p = Parts[i];
                    if (!box.Contains(p.min) || !box.Contains(p.max))
                    {
                        Owners[i].enabled = false; // (a part far off the gun: the duplicate that floated over the head)
                    }
                }
            }
            Owners.Clear();
            return any;
        }

        private static Vector3 At(Transform space, Vector3 world) => space != null ? space.InverseTransformPoint(world) : world;

        /// <summary>
        /// The parts' boxes together, leaving out a part whose middle is far from the parts' middle (the median of their middles): over
        /// 3 times the parts' usual distance from it and at least 75 cm. Pure: the same rule as the sandbox's.
        /// </summary>
        internal static bool Combine(List<Bounds> parts, out Bounds box)
        {
            box = default;
            if (parts.Count == 0)
            {
                return false;
            }
            // The biggest part is the gun (never left out: a launcher's tube is one long part beside a grip and a sight); with two parts
            // the middle is its own, as a median of two is either one (review).
            int biggest = 0;
            for (int i = 1; i < parts.Count; i++)
            {
                if (parts[i].size.sqrMagnitude > parts[biggest].size.sqrMagnitude)
                {
                    biggest = i;
                }
            }
            Vector3 middle = parts.Count <= 2 ? parts[biggest].center : new Vector3(Median(parts, 0), Median(parts, 1), Median(parts, 2));
            Scratch.Clear();
            foreach (Bounds b in parts)
            {
                Scratch.Add(Vector3.Distance(b.center, middle));
            }
            Scratch.Sort();
            float usual = Scratch[(Scratch.Count - 1) / 2]; // (the lower median: the upper one of two was the stray's own distance)
            float far = Mathf.Max(0.75f, 3f * usual); // (under 0.75 m a suppressor, a long barrel or a belt's links were cut off; measured on 287 exports)
            bool any = false;
            for (int i = 0; i < parts.Count; i++)
            {
                Bounds b = parts[i];
                if (i != biggest && Vector3.Distance(b.center, middle) > far)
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

        private static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
    }
}
