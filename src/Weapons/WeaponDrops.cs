using System;
using System.Collections.Generic;
using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>A weapon lying in the world that can be picked up.</summary>
    public sealed class DroppedWeapon
    {
        public GameObject Go;
        private Rigidbody _body;
        /// <summary>Its rigidbody (looked up once).</summary>
        public Rigidbody Body => _body != null ? _body : Go != null ? _body = Go.GetComponent<Rigidbody>() : null;
        /// <summary>The model's own shape (convex pieces: receiver, barrel, stock...), so it lies flat and is grabbed where it is.</summary>
        public List<Collider> Colliders;
        public WeaponManager.WeaponEntry Entry;
        /// <summary>Rounds loaded (-1 = default) and in reserve (-1 = default) for whoever picks it up.</summary>
        public int Ammo = -1;
        public int Spare = -1;
        /// <summary>
        /// Of <see cref="Ammo"/>: an akimbo pair's second pistol's loaded rounds (-1: no pair). Its first pistol's state is restored from the
        /// rest and the second gets these: a pair put down locked back or with a magazine out came back with both pistols empty (wave 45).
        /// </summary>
        public int PartnerLoaded = -1;
        /// <summary>
        /// The player's own weapon put down in a swap (or whose holster slot was taken): the only copy of it, not culled by
        /// lifetime. Past six of them the oldest becomes an ordinary drop with a fresh lifetime (Cull).
        /// </summary>
        public bool Keep;
        /// <summary>
        /// The player's own weapon (put down in a swap, or let go of): its rounds come back to it even when no live owner is left
        /// (a loose magazine of a swapped-away rifle lost its rounds when the rifle was skipped here; 2026-10-19).
        /// </summary>
        public bool PlayerOwned;
        /// <summary>Another PC's player's own gun, shown where he let go of it in a shared match: not to be picked up here (it is his).</summary>
        public bool Shown;
        /// <summary>The soldier whose death left it (null: not a death's): in a shared match each PC makes its own, and a pickup is told.</summary>
        public Actor DiedWith;
        /// <summary>In a shared match, the number this PC's own dropped gun is told by (0: not told).</summary>
        public int NetId;
        /// <summary>Put down with its magazine out: it comes back without one (the rounds in that magazine are the magazine's).</summary>
        public bool MagOut;
        /// <summary>Put down locked back on nothing chambered: it comes back caught back, with its magazine's rounds loaded.</summary>
        public bool SlideBack;
        /// <summary>
        /// Put down empty with its slide brought home by hand or by its release (AmmoState.HomeOnEmpty): it comes back home, not caught
        /// back as a gun empty from a spawn starts (the chamber scout, 2026-11-11: picked up again it was caught, "NO MAG" and dry clicks).
        /// </summary>
        public bool SlideHome;
        /// <summary>
        /// Put down with nothing chambered and its action closed (a pump or bolt gun fired and not worked again): it comes back
        /// still to be worked. The count alone made it "N+1" and its next trigger pull fired with no stroke (reload hunt, 2026-10-20).
        /// </summary>
        public bool EmptyChamber;
        /// <summary>
        /// A machine gun put down with its feed cover lifted, and with a box in whose belt was not laid: it comes back so.
        /// Taken up again it came back shut over a laid belt (its state made anew) and fired without the belt reload (bug
        /// hunt, 2026-10-22).
        /// </summary>
        public bool CoverOpen, BeltUnlaid, BeltLifted;
        /// <summary>A break action or revolver put down: its fired cases not yet thrown out, and whether it lay open. They came back gone, and it came back shut.</summary>
        public int SpentCases;
        public bool ActionOpen;
        /// <summary>
        /// Put down with its bolt, pump or lever left open by hand (and how far), or a fired case still in the chamber: it comes back so.
        /// Picked up again it came back shut and ready to fire, without the bolt ever pushed home, the case gone (reload scout, 2026-11-12).
        /// </summary>
        public bool BoltOpen, SpentInChamber;

        /// <summary>A round put into the open chamber by hand, the bolt still open: drawn there again when taken up (wave 46 parked).</summary>
        public bool ChamberedOpen;
        public float BoltLeftAt;
        /// <summary>Radius from the root that holds every collider (rotation-invariant), so a far drop is skipped whole.</summary>
        public float Reach;
        /// <summary>Reach measured again after its first physics step (the colliders' boxes may not be set the frame they are added).</summary>
        public bool ReachChecked;
        /// <summary>Rounds loaded in each under-barrel weapon (a launcher's grenade), by index; null = their default.</summary>
        public int[] SubAmmo;
        /// <summary>The key the weapon's rig is analysed under (magazines name it), when known.</summary>
        public string Key;
        public float DropTime;
        /// <summary>
        /// The player's own weapon, let go of away from the body: the loadout slot it came from (-1 for a bot's weapon). It
        /// goes back to that holster after a while or when you walk away from it.
        /// </summary>
        public int OwnerSlot = -1;
        public float ReturnAt;
        /// <summary>The player had set it to semi (FireSelector): it comes back in semi.</summary>
        public bool Semi;
        /// <summary>Meshes baked for this copy (skinned parts), destroyed with it.</summary>
        public List<Mesh> OwnedMeshes;
        /// <summary>Body colliders (ragdolls, soldiers' hitboxes) this weapon no longer collides with.</summary>
        public readonly HashSet<Collider> IgnoredBodies = new HashSet<Collider>();
        public float NextBodyCheck;
        /// <summary>When <see cref="IgnoredBodies"/> was last forgotten (bodies switched off and on collide again: redone).</summary>
        public float BodiesForgottenAt;
        /// <summary>The <see cref="PropPhysics.PlayerGeneration"/> the player's colliders were last ignored for.</summary>
        public int PlayerGeneration = -1;
        /// <summary>
        /// The shape key of a model whose shape was never fitted: it lies on a box from its drawn bounds until the fit, made on a
        /// worker thread after the death frame, replaces it (null once it has its own shape; task 309).
        /// </summary>
        public string LateFitKey;
    }

    /// <summary>
    /// Fallen soldiers drop their weapon as a physical third-person model. Gripping a dropped weapon equips it
    /// into its loadout slot; the weapon you had in that slot is dropped in its place (with its ammo), so you can
    /// swap back. Models are inert copies of the weapon prefab (no mod scripts run). Drops expire and are capped.
    /// </summary>
    public sealed partial class WeaponDrops : IDisposable
    {
        public static WeaponDrops Instance { get; private set; }

        private const float PickupReach = 0.11f;
        private readonly List<DroppedWeapon> _drops = new List<DroppedWeapon>();
        private readonly WeaponSystem _sys;
        private readonly bool[] _hovering = new bool[2];

        public WeaponDrops(WeaponSystem sys)
        {
            Instance = this;
            _sys = sys;
        }

        public int Count => _drops.Count;

        /// <summary>Every weapon lying in the world now.</summary>
        internal IReadOnlyList<DroppedWeapon> All => _drops;
        private readonly VRHand[] _handPair = new VRHand[2];

        // ---- lifetime ---------------------------------------------------------------------------------

        private void Cull()
        {
            float lifetime = VRConfig.DroppedWeaponLifetime.Value;
            int max = Mathf.Max(0, VRConfig.MaxDroppedWeapons.Value);
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                DroppedWeapon d = _drops[i];
                if (d.Go == null)
                {
                    Remove(d);
                    continue;
                }
                bool expired = Time.time - d.DropTime > lifetime || d.Go.transform.position.y < -500f;
                if (expired && d.OwnerSlot >= 0)
                {
                    // Your own weapon is the only copy of it (its slot was emptied when it left the hand): it goes back to
                    // its holster when it can (on foot), never away. Once it was deleted after 90 s in a vehicle or after falling
                    // out of the world, and was gone from the loadout for good; now it waits for its return.
                    d.ReturnAt = 0f;
                    continue;
                }
                // A kept weapon that fell out of the world can never be picked up again: it only held a place among the kept ones
                // (pickup hunt, 2026-10-21).
                if (expired && (!d.Keep || d.Go.transform.position.y < -500f))
                {
                    Remove(d, cleared: true);
                }
            }
            // Weapons kept after a swap pile up only so far: past six, the oldest of them stops being kept. It is the only
            // copy of that weapon, so it is not deleted outright (that lost the first swapped-away gun of a long fight on the
            // seventh swap); it becomes an ordinary drop with a fresh lifetime, still grabbable, and goes on the normal timer.
            // (Another PC's guns shown here are kept apart from these: counted with them, six of them made the player's own swapped-
            // away gun an ordinary drop, gone 90 s later; drops scout, 2026-11-11.)
            int kept = 0;
            foreach (DroppedWeapon d in _drops)
            {
                kept += d.Keep && !d.Shown ? 1 : 0;
            }
            for (int i = 0; i < _drops.Count && kept > 6; i++)
            {
                if (_drops[i].Keep && !_drops[i].Shown && _drops[i].OwnerSlot < 0)
                {
                    _drops[i].Keep = false;
                    _drops[i].DropTime = Time.time;
                    kept--;
                }
            }
            // Oldest first when over the cap; your own weapon waiting to go back to its holster is never one of them. The soldiers'
            // drops go before a weapon of yours that stopped being kept: just demoted above, it was the oldest in the list and
            // went in the same call, the only copy of a swapped-away gun lost on the seventh swap (pickup hunt, 2026-10-21).
            int count = 0;
            foreach (DroppedWeapon d in _drops)
            {
                count += d.OwnerSlot < 0 && !d.Keep ? 1 : 0;
            }
            for (int pass = 0; pass < 2 && count > max; pass++)
            {
                for (int i = 0; i < _drops.Count && count > max; i++)
                {
                    DroppedWeapon d = _drops[i];
                    if (d.OwnerSlot < 0 && !d.Keep && (pass == 1 || !d.PlayerOwned))
                    {
                        Remove(d, cleared: true);
                        i--;
                        count--;
                    }
                }
            }
        }

        /// <summary>
        /// Another PC's player's own gun shown where he let go of it (a shared match): a copy of its model, not to be picked up here, taken
        /// away again when he picks it up (<see cref="RemoveShown"/>). Null when this PC lacks the weapon.
        /// </summary>
        internal DroppedWeapon Show(WeaponManager.WeaponEntry entry, RigidPose pose, Vector3 velocity, int ammo = -1, int spare = -1)
        {
            if (entry == null || entry.prefab == null)
            {
                return null;
            }
            // (With its rounds as its owner left it, -1 where not told: taken here, it comes with them.)
            DroppedWeapon d = Spawn(entry, pose, DropScale(Vector3.one), velocity, ammo, spare, keep: true);
            if (d != null)
            {
                d.Shown = true;
            }
            return d;
        }

        /// <summary>A shown copy taken away (its owner picked his gun up again, or left).</summary>
        internal void RemoveShown(DroppedWeapon d)
        {
            if (d != null && d.Shown && _drops.Contains(d))
            {
                Remove(d);
            }
        }

        /// <summary>
        /// Another PC's player took the gun this soldier dropped dying: this PC's copy of it goes too. Each PC runs the death and makes
        /// its own drop, and a gun taken on one still lay on the other, so both players could take it (drops scout, 2026-11-12).
        /// The newest of that soldier's with that weapon (a pooled soldier dies more than once).
        /// </summary>
        internal void RemoveTakenElsewhere(Actor diedWith, string weapon)
        {
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                DroppedWeapon d = _drops[i];
                if (d.DiedWith == diedWith && d.Entry != null && d.Entry.name == weapon)
                {
                    Remove(d);
                    return;
                }
            }
        }

        /// <summary>This player's own drop told by that number taken by another player: gone here too. False: none such.</summary>
        internal bool RemoveOwnByNetId(int id, out string weapon)
        {
            weapon = null;
            foreach (DroppedWeapon d in _drops)
            {
                if (d.NetId == id && !d.Shown)
                {
                    weapon = d.Entry != null ? d.Entry.name : "gun";
                    d.OwnerSlot = -1; // (given away: not put back in his holster)
                    Remove(d);
                    return true;
                }
            }
            return false;
        }

        /// <summary>Takes a drop out of the world; <paramref name="cleared"/>: for its age or the limit, where it lay (it shrinks away).</summary>
        private void Remove(DroppedWeapon d, bool cleared = false)
        {
            _drops.Remove(d);
            if (d.NetId > 0)
            {
                Net.NetGame.OnOwnDropGone(d.NetId); // (picked up again, back to its holster, or gone: the others take theirs away)
            }
            if (d.Shown)
            {
                Net.NetGame.OnShownDropGone(d); // (gone here: the shared match's record of it goes too, or it filled up for the match)
            }
            if (d.Go != null && cleared)
            {
                Util.ShrinkAway.Take(d.Go, d.OwnedMeshes);
                d.Go = null;
                d.OwnedMeshes = null;
            }
            else if (d.Go != null)
            {
                UnityEngine.Object.Destroy(d.Go);
            }
            if (d.OwnedMeshes != null)
            {
                foreach (Mesh m in d.OwnedMeshes)
                {
                    UnityEngine.Object.Destroy(m);
                }
                d.OwnedMeshes = null;
            }
        }

        public void Clear()
        {
            for (int i = _drops.Count - 1; i >= 0; i--)
            {
                Remove(_drops[i]);
            }
        }

        public void Dispose()
        {
            ParkedPartsCache.Write();
            Clear();
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }

    [HarmonyPatch(typeof(Actor), "Die", typeof(DamageInfo), typeof(bool))]
    internal static class ActorDiePatch
    {
        private static void Prefix(Actor __instance, DamageInfo info, bool isSilentKill)
        {
            if (!VRManager.Active || isSilentKill || __instance.dead || WeaponDrops.Instance == null)
            {
                return;
            }
            Log.Guard("weapon drop", () => WeaponDrops.Instance.OnActorDying(__instance, info));
        }
    }
}
