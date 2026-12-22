using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// Body-relative interaction points derived from the head pose and calibrated height: holsters (by what each weapon is
    /// rather than which loadout slot it came in), the magazine pouch, the night-vision touch point beside the head and the
    /// look-at-your-wrist gesture. Two layouts (<see cref="HolsterLayout"/>): the Boneworks one (long guns behind the
    /// shoulders, pistols under the arms, gear at the small of the back and on the belt, the pouch on the side of the hip)
    /// and the mod's earlier one (pistols on the hips, gear on the chest, the pouch at the front of the belt).
    /// The torso yaw lags the head so glancing sideways doesn't swing the holsters away.
    /// </summary>
    public sealed class BodyZones
    {
        private readonly VRRig _rig;
        /// <summary>
        /// The torso's yaw relative to the play space (the rig's root), not the world: a snap turn rotates the play space,
        /// the player's body with it, at once. Kept in the world, the torso caught up with the turned head at 25 degrees a
        /// second, so for a second after each 30-degree snap the holsters, the pouch and the stock's pocket hung 30 degrees
        /// off the body (a shoulder holster 9 cm away from where the hand reached), and through a smooth turn they trailed
        /// the full 35 degrees the neck is allowed (bug hunt, 2026-10-19).
        /// </summary>
        private float _torsoLocalYaw;
        private bool _hasYaw;
        private bool _wasFrozen, _catchingUp;

        public Vector3 Chest, OffHip, DomHip, BackShoulder, OffBackShoulder, OffChest, DomChest, Pouch, HeadSide, Belt;
        /// <summary>Boneworks layout: under each arm (pistols), the small of the back and the belt's front (gear).</summary>
        public Vector3 DomUnderarm, OffUnderarm, LowerBack, DomBeltFront, OffBeltFront;
        /// <summary>The shoulder pocket on the weapon-hand side, where a rifle's stock is set.</summary>
        public Vector3 DomShoulder;

        internal static bool StandardLayout => VRConfig.Holsters == null || VRConfig.Holsters.Value != HolsterLayout.Classic;
        public Vector3 TorsoForward, TorsoRight;

        public const float HolsterRadius = 0.2f;
        public const float PouchRadius = 0.17f;

        // ---- the pouch that learns the reach (invention, 2026-12-08) ---------------------------------------------------------------
        // A squeeze just outside the pouch, followed within a moment by one that takes from it, says where the hand meant to go. The
        // pouch moves part of the way there: as precise as a small zone, as forgiving as a big one, with no squeeze taken by mistake.

        /// <summary>How far past the pouch's rim a squeeze still counts as one meant for it (m).</summary>
        internal const float LearnReach = 0.12f;
        /// <summary>How long (s) after a squeeze just outside the take that confirms it may come.</summary>
        internal const float LearnWindow = 1.2f;
        /// <summary>The share of the way toward the missed squeeze the pouch moves at each confirmed miss.</summary>
        internal const float LearnRate = 0.3f;
        /// <summary>The most the pouch moves from where it starts (m).</summary>
        internal const float LearnMax = 0.08f;

        /// <summary>The learned shift, in the body's frame: outward on the free hand's side (mirrored with the gun hand), up, forward.</summary>
        private static Vector3 _learned;
        private static PouchLocation _learnedFor;
        private static bool _learnedStandard;

        /// <summary>The pouch place's name in the saved text, with its holster layout's letter (the two layouts put the pouch apart; wave 59).</summary>
        private static string PouchKey(PouchLocation at) => (StandardLayout ? "S." : "C.") + at;
        private static string _learnedRead;
        private Vector3 _missLocal;
        private float _missAt = -10f;

        /// <summary>
        /// One confirmed miss: the shift after it. <paramref name="missLocal"/> is the missed squeeze from the pouch's middle as it was
        /// (shift included). It moves toward the squeeze so that one there would sit at 80% of the radius, by <see cref="LearnRate"/> of
        /// that, never past <see cref="LearnMax"/> in all. A squeeze inside the pouch or far past it teaches nothing.
        /// </summary>
        internal static Vector3 LearnStep(Vector3 shift, Vector3 missLocal, float radius)
        {
            float d = missLocal.magnitude;
            if (!(d > radius) || d > radius + LearnReach)
            {
                return shift;
            }
            Vector3 toward = missLocal / d * (d - radius * 0.8f);
            return Vector3.ClampMagnitude(shift + toward * LearnRate, LearnMax);
        }

        /// <summary>The saved shift for this pouch place, read once each time the setting's text or the place changes.</summary>
        private static void ReadLearned()
        {
            string text = VRConfig.LearnedPouchReach != null ? VRConfig.LearnedPouchReach.Value ?? "" : "";
            PouchLocation at = VRConfig.Pouch != null ? VRConfig.Pouch.Value : PouchLocation.OffHandHip;
            if (ReferenceEquals(text, _learnedRead) && at == _learnedFor && _learnedStandard == StandardLayout)
            {
                return;
            }
            _learnedRead = text;
            _learnedFor = at;
            _learnedStandard = StandardLayout;
            _learned = ReadEntry(text, PouchKey(at));
        }

        /// <summary>
        /// One place's shift in the saved text ("OffHandHip:x,y,z;Chest:x,y,z": one entry a place, wave 50), kept within
        /// <see cref="LearnMax"/> (a hand-edited value); none, or one that does not read: zero.
        /// </summary>
        internal static Vector3 ReadEntry(string text, string place)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (string entry in (text ?? "").Split(';'))
            {
                string[] parts = entry.Split(':');
                if (parts.Length != 2 || parts[0].Trim() != place)
                {
                    continue;
                }
                string[] v = parts[1].Split(',');
                if (v.Length == 3 && float.TryParse(v[0], System.Globalization.NumberStyles.Float, inv, out float x)
                    && float.TryParse(v[1], System.Globalization.NumberStyles.Float, inv, out float y)
                    && float.TryParse(v[2], System.Globalization.NumberStyles.Float, inv, out float z))
                {
                    Vector3 shift = Vector3.ClampMagnitude(new Vector3(x, y, z), LearnMax);
                    return float.IsNaN(shift.x) || float.IsNaN(shift.y) || float.IsNaN(shift.z) ? Vector3.zero : shift;
                }
            }
            return Vector3.zero;
        }

        /// <summary>The saved text with this place's entry put in, the other places' kept as they are.</summary>
        internal static string WithEntry(string text, string place, Vector3 shift)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            string mine = place + ":" + shift.x.ToString("0.000", inv) + "," + shift.y.ToString("0.000", inv) + "," + shift.z.ToString("0.000", inv);
            var kept = new System.Text.StringBuilder(mine);
            foreach (string entry in (text ?? "").Split(';'))
            {
                string[] parts = entry.Split(':');
                if (parts.Length == 2 && parts[0].Trim().Length > 0 && parts[0].Trim() != place)
                {
                    kept.Append(';').Append(entry.Trim());
                }
            }
            return kept.ToString();
        }

        private Vector3 ToBody(Vector3 world, float gunSide) =>
            new Vector3(Vector3.Dot(world, TorsoRight) * -gunSide, Vector3.Dot(world, Vector3.up), Vector3.Dot(world, TorsoForward));

        private Vector3 FromBody(Vector3 local, float gunSide) => TorsoRight * (local.x * -gunSide) + Vector3.up * local.y + TorsoForward * local.z;

        /// <summary>
        /// A squeeze of the free, empty hand (the gun hand's drawn slot left out of the holster tie-break): kept if it is just outside
        /// the pouch and no holster is nearer, to be confirmed by a take (<see cref="NoteTake"/>).
        /// </summary>
        internal void NoteSqueeze(Vector3 palm, int skipSlot)
        {
            if (VRConfig.LearnPouchReach == null || !VRConfig.LearnPouchReach.Value || InPouch(palm))
            {
                return;
            }
            Vector3 rel = palm - Pouch;
            // (The distance first: the holster test walks every spot, and most squeezes are far from the pouch; wave 50.)
            if (rel.magnitude > PouchRadius + LearnReach || HolsterNearerThanPouch(palm, skipSlot))
            {
                return;
            }
            _missLocal = ToBody(rel, VRInput.GunHand == Hand.Left ? -1f : 1f);
            _missAt = Time.unscaledTime;
        }

        /// <summary>A take from the pouch: a squeeze just outside it a moment before was meant for it, and the pouch moves toward it.</summary>
        internal void NoteTake()
        {
            if (Time.unscaledTime - _missAt > LearnWindow || VRConfig.LearnPouchReach == null || !VRConfig.LearnPouchReach.Value
                || VRConfig.LearnedPouchReach == null)
            {
                return;
            }
            _missAt = -10f;
            _holsterMissSpot = -1; // (the squeeze was the pouch's: no holster learns from it; wave 55)
            ReadLearned();
            Vector3 before = _learned;
            _learned = LearnStep(_learned, _missLocal, PouchRadius);
            if ((_learned - before).sqrMagnitude < 1e-6f)
            {
                return;
            }
            string text = WithEntry(VRConfig.LearnedPouchReach.Value, PouchKey(_learnedFor), _learned);
            _learnedRead = text; // (read back as it is: not parsed again)
            VRConfig.LearnedPouchReach.Value = text;
            Log.Info($"The pouch learned your reach: now {_learned.x * 100f:0.0} cm out, {_learned.y * 100f:0.0} cm up, {_learned.z * 100f:0.0} cm forward of where it starts.");
        }

        // ---- holsters that learn the reach (invention, 2026-12-08, the pouch's way for every holster spot) ---------------------------
        // A squeeze just outside a holster that drew nothing, then a draw or a put-back at that same holster within a moment: the hand
        // showed where it goes, and that holster moves part of the way there (the copy drawn on the body with it). Per spot and layout.

        /// <summary>Each spot's learned shift, in the body's frame (outward on the configured side, up, forward).</summary>
        private static readonly Vector3[] _spotLearned = new Vector3[SpotCount];
        private static string _spotLearnedRead;
        private static bool _spotLearnedStandard;
        private int _holsterMissSpot = -1;
        private Vector3 _holsterMissLocal;
        private float _holsterMissAt = -10f;

        /// <summary>A spot's name in the saved text: its layout's first letter and the spot (the two layouts put them apart).</summary>
        private static string SpotKey(int spot) => (StandardLayout ? "S." : "C.") + (Spot)spot;

        private static float ConfiguredSide => VRConfig.LeftHanded ? -1f : 1f;

        private static bool HolstersLearn => VRConfig.LearnPouchReach != null && VRConfig.LearnPouchReach.Value && VRConfig.LearnedHolsterReach != null;

        /// <summary>The saved shifts, read again only when the text or the layout changes.</summary>
        private static void ReadSpotLearned()
        {
            string text = VRConfig.LearnedHolsterReach.Value ?? "";
            if (ReferenceEquals(text, _spotLearnedRead) && _spotLearnedStandard == StandardLayout)
            {
                return;
            }
            _spotLearnedRead = text;
            _spotLearnedStandard = StandardLayout;
            for (int i = 0; i < SpotCount; i++)
            {
                _spotLearned[i] = ReadEntry(text, SpotKey(i));
            }
        }

        /// <summary>The learned shift of a spot in the world (none with learning off).</summary>
        private Vector3 SpotShift(Spot s)
        {
            if (!HolstersLearn)
            {
                return Vector3.zero;
            }
            ReadSpotLearned();
            Vector3 shift = _spotLearned[(int)s];
            return shift.sqrMagnitude > 0f ? FromBody(shift, ConfiguredSide) : Vector3.zero;
        }

        /// <summary>
        /// A squeeze that drew nothing (no holster within reach of the hand, <paramref name="skipSlot"/>'s left out as the draw does):
        /// kept if a live holster is just outside it and the pouch does not hold it, to be confirmed by a draw there
        /// (<see cref="NoteHolsterTake"/>).
        /// </summary>
        internal void NoteHolsterMiss(Vector3 palm, int skipSlot, bool includeChest = true)
        {
            if (!HolstersLearn || InPouch(palm))
            {
                return;
            }
            float best = HolsterRadius + LearnReach;
            int spot = -1;
            for (int i = 0; i < SpotCount; i++)
            {
                // (While aiming the chest holds no draw, so no miss there either; wave 55)
                if (!Live(i) || _spotSlot[i] == skipSlot || !includeChest && IsChest((Spot)i))
                {
                    continue;
                }
                float d = Vector3.Distance(palm, Position((Spot)i));
                // (A squeeze the pouch is nearer to is the pouch's, not this holster's miss; wave 55)
                if (d < best && d < Vector3.Distance(palm, Pouch))
                {
                    best = d;
                    spot = i;
                }
            }
            if (spot < 0)
            {
                return;
            }
            _holsterMissSpot = spot;
            _holsterMissLocal = ToBody(palm - Position((Spot)spot), ConfiguredSide);
            _holsterMissAt = Time.unscaledTime;
        }

        /// <summary>
        /// A learned step that would bring the holster into the pouch or nearer another live holster than a hand's width (12 cm), where it
        /// did not start: kept where it is (the copies drawn on each other, the pouch's squeezes taken; wave 55).
        /// </summary>
        private bool Crowds(int spot, Vector3 shift)
        {
            Vector3 now = Position((Spot)spot), then = BasePosition((Spot)spot) + FromBody(shift, ConfiguredSide);
            if (Vector3.Distance(then, Pouch) < PouchRadius && Vector3.Distance(then, Pouch) < Vector3.Distance(now, Pouch))
            {
                return true;
            }
            for (int i = 0; i < SpotCount; i++)
            {
                if (i == spot || !Live(i))
                {
                    continue;
                }
                Vector3 other = Position((Spot)i);
                float d = Vector3.Distance(then, other);
                if (d < 0.12f && d < Vector3.Distance(now, other))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>A draw or a put-back at <paramref name="slot"/>'s holster: a squeeze just outside it a moment before was meant for it.</summary>
        internal void NoteHolsterTake(int slot)
        {
            int spot = _holsterMissSpot;
            if (!HolstersLearn || spot < 0 || Time.unscaledTime - _holsterMissAt > LearnWindow || _spotSlot[spot] != slot)
            {
                return;
            }
            _holsterMissSpot = -1;
            ReadSpotLearned();
            Vector3 before = _spotLearned[spot];
            Vector3 after = LearnStep(before, _holsterMissLocal, HolsterRadius);
            if ((after - before).sqrMagnitude < 1e-6f || Crowds(spot, after))
            {
                return;
            }
            _spotLearned[spot] = after;
            string text = WithEntry(VRConfig.LearnedHolsterReach.Value, SpotKey(spot), after);
            _spotLearnedRead = text; // (read back as it is)
            VRConfig.LearnedHolsterReach.Value = text;
            Log.Info($"The {(Spot)spot} holster learned your reach: now {after.x * 100f:0.0} cm out, {after.y * 100f:0.0} cm up, {after.z * 100f:0.0} cm forward of where it starts.");
        }

        private static GameObject[] _debug;

        public BodyZones(VRRig rig)
        {
            _rig = rig;
        }

        public void Update()
        {
            Transform head = _rig.Head;
            // The facing from the forward alone, and only while it says one: looking steeply down or up (past about 72 degrees)
            // the torso keeps the facing it had. Near straight down the forward swung about with every tilt of the head (a
            // magazine picked off the floor), and the old fallback took the up the wrong way round there: the torso turned 145
            // degrees, the holsters and the pouch behind the back (bug hunt, 2026-10-20). Blending in the up instead let a rolled
            // head (a cheek on the stock) turn them up to 12 degrees at a moderate pitch (review, 2026-10-20).
            Vector3 f = head.forward;
            f.y = 0f;
            bool frozen = !(f.sqrMagnitude > 0.3f * 0.3f || !_hasYaw);
            if (_wasFrozen && !frozen)
            {
                _catchingUp = true; // back from a steep look: the turn made meanwhile is caught up at a pace, not in one frame
            }
            _wasFrozen = frozen;
            if (!frozen)
            {
                if (f.sqrMagnitude < 1e-6f)
                {
                    f = _rig.Root.forward; // the very first frame straight down or up: the play space's facing
                    f.y = 0f;
                }
                if (f.sqrMagnitude < 1e-6f)
                {
                    f = Vector3.forward;
                }
                float headYaw = Quaternion.LookRotation(f.normalized).eulerAngles.y - RootYaw();
                if (!_hasYaw)
                {
                    _torsoLocalYaw = headYaw;
                    _hasYaw = true;
                }
                // Torso follows the head only once it has turned past a comfortable neck angle.
                float delta = Mathf.DeltaAngle(_torsoLocalYaw, headYaw);
                if (Mathf.Abs(delta) > 35f)
                {
                    // Coming back from a steep look down (the facing frozen) after a turn, at most 150 degrees a second: the first
                    // frame up moved the holsters and the pouch round the body by the whole turn at once, up to the other side of
                    // it, and a reach in that moment landed on another holster (holster hunt, 2026-10-21). Otherwise as before.
                    float excess = delta - Mathf.Sign(delta) * 35f;
                    float most = _catchingUp ? 150f * Mathf.Max(Time.unscaledDeltaTime, 1e-3f) : float.MaxValue;
                    _torsoLocalYaw += Mathf.Clamp(excess, -most, most);
                }
                else
                {
                    _catchingUp = false; // within the neck again: a normal head turn follows at once as before
                }
                _torsoLocalYaw = Mathf.MoveTowardsAngle(_torsoLocalYaw, headYaw, 25f * Time.unscaledDeltaTime);
            }

            ComputeSpots();
            UpdateGestures();
            DrawDebug();
        }

        /// <summary>The play space's turn about the vertical (the rig's root, which snap and smooth turns rotate).</summary>
        private float RootYaw()
        {
            Vector3 f = _rig.Root.forward;
            f.y = 0f;
            return f.sqrMagnitude > 1e-6f ? Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg : 0f;
        }

        /// <summary>
        /// Places every body spot from the head pose of this moment and the current torso yaw. Called again just before
        /// rendering, so what is drawn at a spot (holstered weapons, the pouch) does not trail the head by a frame.
        /// </summary>
        public void ComputeSpots()
        {
            Transform head = _rig.Head;
            // From the play space's yaw now: called again before rendering, after the rig has been placed for this frame, so a
            // snap made this frame carries the spots with it before they are drawn.
            Quaternion torso = Quaternion.Euler(0f, RootYaw() + _torsoLocalYaw, 0f);
            TorsoForward = torso * Vector3.forward;
            TorsoRight = torso * Vector3.right;
            float side = VRConfig.LeftHanded ? -1f : 1f;
            // Holsters stay where they were set; the stock's pocket goes with the weapon's hand and the pouch with the hand
            // that reaches for it (the weapon may have been passed to the other hand).
            float gunSide = VRInput.GunHand == Hand.Left ? -1f : 1f;
            float height = 1.65f;
            if (VRConfig.EyeHeight.Value > 0.3f && VRConfig.EyeHeight.Value < 2.3f) // (a bad sample past any eye: the belt 70 cm below the neck; zones scout)
            {
                // A seated calibration is lower than standing anatomy. Only a calibrated height: the 1.65 m default is a standing one
                // already, and scaled it put the spots for a 2.23 m body, the pouch at the shins, until (or, for a seated head under
                // 1 m, never) the calibration landed (round-2 scout, 2026-10-27).
                // (Not one over 1.4 m: a standing calibration kept after Seated play was turned on, scaled, put the belt and holsters about
                // 25 cm low; a seated head is at 1.1 to 1.3 m; holster scout, 2026-11-11.)
                height = VRConfig.EyeHeight.Value * (VRConfig.SeatedMode.Value && VRConfig.EyeHeight.Value < 1.4f ? 1.35f : 1f);
            }

            // The neck pivot the head turns about (about 9 cm under and 8 cm behind the eyes): looking down at the pouch
            // or a holster swings the eyes forward and down, but not the body the spots hang from.
            Vector3 pivot = head.position + head.rotation * new Vector3(0f, -0.09f, -0.08f);
            Vector3 neck = pivot - Vector3.up * 0.03f;
            Chest = neck - Vector3.up * 0.22f + TorsoForward * 0.12f;
            Vector3 waist = neck - Vector3.up * (0.44f * height - 0.12f) + TorsoForward * 0.14f;
            // The belt line, where the pouch rides: about 62% of the eye height above the floor, just in front of the body.
            Vector3 belt = neck - Vector3.up * (0.38f * height - 0.12f) + TorsoForward * 0.14f;
            DomHip = waist + TorsoRight * (0.18f * side);
            OffHip = waist - TorsoRight * (0.18f * side);
            BackShoulder = neck + Vector3.up * 0.05f - TorsoForward * 0.12f + TorsoRight * (0.17f * side);
            OffBackShoulder = neck + Vector3.up * 0.05f - TorsoForward * 0.12f - TorsoRight * (0.17f * side);
            OffChest = Chest - TorsoRight * (0.13f * side);
            DomChest = Chest + TorsoRight * (0.13f * side) - Vector3.up * 0.08f;
            // The free hand's side: after the weapon was passed to the other hand, the configured side could never be met
            // together with BesideHead (night vision could not be switched at all).
            HeadSide = head.position - head.right * (0.11f * gunSide) + head.up * 0.02f;
            Belt = belt;
            // Boneworks: pistols high under the arms (against the ribs, just below the armpit), gear at the small of the
            // back and at the front of the belt.
            Vector3 underarm = neck - Vector3.up * 0.28f + TorsoForward * 0.02f;
            DomUnderarm = underarm + TorsoRight * (0.17f * side);
            DomShoulder = neck - Vector3.up * 0.06f + TorsoForward * 0.05f + TorsoRight * (0.15f * gunSide);
            OffUnderarm = underarm - TorsoRight * (0.17f * side);
            LowerBack = belt - TorsoForward * 0.29f;
            DomBeltFront = belt + TorsoRight * (0.09f * side);
            OffBeltFront = belt - TorsoRight * (0.09f * side);
            // The side of the hip at belt height (the Boneworks belt pouch), a little ahead of the hip bone.
            Vector3 hipSide = belt - TorsoForward * 0.1f;

            switch (VRConfig.Pouch.Value)
            {
                // Each a hand's width from the nearest holster spot's middle. Their grab zones still meet at the rims (the free hand's hip pouch
                // and the belt-front holster's middles are about 13 cm apart, inside a holster's 20 cm): the pouch takes a squeeze nearer to
                // it, the holster one nearer to the holster (HolsterNearerThanPouch; holsters scout, 2026-11-08).
                case PouchLocation.DominantHip: Pouch = StandardLayout ? hipSide + TorsoRight * (0.17f * gunSide) : belt + TorsoRight * (0.1f * gunSide); break;
                case PouchLocation.Chest: Pouch = Chest - Vector3.up * 0.13f; break;
                // (The free hand's side of the chest, as the hip pouch below: from OffChest, the configured side, the pouch stayed on the gun arm's
                // side once the gun was passed to the other hand, the free hand reaching across it; hands scout, 2026-11-08.)
                case PouchLocation.OffHandChest: Pouch = Chest - TorsoRight * (0.13f * gunSide) - Vector3.up * 0.1f + TorsoForward * 0.03f; break;
                default: Pouch = StandardLayout ? hipSide - TorsoRight * (0.17f * gunSide) : belt - TorsoRight * (0.1f * gunSide); break; // free hand's side
            }
            if (VRConfig.LearnPouchReach != null && VRConfig.LearnPouchReach.Value)
            {
                ReadLearned();
                Pouch += FromBody(_learned, gunSide); // (where the hand has shown it goes: NoteTake)
            }
        }

        /// <summary>Since when the wrist look has wanted to change state (-1: it agrees with what is shown).</summary>
        private float _wristChangeSince = -1f;

        /// <summary>How long the look at the wrist is held before the wrist view (map, scoreboard, match bar) opens.</summary>
        public const float WristViewHold = 2f;

        /// <summary>Since when the wrist has been looked at (-1: it is not).</summary>
        private float _wristLookSince = -1f;

        /// <summary>Autotest: the wrist counts as looked at (the null driver's hands cannot turn toward the eyes).</summary>
        internal static bool TestWristLook;

        private static void CloseWristView()
        {
            VRGameInput.WristLooking = false;
            VRGameInput.WristLookGesture = false;
            VRGameInput.WristLookProgress = 0f;
        }

        private void UpdateGestures()
        {
            // The free hand's wrist: with the weapon passed to the other hand, that one holds it and its wrist is no watch.
            VRHand off = _rig.Off;
            if (!off.Tracked && !TestWristLook)
            {
                CloseWristView();
                _wristChangeSince = -1f;
                _wristLookSince = -1f;
                return;
            }
            // Wrist watch: back of the off hand turned toward the face, raised in front of the chest. It comes on after a
            // steady moment and goes off only once the wrist is clearly turned away: on hard thresholds a hand held near them
            // flipped the game's map and scoreboard (both follow this gesture) on and off every frame.
            bool on = VRGameInput.WristLooking;
            Vector3 toHead = (_rig.Head.position - off.Raw.position);
            float dist = toHead.magnitude;
            Vector3 backOfHand = off.Palm.rotation * (off.IsLeft ? Vector3.left : Vector3.right);
            bool facing = dist < (on ? 0.62f : 0.55f) && Vector3.Dot(backOfHand, toHead / Mathf.Max(dist, 1e-3f)) > (on ? 0.45f : 0.6f);
            bool inView = Vector3.Dot(_rig.Head.forward, -toHead.normalized) > (on ? 0.6f : 0.75f);
            bool want = TestWristLook || facing && inView && off.Role == HandRole.Free;
            float now = Time.unscaledTime;
            if (want == on)
            {
                _wristChangeSince = -1f;
            }
            else if (_wristChangeSince < 0f)
            {
                _wristChangeSince = now;
            }
            else if (now - _wristChangeSince >= (want ? 0.1f : 0.2f))
            {
                VRGameInput.WristLooking = want;
                _wristChangeSince = -1f;
            }
            // The wrist view (the map, the scoreboard and the match bar) opens only after the look is held for two seconds,
            // a ring filling on the wrist meanwhile, and closes as soon as the wrist is turned away: nothing of it shows
            // in the middle of a fight because the hand passed the face.
            if (!VRGameInput.WristLooking)
            {
                _wristLookSince = -1f;
                VRGameInput.WristLookProgress = 0f;
                VRGameInput.WristLookGesture = false;
            }
            else
            {
                if (_wristLookSince < 0f)
                {
                    _wristLookSince = now;
                }
                float progress = Mathf.Clamp01((now - _wristLookSince) / WristViewHold);
                VRGameInput.WristLookProgress = progress;
                if (progress >= 1f && !VRGameInput.WristLookGesture)
                {
                    VRGameInput.WristLookGesture = true;
                    off.Haptic(0.03f, 160f, 0.45f);
                }
            }

            // The game's goggles switch drops a press inside its cooldown (ToggleableItem.Toggle): no buzz, no grab taken for it.
            float goggleCooldown = GameManager.instance != null && GameManager.instance.defaultNightVisionGoggles != null ? GameManager.instance.defaultNightVisionGoggles.cooldown : 0.5f;
            if (off.GrabPressed && off.Role == HandRole.Free && Vector3.Distance(off.Palm.position, HeadSide) < 0.13f && BesideHead(off.Palm.position) && Time.time - _goggleAt >= goggleCooldown)
            {
                _goggleAt = Time.time;
                VRGameInput.GogglesGesturePressed = true;
                VRInput.Consume(DigitalAction.Grab, off.Side);
                // (A firm tick when the goggles come on, a soft one when they go off: NightVision.isEnabled is still the state before the game flips it.) (Tasks 431)
                bool turningOn = !NightVision.isEnabled;
                off.Haptic(turningOn ? 0.05f : 0.035f, turningOn ? 180f : 90f, turningOn ? 0.6f : 0.35f);
                Log.Info("Goggles: the hand at the side of the head switched them."); // (the next play log tells a gesture that never came from a picture that never changed)
            }
        }

        // ---- holsters ---------------------------------------------------------------------------------

        /// <summary>When the goggles gesture last went to the game (its cooldown is checked before the next one).</summary>
        private static float _goggleAt = -10f;

        /// <summary>
        /// Holster spots. Classic layout: the two shoulders, the two hips (handguns), the middle and sides of the chest
        /// (gear). Boneworks layout: the two shoulders, under the two arms (handguns), the small of the back and the two
        /// sides of the belt's front (gear).
        /// </summary>
        private enum Spot { BackDominant, BackOff, HandgunDominant, HandgunOff, Gear, GearOff, GearDominant }

        private enum Carry { Long, Hand, Gear }

        private const int SpotCount = 7;

        // Where each kind of weapon is carried, best place first; a full place passes it on to the next.
        private static readonly Spot[] LongSpots = { Spot.BackDominant, Spot.BackOff, Spot.Gear, Spot.GearOff, Spot.GearDominant, Spot.HandgunDominant, Spot.HandgunOff };
        private static readonly Spot[] HandSpots = { Spot.HandgunDominant, Spot.HandgunOff, Spot.GearDominant, Spot.GearOff, Spot.Gear, Spot.BackOff, Spot.BackDominant };
        private static readonly Spot[] GearSpots = { Spot.Gear, Spot.GearOff, Spot.GearDominant, Spot.HandgunOff, Spot.HandgunDominant, Spot.BackOff, Spot.BackDominant };
        // Boneworks: a second gear item goes on the belt at the weapon-hand side, away from the pouch on the other hip.
        private static readonly Spot[] GearSpotsStandard = { Spot.Gear, Spot.GearDominant, Spot.GearOff, Spot.HandgunOff, Spot.HandgunDominant, Spot.BackOff, Spot.BackDominant };

        // Loadout slot carried at each spot (-1 = empty), rebuilt from the player's weapons when asked.
        private readonly int[] _spotSlot = new int[SpotCount];

        /// <summary>
        /// Loadout slot whose holster is under <paramref name="point"/>, or -1. Rifles, launchers and other long weapons
        /// hang behind the shoulders (dominant side first); handguns sit under the arms (Boneworks layout) or on the hips;
        /// grenades and gear at the small of the back and on the belt, or on the chest.
        /// </summary>
        public int HolsterAt(Vector3 point, bool includeChest = true, int skipSlot = -1)
        {
            AssignHolsters(GameContext.PlayerActor);
            float best = HolsterRadius;
            int slot = -1;
            for (int i = 0; i < SpotCount; i++)
            {
                if (!Live(i) || _spotSlot[i] == skipSlot || !includeChest && IsChest((Spot)i))
                {
                    // The chest sits where a shouldered rifle's grip hand is: callers leave it out while aiming.
                    continue;
                }
                Check(point, Position((Spot)i), _spotSlot[i], ref best, ref slot);
            }
            return slot;
        }

        /// <summary>
        /// A spot with something to draw: not a thrown-out grenade (its spot kept, so the others do not move mid-match, but it is
        /// shown empty), and for the pouch's test nor the weapon already in the free hand (it is put back by its own spot, so the draw
        /// and put-back lookups keep it). Counted, the empty spot beat a live holster beside it and refused the pouch's squeezes near it
        /// (holster scout, 2026-11-12).
        /// </summary>
        private bool Live(int i, bool skipSecond = false)
        {
            int slot = _spotSlot[i];
            if (slot < 0)
            {
                return false;
            }
            Actor actor = GameContext.PlayerActor;
            Weapon w = actor != null && actor.weapons != null && slot < actor.weapons.Length ? actor.weapons[slot] : null;
            if (w == null || HolsterDisplay.Spent(w))
            {
                return false;
            }
            WeaponSystem sys = skipSecond ? WeaponSystem.Instance : null;
            return sys == null || sys.Second == null || !ReferenceEquals(sys.Second.Weapon, w);
        }

        private int _assignedFrame = -1;
        private Actor _assignedFor;

        /// <summary>The loadout changed in this frame (a weapon picked up into a slot): the holsters are assigned again at the next ask.</summary>
        internal void LoadoutChanged() => _assignedFrame = -1;

        private void AssignHolsters(Actor actor)
        {
            // Once a frame: every holster query and every holster drawn asked again (the loadout does not change within a frame
            // but by a pick-up, which says so: LoadoutChanged).
            if (_assignedFrame == Time.frameCount && ReferenceEquals(_assignedFor, actor))
            {
                return;
            }
            _assignedFrame = Time.frameCount;
            _assignedFor = actor;
            for (int i = 0; i < SpotCount; i++)
            {
                _spotSlot[i] = -1;
            }
            if (actor == null || actor.weapons == null)
            {
                return;
            }
            for (int slot = 0; slot < actor.weapons.Length; slot++)
            {
                Weapon w = actor.weapons[slot];
                if (w == null)
                {
                    continue;
                }
                Carry carry = CarryOf(w);
                Spot[] order = carry == Carry.Long ? LongSpots : carry == Carry.Hand ? HandSpots : StandardLayout ? GearSpotsStandard : GearSpots;
                foreach (Spot s in order)
                {
                    if (_spotSlot[(int)s] < 0)
                    {
                        _spotSlot[(int)s] = slot;
                        break;
                    }
                }
            }
        }

        /// <summary>A long weapon (rifles, launchers, the game's primary and large-gear slots): carried on the back.</summary>
        internal static bool IsLong(Weapon w) => w != null && CarryOf(w) == Carry.Long;

        /// <summary>What a weapon is, from its own slot type (0 primary, 1 secondary, 2 gear, 3 large gear) and class.</summary>
        private static Carry CarryOf(Weapon w)
        {
            if (w is ThrowableWeapon || w is ToggleableItem || w is SquadLeaderKit || w is FishingRod)
            {
                return Carry.Gear;
            }
            switch (w.slot)
            {
                case 0:
                case 3:
                    return Carry.Long;
                case 1:
                    return Carry.Hand;
                default:
                    // Small gear: a gun (machine pistol, flare gun) goes on the hip, a knife or tool on the chest.
                    return w is MeleeWeapon ? Carry.Gear : Carry.Hand;
            }
        }

        /// <summary>
        /// In front of the chest, where a shouldered rifle's grip hand is (the classic layout's gear spots): left out while
        /// aiming. The Boneworks layout has nothing there.
        /// </summary>
        private static bool IsChest(Spot s) => !StandardLayout && (s == Spot.Gear || s == Spot.GearOff || s == Spot.GearDominant);

        public enum SpotKind { Back, Hip, Chest, Underarm, LowerBack, Belt }

        public const int Spots = SpotCount;

        /// <summary>Loadout slot carried at <paramref name="spot"/> (-1 empty), from the player's weapons right now.</summary>
        public int SlotAtSpot(int spot)
        {
            if (spot == 0)
            {
                AssignHolsters(GameContext.PlayerActor);
            }
            return _spotSlot[spot];
        }

        public Vector3 SpotPosition(int spot) => Position((Spot)spot);

        public SpotKind KindOf(int spot)
        {
            switch ((Spot)spot)
            {
                case Spot.BackDominant:
                case Spot.BackOff:
                    return SpotKind.Back;
                case Spot.HandgunDominant:
                case Spot.HandgunOff:
                    return StandardLayout ? SpotKind.Underarm : SpotKind.Hip;
                case Spot.Gear:
                    return StandardLayout ? SpotKind.LowerBack : SpotKind.Chest;
                default:
                    return StandardLayout ? SpotKind.Belt : SpotKind.Chest;
            }
        }

        /// <summary>+1 on the dominant hand's side of the body, -1 on the other, 0 in the middle (in TorsoRight units).</summary>
        public float SideOf(int spot)
        {
            float dom = VRConfig.LeftHanded ? -1f : 1f;
            switch ((Spot)spot)
            {
                case Spot.BackDominant:
                case Spot.HandgunDominant:
                case Spot.GearDominant:
                    return dom;
                case Spot.BackOff:
                case Spot.HandgunOff:
                case Spot.GearOff:
                    return -dom;
                default:
                    return 0f;
            }
        }

        private Vector3 Position(Spot s) => BasePosition(s) + SpotShift(s);

        private Vector3 BasePosition(Spot s)
        {
            if (StandardLayout)
            {
                switch (s)
                {
                    case Spot.BackDominant: return BackShoulder;
                    case Spot.BackOff: return OffBackShoulder;
                    case Spot.HandgunDominant: return DomUnderarm;
                    case Spot.HandgunOff: return OffUnderarm;
                    case Spot.Gear: return LowerBack;
                    case Spot.GearOff: return OffBeltFront;
                    default: return DomBeltFront;
                }
            }
            switch (s)
            {
                case Spot.BackDominant: return BackShoulder;
                case Spot.BackOff: return OffBackShoulder;
                case Spot.HandgunDominant: return DomHip;
                case Spot.HandgunOff: return OffHip + TorsoForward * 0.06f; // cross-draw, ahead of the hip
                case Spot.Gear: return Chest;
                case Spot.GearOff: return OffChest;
                default: return DomChest;
            }
        }

        private static void Check(Vector3 p, Vector3 zone, int id, ref float best, ref int slot)
        {
            float d = Vector3.Distance(p, zone);
            if (d < best)
            {
                best = d;
                slot = id;
            }
        }

        public bool InPouch(Vector3 point) => Vector3.Distance(point, Pouch) < PouchRadius;

        /// <summary>
        /// A holster with a weapon in it (not <paramref name="skipSlot"/>) is nearer <paramref name="point"/> than the pouch's
        /// middle: a squeeze there draws that weapon. The pouch (17 cm round) took in the off-hip holster, which then could
        /// not be drawn while a gun was held.
        /// </summary>
        public bool HolsterNearerThanPouch(Vector3 point, int skipSlot)
        {
            AssignHolsters(GameContext.PlayerActor);
            float pouch = Vector3.Distance(point, Pouch);
            for (int i = 0; i < SpotCount; i++)
            {
                if (Live(i, skipSecond: true) && _spotSlot[i] != skipSlot && Vector3.Distance(point, Position((Spot)i)) < Mathf.Min(pouch, HolsterRadius))
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// At the body: on a holster, or against the torso (within a forearm of the line from the neck to the hips). Letting
        /// go of a weapon here puts it away instead of dropping it.
        /// </summary>
        public bool AtBody(Vector3 point)
        {
            if (HolsterAt(point) >= 0)
            {
                return true;
            }
            Transform head = _rig.Head;
            Vector3 flat = point - head.position;
            float below = -flat.y;
            flat.y = 0f;
            float waistDrop = head.position.y - (DomHip.y - 0.12f);
            return below > 0.12f && below < waistDrop && flat.magnitude < 0.3f;
        }

        /// <summary>
        /// Out to the off-hand side of the head, at or above eye level and not in front of the face: the night-vision
        /// gesture must not fire while the hand works a charging handle just under the eye of a shouldered rifle.
        /// </summary>
        private bool BesideHead(Vector3 point)
        {
            Transform head = _rig.Head;
            Vector3 local = head.InverseTransformPoint(point);
            float side = Input.VRInput.FreeHand == Input.Hand.Left ? -1f : 1f; // the free hand's side of the head
            return local.x * side > 0.06f && local.y > -0.04f && local.z < 0.08f;
        }

        private void DrawDebug()
        {
            bool show = VRConfig.ShowGrabZones.Value;
            if (!show)
            {
                if (_debug != null)
                {
                    foreach (GameObject g in _debug)
                    {
                        Object.Destroy(g);
                    }
                    _debug = null;
                }
                return;
            }
            // Holsters in use (blue), then the pouch (amber) and the night-vision point.
            AssignHolsters(GameContext.PlayerActor);
            if (_debug != null && System.Array.Exists(_debug, g => g == null))
            {
                // The spheres went with the last scene (they are not kept across loads): made again below.
                foreach (GameObject g in _debug)
                {
                    if (g != null)
                    {
                        Object.Destroy(g);
                    }
                }
                _debug = null;
            }
            if (_debug == null)
            {
                _debug = new GameObject[SpotCount + 2];
                for (int i = 0; i < _debug.Length; i++)
                {
                    bool pouch = i == SpotCount;
                    _debug[i] = DebugSphere(pouch ? new Color(1f, 0.7f, 0.2f, 0.35f) : new Color(0.3f, 0.7f, 1f, 0.3f), pouch ? PouchRadius : HolsterRadius);
                }
            }
            for (int i = 0; i < SpotCount; i++)
            {
                _debug[i].SetActive(_spotSlot[i] >= 0);
                _debug[i].transform.position = Position((Spot)i);
            }
            _debug[SpotCount].transform.position = Pouch;
            _debug[SpotCount + 1].transform.position = HeadSide;
        }

        public static GameObject DebugSphere(Color c, float radius)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Object.Destroy(g.GetComponent<Collider>());
            g.layer = 5;
            g.transform.localScale = Vector3.one * radius * 2f;
            // One material per colour, kept: a new one per sphere stayed behind each time the spheres were made again.
            if (!DebugMaterials.TryGetValue(c, out Material mat) || mat == null)
            {
                mat = new Material(Shader.Find("Sprites/Default")) { color = c };
                DebugMaterials[c] = mat;
            }
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g;
        }

        private static readonly System.Collections.Generic.Dictionary<Color, Material> DebugMaterials = new System.Collections.Generic.Dictionary<Color, Material>();

        public void Destroy()
        {
            if (_debug != null)
            {
                foreach (GameObject g in _debug)
                {
                    Object.Destroy(g);
                }
                _debug = null;
            }
        }
    }
}
