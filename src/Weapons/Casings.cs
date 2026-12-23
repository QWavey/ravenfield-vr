using System.Collections.Generic;
using RavenfieldVR.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// Spent cases you can see land, as in Boneworks: a self-loading gun throws a brass case out of its ejection port with
    /// every shot, a bolt or pump throws the case (or the live round) out when it is worked, a revolver or a break-action
    /// drops its fired cases when opened. They tumble, bounce with a tink and lie on the ground for a while (40 at most,
    /// the oldest go first). Only for weapons that eject cases in the flat game (they have casing particles, which the
    /// held weapon no longer shows): an energy weapon stays clean.
    /// </summary>
    internal static class Casings
    {
        private const int Max = 46;
        /// <summary>Beyond this many the oldest begin to go, so a burst finds room without taking one in plain view.</summary>
        private const int Roomy = 40;
        /// <summary>How long a case takes to go: it shrinks away (at once, it blinked out on the ground before the player).</summary>
        private const float GoSeconds = 0.3f;
        private const float Lifetime = 25f;

        /// <summary>
        /// What a gun's rounds are by its build; values from <see cref="Named"/> on are its own cartridge (<see cref="Cartridges.All"/>'s place
        /// after it), where GunPhysicsTable.cs knows what the gun fires. Pistol, Rifle and Heavy are drawn as 9x19, 5.56x45 and 7.62x51.
        /// </summary>
        private enum Kind { Pistol, Rifle, Heavy, Shell }

        private const int Named = 4;

        /// <summary>The cartridge of <paramref name="kind"/> (not a shell's).</summary>
        private static ref readonly Cartridge CartridgeOf(Kind kind) => ref Cartridges.All[(int)kind >= Named ? (int)kind - Named
            : Cartridges.IndexOf(kind == Kind.Pistol ? "9x19" : kind == Kind.Heavy ? "7.62x51" : "5.56x45")];

        /// <summary>The gun's own cartridge where the table knows it, else <paramref name="kind"/>; a shell stays a shell.</summary>
        private static Kind Own(Kind kind, WeaponRigData d)
        {
            int own = kind == Kind.Shell || d == null ? -1 : GunPhysics.RoundOf(d.Key);
            return own >= 0 ? (Kind)(Named + own) : kind;
        }

        /// <summary>One case object, made once and used again (a shot used to build and later destroy six objects).</summary>
        internal sealed class Case
        {
            public GameObject Go;
            public float Born;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public CapsuleCollider Collider;
            public Rigidbody Body;
            public CaseSound Sound;
            /// <summary>A shotgun's shell, not a cartridge.</summary>
            public bool Shell;
            /// <summary>Since when it is going (shrinking away); -1: it is not. And its size.</summary>
            public float GoingSince = -1f;
            public Vector3 Size = Vector3.one;
            /// <summary>A live round (it can be loaded into a magazine by hand: HandLoading), not a fired case.</summary>
            public bool Live;
            /// <summary>In a hand (HandLoading): kinematic, its collider off, not put away for its age.</summary>
            public bool Held;
            /// <summary>The hand it is in while <see cref="Held"/>.</summary>
            public Rig.VRHand Holder;
            /// <summary>Whose a live round is (the weapon's analysis key): it goes into that weapon's magazines only; null for none.</summary>
            public string Key;
            /// <summary>The reserve a live round came out of: it goes back there when it is put away unused (null: lost, as one racked out).</summary>
            public AmmoState Owner;
            /// <summary>
            /// Lost to the count when it came out (a double barrel's live shell, LoseRoundOnRack): back to its reserve only when put in the pouch
            /// by hand, never by being cleared away. Cleared away after its 25 s, or the oldest of 40, every opening gave a round back for
            /// nothing (ammo scout, 2026-12-01).
            /// </summary>
            public bool PouchOnly;
            /// <summary>The gun's own round or shell's turn onto the made pieces' frame (identity for a made one): held, it is kept.</summary>
            public Quaternion Turn = Quaternion.identity;
            /// <summary>
            /// In its hand's palm behind the round in the fingers (HandLoading's handful): held, though the hand's Held is that other one.
            /// </summary>
            public bool Palmed;
        }

        private static readonly List<Case> Alive = new List<Case>();
        /// <summary>Cases put away (switched off), ready for the next shot.</summary>
        private static readonly List<Case> Idle = new List<Case>();
        private static Mesh[] _meshes, _liveMeshes;
        private static Material _brass, _copper, _hull, _steel;
        // The renderer copies the list it is given: one shared list per look, not a new one per shot.
        private static Material[] _caseMats, _liveMats, _shellMats, _steelCaseMats, _steelLiveMats;
        private static PhysicMaterial _bounce;

        private static Material[] MaterialsFor(Kind kind, bool live) => kind == Kind.Shell ? _shellMats
            : CartridgeOf(kind).Steel ? live ? _steelLiveMats : _steelCaseMats : live ? _liveMats : _caseMats;

        /// <summary>The kind's mesh, made the first time it is asked for: the empty case, or with its bullet.</summary>
        private static Mesh MeshOf(Kind kind, bool live)
        {
            EnsureAssets();
            Mesh[] made = live ? _liveMeshes : _meshes;
            int i = (int)kind;
            if (made[i] == null)
            {
                if (kind == Kind.Shell)
                {
                    // 12 gauge: the hull, its mouth a little drawn in, and the brass head.
                    _meshes[i] = _liveMeshes[i] = Lathe(new[] { 0f, 0f, 0.07f, 0.07f }, new[] { 0f, 0.0105f, 0.0102f, 0.0094f }, 0.016f, null, null);
                }
                else
                {
                    ref readonly Cartridge c = ref CartridgeOf(kind);
                    c.Outline(out float[] z, out float[] r);
                    if (live)
                    {
                        c.BulletOutline(out float[] bulletZ, out float[] bulletR);
                        made[i] = Lathe(z, r, 0f, bulletZ, bulletR);
                    }
                    else
                    {
                        made[i] = Lathe(z, r, 0f, null, null);
                    }
                }
            }
            return made[i];
        }

        /// <summary>
        /// A shotgun's own shell for the shells it throws out: the biggest plain mesh of its shell part (the hull, not its
        /// crimp or head), with its materials and its size in the world, and the turn from a made shell's length (z) onto its own.
        /// </summary>
        private sealed class OwnShell
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Vector3 Scale;
            public Quaternion Turn;
            public int Axis;
            /// <summary>What is drawn, in the mesh's frame, where it is less than the mesh (a case whose bullet is a hidden submesh).</summary>
            public Bounds Box;
            public bool HasBox;

            public Bounds Drawn => HasBox ? Box : Mesh.bounds;
        }

        /// <summary>Per weapon (null where it has no shell of its own to show).</summary>
        private static readonly Dictionary<string, OwnShell> OwnShells = new Dictionary<string, OwnShell>();
        /// <summary>A content reload: the shells' meshes of the old weapons let go (keyless guns added one a spawn; leak scout, 2026-12-01).</summary>
        internal static void ClearOwnShells()
        {
            OwnShells.Clear();
            OwnRounds.Clear();
            NoneFoundRound.Clear();
            NoneFoundShell.Clear();
            CaseFailed.Clear();
            OwnCases.Clear(); // (their cut meshes not destroyed: a case lying on the ground still draws one; small, one a gun)
            FallbackKeys.Clear(); // (a keyless gun's made key per instance: kept, they outlived every content reload; wave 35)
        }

        /// <summary>
        /// The gun's own shell for its thrown shells, when its shell part (the reload's, or the one in its chamber) is a shell's
        /// size and drawn by a plain mesh: they were the mod's made 12-gauge shell on every shotgun (user, 2026-10-22: "shotguns
        /// are not displayed with their real shells"). Read at its real size: hidden while held, it is scaled to nothing.
        /// </summary>
        private static OwnShell OwnShellOf(HeldWeapon held, Kind kind) => OwnShellOf(held.ActiveRig, kind);

        /// <summary>
        /// The gun's own shell (as it throws them) for the hand, its length along <paramref name="insertLocal"/>, centred on the
        /// root; null where it has none. The hand's copy of the shell part drew nothing where the part waits switched off (the BRYSON
        /// 800's), and the made 12-gauge one was held (the user, 2026-11-23: "shells (which are not the same as the guns model btw)").
        /// </summary>
        internal static GameObject HeldOwnShell(WeaponRig rig, Vector3 insertLocal, Vector3 frontLocal, out Bounds bounds)
        {
            bounds = default;
            OwnShell own = rig != null ? OwnShellOf(rig, Kind.Shell) : null;
            if (own == null || own.Mesh == null)
            {
                return null;
            }
            var root = new GameObject("RavenfieldVR Shell");
            var piece = new GameObject("shell");
            piece.transform.SetParent(root.transform, false);
            piece.AddComponent<MeshFilter>().sharedMesh = own.Mesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = own.Materials;
            Vector3 scale = new Vector3(Mathf.Abs(own.Scale.x), Mathf.Abs(own.Scale.y), Mathf.Abs(own.Scale.z));
            // Its long axis (own.Turn takes it onto z) along the way in, its front as the prop's front.
            Vector3 up = Mathf.Abs(Vector3.Dot(insertLocal.normalized, frontLocal.normalized)) > 0.95f ? Vector3.up : frontLocal;
            Quaternion rot = Quaternion.LookRotation(insertLocal, up) * own.Turn;
            piece.transform.localRotation = rot;
            piece.transform.localScale = scale;
            piece.transform.localPosition = -(rot * Vector3.Scale(own.Mesh.bounds.center, scale));
            Vector3 size = Vector3.Scale(own.Mesh.bounds.size, scale);
            float length = size[own.Axis];
            float width = (size.x + size.y + size.z - length) * 0.5f;
            Quaternion along = Quaternion.LookRotation(insertLocal, up);
            Vector3 b = along * new Vector3(width, width, length);
            bounds = new Bounds(Vector3.zero, new Vector3(Mathf.Abs(b.x), Mathf.Abs(b.y), Mathf.Abs(b.z)));
            return root;
        }

        /// <summary>The gun's own shell, or for a rifle or pistol its own round: whole while live, its case (the bullet cut off) once fired.</summary>
        private static OwnShell OwnShellOf(WeaponRig rig, Kind kind, bool live)
        {
            if (kind == Kind.Shell)
            {
                return OwnShellOf(rig, kind);
            }
            return rig != null ? OwnRoundOf(rig, live) : null;
        }

        private static readonly Dictionary<string, OwnShell> OwnRounds = new Dictionary<string, OwnShell>();
        private static readonly Dictionary<string, OwnShell> OwnCases = new Dictionary<string, OwnShell>();
        // A keyless gun's key is built once per id, not every frame of a press check (Tasks 433)
        private static readonly Dictionary<int, string> FallbackKeys = new Dictionary<int, string>();
        private static string FallbackKey(int id)
        {
            if (!FallbackKeys.TryGetValue(id, out string key))
            {
                key = "#" + id;
                FallbackKeys[id] = key;
            }
            return key;
        }

        /// <summary>
        /// A gun where no own round (or shell) was found: looked for again after 15 s, four times at most. Kept as none for good, one look made
        /// while its parts were not drawn yet (the warm-up, a magazine out) gave the made round for the whole session (round scout).
        /// </summary>
        private static readonly Dictionary<string, KeyValuePair<float, int>> NoneFoundRound = new Dictionary<string, KeyValuePair<float, int>>();
        private static readonly Dictionary<string, KeyValuePair<float, int>> NoneFoundShell = new Dictionary<string, KeyValuePair<float, int>>();

        private static readonly HashSet<string> CaseFailed = new HashSet<string>();

        // (Two tables keyed by the gun's own key: a "r:"/"s:" prefix built a string at every shot of a gun with no own round; perf scout.)
        private static bool LookAgain(Dictionary<string, KeyValuePair<float, int>> noneFound, string key)
        {
            if (!noneFound.TryGetValue(key, out KeyValuePair<float, int> last))
            {
                return true;
            }
            return last.Value < 4 && Time.unscaledTime - last.Key >= 15f;
        }

        private static void Found(Dictionary<string, KeyValuePair<float, int>> noneFound, string key, OwnShell own)
        {
            if (own != null)
            {
                noneFound.Remove(key);
                return;
            }
            noneFound.TryGetValue(key, out KeyValuePair<float, int> last);
            noneFound[key] = new KeyValuePair<float, int>(Time.unscaledTime, last.Value + 1);
        }

        /// <summary>A single round's name, as the analyzer's.</summary>
        private static readonly System.Text.RegularExpressions.Regex RoundPieceName = new System.Text.RegularExpressions.Regex(
            @"\b(bullets?|rounds?|cartridges?|shells?|ammo)\b|子弹|弹头", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>A magazine's own pieces that are no round, though round-shaped: the follower plate, the spring, the base or floor
        /// plate. The FNX-45's 'Follower' (3.5 cm) was taken for its round, and its fired cases, cut from that plate, did not show
        /// (user, 2026-12-03: "on some pistol variants the shot out bullets dont render").</summary>
        private static readonly System.Text.RegularExpressions.Regex NotRoundPieceName = new System.Text.RegularExpressions.Regex(
            @"follower|spring|feder|plate|floor|(?<![a-z])base|bottom|butt ?pad|托弹|弹簧|托板|底板|弹匣底", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// The gun's own round, found in its magazine (the round pieces a mod draws on top of it) or modelled on its bolt: the cases and
        /// rounds it throws out are that round, not the mod's made one of its class (the user, 2026-12-01: "rn we only have one standard
        /// for many which is bad ... detect the bullet from the modded or vanilla gun and use it"). Live: the round whole. Fired: its case,
        /// the round's mesh with its front 32% (the bullet) cut off. Null where the gun shows no round of its own (the made one, as before).
        /// </summary>
        private static OwnShell OwnRoundOf(WeaponRig rig, bool live)
        {
            string key = rig.Data.Key ?? FallbackKey(rig.GunBody.GetInstanceID()); // (built once per gun, not every frame of a press check; Tasks 433)
            Dictionary<string, OwnShell> cache = live ? OwnRounds : OwnCases;
            // (None cached: kept where the round was found and only its case could not be made (no use cutting it again every shot), else
            // looked for again a few times.)
            if (cache.TryGetValue(key, out OwnShell known)
                && (known != null ? known.Mesh != null : !LookAgain(NoneFoundRound, key) || !live && CaseFailed.Contains(key)))
            {
                return known;
            }
            OwnShell round = null;
            if (!OwnRounds.TryGetValue(key, out round) || round != null && round.Mesh == null || round == null && LookAgain(NoneFoundRound, key))
            {
                round = FindOwnRound(rig, key);
                OwnRounds[key] = round;
                Found(NoneFoundRound, key, round);
            }
            if (live)
            {
                return round;
            }
            OwnShell kase = round != null ? CaseOf(round) : null;
            OwnCases[key] = kase;
            if (round != null && kase == null)
            {
                CaseFailed.Add(key);
            }
            return kase;
        }

        private static readonly System.Text.RegularExpressions.Regex BulletWord = new System.Text.RegularExpressions.Regex(
            @"\b(bullets?|rounds?|ammo)\b|子弹|弹头", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// The gun's own round (or shell) and its case looked for when the weapon is warmed up for the loadout: a round taken from the pouch
        /// or loaded by hand before the gun's first shot was the made one (only ejects looked for the gun's own; round scout, 2026-12-03).
        /// </summary>
        internal static void PrewarmOwn(WeaponRig rig, Weapon weapon)
        {
            if (rig == null || rig.GunBody == null || weapon == null || weapon.configuration == null)
            {
                return;
            }
            try
            {
                Kind kind = KindOf(rig, weapon);
                if (kind == Kind.Shell)
                {
                    OwnShellOf(rig, kind);
                }
                else
                {
                    OwnRoundOf(rig, true);
                    OwnRoundOf(rig, false);
                }
            }
            catch (System.Exception e)
            {
                Log.ExceptionOnce("ownround-prewarm", e);
            }
        }

        /// <summary>A round's cross-section is round: its two short sides within a factor of two of each other. A follower or a lip
        /// is a flat plate (the FNX-45's 'Follower'). Pure: the offline tests check it.</summary>
        internal static bool RoundSection(Vector3 size)
        {
            float a = Mathf.Abs(size.x), b = Mathf.Abs(size.y), c = Mathf.Abs(size.z);
            float longest = Mathf.Max(a, Mathf.Max(b, c)), shortest = Mathf.Min(a, Mathf.Min(b, c)), middle = a + b + c - longest - shortest;
            return middle > 0f && shortest >= middle * 0.5f;
        }

        /// <summary>The tilted path only for a round named as one (bullet, round, cartridge), not an ammo counter, a round sight, a shell
        /// deflector or a box: those can have a round's box too (review, 2026-12-04).</summary>
        private static bool TiltedRoundName(string a, string b)
        {
            foreach (string n in new[] { a, b })
            {
                if (n != null && TiltedRoundWord.IsMatch(n) && !NotTiltedRoundWord.IsMatch(n))
                {
                    return true;
                }
            }
            return false;
        }

        private static readonly System.Text.RegularExpressions.Regex TiltedRoundWord = new System.Text.RegularExpressions.Regex(
            @"\b(bullets?|rounds?|cartridges?)\b|子弹|弹头", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static readonly System.Text.RegularExpressions.Regex NotTiltedRoundWord = new System.Text.RegularExpressions.Regex(
            @"counter|sight|guide|deflector|box|belt|indicator|window|display|link", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        /// <summary>
        /// A round named so, measured by its box while it lies tilted in the magazine as pistol rounds do: the FNX-45's 'Bullet .45 Auto'
        /// (3.2 cm long, 1.2 across, nose up about 20 degrees) has a 3.5 x 2.35 x 1.4 cm box and failed the slim-box test, so the
        /// follower beside it was taken. Up to 2.8 cm across its tilt, still clearly longer than that. Pure: the offline tests check it.
        /// </summary>
        internal static bool TiltedRoundShaped(Vector3 size)
        {
            float a = Mathf.Abs(size.x), b = Mathf.Abs(size.y), c = Mathf.Abs(size.z);
            float longest = Mathf.Max(a, Mathf.Max(b, c)), shortest = Mathf.Min(a, Mathf.Min(b, c)), middle = a + b + c - longest - shortest;
            return shortest > 0.004f && shortest < 0.016f && middle < 0.028f && longest >= middle * 1.3f && longest < 0.09f;
        }

        private static OwnShell FindOwnRound(WeaponRig rig, string key)
        {
            var places = new List<Transform>();
            if (rig.Magazine != null)
            {
                places.Add(rig.Magazine);
            }
            foreach (Transform m in rig.MagazineParts)
            {
                if (m != null)
                {
                    places.Add(m);
                }
            }
            int fromMagazine = places.Count;
            if (rig.Bolt != null)
            {
                places.Add(rig.Bolt);
            }
            if (rig.Slide != null)
            {
                places.Add(rig.Slide);
            }
            // Last: a round named so anywhere on the gun (a chambered round, a reload's spare round, a loose one on the receiver). The
            // M4/G17/MP9 of the user's play had none in the magazine or on the bolt and threw the made ones (the user, 2026-12-02).
            if (rig.GunBody != null)
            {
                places.Add(rig.GunBody);
            }
            Renderer best = null;
            Mesh bestMesh = null;
            Vector3 bestScale = Vector3.one;
            float bestLength = 0f;
            bool bestNamed = false;
            Vector3[] hidden = rig.ShowMagazineForCopy(); // (the magazine scaled to nothing while held: read at its real size)
            try
            {
                for (int i = 0; i < places.Count; i++)
                {
                    foreach (Renderer f in places[i].GetComponentsInChildren<Renderer>(true))
                    {
                        // A plain mesh or a skinned one (the MW guns' rounds are skinned: drawn in their bind pose, as a round is).
                        Mesh m = f is MeshRenderer ? f.GetComponent<MeshFilter>()?.sharedMesh : f is SkinnedMeshRenderer smr ? smr.sharedMesh : null;
                        if (m == null || rig.ArmRenderers != null && System.Array.IndexOf(rig.ArmRenderers, f) >= 0)
                        {
                            continue;
                        }
                        Vector3 lossy = f.transform.lossyScale;
                        lossy = new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
                        Vector3 size = Vector3.Scale(m.bounds.size, lossy);
                        bool named = RoundPieceName.IsMatch(f.name) || RoundPieceName.IsMatch(m.name);
                        // (On the bolt only one named as a round: its carrier's small pieces are round-shaped too.)
                        if (!(MagazineProp.RoundShaped(size) || named && TiltedRoundShaped(size) && TiltedRoundName(f.name, m.name)) || i >= fromMagazine && !named
                            || !named && (NotRoundPieceName.IsMatch(f.name) || NotRoundPieceName.IsMatch(m.name) || !RoundSection(size)))
                        {
                            continue;
                        }
                        float length = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                        if (length < 0.015f || length > 0.09f)
                        {
                            continue;
                        }
                        if (places[i] == rig.GunBody && ((size.x + size.y + size.z - length) * 0.5f > 0.016f || ShellPieceName.IsMatch(f.name) && !BulletWord.IsMatch(f.name)))
                        {
                            continue; // (on the gun at large: no shotgun shell of an underbarrel launcher; round scout)
                        }
                        // A named round first, then the longest (a round over a stray small part).
                        if (best == null || named && !bestNamed || named == bestNamed && length > bestLength)
                        {
                            best = f;
                            bestMesh = m;
                            bestScale = lossy;
                            bestLength = length;
                            bestNamed = named;
                        }
                    }
                }
            }
            finally
            {
                rig.RestoreMagazineScales(hidden);
            }
            if (best == null)
            {
                Log.InfoOnce("ownround:" + key, $"Rounds thrown by {key}: the made ones of its class (no round of its own found in its magazine or on its bolt).");
                return null;
            }
            Mesh mesh = bestMesh;
            Vector3 sized = Vector3.Scale(mesh.bounds.size, bestScale);
            int axis = sized.x >= sized.y && sized.x >= sized.z ? 0 : sized.y >= sized.z ? 1 : 2;
            Vector3 along = Vector3.zero;
            if (mesh.isReadable)
            {
                along[axis] = TipSign(mesh, axis);
            }
            else if (BulletSubMesh(mesh, axis, out float sign) >= 0)
            {
                along[axis] = sign;
            }
            else
            {
                // One piece that cannot be read: a round in a magazine or a chamber points its bullet at the muzzle (it was a coin toss).
                Vector3 unit = Vector3.zero;
                unit[axis] = 1f;
                along[axis] = Vector3.Dot(best.transform.TransformDirection(unit), rig.AimWorld) >= 0f ? 1f : -1f;
            }
            Log.InfoOnce("ownround:" + key, $"Rounds thrown by {key}: its own '{best.name}' ({bestLength * 100f:0.0} cm, "
                + (mesh.isReadable ? "readable" : "not readable, " + mesh.subMeshCount + " submesh(es)") + "), its cases the same with the bullet off.");
            return new OwnShell
            {
                Mesh = mesh, Materials = best.sharedMaterials, Scale = bestScale,
                Turn = Quaternion.FromToRotation(along, Vector3.forward), Axis = axis,
            };
        }

        /// <summary>Which end of a round's long axis is its bullet: the narrower one (+1 or -1). An unreadable mesh: +1.</summary>
        private static float TipSign(Mesh mesh, int axis)
        {
            if (!mesh.isReadable)
            {
                return 1f;
            }
            Vector3[] v = mesh.vertices;
            Bounds b = mesh.bounds;
            float lo = b.min[axis], len = Mathf.Max(1e-6f, b.size[axis]);
            float wideLo = 0f, wideHi = 0f;
            int nLo = 0, nHi = 0;
            foreach (Vector3 p in v)
            {
                float t = (p[axis] - lo) / len;
                Vector3 off = p - b.center;
                off[axis] = 0f;
                if (t < 0.15f)
                {
                    wideLo += off.magnitude;
                    nLo++;
                }
                else if (t > 0.85f)
                {
                    wideHi += off.magnitude;
                    nHi++;
                }
            }
            if (nLo == 0 || nHi == 0)
            {
                return 1f;
            }
            return wideHi / nHi <= wideLo / nLo ? 1f : -1f;
        }

        /// <summary>A round's case: its mesh's triangles behind 68% of its length from the base (the bullet's end left), made once a gun.
        /// Null for a mesh that cannot be read (the made case then).</summary>
        private static OwnShell CaseOf(OwnShell round)
        {
            Mesh mesh = round.Mesh;
            if (mesh == null)
            {
                return null;
            }
            if (!mesh.isReadable)
            {
                // Mods' meshes mostly cannot be read (their bundles drop the CPU copy), and every fired case was the made one (the user,
                // 2026-12-02: "not the real bullet comes out but a predefined ones ... bullet cases"). Its bullet as a submesh of its own:
                // that submesh drawn with nothing. One piece: the round itself (the gun's own look, the bullet on).
                return UnreadableCase(round);
            }
            Vector3[] v = mesh.vertices;
            Bounds b = mesh.bounds;
            int axis = round.Axis;
            // The base is the end away from the bullet (Turn takes the bullet's end onto +z).
            float tipSign = Mathf.Sign((round.Turn * (axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward)).z);
            float lo = b.min[axis], len = Mathf.Max(1e-6f, b.size[axis]);
            var keepVert = new bool[v.Length];
            for (int i = 0; i < v.Length; i++)
            {
                float t = (v[i][axis] - lo) / len; // 0 at the min end
                float fromBase = tipSign > 0f ? t : 1f - t;
                keepVert[i] = fromBase <= 0.68f;
            }
            var cut = new Mesh { name = mesh.name + " (case)", indexFormat = mesh.indexFormat }; // (a round over 65535 vertices: refused in 16 bits)
            cut.vertices = v;
            if (mesh.normals.Length == v.Length) cut.normals = mesh.normals;
            if (mesh.uv.Length == v.Length) cut.uv = mesh.uv;
            cut.subMeshCount = mesh.subMeshCount;
            int kept = 0;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                if (mesh.GetTopology(sm) != MeshTopology.Triangles)
                {
                    cut.SetTriangles(new int[0], sm);
                    continue;
                }
                int[] tris = mesh.GetTriangles(sm);
                var keep = new List<int>(tris.Length);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    if (keepVert[tris[i]] && keepVert[tris[i + 1]] && keepVert[tris[i + 2]])
                    {
                        keep.Add(tris[i]);
                        keep.Add(tris[i + 1]);
                        keep.Add(tris[i + 2]);
                    }
                }
                kept += keep.Count / 3;
                cut.SetTriangles(keep, sm);
            }
            if (kept < 4)
            {
                Object.Destroy(cut);
                return null;
            }
            cut.RecalculateBounds();
            return new OwnShell { Mesh = cut, Materials = round.Materials, Scale = round.Scale, Turn = round.Turn, Axis = round.Axis };
        }

        private static Material _nothing;

        /// <summary>A material that draws nothing (alpha 0, blended, no depth): a submesh given it is hidden.</summary>
        private static Material Nothing()
        {
            if (_nothing == null)
            {
                Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("UI/Default");
                if (sh == null)
                {
                    return null;
                }
                _nothing = new Material(sh) { name = "RavenfieldVR Nothing", color = new Color(0f, 0f, 0f, 0f) };
                Object.DontDestroyOnLoad(_nothing);
            }
            return _nothing;
        }

        /// <summary>
        /// The submesh that is a round's bullet, read from the submeshes' boxes alone (no vertices needed): the one at an end of its long axis,
        /// shorter than 60% of the round, the others behind it. -1: none (one piece). <paramref name="tipSign"/>: which end the bullet is at.
        /// </summary>
        private static int BulletSubMesh(Mesh mesh, int axis, out float tipSign)
        {
            tipSign = 1f;
            if (mesh == null || mesh.subMeshCount < 2)
            {
                return -1;
            }
            try
            {
                Bounds all = mesh.bounds;
                float len = Mathf.Max(1e-6f, all.size[axis]);
                int best = -1;
                float bestOut = 0f, bestWidth = float.MaxValue;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    Bounds b = mesh.GetSubMesh(i).bounds;
                    // A bullet's share of a round's length: 15-60% (a primer or a rim ring at the base is less, and is no bullet).
                    if (b.size[axis] < 0.15f * len || b.size[axis] > 0.6f * len)
                    {
                        continue;
                    }
                    float off = (b.center[axis] - all.center[axis]) / len; // -0.5..0.5
                    // At an end: its far side within 5% of the round's end. The narrowest such piece (the bullet is narrower than its
                    // case: by the longest, a case of its own 60% long at the other end won and the round was cut wrong way round;
                    // round scout), the longer of two as wide.
                    float far = off > 0f ? all.max[axis] - b.max[axis] : b.min[axis] - all.min[axis];
                    float width = Mathf.Max(b.size[(axis + 1) % 3], b.size[(axis + 2) % 3]);
                    bool narrower = width < bestWidth * 0.95f, asWide = width <= bestWidth * 1.05f;
                    if (Mathf.Abs(off) > 0.15f && far < 0.05f * len && (narrower || asWide && b.size[axis] > bestOut))
                    {
                        best = i;
                        bestOut = b.size[axis];
                        bestWidth = width;
                        tipSign = off > 0f ? 1f : -1f;
                    }
                }
                return best;
            }
            catch (System.Exception)
            {
                return -1;
            }
        }

        private static OwnShell UnreadableCase(OwnShell round)
        {
            Mesh mesh = round.Mesh;
            int bullet = BulletSubMesh(mesh, round.Axis, out float _);
            Material nothing = bullet >= 0 ? Nothing() : null;
            if (bullet < 0 || nothing == null)
            {
                return round; // (the gun's own round, whole: closer to its case than the made brass)
            }
            var mats = new Material[mesh.subMeshCount];
            Bounds box = default;
            bool any = false;
            for (int i = 0; i < mats.Length; i++)
            {
                Material own = round.Materials != null && round.Materials.Length > 0 ? round.Materials[Mathf.Min(i, round.Materials.Length - 1)] : null;
                mats[i] = i == bullet ? nothing : own;
                if (i != bullet)
                {
                    Bounds b = mesh.GetSubMesh(i).bounds;
                    if (any)
                    {
                        box.Encapsulate(b);
                    }
                    else
                    {
                        box = b;
                        any = true;
                    }
                }
            }
            return new OwnShell
            {
                Mesh = mesh, Materials = mats, Scale = round.Scale, Turn = round.Turn, Axis = round.Axis,
                Box = any ? box : mesh.bounds, HasBox = any,
            };
        }

        /// <summary>A shotgun shell's name (the BRYSON's '霰弹' = shotgun shell).</summary>
        private static readonly System.Text.RegularExpressions.Regex ShellPieceName = new System.Text.RegularExpressions.Regex(
            @"\b(shells?|buck(shot)?|slugs?|12ga|12g|cartridges?)\b|霰弹|弹壳", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        private static OwnShell OwnShellOf(WeaponRig rig, Kind kind)
        {
            if (kind != Kind.Shell || rig == null || rig.GunBody == null)
            {
                return null;
            }
            bool fromPart = rig.Magazine != null && WeaponAnalyzer.ShellSized(rig.Data.AnalysedMagBounds); // (the analysed box, as KindOf: a copy's box classed it a shell gun and missed its own shell; round scout)
            string key = rig.Data.Key ?? FallbackKey((rig.Magazine != null ? rig.Magazine : rig.GunBody).GetInstanceID()); // (built once per gun, not every frame of a press check; Tasks 433) // (no key: its own part's; scout)
            if (OwnShells.TryGetValue(key, out OwnShell known) && (known != null ? known.Mesh != null : !LookAgain(NoneFoundShell, key)))
            {
                return known; // (made again when a content reload destroyed its mesh; none found looked for again a few times)
            }
            OwnShell own = null;
            Renderer best = null;
            Mesh bestMesh = null;
            Vector3 bestScale = Vector3.one;
            Vector3[] hidden = rig.ShowMagazineForCopy(); // (read at its real size: hidden while held, it is scaled to nothing)
            try
            {
                // First the shell part (the reload's), its biggest piece (the hull, not its crimp or head); then, where it has none (the ARS
                // M500 threw the made 12-gauge shell, the user 2026-12-02), a piece named as a shell anywhere on the gun. Plain or skinned.
                for (int pass = fromPart ? 0 : 1; pass < 2 && best == null; pass++)
                {
                    Transform where = pass == 0 ? rig.Magazine : rig.GunBody;
                    float size = 0f;
                    foreach (Renderer r in where.GetComponentsInChildren<Renderer>(true))
                    {
                        Mesh m = r is MeshRenderer ? r.GetComponent<MeshFilter>()?.sharedMesh : r is SkinnedMeshRenderer smr ? smr.sharedMesh : null;
                        if (m == null || rig.ArmRenderers != null && System.Array.IndexOf(rig.ArmRenderers, r) >= 0)
                        {
                            continue;
                        }
                        Vector3 lossy = r.transform.lossyScale;
                        lossy = new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
                        Vector3 sized = Vector3.Scale(m.bounds.size, lossy);
                        float length = Mathf.Max(sized.x, Mathf.Max(sized.y, sized.z));
                        if (length <= 0.03f || length >= 0.15f)
                        {
                            continue;
                        }
                        if (pass == 1)
                        {
                            float width = (sized.x + sized.y + sized.z - length) * 0.5f;
                            // Named so, a shell's girth (12-gauge about 2-2.3 cm, 20-gauge 1.7) and longer than wide.
                            if (!(ShellPieceName.IsMatch(r.name) || ShellPieceName.IsMatch(m.name)) || width < 0.012f || width > 0.03f || length < width * 1.4f)
                            {
                                continue;
                            }
                        }
                        if (sized.magnitude > size)
                        {
                            size = sized.magnitude;
                            best = r;
                            bestMesh = m;
                            bestScale = lossy;
                        }
                    }
                }
            }
            finally
            {
                rig.RestoreMagazineScales(hidden);
            }
            if (best != null)
            {
                Vector3 sized = Vector3.Scale(bestMesh.bounds.size, bestScale);
                int axis = sized.x >= sized.y && sized.x >= sized.z ? 0 : sized.y >= sized.z ? 1 : 2;
                Vector3 along = Vector3.zero;
                // Its mouth (the crimp, the narrower end) as the front, as a round's bullet: +axis was a coin toss, and half the guns threw
                // their shells base first (round scout). Unreadable: the end toward the muzzle, as a shell lies in a tube.
                if (bestMesh.isReadable)
                {
                    along[axis] = TipSign(bestMesh, axis);
                }
                else
                {
                    Vector3 unit = Vector3.zero;
                    unit[axis] = 1f;
                    along[axis] = Vector3.Dot(best.transform.TransformDirection(unit), rig.AimWorld) >= 0f ? 1f : -1f;
                }
                own = new OwnShell
                {
                    Mesh = bestMesh, Materials = best.sharedMaterials,
                    Scale = bestScale, // (a mirrored gun's: inside out otherwise)
                    Turn = Quaternion.FromToRotation(along, Vector3.forward), Axis = axis,
                };
            }
            OwnShells[key] = own;
            Found(NoneFoundShell, key, own);
            Log.InfoOnce("ownshell:" + key, own != null
                ? $"Shells thrown by {key}: its own ('{best.name}', {bestMesh.bounds.size[own.Axis] * own.Scale[own.Axis] * 100f:0.0} cm long{(fromPart ? "" : ", found on the gun by its name")})."
                : $"Shells thrown by {key}: the made 12-gauge shell (no shell part or piece named as a shell of a shell's size).");
            return own;
        }

        /// <summary>Whether the held gun throws its own shells (the autotest says so).</summary>
        internal static bool ThrowsOwnShells(HeldWeapon held) => held != null && held.ActiveWeapon != null && OwnShellOf(held, KindOf(held)) != null;

        /// <summary>The weapon throws cases in the flat game (and so in VR).</summary>
        public static bool Ejects(HeldWeapon held) => Ejects(held?.ActiveWeapon);

        private static bool Ejects(Weapon w)
        {
            ParticleSystem[] p = w != null ? w.configuration.casingParticles : null;
            return p != null && p.Length > 0 && p[0] != null;
        }

        /// <summary>
        /// The port a case leaves by: on a gun with several (two barrels side by side, a pair of pistols) the one of the barrel that fired, as the
        /// game plays its puff (<c>casingParticles[muzzleIndex % Length]</c>). The game has moved on to the next muzzle by the time a shot is told.
        /// </summary>
        private static Transform PortOf(Weapon w)
        {
            ParticleSystem[] p = w.configuration.casingParticles;
            int muzzles = w.configuration.muzzles != null ? w.configuration.muzzles.Length : 0;
            int fired = muzzles > 1 ? (w.currentMuzzleIndex + muzzles - 1) % muzzles : 0;
            ParticleSystem port = p[fired % p.Length];
            return (port != null ? port : p[0]).transform;
        }

        /// <summary>Where this weapon's ejection port is in the world (its chamber lies under it), when it has one.</summary>
        internal static bool TryPort(Weapon w, out Vector3 at)
        {
            at = Vector3.zero;
            if (!Ejects(w))
            {
                return false;
            }
            Transform port = PortOf(w);
            if (port == null)
            {
                return false;
            }
            at = port.position;
            return true;
        }

        /// <summary>The flat game's casing particles of this weapon and its sub weapons switched off (real cases take their place), kept in <paramref name="hidden"/>.</summary>
        internal static void HideFlat(Weapon weapon, List<ParticleSystemRenderer> hidden)
        {
            foreach (Weapon w in weapon.GetComponentsInChildren<Weapon>(true))
            {
                ParticleSystem[] casings = w.configuration != null ? w.configuration.casingParticles : null;
                if (casings == null)
                {
                    continue;
                }
                foreach (ParticleSystem p in casings)
                {
                    ParticleSystemRenderer pr = p != null ? p.GetComponent<ParticleSystemRenderer>() : null;
                    if (pr != null && pr.enabled)
                    {
                        pr.enabled = false;
                        hidden.Add(pr);
                    }
                }
            }
        }

        /// <summary>What <see cref="HideFlat"/> switched off, on again.</summary>
        internal static void ShowFlat(List<ParticleSystemRenderer> hidden)
        {
            foreach (ParticleSystemRenderer pr in hidden)
            {
                if (pr != null)
                {
                    pr.enabled = true;
                }
            }
            hidden.Clear();
        }

        /// <summary>
        /// Throws one spent case (or a live round) out of the held weapon's ejection port. With magazines loaded by hand a live
        /// round racked out (and lost by the rack, LoseRoundOnRack) is that weapon's: picked up, it can be loaded again.
        /// </summary>
        public static void Eject(HeldWeapon held, bool live = false, bool byHand = false)
        {
            if (held != null)
            {
                Case c = Eject(held.ActiveWeapon, held.ActiveRig, Rig.VRRig.Instance != null ? Rig.VRRig.Instance.Dominant.Velocity : Vector3.zero, live, byHand);
                if (c != null && c.Key != null)
                {
                    // Racked out and lost to the count: let go at the pouch, back to this gun's reserve, as a double barrel's dropped shell is
                    // (Drop). It had no owner and went nowhere (hand-loading scout, 2026-12-02); cleared away it still gives nothing back.
                    c.Owner = held.ActiveAmmo;
                    c.PouchOnly = true;
                }
            }
        }

        /// <summary>
        /// Where a gun with no casing particles (no port of its own) throws a case worked out by hand: over the chamber, on the bore line
        /// level with its magazine's or tube's seat (or 8 cm ahead of the grip), a little up and to the right. The ARS M500 has none, and
        /// pumped no shell came out (the user, 2026-11-28).
        /// </summary>
        internal static Vector3 GuessedPort(WeaponRigData d)
        {
            Vector3 aim = d.AimAxis.sqrMagnitude > 0.5f ? d.AimAxis.normalized : Vector3.forward;
            Vector3 near = d.MagEjectAxis.sqrMagnitude > 0.5f ? d.MagSeat.position : d.GripPoint + aim * 0.08f;
            Vector3 onBore = d.MuzzlePoint + aim * Vector3.Dot(near - d.MuzzlePoint, aim);
            Vector3 right = Vector3.Cross(d.Up, aim).normalized;
            return onBore + d.Up * 0.012f + right * 0.015f;
        }

        /// <summary>A self-loading gun with a magazine and a moving slide or bolt of its own: it fires cartridges, particles or not. A
        /// self-loading pistol needs only one of them: the P220 Double Evil and the P220 akimbo variants have a slide and no magazine part
        /// and threw no case (pistol scout, 2026-12-04).</summary>
        private static bool FiresCartridges(WeaponRigData d) =>
            d != null && d.Action == ActionType.SelfLoading && !d.InfiniteAmmo
            && (d.MagazinePath != null && d.SlidePath != null || d.Handgun && (d.MagazinePath != null || d.SlidePath != null));

        /// <summary>The same out of a gun in the free hand (it threw none: a pistol beside a rifle fired with no brass, a pump's shell stayed in nowhere).</summary>
        internal static void Eject(Weapon weapon, WeaponRig rig, Rig.VRHand hand) => Eject(weapon, rig, hand != null ? hand.Velocity : Vector3.zero, false);

        /// <summary>Moved by this pose from the gun's port to where it is thrown (an akimbo weapon's second pistol in the free hand).</summary>
        private static Runtime.RigidPose? _relocate;

        /// <summary>A case out of a copy of the gun drawn elsewhere: <paramref name="relocate"/> takes the gun's port to the copy's.</summary>
        internal static void EjectFrom(Weapon weapon, WeaponRig rig, Rig.VRHand hand, Runtime.RigidPose relocate)
        {
            _relocate = relocate;
            try
            {
                Eject(weapon, rig, hand != null ? hand.Velocity : Vector3.zero, false);
            }
            finally
            {
                _relocate = null;
            }
        }

        private static Case Eject(Weapon weapon, WeaponRig rig, Vector3 hand, bool live, bool byHand = false)
        {
            // (Worked by hand, a gun with no casing particles throws its case too, from a guessed port. Fired, so does a self-loader with
            // a magazine and a slide or bolt of its own: it fires cartridges whatever its particles (some pistol variants had none and
            // threw nothing; user, 2026-12-03: "on some pistol variants the shot out bullets dont render"). Other guns without particles
            // keep the modder's choice: bows, energy guns, launchers.)
            bool particles = weapon != null && Ejects(weapon);
            if (rig == null || rig.GunBody == null || weapon == null || !particles && !byHand && !FiresCartridges(rig.Data))
            {
                return null;
            }
            WeaponRigData d = rig.Data;
            Vector3 portAt = particles ? PortOf(weapon).position : rig.ToWorld(GuessedPort(d));
            Vector3 right = rig.DirToWorld(Vector3.Cross(d.Up, d.AimAxis).normalized);
            Vector3 up = rig.UpWorld, back = -rig.AimWorld;
            if (_relocate.HasValue)
            {
                Runtime.RigidPose to = _relocate.Value;
                portAt = to.TransformPoint(portAt);
                right = to.rotation * right;
                up = to.rotation * up;
                back = to.rotation * back;
            }
            Vector3 velocity = hand + right * Random.Range(1.8f, 2.6f) + up * Random.Range(0.8f, 1.5f) + back * Random.Range(0.1f, 0.5f);
            // The port is where the gun was drawn last frame (it is placed again before this frame renders): led by the hand's
            // motion over a frame, or on a swing the case came out a couple of centimetres behind the port (visual hunt, 2026-10-20).
            Vector3 lead = hand * Mathf.Min(Time.unscaledDeltaTime, 0.05f);
            Kind kind = KindOf(rig, weapon);
            Case c = Spawn(kind, live, portAt + lead + right * 0.01f, Quaternion.LookRotation(right, up), velocity,
                Random.insideUnitSphere * 25f + rig.DirToWorld(d.Up) * 10f, OwnShellOf(rig, kind, live));
            if (live && HandLoading.Enabled && VRConfig.LoseRoundOnRack.Value && kind != Kind.Shell)
            {
                c.Key = d.Key;
            }
            else if (live && HandLoading.ChamberEnabled && VRConfig.LoseRoundOnRack.Value)
            {
                c.Key = d.Key; // (racked out and lost to the count: it is the gun's again when picked up and put into its chamber)
            }
            return c;
        }

        /// <summary>Fired cases falling out of an opened cylinder or break-action, straight down out of the chambers.</summary>
        public static void Drop(HeldWeapon held, int count, Vector3 chambers, bool live = false)
        {
            // Whatever its flat casing particles: an opened break action or cylinder always lets its fired cases out (the
            // vanilla DOUBLE-BARREL and SAWED-OFF have none, and their shells stayed in; user, 2026-10-16). The count was
            // already taken from the gun, so returning here lost them.
            if (held == null || held.ActiveWeapon == null || held.ActiveRig == null || held.ActiveRig.GunBody == null) // (as Eject's guard; casings scout)
            {
                return;
            }
            Kind kind = KindOf(held);
            OwnShell own = OwnShellOf(held.ActiveRig, kind, live);
            Vector3 aim = held.ActiveRig.AimWorld;
            for (int i = 0; i < Mathf.Min(count, 8); i++)
            {
                Vector3 at = chambers + Random.insideUnitSphere * 0.012f;
                // (As they sat in the chambers: mouth or bullet toward the muzzle, as ShowChamber draws them; -aim dropped them turned round; round scout.)
                Case c = Spawn(kind, live, at, Quaternion.LookRotation(aim, Vector3.up), Vector3.down * Random.Range(0.3f, 0.9f) - aim * 0.4f, Random.insideUnitSphere * 8f, own);
                if (c != null && live && VRConfig.LoseRoundOnRack.Value && (HandLoading.Enabled || HandLoading.ChamberEnabled))
                {
                    // Lost to the count as a racked-out round is, so it is the gun's again when picked up, as an ejected one is: a
                    // double barrel opened with a shell unfired dropped it for good (scout, 2026-11-28, the user: "but double barrel"). Put
                    // back at the pouch it goes to the gun's reserve.
                    c.Key = held.ActiveRig.Data.Key;
                    c.Owner = held.ActiveAmmo; // (let go at the pouch, back to this gun's reserve)
                    c.PouchOnly = true;
                }
            }
        }

        private static Kind KindOf(HeldWeapon held) => KindOf(held.ActiveRig, held.ActiveWeapon);

        private static Kind KindOf(WeaponRig rig, Weapon weapon) => Own(BuildOf(rig, weapon), rig.Data);

        private static Kind BuildOf(WeaponRig rig, Weapon weapon)
        {
            WeaponRigData d = rig.Data;
            Weapon.Configuration c = weapon.configuration;
            // A slug gun's are shells too, when its own shell part is one (the R870 [SLUG]'s and M1878 Slugs' were rifle cases).
            if ((c.projectilesPerShot > 1 || rig.Magazine != null && WeaponAnalyzer.ShellSized(d.AnalysedMagBounds)) // (not a copy's box)
                && (d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen || d.Action == ActionType.Manual))
            {
                return Kind.Shell;
            }
            // A self-loading shotgun's, magazine-fed: three pellets or more (a double-barrelled pistol fires two). They were rifle cases.
            if (c.projectilesPerShot > 2 && !d.Handgun)
            {
                return Kind.Shell;
            }
            if (d.Handgun)
            {
                return Kind.Pistol;
            }
            return BuildOf(d);
        }

        /// <summary>The round of a magazine-fed weapon by its analysis alone (no gun drawn: a magazine in a free hand).</summary>
        private static Kind KindOf(WeaponRigData d) => Own(BuildOf(d), d);

        private static Kind BuildOf(WeaponRigData d)
        {
            if (d == null)
            {
                return Kind.Rifle;
            }
            // A shotgun's: as KindOf(rig, weapon) reads it from the gun (a shell made in the hand for the chamber, a magazine's round
            // let out, the pouch's look were 5.56 rounds on a shotgun; casings scout, 2026-11-27).
            if ((d.Pellets > 1 || d.MagazinePath != null && WeaponAnalyzer.ShellSized(d.AnalysedMagBounds))
                && (d.Action == ActionType.ShellFed || d.Action == ActionType.BreakOpen || d.Action == ActionType.Manual)
                || d.Pellets > 2 && !d.Handgun)
            {
                return Kind.Shell;
            }
            if (d.Handgun)
            {
                return Kind.Pistol;
            }
            float length = Mathf.Abs(Vector3.Dot(d.MuzzlePoint - d.GripPoint, d.AimAxis));
            return d.IsMachineGun || d.Action == ActionType.Manual && length > 0.55f ? Kind.Heavy : Kind.Rifle;
        }

        private static Case Spawn(Kind kind, bool live, Vector3 position, Quaternion rotation, Vector3 velocity, Vector3 spin, OwnShell own = null)
        {
            EnsureAssets();
            Cull();
            Case c;
            int oldest = Alive.FindIndex(a => !a.Held); // (never one in a hand)
            if (Alive.Count >= Max && oldest >= 0)
            {
                c = Alive[oldest]; // the oldest one lying around is taken
                Alive.RemoveAt(oldest);
                GiveBack(c);
            }
            else if (Idle.Count > 0)
            {
                c = Idle[Idle.Count - 1];
                Idle.RemoveAt(Idle.Count - 1);
            }
            else
            {
                c = Build();
            }
            GameObject go = c.Go;
            // Placed while switched off: switched on again it starts here, with no interpolation from where it lay.
            go.SetActive(false);
            go.name = live ? "RavenfieldVR Round" : "RavenfieldVR Case";
            int layer = PropPhysics.Layer;
            go.layer = layer >= 0 ? layer : 0; // bullets pass through it
            // An own round's model may have its origin far from itself (a magazine's round at the gun's origin): its drawn middle is put
            // where it was asked for, as Follow and the pouch do; it came out away from the port (round scout, 2026-12-03).
            Quaternion placed = own != null ? rotation * own.Turn : rotation;
            if (own != null)
            {
                position -= placed * Vector3.Scale(own.Drawn.center, own.Scale);
            }
            go.transform.SetPositionAndRotation(position, placed);
            c.Size = own != null ? own.Scale : Vector3.one; // (a pooled case may have been another gun's shell)
            go.transform.localScale = c.Size;
            c.GoingSince = -1f;
            c.Shell = kind == Kind.Shell;
            c.Turn = own != null ? own.Turn : Quaternion.identity;
            Mesh mesh = own != null ? own.Mesh : MeshOf(kind, live);
            c.Filter.sharedMesh = mesh;
            c.Renderer.sharedMaterials = own != null ? own.Materials : MaterialsFor(kind, live);
            Bounds b = own != null ? own.Drawn : mesh.bounds;
            int axis = own != null ? own.Axis : 2;
            c.Collider.center = b.center;
            c.Collider.direction = axis;
            c.Collider.radius = own != null ? Mathf.Max(b.extents[(axis + 1) % 3], b.extents[(axis + 2) % 3]) : Mathf.Max(b.extents.x, 0.003f);
            c.Collider.height = b.size[axis];
            c.Body.mass = kind == Kind.Shell ? 0.03f : Mathf.Max(0.003f, live ? CartridgeOf(kind).RoundMass : CartridgeOf(kind).CaseMass);
            c.Sound.Ring = kind == Kind.Shell ? 1f : CartridgeOf(kind).Ring;
            c.Body.isKinematic = false;
            c.Collider.enabled = true;
            c.Live = live;
            c.Held = false;
            c.Holder = null;
            c.Key = null;
            c.Owner = null; c.PouchOnly = false;
            c.Body.interpolation = RigidbodyInterpolation.Interpolate; // (in flight smooth again: lying still it had it off, RestingBodies)
            c.Sound.Rearm();
            go.SetActive(true);
            c.Body.velocity = velocity;
            c.Body.angularVelocity = spin;
            // Switching the collider off and on made Unity forget its ignored pairs: the player and the gun again.
            PropPhysics.IgnorePlayer(c.Collider);
            GunCollider.Current?.OnPropDropped(c.Collider); // out of the port it passes through the gun
            c.Born = Time.time;
            Alive.Add(c);
            Spawned++;
            return c;
        }

        /// <summary>A live round put away unused goes back to the reserve it came out of (HandLoading: from the pouch, or out of a magazine).</summary>
        private static void GiveBack(Case c)
        {
            if (c.Live && c.Owner != null && c.Owner.Weapon != null && !c.PouchOnly)
            {
                c.Owner.ReturnSpareCapped(1);
            }
            c.Owner = null; c.PouchOnly = false;
        }

        // ---- in the hand (HandLoading) ---------------------------------------------------------------------

        /// <summary>Where a held case or round sits against the palm (palm frame): its middle between the thumb and the fingers' first joints.</summary>
        private static readonly Vector3 HeldAt = new Vector3(0f, 0.012f, 0.05f);
        /// <summary>
        /// Where it sits with the weapon's arms drawn (palm frame, +y the thumb's side): standing on top of the hand, tip up and a little
        /// forward, as a round held up between thumb and finger. Straight out past the fingertips (as it was) it pointed away along the hand, a
        /// 1 cm end behind the fist from where the eye is, and was not seen (user, 2026-11-04: "Bullets are also still invisible").
        /// </summary>
        private static readonly Vector3 HeldOut = new Vector3(0f, 0.055f, 0.05f);
        private static readonly Quaternion HeldOutTurn = new Quaternion(-0.4964f, 0f, 0f, 0.8681f); // (its length, +z, up and forward: about the palm's x, 60 degrees)

        /// <summary>Whether a collider is one of the cases or rounds lying around (bullets push them).</summary>
        internal static bool IsCase(Collider c) => c != null && c.GetComponent<CaseSound>() != null;

        /// <summary>Whether a live round of the weapon <paramref name="liveKey"/> lies within <paramref name="radius"/> of <paramref name="point"/> (nothing taken).</summary>
        internal static bool HasLying(Vector3 point, float radius, string liveKey)
        {
            float sq = radius * radius;
            foreach (Case c in Alive)
            {
                if (!c.Held && c.Live && c.Key == liveKey && c.Go != null && c.Go.activeSelf && (CentreOf(c) - point).sqrMagnitude < sq)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The nearest case or round lying within <paramref name="radius"/> of <paramref name="point"/>, taken into <paramref name="hand"/>; null
        /// for none. With <paramref name="liveKey"/>: only a live round of that weapon (one more into a palm already holding its rounds).
        /// </summary>
        internal static Case Take(Rig.VRHand hand, Vector3 point, float radius, string liveKey = null)
        {
            Case best = null;
            float bestSq = radius * radius;
            foreach (Case c in Alive)
            {
                if (c.Held || c.Go == null || !c.Go.activeSelf || liveKey != null && (!c.Live || c.Key != liveKey))
                {
                    continue;
                }
                float d = (CentreOf(c) - point).sqrMagnitude;
                if (d < bestSq)
                {
                    bestSq = d;
                    best = c;
                }
            }
            if (best != null)
            {
                Hold(best, hand);
            }
            return best;
        }

        private static void Hold(Case c, Rig.VRHand hand)
        {
            c.Held = true;
            c.Holder = hand;
            c.Palmed = false;
            if (c.GoingSince >= 0f)
            {
                c.GoingSince = -1f; // (caught as it went)
                c.Go.transform.localScale = c.Size;
            }
            c.Body.isKinematic = true;
            c.Collider.enabled = false;
            c.Go.layer = MagazineProp.DisplayLayer; // drawn as what else is held: the first-person layer the view always has
        }

        /// <summary>A live round of the weapon <paramref name="d"/> (key <paramref name="key"/>, out of <paramref name="owner"/>'s reserve) made in a hand.</summary>
        internal static Case RoundInHand(WeaponRigData d, string key, AmmoState owner, Rig.VRHand hand)
        {
            Kind kind = KindOf(d);
            Case c = Spawn(kind, true, hand.Palm.position, hand.Palm.rotation, Vector3.zero, Vector3.zero, KnownOwnRound(d, kind));
            c.Key = key;
            c.Owner = owner;
            Hold(c, hand);
            Follow(c, hand);
            return c;
        }

        /// <summary>
        /// The gun's own live round or shell as found already (its ejects and press checks look for it while it is held), by its key: a round
        /// taken from the pouch or thumbed out of its magazine was the mod's made one while the gun threw its own (Tasks 423 asked for the gun's
        /// own everywhere; improve, 2026-12-02). Null: not found yet, or none of its own (the made one, as before).
        /// </summary>
        private static OwnShell KnownOwnRound(WeaponRigData d, Kind kind)
        {
            if (d == null || d.Key == null)
            {
                return null;
            }
            Dictionary<string, OwnShell> cache = kind == Kind.Shell ? OwnShells : OwnRounds;
            return cache.TryGetValue(d.Key, out OwnShell own) && own != null && own.Mesh != null ? own : null;
        }

        /// <summary>
        /// The gun's own live round as found already (<see cref="KnownOwnRound"/>), for a picture of one: its mesh and materials, the turn and
        /// scale that stand it along +Z with its bullet up, its mesh centre and its length. False: none known (the made one, <see cref="RoundLook"/>).
        /// </summary>
        internal static bool OwnRoundLook(WeaponRigData d, out Mesh mesh, out Material[] materials, out Quaternion turn, out Vector3 scale, out Vector3 centre,
            out float length)
        {
            EnsureAssets();
            OwnShell own = d != null ? KnownOwnRound(d, KindOf(d)) : null;
            if (own == null)
            {
                mesh = null;
                materials = null;
                turn = Quaternion.identity;
                scale = Vector3.one;
                centre = Vector3.zero;
                length = 0f;
                return false;
            }
            mesh = own.Mesh;
            materials = own.Materials;
            turn = own.Turn;
            scale = own.Scale;
            centre = own.Mesh.bounds.center;
            length = own.Mesh.bounds.size[own.Axis] * Mathf.Abs(own.Scale[own.Axis]);
            return true;
        }

        /// <summary>What a live round of the weapon <paramref name="d"/> is drawn with (the pouch shows one, loaded by hand).</summary>
        internal static void RoundLook(WeaponRigData d, out Mesh mesh, out Material[] materials)
        {
            EnsureAssets();
            Kind kind = KindOf(d);
            mesh = MeshOf(kind, true);
            materials = MaterialsFor(kind, true);
        }

        /// <summary>A live round of the weapon <paramref name="d"/> let out of a magazine's top, flying.</summary>
        internal static Case RoundOut(WeaponRigData d, string key, AmmoState owner, Vector3 position, Quaternion rotation, Vector3 velocity)
        {
            Kind kind = KindOf(d);
            Case c = Spawn(kind, true, position, rotation, velocity, Random.insideUnitSphere * 6f, KnownOwnRound(d, kind));
            c.Key = key;
            c.Owner = owner;
            return c;
        }

        /// <summary>
        /// The pinch's line in the palm's frame: along the fingers, tipped 22 degrees toward the palm's heel (MagazineProp's shell
        /// pinch, from tools/hands/grip_check.py).
        /// </summary>
        private static readonly Vector3 PinchAxis = new Vector3(0f, -0.3714f, 0.9285f);

        /// <summary>
        /// A held case or round in the hand's fingers: its middle at the glove's pinch (between the thumb and the index tips), along
        /// the pinch's line, as the glove's shell pose holds a shell; without a glove a little out along the fingers.
        /// </summary>
        internal static void Follow(Case c, Rig.VRHand hand)
        {
            Quaternion rot = hand.Palm.rotation;
            Vector3 at = hand.Palm.position + rot * HeldAt;
            if (hand.Model != null && hand.Model.Suppressed)
            {
                // The weapon's arms drawn instead of the glove: its fist closes round the glove's pinch, and a round held there was not seen
                // (user, 2026-11-03: "the bullets are invisible"). Stood on top of the hand instead (HeldOut).
                at = hand.Palm.position + rot * HeldOut;
                rot *= HeldOutTurn;
            }
            else if (hand.Model != null)
            {
                Vector3 axis = rot * PinchAxis;
                Vector3 up = Vector3.ProjectOnPlane(hand.Palm.Up, axis);
                at = hand.Palm.TransformPoint(hand.Model.PinchInPalm);
                rot = Quaternion.LookRotation(axis, up.sqrMagnitude > 1e-6f ? up : hand.Palm.Up);
            }
            rot *= c.Turn; // (the gun's own round held as it flies: its long axis along the pinch, its bullet forward; review)
            Transform t = c.Go.transform;
            t.SetPositionAndRotation(at - rot * Vector3.Scale(c.Collider.center, t.localScale), rot);
        }

        /// <summary>A held case or round let go: flying again with the hand's throw, put away for its age from now.</summary>
        internal static void LetGo(Case c, Vector3 velocity, Vector3 spin)
        {
            c.Held = false;
            c.Holder = null;
            c.Palmed = false;
            int layer = PropPhysics.Layer;
            c.Go.layer = layer >= 0 ? layer : 0; // (bullets pass through it again)
            c.Collider.enabled = true;
            c.Body.isKinematic = false;
            c.Body.interpolation = RigidbodyInterpolation.Interpolate;
            c.Body.velocity = velocity;
            c.Body.angularVelocity = spin;
            c.Body.WakeUp(); // (held still, it had fallen asleep in the hand: let go with no speed, it hung in the air; casings scout)
            RealTimeFlight.Begin(c.Body); // (the hand's speed is real time: in slow motion a round let go dropped at the fingers)
            PropPhysics.IgnorePlayer(c.Collider); // (switched off and on, the collider forgot its ignored pairs)
            if (c.Sound != null)
            {
                c.Sound.Rearm(); // (a case thrown from the hand tinks again where it lands; casings scout)
            }
            c.Born = Time.time;
            // (To the list's end: it is in order of age, and the next shot with the pool full took a case thrown a moment ago from where it first lay.)
            Alive.Remove(c);
            Alive.Add(c);
        }

        /// <summary>A round loaded into a magazine: put away, nothing back to the reserve (it is in the magazine now).</summary>
        internal static void LoadedAway(Case c)
        {
            c.Held = false;
            c.Holder = null;
            c.Palmed = false;
            c.Owner = null; c.PouchOnly = false;
            c.Body.isKinematic = false;
            c.Collider.enabled = true;
            c.Go.SetActive(false);
            Alive.Remove(c);
            Idle.Add(c);
        }

        /// <summary>Where a case or round's middle is.</summary>
        internal static Vector3 CentreOf(Case c) => c.Go.transform.TransformPoint(c.Collider.center);

        /// <summary>A new case object (made only until the pool holds <see cref="Max"/>).</summary>
        private static Case Build()
        {
            var go = new GameObject("RavenfieldVR Case");
            go.SetActive(false);
            var c = new Case { Go = go };
            c.Filter = go.AddComponent<MeshFilter>();
            c.Renderer = go.AddComponent<MeshRenderer>();
            c.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            c.Collider = go.AddComponent<CapsuleCollider>();
            c.Collider.direction = 2;
            c.Collider.sharedMaterial = _bounce;
            c.Body = go.AddComponent<Rigidbody>();
            c.Body.drag = 0.1f;
            c.Body.angularDrag = 0.2f;
            c.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            c.Body.interpolation = RigidbodyInterpolation.Interpolate;
            RestingBodies.Add(c.Body);
            c.Sound = go.AddComponent<CaseSound>();
            Built++;
            return c;
        }

        private static float _nextFallCheck;

        /// <summary>Puts away cases past their time (also called per frame by the weapon system).</summary>
        public static void Cull()
        {
            float now = Time.time;
            // The out-of-the-world fall-out is a transform read per live case: it only matters when a case drops below the
            // map, so it is tested twice a second rather than every frame. A case is then put away up to 0.5 s late (unseen).
            bool checkFall = now >= _nextFallCheck;
            if (checkFall)
            {
                _nextFallCheck = now + 0.5f;
            }
            int over = Alive.Count - Roomy;
            for (int i = 0; i < Alive.Count && over > 0; i++)
            {
                Case c = Alive[i];
                if (!c.Held)
                {
                    c.GoingSince = c.GoingSince >= 0f ? c.GoingSince : now;
                    over--;
                }
            }
            for (int i = Alive.Count - 1; i >= 0; i--)
            {
                Case c = Alive[i];
                if (c.Go == null)
                {
                    Alive.RemoveAt(i); // gone with its scene
                    continue;
                }
                // (A palmed one is its hand's while that hand holds a round in its fingers: HandLoading's handful.)
                if (c.Held && (c.Holder == null || !ReferenceEquals(c.Holder.Held, c) && !(c.Palmed && c.Holder.Held is Case)))
                {
                    // Its hand holds something else now (a gun drawn into it, its role reset by the reload): it falls from where it
                    // was, rather than hanging there for good, out of the pool.
                    LetGo(c, Vector3.zero, Vector3.zero);
                    continue; // (LetGo moves it to the list's end: index i is another case now, which the clean-up below took instead; casings scout)
                }
                if (!c.Held && c.GoingSince < 0f && now - c.Born > Lifetime)
                {
                    c.GoingSince = now;
                }
                float left = c.Held || c.GoingSince < 0f ? 1f : 1f - (now - c.GoingSince) / GoSeconds;
                if (left < 1f && left > 0f)
                {
                    c.Go.transform.localScale = c.Size * left;
                }
                if (left <= 0f || !c.Held && checkFall && c.Go.transform.position.y < -500f)
                {
                    GiveBack(c);
                    c.Go.SetActive(false);
                    Alive.RemoveAt(i);
                    Idle.Add(c);
                }

            }
        }

        private static GameObject _chamber;

        private static MeshFilter _chamberFilter;
        private static bool _chamberLive;
        private static OwnShell _chamberOwn;

        /// <summary>
        /// Press check: with the slide or bolt eased back part way, the round in the chamber (or a bolt gun's fired case)
        /// shows in the ejection port. Hidden otherwise.
        /// </summary>
        public static void ShowChamber(HeldWeapon held, bool show, bool live)
        {
            // (the rig is checked before it is read, and && short-circuits: &= read it every frame with show off; wave 55)
            show = show && held != null && held.ActiveRig != null && (Ejects(held) || FiresCartridges(held.ActiveRig.Data)) && held.ActiveRig.GunBody != null; // (as Eject: review)
            if (held != null)
            {
                held.ChamberShownByMod = show;
            }
            if (!show)
            {
                if (_chamber != null && _chamber.activeSelf)
                {
                    _chamber.SetActive(false);
                }
                return;
            }
            EnsureAssets();
            Kind kind = KindOf(held);
            if (_chamber == null)
            {
                _chamberFilter = null;
            }
            if (_chamber == null)
            {
                _chamber = new GameObject("RavenfieldVR Chambered Round") { layer = MagazineProp.DisplayLayer };
                Object.DontDestroyOnLoad(_chamber);
                _chamberFilter = _chamber.AddComponent<MeshFilter>();
                var mr = _chamber.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off;
            }
            // (Kept: looked up every frame of a press check; perf scout.)
            MeshFilter mf = _chamberFilter != null ? _chamberFilter : _chamberFilter = _chamber.GetComponent<MeshFilter>();
            // The gun's own shell, as the ones it throws out (the port showed the made 12-gauge shell while the gun ejected its
            // own; props scout, 2026-10-24).
            OwnShell own = OwnShellOf(held.ActiveRig, kind, live);
            Mesh mesh = own != null ? own.Mesh : MeshOf(kind, live);
            if (mf.sharedMesh != mesh || _chamberLive != live || !ReferenceEquals(_chamberOwn, own))
            {
                mf.sharedMesh = mesh;
                _chamberLive = live;
                _chamberOwn = own;
                _chamber.GetComponent<MeshRenderer>().sharedMaterials = own != null ? own.Materials : MaterialsFor(kind, live);
                _chamber.transform.localScale = own != null ? own.Scale : Vector3.one;
            }
            WeaponRig rig = held.ActiveRig;
            // (A self-loader without casing particles has its port guessed, as Eject has: read from particle 0 it threw every frame of a
            // press check; review, 2026-12-04.)
            Vector3 portAt = Ejects(held.ActiveWeapon) ? PortOf(held.ActiveWeapon).position : rig.ToWorld(GuessedPort(rig.Data));
            Vector3 aim = rig.AimWorld;
            // In the port, head toward the shooter, the length of a case back from its mouth.
            Vector3 right = rig.DirToWorld(Vector3.Cross(rig.Data.Up, rig.Data.AimAxis).normalized);
            float length = own != null ? own.Drawn.size[own.Axis] * own.Scale[own.Axis] : mesh.bounds.size.z;
            Quaternion look = Quaternion.LookRotation(aim, rig.UpWorld);
            // In the chamber: on the bore's line where the port is along the gun, at most a centimetre toward the port. At the
            // casing emitter itself (the game's particle point, which many mods put outside the gun) it showed beside the gun and
            // not in it (the user, 2026-11-14: "besides sometimes and not in the chamber").
            Vector3 muzzle = rig.ToWorld(rig.Data.MuzzlePoint);
            Vector3 bore = muzzle + aim * Vector3.Dot(portAt - muzzle, aim);
            Vector3 at = bore + Vector3.ClampMagnitude(portAt - bore, 0.01f);
            // (On its own centre: a round whose pivot is at its middle stood half its length out of the chamber; review.)
            Quaternion chamberRot = own != null ? look * own.Turn : look;
            Vector3 centreOff = own != null ? chamberRot * Vector3.Scale(own.Drawn.center, own.Scale) : Vector3.zero;
            _chamber.transform.SetPositionAndRotation(at - aim * length * 0.5f - centreOff, chamberRot);
            if (!_chamber.activeSelf)
            {
                _chamber.SetActive(true);
            }
        }

        /// <summary>Cases and rounds thrown since start (self-test).</summary>
        internal static int Spawned { get; private set; }

        /// <summary>How many cases lie around (self-test).</summary>
        internal static int Count => Alive.Count;

        /// <summary>
        /// Self-test: of a turned mesh's side faces (about +Z), how many face away from the axis, so they are drawn from
        /// outside (Unity draws a triangle whose corners run clockwise as seen; these were all wound the other way once).
        /// </summary>
        internal static void CountFacingOut(Mesh mesh, ref int outward, ref int total)
        {
            Vector3[] v = mesh.vertices;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                int[] t = mesh.GetTriangles(sm);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                    Vector3 n = Vector3.Cross(b - a, c - a);
                    Vector3 centre = (a + b + c) / 3f;
                    var radial = new Vector3(centre.x, centre.y, 0f);
                    if (n.sqrMagnitude < 1e-20f || radial.sqrMagnitude < 1e-12f || Mathf.Abs(n.z) > new Vector2(n.x, n.y).magnitude)
                    {
                        continue; // degenerate, on the axis, or an end face
                    }
                    total++;
                    if (Vector3.Dot(n, radial) > 0f)
                    {
                        outward++;
                    }
                }
            }
        }

        /// <summary>Self-test line: the cases', rounds' and shells' meshes and the belt's round are drawn from outside.</summary>
        internal static string MeshCheck()
        {
            EnsureAssets();
            int outward = 0, total = 0;
            for (int k = 0; k < _meshes.Length; k++)
            {
                CountFacingOut(MeshOf((Kind)k, false), ref outward, ref total);
                if (MeshOf((Kind)k, true) != _meshes[k])
                {
                    CountFacingOut(_liveMeshes[k], ref outward, ref total);
                }
            }
            BeltStrip.CountFacingOut(ref outward, ref total);
            return $"{outward}/{total} side faces drawn from outside{(outward < total ? " (INSIDE OUT)" : "")}";
        }

        /// <summary>Case objects made since start (self-test: stays at the pool size however long you shoot).</summary>
        internal static int Built { get; private set; }

        public static void DestroyAll()
        {
            if (_chamber != null)
            {
                _chamber.SetActive(false);
            }
            foreach (Case c in Alive)
            {
                if (c.Held && c.Holder != null && ReferenceEquals(c.Holder.Held, c))
                {
                    // (A round in the fingers: the hand lets go of it with the object, else it held a destroyed one; casings scout.)
                    c.Holder.Held = null;
                    if (c.Holder.Role == Rig.HandRole.Magazine)
                    {
                        c.Holder.Role = Rig.HandRole.Free;
                    }
                }
                GiveBack(c); // (a live round out of a reserve still carried: back into it, as when it is put away for its age)
                if (c.Go != null)
                {
                    Object.Destroy(c.Go);
                }
            }
            foreach (Case c in Idle)
            {
                if (c.Go != null)
                {
                    Object.Destroy(c.Go);
                }
            }
            Alive.Clear();
            Idle.Clear();
        }

        private static void EnsureAssets()
        {
            if (_meshes != null)
            {
                return;
            }
            Shader s = Shader.Find("Standard") ?? Shader.Find("Legacy Shaders/Diffuse");
            _brass = new Material(s) { name = "RavenfieldVR case brass", color = new Color(0.78f, 0.6f, 0.27f) };
            _copper = new Material(s) { name = "RavenfieldVR bullet", color = new Color(0.66f, 0.38f, 0.22f) };
            _steel = new Material(s) { name = "RavenfieldVR case steel", color = new Color(0.40f, 0.38f, 0.31f) }; // (lacquered: grey with a green-brown cast)
            _hull = new Material(s) { name = "RavenfieldVR shell hull", color = new Color(0.55f, 0.08f, 0.06f) };
            _caseMats = new[] { _brass };
            _liveMats = new[] { _brass, _copper };
            _shellMats = new[] { _hull, _brass };
            _steelCaseMats = new[] { _steel };
            _steelLiveMats = new[] { _steel, _copper };
            if (_brass.HasProperty("_Metallic"))
            {
                _brass.SetFloat("_Metallic", 0.9f);
                _brass.SetFloat("_Glossiness", 0.6f);
                _steel.SetFloat("_Metallic", 0.6f);
                _steel.SetFloat("_Glossiness", 0.45f);
                _copper.SetFloat("_Metallic", 0.85f);
                _copper.SetFloat("_Glossiness", 0.5f);
                _hull.SetFloat("_Glossiness", 0.35f);
            }
            _bounce = new PhysicMaterial("RavenfieldVR case") { bounciness = 0.35f, dynamicFriction = 0.5f, staticFriction = 0.6f, bounceCombine = PhysicMaterialCombine.Maximum };
            _meshes = new Mesh[Named + Cartridges.All.Length];
            _liveMeshes = new Mesh[Named + Cartridges.All.Length];
        }

        /// <summary>
        /// A round to hold (from the pouch, loaded by hand) along +Z with its base at 0, of the kind the gun's spent cases are:
        /// a 12 gauge shell (red hull, brass head) or a live pistol, rifle or heavy round (brass case, copper bullet). A
        /// revolver's was a 12 gauge shell, any other a 5.56 round (load pass). Shared mesh and materials; the caller owns it.
        /// </summary>
        internal static GameObject MakeRound(WeaponRig rig, Transform parent, out float length, out float radius)
        {
            EnsureAssets();
            Kind kind = rig == null ? Kind.Shell
                : rig.Weapon != null && rig.Weapon.configuration != null ? KindOf(rig, rig.Weapon) : KindOf(rig.Data);
            bool shotgunShell = kind == Kind.Shell;
            Mesh mesh = MeshOf(kind, true);
            var go = new GameObject(shotgunShell ? "shell" : "round");
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = MaterialsFor(kind, true);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            length = mesh.bounds.max.z;
            radius = Mathf.Max(mesh.bounds.extents.x, mesh.bounds.extents.y);
            return go;
        }

        /// <summary>
        /// A turned case along +Z. Shells: the brass head (submesh 1) up to <paramref name="head"/>, the hull above (submesh
        /// 0). Live rounds: the bullet's rings (<paramref name="bulletZ"/>, <paramref name="bulletR"/>) from the mouth on (submesh 1).
        /// </summary>
        private static Mesh Lathe(float[] z, float[] r, float head, float[] bulletZ, float[] bulletR)
        {
            const int sides = 10;
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var main = new List<int>();
            var second = new List<int>();
            var zs = new List<float>(z);
            var rs = new List<float>(r);
            bool bullet = bulletZ != null;
            if (bullet)
            {
                zs.AddRange(bulletZ);
                rs.AddRange(bulletR);
            }
            for (int i = 0; i < zs.Count; i++)
            {
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    verts.Add(new Vector3(dir.x * rs[i], dir.y * rs[i], zs[i]));
                    normals.Add(rs[i] > 0f ? dir : new Vector3(0f, 0f, i == 0 ? -1f : 1f));
                }
            }
            int caseRings = z.Length;
            for (int i = 0; i < zs.Count - 1; i++)
            {
                bool other = bullet ? i >= caseRings - 1 : head > 0f && zs[i + 1] <= head + 1e-4f;
                List<int> tris = other ? second : main;
                for (int k = 0; k < sides; k++)
                {
                    int a = i * (sides + 1) + k, b = (i + 1) * (sides + 1) + k;
                    // Clockwise seen from outside (Unity's front face), so the outside is drawn.
                    tris.Add(a); tris.Add(a + 1); tris.Add(b);
                    tris.Add(b); tris.Add(a + 1); tris.Add(b + 1);
                }
            }
            if (head > 0f)
            {
                // The shell's brass head band, a little proud of the hull.
                int start = verts.Count;
                for (int k = 0; k <= sides; k++)
                {
                    float a = k * Mathf.PI * 2f / sides;
                    var dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                    verts.Add(dir * (r[1] + 0.0004f));
                    normals.Add(dir);
                    verts.Add(dir * (r[1] + 0.0004f) + new Vector3(0f, 0f, head));
                    normals.Add(dir);
                }
                for (int k = 0; k < sides; k++)
                {
                    int a = start + k * 2;
                    second.Add(a); second.Add(a + 2); second.Add(a + 1);
                    second.Add(a + 1); second.Add(a + 2); second.Add(a + 3);
                }
            }
            var mesh = new Mesh { name = "RavenfieldVR case" };
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.subMeshCount = second.Count > 0 ? 2 : 1;
            mesh.SetTriangles(main, 0);
            if (second.Count > 0)
            {
                mesh.SetTriangles(second, 1);
            }
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// A mesh made for one copy (a skinned magazine baked, its triangles cut out of a skinned gun), destroyed with the copy
    /// however it goes: every reload, pouch display and rejected copy left one behind in memory for the session.
    /// </summary>
    internal sealed class OwnedMesh : MonoBehaviour
    {
        public Mesh Mesh;

        private void OnDestroy()
        {
            if (Mesh != null)
            {
                Object.Destroy(Mesh);
            }
        }
    }

    /// <summary>
    /// A case's tink when it lands (twice at most, softer for a slow touch); on earth, grass or sand a dull tap instead (a
    /// bright metal ring on the ground of every map sounded wrong).
    /// </summary>
    internal sealed class CaseSound : MonoBehaviour
    {
        private int _tinks;

        /// <summary>The pitch it rings at, by its size (<see cref="Cartridge.Ring"/>).</summary>
        internal float Ring = 1f;

        /// <summary>Thrown again (the case object is used again): it may tink again.</summary>
        public void Rearm() => _tinks = 0; // not "Reset": Unity calls that one itself (in the editor)

        private void OnCollisionEnter(Collision c)
        {
            float speed = c.relativeVelocity.magnitude;
            if (_tinks >= 2 || speed < 0.6f || WeaponSystem.Instance == null)
            {
                return;
            }
            _tinks++;
            bool soft = IsSoft(c.collider);
            float volume = Mathf.Clamp01(speed / 4f) * (_tinks == 1 ? 0.55f : 0.3f) * (soft ? 0.6f : 1f);
            WeaponSystem.Instance.Sounds.Play(soft ? MechSound.CasingSoft : MechSound.Casing, transform.position, volume, pitch: soft ? 1f : Ring); // (earth does not ring)
        }

        /// <summary>The ground of a map (terrain), or anything whose physics material is named like earth.</summary>
        internal static bool IsSoft(Collider c)
        {
            if (c == null)
            {
                return false;
            }
            if (c is TerrainCollider)
            {
                return true;
            }
            PhysicMaterial m = c.sharedMaterial;
            if (m == null)
            {
                return false;
            }
            string name = m.name;
            return name.IndexOf("dirt", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("grass", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("sand", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("mud", System.StringComparison.OrdinalIgnoreCase) >= 0
                   || name.IndexOf("soil", System.StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("earth", System.StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
