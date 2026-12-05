using RavenfieldVR.Rig;
using RavenfieldVR.Runtime;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    // An akimbo weapon's reloads with both hands full (AkimboPair): the gun hand's pistol takes its magazine at the pouch, and the free
    // hand's pistol drops a copy of this gun's magazine where its own was.
    public sealed partial class ReloadInteractions
    {
        private bool _akimboWellLeftPouch;

        /// <summary>
        /// The gun hand's pistol of an akimbo pair, its magazine out and its well at the pouch: a fresh magazine from the reserve seats,
        /// and a slide held back (or shut on nothing) goes home on it and chambers.
        /// </summary>
        internal void AkimboSeatFromPouch(VRHand dom)
        {
            if (!Ammo.UsesDetachableMag || Ammo.MagInserted)
            {
                _akimboWellLeftPouch = false;
                return;
            }
            if (!_sys.Zones.InPouch(SeatPose.position))
            {
                _akimboWellLeftPouch = true;
                return;
            }
            if (!_akimboWellLeftPouch)
            {
                return; // (dropped at the pouch: the well leaves it once before a fresh one seats; review)
            }
            int rounds = Ammo.RoundsForFreshMagazine();
            if (rounds <= 0)
            {
                // (No reserve: a dull tick once per entry into the pouch, as the second pistol's; it was silent; gun pass 2.)
                _akimboWellLeftPouch = false;
                _held.Sounds?.Play(MechSound.DryFire, SeatPose.position, 0.4f);
                dom.Haptic(0.04f, 120f, 0.4f);
                if (!Ammo.InfiniteSpare && Ammo.SpareAmmo <= 0)
                {
                    _sys.FlashMessage("NO AMMO"); // (the tick alone said nothing of why: the pistol looked broken; wave 45)
                }
                return;
            }
            if (_ejecting != null)
            {
                FinishEject();
            }
            Ammo.TakeSpare(rounds);
            Ammo.InsertMagazine(rounds);
            _held.Sounds?.Play(MechSound.MagIn, SeatPose.position);
            if ((Ammo.SlideLocked || !Ammo.Chambered) && Ammo.MagRounds > 0)
            {
                ReleaseSlide();
            }
            dom.Haptic(0.06f, 100f, 0.9f);
        }

        /// <summary>
        /// A copy of this gun's magazine with <paramref name="rounds"/>, dropped from the second pistol's well (<paramref name="firstToSecond"/>
        /// takes this pistol's seat to it). False when the gun has no magazine part to copy.
        /// </summary>
        /// <param name="rounds">Its rounds.</param>
        /// <param name="firstToSecond">This pistol's seat taken to the second's.</param>
        /// <param name="pouch">Of them, the endless pouch's (loading by hand): marked so, they go to no reserve.</param>
        internal bool AkimboDropMagazine(int rounds, RigidPose firstToSecond, int pouch = 0)
        {
            if (Rig.Magazine == null || Rig.GunBody == null)
            {
                return false;
            }
            MagazineProp prop = MagazineProp.Create(Rig, PropKind.Magazine, rounds);
            if (prop == null || prop.Go == null)
            {
                return false;
            }
            prop.NotFresh();
            prop.Owner = Ammo; // (its rounds this gun's: back to the reserve if it is left to despawn)
            prop.PouchRounds = Mathf.Clamp(pouch, 0, rounds); // (of no one's: not back to the reserve; wave 41)
            prop.RailDepth = prop.RailLength;
            firstToSecond.Multiply(prop.RailPose(SeatPose)).ApplyTo(prop.Go.transform);
            prop.OnRail = false;
            prop.Drop(firstToSecond.rotation * -Rig.UpWorld * 0.8f, Vector3.zero);
            return true;
        }
    }
}
