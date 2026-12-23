using System.Collections.Generic;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// The second pistol of an akimbo weapon in the other hand (user, 2026-12-04: "do them like 2 pistols on each side ... so i can
    /// reload both"). An akimbo weapon is one game weapon with two muzzles, each in its own copy of the same pistol side by side, and
    /// one magazine count the game fires from both by turns. Here the gun hand holds the first pistol as any gun; the free hand takes
    /// the second by its grip (from where it hangs beside the first, or at once as the weapon is drawn) and holds it as a second gun.
    /// Each hand's trigger fires its own pistol (the game's muzzle chosen for the shot: <see cref="NextMuzzle"/>), each pistol has its
    /// own half of the rounds (the first is the weapon's <see cref="AmmoState"/> at half its capacity, the second this pair's
    /// <see cref="AkimboAmmo"/>), and each hand's magazine release drops its own magazine. With both hands full a pistol is loaded by
    /// putting its empty well to the pouch: a fresh magazine seats from the reserve and a slide held back goes home on it. Let go
    /// (grip to hold) or with the free hand busy, the second pistol is back beside the first, where the game has it.
    /// </summary>
    internal sealed class AkimboPair
    {
        /// <summary>The pair of the gun in the gun hand, if it is an akimbo weapon (set by <see cref="WeaponSystem"/>).</summary>
        internal static AkimboPair Current;

        public readonly Weapon Weapon;
        public readonly WeaponRig Rig;
        public readonly AkimboAmmo Ammo;
        private readonly WeaponSystem _sys;
        private readonly HeldWeapon _held;
        public readonly int MuzzleA, MuzzleB;
        private readonly Transform _rootB;
        /// <summary>The second pistol's parts: its own subtree and pieces of it the model keeps elsewhere (its magazine).</summary>
        private readonly List<Transform> _partsB = new List<Transform>();
        private readonly List<RigidPose> _restInGun = new List<RigidPose>();
        private readonly List<Vector3> _restLocalPos = new List<Vector3>();
        private readonly List<Quaternion> _restLocalRot = new List<Quaternion>();
        /// <summary>Pieces of the second pistol the rig hides as parked spares (its magazine kept outside its subtree) and their scales.</summary>
        private readonly List<Transform> _unhide = new List<Transform>();
        private readonly List<Vector3> _unhideScale = new List<Vector3>();
        /// <summary>The second pistol's own magazine part (hidden while its magazine is out) and its scale.</summary>
        private readonly Transform _magB;
        private readonly Vector3 _magBScale;
        /// <summary>The second pistol's slide (the piece of it on the first's slide once moved onto it) and its place at rest.</summary>
        private readonly Transform _slideB;
        private readonly Vector3 _slideBRest;
        private bool _slideBHeld;
        /// <summary>Gun space: from the second pistol's place to the first's (the two side by side in the model).</summary>
        private readonly Vector3 _shift;
        private readonly ModHand _gripHand;

        /// <summary>The free hand holds the second pistol.</summary>
        public bool InOffHand { get; private set; }
        private VRHand _hand;
        private bool _posed;

        /// <summary>The side the next shot leaves from: false the gun hand's pistol, true the free hand's.</summary>
        public bool NextIsB { get; private set; }
        private bool _lastShotB;
        private float _lastTapAt = -1f; // (the second pistol's last-rounds tap: one round left in it)
        private bool _domWas, _offWas;
        private readonly RecoilSpring _recoil = new RecoilSpring();
        /// <summary>The free hand's pose of the gun (its gun body, as the gun hand's would be), this frame.</summary>
        private RigidPose _gunOff;

        /// <summary>
        /// Where the weapon's root would be for its second pistol to lie in the free hand, this frame (null when the free hand does not hold
        /// it): told to the other players as the free hand's gun (NetAvatar), who draw a copy of the weapon there with its other pistol hidden.
        /// </summary>
        internal RigidPose? OffRootPose { get; private set; }

        private AkimboPair(WeaponSystem sys, HeldWeapon held, int a, int b, Transform rootB, Vector3 shift)
        {
            _sys = sys;
            _held = held;
            Weapon = held.Weapon;
            Rig = held.Rig;
            MuzzleA = a;
            MuzzleB = b;
            _rootB = rootB;
            _shift = shift;
            AmmoState state = held.Ammo;
            // (Its own rounds made last, once everything else is: a pair that failed to be made left the gun with half its rounds in a
            // pistol that never fired; akimbo review.)
            Ammo = state.Partner ?? new AkimboAmmo(Mathf.Max(1, Weapon.configuration.ammo) / 2);
            RigidPose gunInv = RigidPose.Of(Rig.GunBody).Inverse();
            Bounds boundsB = BoundsOf(rootB);
            Add(rootB, gunInv);
            // (Its muzzle kept beside it, not in it: moved with it, or its shots left from where it hung beside the first; 2026-12-05.)
            Transform muzzleB = Weapon.configuration.muzzles != null && b < Weapon.configuration.muzzles.Length ? Weapon.configuration.muzzles[b] : null;
            if (muzzleB != null && !muzzleB.IsChildOf(rootB))
            {
                Add(muzzleB, gunInv);
            }
            // (The rig keeps its parked spares at no size: measured so, the Berettas' second magazine was no piece of the second pistol, and
            // never found or drawn. Measured at their own size, put back after; gun pass 2.)
            var shrunk = new List<KeyValuePair<Transform, Vector3>>();
            for (int i = 0; i < Rig.SpareParts.Length; i++)
            {
                Transform t = Rig.SpareParts[i];
                if (t != null && t.localScale.sqrMagnitude < 1e-6f && Rig.SpareScales[i].sqrMagnitude > 1e-6f)
                {
                    shrunk.Add(new KeyValuePair<Transform, Vector3>(t, t.localScale));
                    t.localScale = Rig.SpareScales[i];
                }
            }
            try
            {
                // Pieces of it elsewhere in the model (the akimbo Berettas' second magazine hangs off the root, taken for a parked spare).
                for (int i = 0; i < Rig.SpareParts.Length; i++)
                {
                    Transform t = Rig.SpareParts[i];
                    if (t == null || t.IsChildOf(rootB) || rootB.IsChildOf(t))
                    {
                        continue;
                    }
                    Bounds own = BoundsOf(t);
                    Bounds grown = boundsB;
                    grown.Expand(0.06f);
                    if (own.size.sqrMagnitude > 1e-8f && grown.Contains(own.center))
                    {
                        Add(t, gunInv);
                        _unhide.Add(t);
                        _unhideScale.Add(Rig.SpareScales[i]);
                    }
                }
                // Its magazine: the piece of it nearest the first pistol's magazine once moved onto it (within 3 cm).
                if (Rig.Magazine != null)
                {
                    Vector3 magA = gunInv.TransformPoint(BoundsOf(Rig.Magazine).center);
                    float best = 0.03f;
                    // (The one found before, first: a magazine out at the last release rests hidden at no size, and the size match below never
                    // found it again, so it was never shown in that pistol; wave 49.)
                    foreach (Transform piece in _partsB)
                    {
                        foreach (Renderer r in piece.GetComponentsInChildren<Renderer>(true))
                        {
                            if (_magB == null && ShownMagScale.ContainsKey(r.transform))
                            {
                                _magB = r.transform;
                                best = 0f;
                            }
                        }
                    }
                    foreach (Transform piece in _partsB)
                    {
                        foreach (Renderer r in piece.GetComponentsInChildren<Renderer>(true))
                        {
                            Vector3 c = gunInv.TransformPoint(r.bounds.center) + _shift;
                            float dist = Vector3.Distance(c, magA);
                            Vector3 sizeA = BoundsOf(Rig.Magazine).size, sizeB = r.bounds.size;
                            if (dist < best && Mathf.Abs(sizeA.magnitude - sizeB.magnitude) < sizeA.magnitude * 0.35f)
                            {
                                best = dist;
                                _magB = r.transform;
                            }
                        }
                    }
                    // (Its shown scale, not the hidden one a magazine out at the last release rests at; wave 45.)
                    // (Shown: above the hidden 1e-4 an axis, whatever the model's own size or mirroring; review 1.20.10.)
                    if (_magB != null && Mathf.Abs(_magB.localScale.x) > 2e-4f)
                    {
                        if (ShownMagScale.Count > 64)
                        {
                            ShownMagScale.Clear(); // (models of a past match: a fresh start costs one remembered scale each)
                        }
                        ShownMagScale[_magB] = _magB.localScale;
                    }
                    // (Never seen shown: the first pistol's own, a copy of the same pistol, before a plain one; wave 49.)
                    _magBScale = _magB != null && ShownMagScale.TryGetValue(_magB, out Vector3 shown) ? shown
                        : Mathf.Abs(Rig.Magazine.localScale.x) > 2e-4f ? Rig.Magazine.localScale : Vector3.one;
                }
                // Its slide: as its magazine, the piece of it nearest the first pistol's slide once moved onto it.
                if (Rig.Slide != null && Rig.Slide.GetComponentInChildren<Renderer>(true) != null)
                {
                    Bounds slideA = BoundsOf(Rig.Slide);
                    Vector3 atA = gunInv.TransformPoint(slideA.center);
                    float best = 0.02f;
                    foreach (Transform piece in _partsB)
                    {
                        foreach (Renderer r in piece.GetComponentsInChildren<Renderer>(true))
                        {
                            float dist = Vector3.Distance(gunInv.TransformPoint(r.bounds.center) + _shift, atA);
                            if (dist < best && r.transform != rootB && Mathf.Abs(r.bounds.size.magnitude - slideA.size.magnitude) < slideA.size.magnitude * 0.3f)
                            {
                                best = dist;
                                _slideB = r.transform;
                            }
                        }
                    }
                    _slideBRest = _slideB != null ? _slideB.localPosition : Vector3.zero;
                }
            }
            finally
            {
                foreach (KeyValuePair<Transform, Vector3> s in shrunk)
                {
                    if (s.Key != null)
                    {
                        s.Key.localScale = s.Value;
                    }
                }
            }
            _gripHand = ModHand.Find(Weapon.transform, Rig.Data.ArmRight);
            if (state.Partner == null)
            {
                state.TakePartner(Ammo); // (half of the first's rounds to the second, or the second's own kept from a put-down; wave 45)
            }
            Log.InfoOnce("akimbo:" + Rig.Data.Key, $"{Rig.Data.Key}: akimbo: the second pistol '{rootB.name}' (muzzle {b}) goes to the free hand, {(Rig.ToWorld(Vector3.zero) - rootB.position).magnitude * 100f:0} cm from the gun body; "
                                                + $"{_partsB.Count} part(s), its magazine {(_magB != null ? "'" + _magB.name + "'" : "not found")}; {Ammo.Capacity} + {state.Capacity} rounds.");
        }

        private void Add(Transform t, RigidPose gunInv)
        {
            _partsB.Add(t);
            _restInGun.Add(gunInv.Multiply(RigidPose.Of(t)));
            _restLocalPos.Add(t.localPosition);
            _restLocalRot.Add(t.localRotation);
        }

        private static Bounds BoundsOf(Transform t)
        {
            bool any = false;
            var b = new Bounds(t.position, Vector3.zero);
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer)
                {
                    continue;
                }
                if (!any)
                {
                    b = r.bounds;
                    any = true;
                }
                else
                {
                    b.Encapsulate(r.bounds);
                }
            }
            return b;
        }

        /// <summary>
        /// The pair of an akimbo weapon: two muzzles fired by turns, each in its own copy of one pistol (the same size within a third),
        /// 10 cm or more apart; the first is the one with the grip. Null for any other weapon.
        /// </summary>
        internal static AkimboPair TryMake(WeaponSystem sys, HeldWeapon held)
        {
            Weapon w = held != null ? held.Weapon : null;
            WeaponRig rig = held != null ? held.Rig : null;
            if (w == null || rig == null || rig.GunBody == null || held.Ammo == null || w.configuration == null || w is ThrowableWeapon || w is MeleeWeapon)
            {
                return null;
            }
            // (Each refusal of a weapon that looks like a pair is said once: the user's akimbo Berettas and P220s were never split, and
            // nothing said why; 2026-12-05.)
            bool looksPaired = w.configuration.muzzles != null && w.configuration.muzzles.Length >= 2 || PairName.IsMatch(w.name ?? "") || PairName.IsMatch(rig.Data.Key ?? "");
            string key = rig.Data.Key;
            if (!held.Ammo.Participates || w.configuration.fireFromAllMuzzles || w.configuration.muzzles == null || w.configuration.muzzles.Length != 2
                || held.Ammo.Shared || rig.Data.Action != ActionType.SelfLoading)
            {
                if (looksPaired)
                {
                    Refused(key, $"muzzles {(w.configuration.muzzles != null ? w.configuration.muzzles.Length : 0)}, fires from all {w.configuration.fireFromAllMuzzles}, "
                                 + $"counted {held.Ammo.Participates}, a fire mode's shared magazine {held.Ammo.Shared}, action {rig.Data.Action}");
                }
                return null;
            }
            Transform m0 = w.configuration.muzzles[0], m1 = w.configuration.muzzles[1];
            if (m0 == null || m1 == null || m0 == m1)
            {
                if (looksPaired)
                {
                    Refused(key, "the two muzzles are one, or missing");
                }
                return null;
            }
            Transform r0 = TopOf(m0, m1), r1 = TopOf(m1, m0);
            // A muzzle kept beside its pistol, not in it (an empty under the weapon's root): its "pistol" was the muzzle itself, drawing
            // nothing, and the pair was refused. The drawn part beside it then, nearest the muzzle and not the other's (2026-12-05).
            if (r0 != null && r1 != null && r0 != r1 && (Drawn(r0) == null || Drawn(r1) == null))
            {
                Transform p0 = Drawn(r0) == null ? NearestDrawnChild(r0.parent, m0.position, r1) : r0;
                Transform p1 = Drawn(r1) == null ? NearestDrawnChild(r1.parent, m1.position, p0) : r1;
                if (p0 != null && p1 != null && p0 != p1)
                {
                    r0 = p0;
                    r1 = p1;
                }
            }
            if (r0 == null || r1 == null || r0 == r1)
            {
                if (looksPaired)
                {
                    Refused(key, $"no pistol of its own above each muzzle ('{m0.name}', '{m1.name}')");
                }
                return null;
            }
            Bounds b0 = BoundsOf(r0), b1 = BoundsOf(r1);
            if (b0.size.sqrMagnitude < 1e-6f || b1.size.sqrMagnitude < 1e-6f || Vector3.Distance(b0.center, b1.center) < 0.1f)
            {
                if (looksPaired)
                {
                    Refused(key, $"'{r0.name}' and '{r1.name}': {(b0.size.sqrMagnitude < 1e-6f || b1.size.sqrMagnitude < 1e-6f ? "one draws nothing" : $"{Vector3.Distance(b0.center, b1.center) * 100f:0} cm apart (10 wanted)")}");
                }
                return null;
            }
            // Two copies of one pistol: the same size overall within a third (a rifle with an under-barrel launcher is not, nor a double
            // barrel, 10 cm apart at most). Not axis by axis: the P220 akimbos' left pistol carries a magazine piece the right one has not,
            // 5.5 cm across, and the pair was refused (and the boxes are the world's, turned with the gun as it is drawn; 2026-12-05).
            float size0 = b0.size.magnitude, size1 = b1.size.magnitude;
            if (!TwoCopies(b0.size, b1.size))
            {
                if (looksPaired)
                {
                    Refused(key, $"'{r0.name}' {size0 * 100f:0} cm and '{r1.name}' {size1 * 100f:0} cm across: not two copies of one pistol");
                }
                return null;
            }
            Vector3 grip = rig.ToWorld(rig.Data.GripPoint);
            bool firstHasGrip = b0.SqrDistance(grip) <= b1.SqrDistance(grip);
            int a = firstHasGrip ? 0 : 1, b = 1 - a;
            Transform rootB = firstHasGrip ? r1 : r0;
            if (rootB == rig.GunBody || rig.GunBody.IsChildOf(rootB))
            {
                if (looksPaired)
                {
                    Refused(key, $"the gun body '{rig.GunBody.name}' is in the free hand's pistol '{rootB.name}'");
                }
                return null; // (the gun body inside the free hand's pistol: moving it would take the other along)
            }
            RigidPose gunInv = RigidPose.Of(rig.GunBody).Inverse();
            Vector3 shift = gunInv.TransformPoint((firstHasGrip ? b0 : b1).center) - gunInv.TransformPoint((firstHasGrip ? b1 : b0).center);
            Vector3 across = Vector3.Cross(rig.Data.Up, rig.Data.AimAxis);
            if (across.sqrMagnitude < 1e-6f || Mathf.Abs(Vector3.Dot(shift.normalized, across.normalized)) < 0.7f)
            {
                if (looksPaired)
                {
                    Refused(key, $"the two are not side by side across the gun (shift {shift * 100f} cm)");
                }
                return null; // (the two side by side across the gun, as a pair is held: not two parts one behind or over the other; review)
            }
            try
            {
                return new AkimboPair(sys, held, a, b, rootB, shift);
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("akimbo:" + rig.Data.Key, e);
                return null;
            }
        }

        /// <summary>
        /// The shown scale of each second pistol's magazine part, kept from when it was seen shown: a magazine out at a release rests at the
        /// hidden scale, and the next draw read that one and never showed a magazine in that pistol again (wave 45).
        /// </summary>
        private static readonly Dictionary<Transform, Vector3> ShownMagScale = new Dictionary<Transform, Vector3>();

        /// <summary>
        /// Named as a pair of pistols with two muzzles fired one at a time: split by <see cref="TryMake"/> in the gun hand, so never taken
        /// as one second weapon in the free hand (wave 45).
        /// </summary>
        internal static bool LooksLikePair(Weapon w)
        {
            if (w == null || w.configuration == null || w.configuration.fireFromAllMuzzles || w.configuration.muzzles == null || w.configuration.muzzles.Length != 2)
            {
                return false;
            }
            // (Its name read once a weapon: read every frame a two-muzzle gun was in the free hand, a string each time; wave 56.)
            if (!PairByName.TryGetValue(w, out bool pair))
            {
                if (PairByName.Count > 64)
                {
                    PairByName.Clear();
                }
                pair = PistolPairName.IsMatch(w.name ?? ""); // (not "double": a double-barrelled gun has two muzzles too)
                PairByName[w] = pair;
            }
            return pair;
        }

        private static readonly System.Collections.Generic.Dictionary<Weapon, bool> PairByName = new System.Collections.Generic.Dictionary<Weapon, bool>();

        private static readonly System.Text.RegularExpressions.Regex PistolPairName = new System.Text.RegularExpressions.Regex(@"akimbo|\bdual|双持", System.Text.RegularExpressions.RegexOptions.IgnoreCase); // (a word's start: not "individual"; wave 46)

        /// <summary>A weapon named as a pair of pistols.</summary>
        private static readonly System.Text.RegularExpressions.Regex PairName = new System.Text.RegularExpressions.Regex(@"akimbo|dual|double|双持", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>The first renderer under <paramref name="t"/> that draws something, or null.</summary>
        private static Renderer Drawn(Transform t)
        {
            foreach (Renderer r in t.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) && r.bounds.size.sqrMagnitude > 1e-6f)
                {
                    return r;
                }
            }
            return null;
        }

        /// <summary>The child of <paramref name="parent"/> that draws something, nearest <paramref name="point"/>, never <paramref name="not"/>.</summary>
        private static Transform NearestDrawnChild(Transform parent, Vector3 point, Transform not)
        {
            if (parent == null)
            {
                return null;
            }
            Transform best = null;
            float bestSq = 0.15f * 0.15f; // (beside it: a pistol's muzzle is at most a hand's width off its slide's box)
            foreach (Transform child in parent)
            {
                if (child == not || not != null && (not.IsChildOf(child) || child.IsChildOf(not)) || Drawn(child) == null)
                {
                    continue;
                }
                float d = BoundsOf(child).SqrDistance(point);
                if (d < bestSq)
                {
                    bestSq = d;
                    best = child;
                }
            }
            return best;
        }

        /// <summary>Two boxes of the same pistol: their overall sizes within a third (pure: the offline tests check it).</summary>
        internal static bool TwoCopies(Vector3 size0, Vector3 size1)
        {
            float a = size0.magnitude, b = size1.magnitude;
            return Mathf.Abs(a - b) <= Mathf.Max(a, b) * 0.35f + 0.01f;
        }

        private static void Refused(string key, string why) => Log.InfoOnce("akimbo-no:" + key, $"{key}: not split into two pistols ({why}).");

        /// <summary>The highest part above <paramref name="muzzle"/> that does not hold <paramref name="other"/> (its pistol).</summary>
        private static Transform TopOf(Transform muzzle, Transform other)
        {
            Transform t = muzzle;
            while (t.parent != null && !other.IsChildOf(t.parent))
            {
                t = t.parent;
            }
            return t.parent != null ? t : null;
        }

        /// <summary>The muzzle the next shot leaves from.</summary>
        public int NextMuzzle => NextIsB ? MuzzleB : MuzzleA;

        /// <summary>Whether <paramref name="w"/> is this pair's weapon in the hands now.</summary>
        internal static bool Governs(Weapon w) => Current != null && w != null && ReferenceEquals(Current.Weapon, w);

        /// <summary>
        /// Before the gun's own update: the free hand takes the second pistol or lets it go, the triggers say which pistol fires next, and
        /// each hand's magazine release and the pouch work its own pistol.
        /// </summary>
        public void Update()
        {
            if (_lastTapAt >= 0f && Time.unscaledTime >= _lastTapAt)
            {
                _lastTapAt = -1f; // (before the hands' check: it waited through a frame without them and came late; wave 54)
                _hand?.HapticTell(0.02f, 220f, 0.35f);
            }
            VRHand off = _sys.Rig.Off, dom = _sys.Rig.Dominant;
            if (off == null || dom == null)
            {
                return;
            }
            bool blocked = VRGameInput.GunInputBlocked;
            if (VRConfig.GripToHoldWeapon.Value)
            {
                GripOpenFor(off); // (the open time kept every frame: a grip closed in a pause or a menu left it stale, and the grace was skipped; review 1.20.9)
            }
            if (!InOffHand)
            {
                // Taken: by the grip near where it hangs beside the first pistol, or already closed (grip to hold) as it is drawn.
                if (off.Tracked && off.Role == HandRole.Free && off.Held == null && !blocked
                    && ((off.GrabPressed || off.GrabReaching || VRConfig.GripToHoldWeapon.Value && off.GrabHeld) && Vector3.Distance(off.PalmCentre, GripWorldParked) < 0.15f
                        || !_posed && (off.GrabHeld || !VRConfig.GripToHoldWeapon.Value)))
                {
                    // (A squeeze just before the hand arrived counts too, as every other pickup takes it: only the press frame did; gun pass 2.)
                    if (off.GrabPressed || off.GrabReaching)
                    {
                        VRInput.Consume(DigitalAction.Grab, off.Side);
                    }
                    Take(off);
                }
                _posed = true; // (only the first frame takes it without a reach)
                // Hanging beside the first, its magazine out: the free hand pushes one of this gun's magazines into its well by hand.
                // (Not while the game is paused or a menu is open: no magazine taken from a hand in the menu; akimbo scenario scout.)
                if (!blocked && !Ammo.MagInserted && off.Held is MagazineProp fresh && fresh.Go != null && fresh.Kind == PropKind.Magazine
                    && fresh.WeaponKey == Rig.Data.Key && fresh.DistanceTo(MagWellB) < 0.06f) // (measured on the magazine's shape, not its pivot, which some models keep far off it: the push never seated; reload 30)
                {
                    SeatBFrom(fresh);
                }
            }
            else if (_hand != off || off.Role != HandRole.Weapon || !off.Tracked && !off.HasPose
                     || !GameManager.IsPaused() && !GameContext.GameMenuOpen && (VRConfig.GripToHoldWeapon.Value ? GripOpenFor(off) >= 0.12f : off.GrabPressed))
            {
                if (!VRConfig.GripToHoldWeapon.Value && off.GrabPressed)
                {
                    VRInput.Consume(DigitalAction.Grab, off.Side);
                }
                if (off.Tracked)
                {
                    _held.Sounds?.Play(MechSound.Holster, off.Palm.position, 0.5f); // (let go as it was taken: felt and heard; idea scout)
                    off.Haptic(0.04f, 100f, 0.5f);
                }
                LetGo();
            }

            bool domHeld = !blocked && VRInput.GetHeld(DigitalAction.Fire, dom.Side);
            bool offHeld = InOffHand && !blocked && (VRInput.GetHeld(DigitalAction.Use, off.Side) || VRInput.GetHeld(DigitalAction.Fire, off.Side));
            bool domNew = domHeld && !_domWas, offNew = offHeld && !_offWas;
            _domWas = domHeld;
            _offWas = offHeld;
            AmmoState a = _held.Ammo;
            bool aCan = a == null || a.CanFire, bCan = Ammo.CanFire;
            if (domHeld && offHeld)
            {
                // Both: a semi-automatic fires the one just squeezed; an automatic by turns, past an empty one.
                bool b = Weapon.configuration.auto ? !_lastShotB : offNew || !domNew && NextIsB;
                if (Weapon.configuration.auto && (b && !bCan && aCan || !b && !aCan && bCan)) // (a semi-automatic's empty one clicks; review)
                {
                    b = !b;
                }
                NextIsB = b;
                if (!Weapon.configuration.auto && (domNew || offNew) && (domNew != offNew))
                {
                    // A trigger squeezed while the other is held: the game's fire key is held already and a semi-automatic would not fire
                    // again. It is let go for this frame and pressed again with the next.
                    VRGameInput.SuppressFire = true;
                }
            }
            else if (offHeld)
            {
                NextIsB = true;
            }
            else if (domHeld)
            {
                NextIsB = false;
            }
            if (InOffHand)
            {
                VRGameInput.SupportTriggerOwned = true; // (its trigger fires the pistol, not the game's Use)
                if (offHeld)
                {
                    VRGameInput.SupportFire = true; // the game's fire key, its muzzle chosen at the shot
                }
                // Its magazine release: the free hand's face button (the controllers bind the magazine release on the gun hand only; on the
                // free hand it is the button that is the gun hand's release when the hands swap, the squad map's, not that while it holds this).
                VRGameInput.MapButtonOwned = true;
                bool release = VRInput.GetPressed(DigitalAction.MagRelease, off.Side) || VRInput.GetPressed(DigitalAction.Map, off.Side);
                // (Only with manual reloading: with the assisted one the free hand's release emptied the second pistol, and the game's
                // reload never fills one with its magazine out; reload 30.)
                if (!blocked && release && VRConfig.ReloadNow == ReloadMode.Manual)
                {
                    VRInput.Consume(DigitalAction.MagRelease, off.Side);
                    VRInput.Consume(DigitalAction.Map, off.Side);
                    EjectB();
                    _wellLeftPouch = false;
                }
                bool atPouch = _sys.Zones.InPouch(MagWellB);
                if (!blocked && !Ammo.MagInserted && atPouch && _wellLeftPouch) // (not while paused: no magazine from the reserve in a menu; akimbo scenario scout)
                {
                    SeatB();
                }
                // (Kept while a menu or pause stops the seat: cleared then, the well had to leave the pouch again after it; wave 45.)
                _wellLeftPouch = !atPouch || (blocked || Ammo.MagInserted) && _wellLeftPouch;
                // The first pistol's well at the pouch too: the free hand cannot bring it a magazine.
                if (!blocked && _held.Reload != null) // (the gun hand's pistol at the pouch: not while paused; akimbo scenario scout)
                {
                    _held.Reload.AkimboSeatFromPouch(dom);
                }
            }
        }

        /// <summary>
        /// How long (s) the free hand's grip has been open: the second pistol is let go after 0.12 s of it, as the gun hand's gun is
        /// (WeaponSystem's grip-to-hold grace): a grip loosened for a frame dropped it (wave 29).
        /// </summary>
        private float GripOpenFor(VRHand off)
        {
            if (off.GrabHeld)
            {
                _gripOpenAt = -1f;
                return 0f;
            }
            if (_gripOpenAt < 0f)
            {
                _gripOpenAt = Time.unscaledTime;
            }
            return Time.unscaledTime - _gripOpenAt;
        }

        private float _gripOpenAt = -1f;

        /// <summary>The second pistol's well was away from the pouch since its magazine came out (dropped there, it seated at once; review).</summary>
        private bool _wellLeftPouch;

        private Vector3 GripWorldParked => Rig.ToWorld(Rig.Data.GripPoint - _shift);

        /// <summary>The second pistol's magazine well, where it is drawn now.</summary>
        private Vector3 MagWellB => InOffHand ? _gunOff.TransformPoint(Rig.Data.MagSeat.position) : Rig.ToWorld(Rig.Data.MagSeat.position - _shift);

        private void Take(VRHand off)
        {
            InOffHand = true;
            _hand = off;
            off.Role = HandRole.Weapon;
            if (off.Model != null)
            {
                // Its grip pose, as the free hand's second weapon gets: unset, the hand closed in the rifle grip, the thumb over the slide.
                off.Model.WeaponIsPistol = Rig.Data.IsPistol || Rig.Data.Handgun;
                off.Model.WeaponClass = HeldWeapon.ClassOf(Rig, Weapon);
                off.Model.WeaponGripCurls = Rig.Data.GripCurls;
                off.Model.WeaponGripThumbBase = Rig.Data.GripThumbBase;
                off.Model.WeaponGripThumbCurl = Rig.Data.GripThumbCurl;
            }
            off.Haptic(0.05f, 100f, 0.6f);
            _held.Sounds?.Play(MechSound.Holster, off.Palm.position, 0.6f);
        }

        /// <summary>The free hand lets the second pistol go: back beside the first, as the model has it.</summary>
        public void LetGo()
        {
            if (!InOffHand)
            {
                return;
            }
            InOffHand = false;
            OffRootPose = null;
            NextIsB = false; // (the gun hand's pistol from now: its dry click was taken for the other's; review)
            if (_hand != null)
            {
                if (_hand.Role == HandRole.Weapon && _hand != _sys.Rig.Dominant)
                {
                    _hand.Role = HandRole.Free;
                }
                if (_hand.Model != null)
                {
                    _hand.Model.SnapPose = null;
                    if (_hand.Role == HandRole.Free)
                    {
                        _hand.Model.WeaponIsPistol = false;
                        _hand.Model.WeaponClass = WeaponClass.None;
                        _hand.Model.WeaponGripCurls = null;
                        _hand.Model.WeaponGripThumbBase = -1f;
                        _hand.Model.WeaponGripThumbCurl = -1f;
                    }
                }
            }
            _hand = null;
            // (The kick of the last shot is not carried into the next take: frozen while let go, it snapped the pistol at the grip; wave 56)
            _recoil.Clear();
            Restore();
        }

        private void Restore()
        {
            for (int i = 0; i < _partsB.Count; i++)
            {
                if (_partsB[i] != null)
                {
                    _partsB[i].localPosition = _restLocalPos[i];
                    _partsB[i].localRotation = _restLocalRot[i];
                }
            }
            if (_magB != null)
            {
                // (Its magazine out stays hidden at rest too: BeforeRender stops hiding it once the pair is released; akimbo scenario scout)
                _magB.localScale = Ammo.MagInserted ? _magBScale : Vector3.one * 1e-4f;
            }
            if (_slideB != null && _slideBHeld)
            {
                _slideB.localPosition = _slideBRest;
                _slideBHeld = false;
            }
        }

        /// <summary>The gun is put away or dropped: everything as the model had it.</summary>
        public void Release()
        {
            LetGo();
            Restore();
            if (ReferenceEquals(Current, this))
            {
                Current = null;
            }
        }

        /// <summary>After the gun is drawn this frame: the second pistol in the free hand, its magazine shown or not.</summary>
        public void BeforeRender()
        {
            if (Weapon == null || Rig.GunBody == null)
            {
                return;
            }
            // Its magazine shown with it in the pistol: the rig hides its parked spares every frame, and this one is no spare.
            if (InOffHand)
            {
                for (int i = 0; i < _unhide.Count; i++)
                {
                    if (_unhide[i] != null)
                    {
                        _unhide[i].localScale = _unhideScale[i];
                    }
                }
            }
            if (_magB != null)
            {
                _magB.localScale = Ammo.MagInserted ? _magBScale : Vector3.one * 1e-4f;
            }
            // Its slide held back on empty (the game draws the empty pose only with both pistols empty). Written only while held back, so its
            // shot animation is the game's; put home once when it goes.
            if (_slideB != null && _slideB.parent != null)
            {
                if (Ammo.SlideLocked)
                {
                    Vector3 travel = InOffHand ? _gunOff.TransformDirection(Rig.Data.SlideTravel) : Rig.DirToWorld(Rig.Data.SlideTravel); // (along the pistol where it is)
                    Vector3 back = _slideB.parent.InverseTransformVector(travel);
                    _slideB.localPosition = _slideBRest + back;
                    _slideBHeld = true;
                }
                else if (_slideBHeld)
                {
                    _slideB.localPosition = _slideBRest;
                    _slideBHeld = false;
                }
            }
            if (!InOffHand || _hand == null || !_hand.HasPose)
            {
                return;
            }
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            _recoil.Step(RecoilSpring.Stiffness(false, false, false, false) * HeldWeapon.ReturnOf(Rig.Data, WeaponClass.Pistol), VRConfig.SlowedHands ? dt * Time.timeScale : dt);

            // As the free hand's second weapon is held (SecondWeapon.BeforeRender): the grip in the hand's hold frame, the gun body from it.
            WeaponRigData d = Rig.Data;
            RigidPose hand = HeldWeapon.HoldFrame(_hand, d);
            Quaternion gripInGun = d.HasGripRotation ? d.GripRotation : Quaternion.LookRotation(d.AimAxis, d.Up);
            Quaternion aimFrame = hand.rotation * _recoil.Turn(out Vector2 _);
            Quaternion gunRot = aimFrame * RigidPose.Conjugate(gripInGun);
            Vector3 gripWorld = hand.position + aimFrame * _recoil.Push;
            _gunOff = new RigidPose(gripWorld - gunRot * d.GripPoint, gunRot);
            // Each part where the first pistol's would be in this hand: its place moved onto the first's (the two lie side by side).
            var onFirst = new RigidPose(_shift, Quaternion.identity);
            RigidPose placed = _gunOff.Multiply(onFirst);
            OffRootPose = placed.Multiply(RigidPose.Of(Rig.GunBody).Inverse().Multiply(RigidPose.Of(Weapon.transform)));
            for (int i = 0; i < _partsB.Count; i++)
            {
                if (_partsB[i] != null)
                {
                    placed.Multiply(_restInGun[i]).ApplyTo(_partsB[i]);
                }
            }
            if (_hand.Model != null)
            {
                _hand.Model.FollowOffset = aimFrame * _recoil.Push;
                _hand.Model.FollowFrame = Time.frameCount;
                // On the weapon's own grip pose, moved from the first pistol in the gun hand to this one, mirrored for a left hand.
                RigidPose gunDom = RigidPose.Of(Rig.GunBody);
                if (_gripHand != null && _gripHand.TryPose(Weapon.transform, out RigidPose grip)
                    && (grip.position - Rig.ToWorld(d.GripPoint)).sqrMagnitude < 0.06f * 0.06f)
                {
                    RigidPose onB = _gunOff.Multiply(gunDom.Inverse().Multiply(grip));
                    _hand.Model.SnapPose = _hand.IsLeft ? Mirror(onB) : onB;
                }
                else
                {
                    _hand.Model.SnapPose = null;
                }
            }
        }

        /// <summary>A pose mirrored across the free hand's gun's upright plane through its bore (as HeldWeapon.MirrorAcrossGun).</summary>
        private RigidPose Mirror(RigidPose p)
        {
            WeaponRigData d = Rig.Data;
            Vector3 right = _gunOff.TransformDirection(OpenVRMath.SafeLookRotation(d.AimAxis, d.Up) * Vector3.right);
            Vector3 centre = _gunOff.TransformPoint(d.MuzzlePoint);
            Vector3 position = p.position - 2f * Vector3.Dot(p.position - centre, right) * right;
            Vector3 forward = Vector3.Reflect(p.rotation * Vector3.forward, right);
            Vector3 up = Vector3.Reflect(p.rotation * Vector3.up, right);
            return new RigidPose(position, OpenVRMath.SafeLookRotation(forward, up));
        }

        /// <summary>From the first pistol in the gun hand to the second where it is drawn: for its cases and its dropped magazine.</summary>
        private RigidPose FirstToSecond => InOffHand
            ? _gunOff.Multiply(RigidPose.Of(Rig.GunBody).Inverse())
            : RigidPose.Of(Rig.GunBody).Multiply(new RigidPose(-_shift, Quaternion.identity)).Multiply(RigidPose.Of(Rig.GunBody).Inverse());

        /// <summary>A shot left from the second pistol: its round, its case, its kick.</summary>
        public void OnShotB()
        {
            _lastShotB = true;
            Ammo.OnShot(Rig.Data.LockOnEmpty);
            // (The gun's own kick at the player's strength, as the first pistol's: it was the same for a .32 and a Desert Eagle, and stayed with recoil off.)
            Weapon.Configuration c = Weapon.configuration;
            float kick = HeldWeapon.ShotKick(c, Rig.Data, WeaponClass.Pistol, out float climbShare);
            HeldWeapon.Handling(Rig.Data, Weapon, out float oneHand, out _, out _);
            float strength = VRConfig.RecoilStrength.Value * oneHand * Mathf.Sqrt(HeldWeapon.ReturnOf(Rig.Data, WeaponClass.Pistol));
            if (InOffHand) // (lying with the first pistol its springs stand still: the shots would come out at the next grip)
            {
                _recoil.Shot(kick, climbShare, HeldWeapon.MuzzleWeight(c, Rig.Data), strength, Mathf.Clamp(c.randomKick, 0f, 5f), 1f);
            }
            // (Its own last-rounds tell, and the one barrel warmed: the free hand's shots had neither; wave 53.)
            HeldWeapon.LastRounds(Ammo.Loaded, Ammo.Capacity + 1, out float tell, out bool lastTap);
            _sys.Held?.WarmBarrel();
            if (_hand != null)
            {
                _hand.Haptic(0.03f, 160f, Mathf.Max(0.35f, 0.75f * tell));
                _lastTapAt = lastTap ? Time.unscaledTime + 0.07f : -1f;
            }
            Casings.EjectFrom(Weapon, Rig, _hand, FirstToSecond);
            Net.NetAvatar.OnSecondShot(); // (the others hear it at his free hand, as a second weapon's)
        }

        /// <summary>A shot left from the first pistol.</summary>
        public void OnShotA() => _lastShotB = false;

        private void EjectB()
        {
            if (!Ammo.MagInserted)
            {
                return;
            }
            int rounds = Ammo.MagRounds;
            int pouch = Ammo.PouchLeft; // (its rounds of no one's go out as such: to the reserve they made ammo of nothing; wave 41)
            Ammo.MagInserted = false;
            Ammo.MagRounds = 0;
            Ammo.PouchAtSeat = 0;
            _held.Ammo.Sync();
            Vector3 at = MagWellB;
            _held.Sounds?.Play(MechSound.MagOut, at);
            _hand?.Haptic(0.05f, 90f, 0.6f);
            // (No reload part at all: the drop is not made, so the rounds go back as a failed drop's do; wave 56)
            if (_held.Reload == null || !_held.Reload.AkimboDropMagazine(rounds, FirstToSecond, pouch))
            {
                // No magazine of its own to drop (a pistol with none drawn): its rounds back to the reserve, as a dropped one's (not the pouch's).
                if (VRConfig.ReturnRoundsOnMagDrop.Value)
                {
                    _held.Ammo.ReturnSpare(rounds - pouch);
                }
            }
        }

        /// <summary>The magazine in the free hand pushed into the second pistol's well where it hangs: its rounds in, it is gone from the hand.</summary>
        private void SeatBFrom(MagazineProp prop)
        {
            AmmoState a = _held.Ammo;
            // (The chambered round counts in the room without chamber plus one, as AmmoState.InsertMagazine has it; reload 30.)
            int room = Mathf.Max(0, Ammo.Capacity - (!VRConfig.ChamberPlusOne.Value && Ammo.Chambered ? 1 : 0));
            int rounds = Mathf.Min(prop.Rounds, room);
            // (The pouch's rounds were pressed in last: the ones over the room are theirs first, and go to no reserve; wave 41.)
            int pouchOver = Mathf.Min(prop.PouchRounds, prop.Rounds - rounds);
            a.ReturnSpare(prop.Rounds - rounds - pouchOver); // (more than one pistol's magazine holds: the rest to the reserve)
            Ammo.PouchAtSeat = Mathf.Min(prop.PouchRounds - pouchOver, rounds);
            Ammo.RoundsAtSeat = rounds;
            prop.Rounds = 0;
            prop.PouchRounds = 0;
            Ammo.MagInserted = true;
            Ammo.MagRounds = rounds;
            bool slam = (Ammo.SlideLocked || !Ammo.Chambered) && Ammo.MagRounds > 0 && !Ammo.Chambered;
            if (slam)
            {
                Ammo.SlideLocked = false; // (seated with a push, as a slam: the slide goes home and chambers)
                Ammo.MagRounds--;
                Ammo.Chambered = true;
            }
            a.Sync();
            Vector3 at = MagWellB;
            _held.Sounds?.Play(MechSound.MagIn, at);
            if (slam)
            {
                // The slide going home on the push is heard, as SeatB's slam is; once per seat. (Tasks 431)
                _held.Sounds?.Play(MechSound.SlideForward, at);
            }
            prop.Destroy();
            _sys.Rig.Off?.Haptic(0.05f, 110f, 0.8f);
            Log.InfoOnce("akimbo-hand:" + Rig.Data.Key, $"{Rig.Data.Key}: akimbo: a magazine of {rounds} pushed into the second pistol by hand.");
        }

        private void SeatB()
        {
            AmmoState a = _held.Ammo;
            // (The chambered round counts in the room without chamber plus one, as AmmoState.InsertMagazine has it; reload 30.)
            int room = Mathf.Max(0, Ammo.Capacity - (!VRConfig.ChamberPlusOne.Value && Ammo.Chambered ? 1 : 0));
            int rounds = a.InfiniteSpare ? room : Mathf.Min(room, a.SpareAmmo);
            if (rounds <= 0)
            {
                // (No reserve to seat: a dull tick and a short buzz so the push at the pouch is felt, not silent. Edge-triggered: once per entry into the pouch. (Tasks 431))
                _held.Sounds?.Play(MechSound.DryFire, MagWellB, 0.4f);
                _hand?.Haptic(0.04f, 120f, 0.4f);
                if (!a.InfiniteSpare && a.SpareAmmo <= 0)
                {
                    _sys.FlashMessage("NO AMMO"); // (the tick alone said nothing of why: the pistol looked broken; wave 45)
                }
                return;
            }
            a.TakeSpare(rounds);
            Ammo.MagInserted = true;
            Ammo.MagRounds = rounds;
            bool home = Ammo.SlideLocked || !Ammo.Chambered;
            if (home)
            {
                // Held back or empty, it goes home on the new magazine and chambers its first round (one hand: the slam drops the slide).
                Ammo.SlideLocked = false;
                if (!Ammo.Chambered && Ammo.MagRounds > 0)
                {
                    Ammo.MagRounds--;
                    Ammo.Chambered = true;
                }
            }
            a.Sync();
            Vector3 at = MagWellB;
            _held.Sounds?.Play(MechSound.MagIn, at);
            if (home)
            {
                _held.Sounds?.Play(MechSound.SlideForward, at);
            }
            _hand?.Haptic(0.06f, 100f, 0.9f);
            Log.InfoOnce("akimbo-seat:" + Rig.Data.Key, $"{Rig.Data.Key}: akimbo: the free hand's pistol took a magazine of {rounds} at the pouch.");
        }
    }
}
