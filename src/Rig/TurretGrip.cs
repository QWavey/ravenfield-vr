using System.Collections.Generic;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Rig
{
    /// <summary>
    /// Mounted guns within reach taken by their handles (the user, 2026-11-15: "let me actually grab the standed things like standed
    /// turrets with my fingers and when i hold on them it moves with my hand but if i dont hold on them it doesnt move (also on car mgs
    /// like razorback car mg)"; "make sure modded turrets on vehicles work too or modded turrets that are standing. Everything").
    /// <list type="bullet">
    /// <item>The handles: the seat's hand targets (where the game puts a soldier's hands); a gun with none (many mods' guns) gets two
    /// at the rear of its own model, either side.</item>
    /// <item>Held, the gun turns as a rigid body round its pivot with the hands: by the angle the hands go round the pivot, sideways and
    /// up and down (handles behind the pivot: to the right turns it left; handles in front: right; under it: the up and down only,
    /// the sideways by the hand's own turn). Let go, it stays where it points.</item>
    /// <item>Reloaded by hand (Manual reload): the cocking handle on the receiver's right pulled back 7 cm; a gun with no magazine size
    /// never needs it.</item>
    /// <item>Which guns: a mounted turret (stabilised or not) of the player's seat with its pivot within arm's reach of the head; a
    /// tank's or a gunship's turret, out of reach, keeps TurretAim's head or hand aim.</item>
    /// </list>
    /// </summary>
    public sealed class TurretGrip
    {
        /// <summary>How near the palm must be to a handle to take it (m).</summary>
        private const float Reach = 0.17f;
        /// <summary>The pivot of a gun taken by hand, from the head: further is a turret aimed from a sight (a tank's, a gunship's).</summary>
        private const float ArmsLength = 1.7f; // (a ZU-23's seated gunner: its pivot 1.3 to 1.6 m from the eyes)
        /// <summary>Kept while held up to this far (stood up or leant in a seat, past 1.7 m the gun dropped to the head's aim mid-hold; turret scout).</summary>
        private const float HeldReach = 2.3f;
        private static bool _heldNow;
        /// <summary>Under this from the pivot (across a turning axis), the hands do not swing that way: the hand's own turn does.</summary>
        private const float ShortArm = 0.2f; // (closer, 20 cm of hand swung a gun 96 degrees: twitchy)
        private const float TrackingGrace = 0.2f;

        internal static TurretGrip Instance;

        private readonly VRRig _rig;
        private Seat _seat;
        private Weapon _gun;
        private Transform _frame; // what the gun turns in (the vehicle, the nest)
        private Transform _pivotT;
        /// <summary>The handles in the pivot's own frame (so they move with the gun), whether from the seat or made from the model.</summary>
        private readonly List<Vector3> _handlesLocal = new List<Vector3>(2);
        private bool _madeHandles;
        private readonly bool[] _holding = new bool[2];
        private readonly float[] _trackedAt = new float[2];
        private readonly Vector3[] _palmInFrame = new Vector3[2];
        private readonly Quaternion[] _palmTurnInFrame = { Quaternion.identity, Quaternion.identity };
        private Transform _palmFrame;
        private int _heldCount = -1, _heldMask;
        private Vector3 _gripAtGrab;
        private Quaternion _turnAtGrab = Quaternion.identity;
        private Vector3 _aimAtGrab;
        private Vector3? _aim; // the wanted aim, frame space; null: not held

        public TurretGrip(VRRig rig)
        {
            _rig = rig;
            Instance = this;
        }

        /// <summary>This gun is aimed by its handles (held or not): TurretAim gives it no head aim.</summary>
        internal static bool Governs(Weapon turret) => Instance != null && Instance._gun != null && turret == Instance._gun;

        /// <summary>The mounted gun the hands hold by its handles (null: none held); its heat is felt as a held gun's.</summary>
        internal static Weapon HeldGun => Instance != null && Instance.Held ? Instance._gun : null;

        /// <summary>Where the held gun is wanted to point (world), or null: not held, it stays as it is.</summary>
        internal static Vector3? Direction(Weapon turret)
        {
            if (!Governs(turret) || Instance._aim == null || Instance._frame == null)
            {
                return null;
            }
            return Instance._frame.rotation * Instance._aim.Value;
        }

        /// <summary>Whether the seat's gun is one taken by hand (see the class), from where the head is now.</summary>
        internal static bool Grabbable(Seat seat, out Weapon gun)
        {
            gun = null;
            // (Not an enclosed seat: inside a hull the gun is aimed from the inside (Rig.VehicleInterior), not taken by hand. A mod's
            // closed gunner seat was taken for a roof MG: no inside drawn, the hull seen through, the gun still with the view moving;
            // the user, 2026-11-15.)
            // (An aircraft's gun seat, a helicopter's door gun, a bomber's tail gun, is "enclosed" to the game but has no inside drawn and its
            // gun is right at the hands: taken by hand.)
            bool aircraft = seat != null && (seat.vehicle is Helicopter || seat.vehicle is Airplane || seat.vehicle is Plane);
            if (seat == null || seat.enclosed && !aircraft || !VRConfig.GrabMountedGuns.Value)
            {
                return false;
            }
            MountedWeapon w = seat.activeWeapon;
            if (!(w is MountedTurret || w is MountedStabilizedTurret))
            {
                return false;
            }
            // Not a driver's gun of something that drives (a tank's main gun, a gunship's: the hands are on the levers or the stick), nor
            // one aimed through a sight of its own (the gunner looks through its camera). A gun nest's one seat is its driver's.
            Vehicle v = seat.vehicle;
            if (seat.IsDriverSeat() && (v is Car || v is ArcadeCar || v is Tank || v is Helicopter || v is Airplane || v is Plane || v is Boat)
                || w.overrideCamera != null)
            {
                return false;
            }
            Transform pivot = Pivot(w);
            VRRig rig = VRRig.Instance;
            if (pivot == null || rig == null || rig.Head == null || Vector3.Distance(pivot.position, rig.Head.position) > (_heldNow ? HeldReach : ArmsLength))
            {
                return false;
            }
            gun = w;
            return true;
        }

        internal static Transform Pivot(Weapon gun)
        {
            if (gun is MountedTurret t)
            {
                return t.pitchTransform != null ? t.pitchTransform : t.bearingTransform;
            }
            if (gun is MountedStabilizedTurret s)
            {
                return s.pitchTransform != null ? s.pitchTransform : s.bearingTransform;
            }
            return null;
        }

        private static Transform Frame(Weapon gun)
        {
            Transform bearing = gun is MountedTurret t ? t.bearingTransform : gun is MountedStabilizedTurret s ? s.bearingTransform : null;
            if (bearing != null && bearing.parent != null)
            {
                return bearing.parent;
            }
            return gun.transform.parent != null ? gun.transform.parent : gun.transform;
        }

        private Transform Muzzle() => AimReference(_gun);

        /// <summary>
        /// The transform whose forward the game steers the gun by (TurretAim's reference): a stabilised turret's pitch part, else its
        /// muzzle. Read from the muzzle alone, a gun whose muzzle part faces another way was swung the wrong way.
        /// </summary>
        internal static Transform AimReference(Weapon gun)
        {
            if (gun is MountedStabilizedTurret s && s.pitchTransform != null)
            {
                return s.pitchTransform;
            }
            return gun.CurrentMuzzle() != null ? gun.CurrentMuzzle() : gun.transform;
        }

        /// <summary>
        /// The handles: the seat's hand targets near the gun, else two made at the rear of the gun's own model (its renderers under the
        /// pivot, the point furthest back along the barrel, 12 cm either side of it).
        /// </summary>
        private void FindHandles()
        {
            _handlesLocal.Clear();
            _madeHandles = false;
            foreach (Transform h in new[] { _seat.handTargetL, _seat.handTargetR })
            {
                if (h != null && Vector3.Distance(h.position, _pivotT.position) < 1.5f)
                {
                    _handlesLocal.Add(_pivotT.InverseTransformPoint(h.position));
                }
            }
            if (_handlesLocal.Count > 0)
            {
                // (The targets move with the gun when they are its children; else they are taken where they sit at the start, in the gun.)
                return;
            }
            _madeHandles = true;
            Transform m = Muzzle();
            Vector3 aim = m.forward, right = m.right, pivot = _pivotT.position;
            float back = -0.5f;
            foreach (Renderer r in _pivotT.GetComponentsInChildren<Renderer>())
            {
                if (r == null || !r.enabled || r is ParticleSystemRenderer)
                {
                    continue;
                }
                Bounds b = r.bounds;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 c = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    back = Mathf.Min(back, Vector3.Dot(c - pivot, aim));
                }
            }
            back = Mathf.Max(back, -1.2f); // (a gun's rear within reach of its gunner)
            Vector3 rear = pivot + aim * (back + 0.05f);
            _handlesLocal.Add(_pivotT.InverseTransformPoint(rear - right * 0.12f));
            _handlesLocal.Add(_pivotT.InverseTransformPoint(rear + right * 0.12f));
        }

        public void Update()
        {
            Actor actor = GameContext.PlayerActor;
            Seat seat = actor != null && !actor.dead && actor.IsSeated() ? actor.seat : null;
            Weapon gun = null;
            _heldNow = _holding[0] || _holding[1];
            if (seat != null && !Grabbable(seat, out gun))
            {
                seat = null;
            }
            // (By reference: a destroyed seat or gun equals null to Unity, and a vehicle blown up under the hands never let them go: the
            // hand stayed on the controls and turning was blocked; scout, 2026-11-15.)
            if (!ReferenceEquals(seat, _seat) || !ReferenceEquals(gun, _gun) || _gun == null && (_holding[0] || _holding[1] || _cockHand >= 0))
            {
                ReleaseAll();
                _seat = seat;
                _gun = gun;
                _toldEmpty = false;
                _frame = gun != null ? Frame(gun) : null;
                _pivotT = gun != null ? Pivot(gun) : null;
                _palmFrame = null;
                if (_gun != null && _pivotT != null)
                {
                    FindHandles();
                    Log.InfoOnce("turret-grip:" + _seat.vehicle.name + ":" + _gun.name,
                        $"Mounted gun {_gun.name} on {_seat.vehicle.name}: taken by hand, {(_madeHandles ? "handles made at the rear of its model" : _handlesLocal.Count + " handle(s) from the seat")}, "
                        + $"{(ReloadsByHand(_gun) ? "reloaded by its cocking handle" : "no reload by hand")}.");
                }
            }
            if (_gun == null || _frame == null || _pivotT == null)
            {
                _aim = null;
                return;
            }
            if (GameContext.GameMenuOpen || GameManager.IsPaused())
            {
                ReleaseAll(); // (let go over a menu or a pause: a trigger held through it fired the gun on resume)
                return;
            }
            int held = 0;
            foreach (VRHand hand in _rig.Hands)
            {
                int i = (int)hand.Side;
                if (hand.Tracked)
                {
                    _trackedAt[i] = Time.unscaledTime;
                }
                Vector3 palm = PalmInFrame(hand);
                bool keeps = Time.unscaledTime - _trackedAt[i] < TrackingGrace && hand.GrabHeld;
                bool squeeze = !_holding[i] && _cockHand != i && hand.Tracked && hand.Role == HandRole.Free && VRInput.GetHeldUnclaimed(DigitalAction.Grab, hand.Side);
                float toCock = ReloadsByHand(_gun) ? Vector3.Distance(palm, InFrame(CockPoint())) : float.MaxValue;
                float toHandle = HandleDistance(palm);
                if (squeeze && toCock < CockReach && toCock <= toHandle)
                {
                    // The cocking handle: pulled back, the gun reloads (the game's own reload, its time and sound).
                    _cockHand = i;
                    _cockStart = palm;
                    _cockPulled = false;
                    Take(hand);
                    hand.Haptic(0.02f, 160f, 0.4f);
                }
                else if (_cockHand == i)
                {
                    if (!keeps)
                    {
                        _cockHand = -1;
                        Free(hand);
                    }
                    else if (!_cockPulled && Vector3.Dot(palm - _cockStart, -AimNow()) > CockPull)
                    {
                        _cockPulled = true;
                        hand.Haptic(0.04f, 90f, 0.8f); // (the bolt's clack)
                        ReloadNow(_gun);
                    }
                    else if (_cockPulled && Vector3.Dot(palm - _cockStart, -AimNow()) < CockPull * 0.3f)
                    {
                        _cockPulled = false; // (pushed back home: the next pull works again without letting go; turret scout)
                    }
                }
                else if (squeeze && toHandle < Reach)
                {
                    _holding[i] = true;
                    Take(hand);
                    hand.Haptic(0.03f, 120f, 0.5f);
                }
                else if (_holding[i] && !keeps)
                {
                    _holding[i] = false;
                    Free(hand);
                    hand.Haptic(0.02f, 100f, 0.4f); // (felt as let go of the gun's handle: once per release, not per frame; Tasks 431)
                }
                held += _holding[i] ? 1 : 0;
            }
            if (ReloadsByHand(_gun) && _gun.ammo <= 0 && !_gun.reloading && (_gun.HasSpareAmmo() || _gun.HasInfiniteSpareAmmo()))
            {
                if (!_toldEmpty) // (as it runs dry, the hands still on it: that is when he wonders)
                {
                    _toldEmpty = true;
                    UI.UISystem.Instance?.Notice?.Show("Empty: pull the cocking handle on the gun's right side back to reload.", 3f);
                }
            }
            else if (_gun.ammo > 0)
            {
                _toldEmpty = false;
            }
            // (The glow and the counter in their own catch: a throw in them came before the aim below, and the gun did not move
            // with the hands at all; the user, 2026-12-01: "turrets are kinda broken, i cant move them".)
            try
            {
                Markers(held > 0);
                Counter(held > 0);
            }
            catch (System.Exception e)
            {
                Core.Log.ExceptionOnce("TurretGrip.Markers", e);
            }
            if (held == 0)
            {
                _aim = null; // let go: the gun stays where it points
                _heldCount = 0;
                return;
            }
            Vector3 grip = Vector3.zero;
            VRHand first = null;
            foreach (VRHand hand in _rig.Hands)
            {
                if (_holding[(int)hand.Side])
                {
                    grip += PalmInFrame(hand);
                    first = first ?? hand;
                }
            }
            grip /= held;
            Vector3 pivot = InFrame(_pivotT.position);
            // Which hands, not how many: one letting go as the other took the handle in the same frame kept the old hand's grab, and the
            // gun jumped to the new hand (turret scout, 2026-11-25).
            int heldMask = (_holding[0] ? 1 : 0) | (_holding[1] ? 2 : 0);
            if (held != _heldCount || heldMask != _heldMask)
            {
                // Taken (or a hand added or let go): from the gun's aim as it is, no jump.
                _heldCount = held;
                _heldMask = heldMask;
                _aimAtGrab = _aim ?? AimNow(); // (from where it was going: the gun turns at a set rate, and its lagging muzzle stopped it short; turret scout)
                _gripAtGrab = grip - pivot;
                _turnAtGrab = PalmTurnInFrame(first);
            }
            // (Up is the vehicle's up in the frame: a model's turning parent is often tipped (exported Z-up), and its own y as the
            // upright axis swung some guns the wrong way and others hardly at all; the vehicle check, 2026-11-15.)
            Vector3 up = (Quaternion.Inverse(_frame.rotation) * _seat.vehicle.transform.up).normalized;
            _aim = Swing(_aimAtGrab, _gripAtGrab, grip - pivot, PalmTurnInFrame(first) * Quaternion.Inverse(_turnAtGrab), up);
            // Swept far round from where it was taken: taken again from here (the aim the same this frame, so no jump). The swing is read
            // from the grab, -180 to 180 degrees: past half a turn in one hold the gun flipped round the other way (turret scout, 2026-11-25).
            if (_aim.HasValue && Vector3.Angle(Vector3.ProjectOnPlane(_aimAtGrab, up), Vector3.ProjectOnPlane(_aim.Value, up)) > 120f)
            {
                _aimAtGrab = _aim.Value;
                _gripAtGrab = grip - pivot;
                _turnAtGrab = PalmTurnInFrame(first);
            }
        }

        /// <summary>
        /// The gun turned with the grip as one rigid body round its pivot (all in the frame, up is up): sideways by the angle the grip
        /// went round the upright axis, then up and down by the angle it went round the gun's own across axis. Where the grip sits
        /// (nearly) on an axis, that axis's turn is the hand's own instead.
        /// </summary>
        internal static Vector3 Swing(Vector3 aim0, Vector3 grip0, Vector3 grip1, Quaternion handTurn, Vector3 up)
        {
            Vector3 h0 = Vector3.ProjectOnPlane(grip0, up), h1 = Vector3.ProjectOnPlane(grip1, up);
            // The arm's swing from a full ShortArm out, the hand's own turn under half of it, blended between: a hard switch at ShortArm
            // jumped the aim when the palm crossed it (turret scout, 2026-12-02).
            float yawArm = Mathf.InverseLerp(ShortArm * 0.5f, ShortArm, Mathf.Min(h0.magnitude, h1.magnitude));
            float yaw = 0f;
            if (yawArm > 0f)
            {
                yaw = Vector3.SignedAngle(h0, h1, up) * yawArm;
            }
            if (yawArm < 1f)
            {
                Vector3 f = Vector3.ProjectOnPlane(handTurn * aim0, up);
                yaw += (f.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(Vector3.ProjectOnPlane(aim0, up), f, up) : 0f) * (1f - yawArm); // (the hand's own turn sideways)
            }
            Vector3 aimFlat = Vector3.ProjectOnPlane(aim0, up);
            Vector3 across = Vector3.Cross(up, aimFlat.sqrMagnitude > 1e-4f ? aimFlat.normalized : Mathf.Abs(Vector3.Dot(up, Vector3.forward)) < 0.9f ? Vector3.forward : Vector3.right); // the gun's right (never along up: a Z-up frame aimed straight up lost its pitch; scout)
            // The grip with the sideways turn taken off, against where it was, round the across axis.
            Vector3 unturned = Rotate(grip1, up, -yaw);
            Vector3 v0 = Vector3.ProjectOnPlane(grip0, across), v1 = Vector3.ProjectOnPlane(unturned, across);
            float pitchArm = Mathf.InverseLerp(ShortArm * 0.5f, ShortArm, Mathf.Min(v0.magnitude, v1.magnitude));
            float pitch = 0f;
            if (pitchArm > 0f)
            {
                pitch = Vector3.SignedAngle(v0, v1, across) * pitchArm;
            }
            if (pitchArm < 1f)
            {
                Vector3 f = Vector3.ProjectOnPlane(handTurn * aim0, across);
                pitch += (f.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(Vector3.ProjectOnPlane(aim0, across), f, across) : 0f) * (1f - pitchArm);
            }
            return Rotate(Rotate(aim0, across, pitch), up, yaw).normalized;
        }

        /// <summary>
        /// A vector turned round an axis by degrees (Unity's sense: clockwise looking down the axis), in plain arithmetic (Rodrigues):
        /// the offline tests run Swing outside the game, where Unity's native Quaternion.AngleAxis is not there.
        /// </summary>
        internal static Vector3 Rotate(Vector3 v, Vector3 axis, float degrees)
        {
            Vector3 k = axis.normalized;
            float a = degrees * Mathf.Deg2Rad; // (with Unity's own cross product this is AngleAxis's sense: up by 90 takes forward to right)
            float c = Mathf.Cos(a), s = Mathf.Sin(a);
            return v * c + Vector3.Cross(k, v) * s + k * (Vector3.Dot(k, v) * (1f - c));
        }

        /// <summary>The palms against the vehicle as both are drawn (VRRig poses the hands just before): read by the next Update.</summary>
        private readonly List<Transform> _markers = new List<Transform>();
        private readonly List<Vector3> _spots = new List<Vector3>(3);
        private Material _markerMat;

        /// <summary>
        /// Where to take hold: a small glow on each handle while a free hand is within 35 cm and the gun is not held, and on the
        /// cocking handle while the gun is empty (the handles are not drawn by the game: they were found by feel).
        /// </summary>
        private void Markers(bool held)
        {
            List<Vector3> spots = _spots;
            spots.Clear();
            foreach (Vector3 l in _handlesLocal)
            {
                spots.Add(_pivotT.TransformPoint(l)); // (a kept list: one made each frame before)
            }
            bool empty = ReloadsByHand(_gun) && _gun.ammo <= 0 && !_gun.reloading && (_gun.HasSpareAmmo() || _gun.HasInfiniteSpareAmmo()); // (its handle glows only where pulling it does something)
            if (empty)
            {
                spots.Add(CockPoint());
            }
            // (Markers gone with their scene, the vehicle left in a match that ended: dropped and made again. Kept, each frame threw at
            // the first, 145 times in the log of 2026-12-01, on the RAZORBACK's mounted gun.)
            for (int i = 0; i < _markers.Count; i++)
            {
                if (_markers[i] == null)
                {
                    _markers.RemoveAll(GoneMarker);
                    break;
                }
            }
            while (_markers.Count < spots.Count)
            {
                if (_markerMat == null)
                {
                    _markerMat = new Material(Shader.Find("Standard")) { color = new Color(1f, 0.85f, 0.35f, 1f) };
                    _markerMat.EnableKeyword("_EMISSION");
                    _markerMat.SetColor("_EmissionColor", new Color(0.9f, 0.7f, 0.25f));
                }
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Object.Destroy(g.GetComponent<Collider>());
                g.name = "RavenfieldVR handle marker";
                g.transform.localScale = Vector3.one * 0.025f;
                Renderer r = g.GetComponent<Renderer>();
                r.sharedMaterial = _markerMat;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _markers.Add(g.transform);
            }
            for (int i = 0; i < _markers.Count; i++)
            {
                // (Grown by the nearest free hand: nothing at 35 cm, full size at 10 cm, so a hand at the edge grows the glow instead of popping it on and off.)
                float near = i < spots.Count && (!held || empty && i == spots.Count - 1) ? NearestFreeHand(spots[i]) : float.MaxValue;
                bool show = near < 0.35f;
                _markers[i].gameObject.SetActive(show);
                if (show)
                {
                    _markers[i].position = spots[i];
                    _markers[i].localScale = Vector3.one * 0.025f * Mathf.Clamp01((0.35f - near) / 0.25f);
                }
            }
        }

        private static readonly System.Predicate<Transform> GoneMarker = t => t == null;

        private float NearestFreeHand(Vector3 at)
        {
            float best = float.MaxValue;
            foreach (VRHand hand in _rig.Hands)
            {
                if (hand != null && hand.Tracked && (hand.Role == HandRole.Free || _holding[(int)hand.Side]))
                {
                    best = Mathf.Min(best, Vector3.Distance(hand.Palm.position, at));
                }
            }
            return best;
        }

        private TextMesh _counter;
        private float _nextCount;

        /// <summary>For the vehicle check: the held gun's counter text (null: none shown).</summary>
        internal string CounterText => _counter != null && _counter.gameObject.activeSelf ? _counter.text : null;

        /// <summary>
        /// A held gun's rounds over its receiver, as a closed vehicle's readout shows them (the user's tanks' roof guns, the gun nests):
        /// rounds | spare, RELOAD when it waits for the cocking handle. Only while held; turned to the eyes.
        /// </summary>
        private void Counter(bool held)
        {
            if (!held || _gun == null || _gun.configuration == null || _pivotT == null || _rig.Head == null)
            {
                if (_counter != null && _counter.gameObject.activeSelf)
                {
                    _counter.gameObject.SetActive(false);
                }
                return;
            }
            if (_counter == null)
            {
                var go = new GameObject("RavenfieldVR gun counter");
                _counter = go.AddComponent<TextMesh>();
                Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                _counter.font = font;
                go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                _counter.anchor = TextAnchor.MiddleCenter;
                _counter.alignment = TextAlignment.Center;
                _counter.fontSize = 48;
                _counter.characterSize = 0.0022f;
                _counter.fontStyle = FontStyle.Bold;
                _counter.color = new Color(1f, 0.55f, 0.15f);
            }
            if (!_counter.gameObject.activeSelf)
            {
                _counter.gameObject.SetActive(true);
                _nextCount = 0f;
            }
            // (On the gun's right, just over the cocking handle, facing the eyes: over the receiver's middle it stood in the sight line.)
            Transform m = Muzzle();
            Vector3 at = CockPoint() + m.up * 0.05f;
            Vector3 toEyes = _rig.Head.position - at;
            _counter.transform.SetPositionAndRotation(at, toEyes.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(-toEyes, Vector3.up) : Quaternion.identity);
            if (Time.unscaledTime < _nextCount)
            {
                return;
            }
            _nextCount = Time.unscaledTime + 0.15f;
            string text = _gun.reloading ? "RELOADING"
                        : _gun.ammo <= 0 && ReloadsByHand(_gun) && (_gun.HasSpareAmmo() || _gun.HasInfiniteSpareAmmo()) ? "RELOAD"
                        : $"{_gun.ammo}  |  {(_gun.HasInfiniteSpareAmmo() ? "\u221E" : _gun.spareAmmo.ToString())}";
            if (_counter.text != text)
            {
                _counter.text = text;
            }
        }

        private void HideMarkers()
        {
            if (_counter != null)
            {
                _counter.gameObject.SetActive(false);
            }
            foreach (Transform m in _markers)
            {
                if (m != null)
                {
                    m.gameObject.SetActive(false);
                }
            }
        }

        public void BeforeRender()
        {
            Pins();
            if (_frame == null)
            {
                return;
            }
            foreach (VRHand hand in _rig.Hands)
            {
                _palmInFrame[(int)hand.Side] = InFrame(hand.Palm.position);
                _palmTurnInFrame[(int)hand.Side] = Quaternion.Inverse(_frame.rotation) * hand.Palm.rotation;
            }
            _palmFrame = _frame;
        }

        /// <summary>
        /// The holding hands drawn on the gun: each on the handle nearest its palm, the cocking hand on the cocking handle (sliding back
        /// with the pull, 10 cm at most). Let go, or no gun: back to the controller.
        /// </summary>
        private void Pins()
        {
            List<Vector3> handles = _frame != null && _pivotT != null && _gun != null && (_holding[0] || _holding[1]) ? HandlesNow() : null;
            foreach (VRHand hand in _rig.Hands)
            {
                if (hand == null)
                {
                    continue;
                }
                int i = (int)hand.Side;
                Vector3? at = null;
                if (handles != null && _holding[i] && handles.Count > 0)
                {
                    at = handles[HandleFor(i, handles)];
                }
                else if (_cockHand == i && _frame != null && _pivotT != null && _gun != null)
                {
                    // (As far back as it has been pulled, which is what reloads the gun; never past its home. From the knob itself, a hand
                    // that took it a few centimetres before it stood still for the first part of its pull.)
                    float back = Mathf.Clamp(Vector3.Dot(PalmInFrame(hand) - _cockStart, -AimNow()), 0f, 0.1f);
                    at = CockPoint() - Muzzle().forward * back;
                }
                CockpitPin.Set(this, hand, at);
            }
        }

        /// <summary>
        /// The handle a holding hand is drawn on: its nearest, but with both hands on a gun of two handles each its own (both drawn in
        /// one fist on the nearer handle otherwise): the pair of handles to hands with the shorter reach in all.
        /// </summary>
        private int HandleFor(int i, List<Vector3> handles)
        {
            Vector3 mine = _rig.Hands[i].PalmCentre;
            int nearest = 0;
            for (int k = 1; k < handles.Count; k++)
            {
                if ((handles[k] - mine).sqrMagnitude < (handles[nearest] - mine).sqrMagnitude)
                {
                    nearest = k;
                }
            }
            VRHand other = _rig.Hands[1 - i];
            if (handles.Count != 2 || !_holding[1 - i] || other == null)
            {
                return nearest;
            }
            Vector3 theirs = other.PalmCentre;
            float straight = (handles[0] - mine).magnitude + (handles[1] - theirs).magnitude;
            float crossed = (handles[1] - mine).magnitude + (handles[0] - theirs).magnitude;
            // (An exact tie: each hand by its side, left on the first. Both took the first handle there; scout.)
            return Mathf.Abs(straight - crossed) < 1e-5f ? Mathf.Min(i, 1) : straight < crossed ? 0 : 1;
        }

        private Vector3 InFrame(Vector3 world) => Quaternion.Inverse(_frame.rotation) * (world - _frame.position);

        private Vector3 AimNow() => (Quaternion.Inverse(_frame.rotation) * Muzzle().forward).normalized;

        private Vector3 PalmInFrame(VRHand hand) => _palmFrame == _frame ? _palmInFrame[(int)hand.Side] : InFrame(hand.Palm.position);

        private Quaternion PalmTurnInFrame(VRHand hand) =>
            _palmFrame == _frame ? _palmTurnInFrame[(int)hand.Side] : Quaternion.Inverse(_frame.rotation) * hand.Palm.rotation;

        /// <summary>The handles where they are now (world).</summary>
        internal List<Vector3> HandlesWorld()
        {
            var list = new List<Vector3>(2);
            if (_pivotT != null)
            {
                foreach (Vector3 l in _handlesLocal)
                {
                    list.Add(_pivotT.TransformPoint(l));
                }
            }
            return list;
        }

        private readonly List<Vector3> _handlesNow = new List<Vector3>(2);

        /// <summary>As <see cref="HandlesWorld"/>, into one list kept for it (asked every frame by the pins and the cocking handle: two new
        /// lists a frame; scout). Read before the next call.</summary>
        private List<Vector3> HandlesNow()
        {
            _handlesNow.Clear();
            if (_pivotT != null)
            {
                foreach (Vector3 l in _handlesLocal)
                {
                    _handlesNow.Add(_pivotT.TransformPoint(l));
                }
            }
            return _handlesNow;
        }

        internal bool MadeHandles => _madeHandles;

        /// <summary>For the vehicle check: where the hands want the gun (world), null when not held.</summary>
        internal Vector3? WantedWorld => _aim != null && _frame != null ? _frame.rotation * _aim.Value : (Vector3?)null;

        private float HandleDistance(Vector3 palm)
        {
            float best = float.MaxValue;
            foreach (Vector3 l in _handlesLocal)
            {
                best = Mathf.Min(best, Vector3.Distance(palm, InFrame(_pivotT.TransformPoint(l))));
            }
            return best;
        }

        // ---- reloading by hand ---------------------------------------------------------------------------------------------

        private const float CockReach = 0.13f, CockPull = 0.07f;
        private int _cockHand = -1;
        private Vector3 _cockStart;
        private bool _cockPulled, _toldEmpty;
        private static bool _reloadAllowed;

        /// <summary>
        /// This gun is reloaded by hand (taken by its handles, Manual reload, and it has a magazine to run dry: a gun with no
        /// magazine size never needs it). The user, 2026-11-15: "reloadable manually or if not needed to reload, then its not needed".
        /// </summary>
        internal static bool ReloadsByHand(Weapon gun) =>
            Governs(gun) && VRConfig.ReloadNow == ReloadMode.Manual && gun.configuration != null && gun.configuration.ammo > 0;

        /// <summary>The reload button on a gun that is reloaded by its cocking handle: how it is done, said. False on any other.</summary>
        internal static bool TellHandle()
        {
            Weapon gun = Instance != null ? Instance._gun : null;
            if (gun == null || !ReloadsByHand(gun))
            {
                return false;
            }
            if (!gun.reloading && gun.ammo < gun.configuration.ammo)
            {
                UI.UISystem.Instance?.Notice?.Show("Pull the cocking handle on the gun's right side back to reload.", 3f);
            }
            return true;
        }

        /// <summary>The game's own reload of a gun reloaded by hand waits for the hand (not its automatic one, nor the reload key).</summary>
        internal static bool HoldsReload(Weapon gun) => ReloadsByHand(gun) && !_reloadAllowed;

        private static void ReloadNow(Weapon gun)
        {
            if (gun.reloading || gun.ammo >= gun.configuration.ammo)
            {
                return;
            }
            if (!gun.HasSpareAmmo() && !gun.HasInfiniteSpareAmmo())
            {
                UI.UISystem.Instance?.Notice?.Show("No spare ammunition for this gun.", 3f);
                return;
            }
            _reloadAllowed = true;
            try
            {
                gun.Reload();
            }
            finally
            {
                _reloadAllowed = false;
            }
        }

        /// <summary>The cocking handle: the receiver's right side, between the handles and the pivot (world).</summary>
        private Vector3 CockPoint()
        {
            Transform m = Muzzle();
            Vector3 handles = Vector3.zero;
            List<Vector3> hs = HandlesNow();
            foreach (Vector3 h in hs)
            {
                handles += h;
            }
            handles = hs.Count > 0 ? handles / hs.Count : _pivotT.position - m.forward * 0.4f;
            return Vector3.Lerp(handles, _pivotT.position, 0.4f) + m.right * 0.12f + m.up * 0.04f;
        }

        /// <summary>For the vehicle check: where the cocking handle is (world).</summary>
        internal Vector3 CockPointWorld => _gun != null && _pivotT != null ? CockPoint() : Vector3.zero;

        // ---- hands ---------------------------------------------------------------------------------------------------------

        private static void Take(VRHand hand)
        {
            hand.Role = HandRole.Cockpit;
            hand.Model.CockpitStick = true; // (the fist round a grip)
            VRInput.Consume(DigitalAction.Grab, hand.Side);
        }

        private static void Free(VRHand hand)
        {
            if (hand.Role == HandRole.Cockpit)
            {
                hand.Role = HandRole.Free;
            }
            hand.Model.CockpitStick = false;
        }

        internal bool Held => _holding[0] || _holding[1];

        /// <summary>That hand holds the mounted gun by a handle (its trigger fires it).</summary>
        internal static bool HoldsWith(Hand side) => Instance != null && Instance._gun != null && (int)side < 2 && Instance._holding[(int)side];

        /// <summary>A shot of the held gun: a short hard buzz in each hand on it.</summary>
        internal static void Kick()
        {
            if (Instance == null)
            {
                return;
            }
            foreach (VRHand hand in Instance._rig.Hands)
            {
                if (hand != null && Instance._holding[(int)hand.Side])
                {
                    hand.Haptic(0.025f, 70f, 0.7f);
                }
            }
        }

        /// <summary>The rig is gone (VR off): nothing held, no gun governed (its flat aim and reload the game's own again).</summary>
        public void Destroy()
        {
            ReleaseAll();
            CockpitPin.ClearAll(this, _rig.Hands);
            foreach (Transform m in _markers)
            {
                if (m != null)
                {
                    Object.Destroy(m.gameObject);
                }
            }
            _markers.Clear();
            if (_markerMat != null)
            {
                Object.Destroy(_markerMat);
            }
            if (_counter != null)
            {
                Object.Destroy(_counter.gameObject);
                _counter = null;
            }
            _seat = null;
            _gun = null;
            _frame = null;
            _pivotT = null;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void ReleaseAll()
        {
            HideMarkers();
            _toldEmpty = false; // (the next gun's empty notice its own: an empty one left kept the next empty one quiet; scout)
            for (int i = 0; i < 2; i++)
            {
                VRHand hand = _rig.Hands[i];
                if (hand != null && (_holding[i] || _cockHand == i))
                {
                    Free(hand);
                }
                _holding[i] = false;
            }
            _cockHand = -1;
            _aim = null;
            _heldCount = -1;
        }
    }
}
