using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// Physical ammunition state of one weapon under manual reloading: rounds in the inserted magazine (or
    /// internal tube), a round in the chamber, whether a magazine is seated and whether the slide/bolt is locked
    /// back. <c>weapon.ammo</c> is kept equal to <see cref="Loaded"/> so the HUD and game logic stay correct.
    /// </summary>
    public sealed class AmmoState
    {
        public readonly Weapon Weapon;
        public readonly WeaponRigData Rig;

        /// <summary>Rounds in the magazine (a fire-mode variant on its parent's model reads and moves the parent's; 255.B6-3).</summary>
        public int MagRounds
        {
            get => Shared ? MagazineOf.MagRounds : _magRounds;
            set
            {
                if (Shared)
                {
                    MagazineOf.MagRounds = value;
                }
                else
                {
                    _magRounds = value;
                }
            }
        }
        private int _magRounds;

        /// <summary>This is a fire-mode variant that shares its parent's magazine, cover and belt.</summary>
        internal bool Shared => MagazineOf != null && !ReferenceEquals(MagazineOf, this);

        /// <summary>
        /// An akimbo weapon's second pistol in the free hand (<see cref="AkimboPair"/>): its own half of the rounds. This state is then
        /// the first pistol's, at the other half of the capacity, and the game's count is the two together.
        /// </summary>
        internal AkimboAmmo Partner;
        // (A picked-up pair's second pistol's rounds kept for its draw count too: put down again before the draw, they were lost; review 1.20.10.)
        private int PartnerLoaded => Partner != null ? Partner.Loaded : Mathf.Max(0, _partnerPending);

        /// <summary>An akimbo pair's second pistol's loaded rounds, or those kept for its draw (-1: no pair).</summary>
        internal int PartnerRecord => Partner != null ? Partner.Loaded : _partnerPending;

        /// <summary>
        /// A picked-up akimbo pair's second pistol's loaded rounds, for the pair made at the draw (<see cref="TakePartner"/>); -1: none kept.
        /// </summary>
        private int _partnerPending = -1;

        /// <summary>A picked-up pair restored as it was put down: its second pistol's rounds kept for the draw (none for any other weapon).</summary>
        internal void HandPartner(int loaded)
        {
            if (Partner == null && loaded >= 0)
            {
                _partnerPending = loaded;
            }
        }

        /// <summary>
        /// Drawn and not split into two pistols (refused, or not a pair any more): the rounds kept for a second pistol go into this magazine,
        /// up to its room, the rest to the reserve. They stayed in the game's count, shown and never fireable (review evening).
        /// </summary>
        internal void ForgetPartner()
        {
            if (Partner != null || _partnerPending < 0)
            {
                return;
            }
            int kept = _partnerPending;
            _partnerPending = -1;
            // (The room the chamber leaves too, as TubeRoom has it; counted from here as a refill is, not as the pouch's; review 48.)
            int into = MagInserted || !UsesDetachableMag ? Mathf.Min(kept, TubeRoom) : 0;
            MagRounds += into;
            MagOwner._roundsAtSeat += into;
            ReturnSpare(kept - into);
            Sync();
        }

        /// <summary>
        /// The second pistol of a pair, found at the draw: its rounds kept from the put-down, else its half taken from this one's magazine,
        /// the rest of this state as it is. It took the game's count anew, and with it every put-down state was lost: a locked slide's rounds
        /// (the game's count is none for a locked gun) and a magazine out (wave 45).
        /// </summary>
        internal void TakePartner(AkimboAmmo partner)
        {
            Partner = partner;
            if (_partnerPending >= 0)
            {
                partner.Set(_partnerPending);
                _partnerPending = -1;
            }
            else
            {
                int own = (MagInserted || !UsesDetachableMag ? MagRounds : 0) + (Chambered ? 1 : 0);
                int second = Mathf.Min(partner.Capacity + 1, own / 2);
                partner.Set(second);
                int fromMag = Mathf.Min(second, MagRounds);
                MagRounds -= fromMag;
                if (second > fromMag)
                {
                    Chambered = false; // (two rounds: the magazine's one and the chambered one, one each)
                }
                // (No clamp of the pouch mark: the split takes the top rounds, the pouch's first, and PouchRoundsIn counts them down from the
                // seat's mark as rounds fed; the clamp counted 8 pouch rounds of 10 as none after a split of 5, and the eject gave 3 to the reserve; wave 53)
            }
            if (partner.Loaded <= 0 && Rig.LockOnEmpty && UsesChamber && !Rig.CyclesByHand)
            {
                partner.SlideLocked = true; // (an empty second pistol of a gun that locks open: caught back as the first is; wave 42)
            }
            Sync();
        }
        /// <summary>
        /// A round in the chamber. Shared with a fire-mode variant as the magazine is (one gun, one chamber): its own, set from its
        /// weapon's full load when it was made, gave the first switch to it with the magazine empty a round to fire it did not
        /// have (round-2 scout, 2026-10-27). The slide and bolt as well.
        /// </summary>
        public bool Chambered
        {
            get => Shared ? MagazineOf.Chambered : _chambered;
            set
            {
                if (Shared)
                {
                    MagazineOf.Chambered = value;
                }
                else
                {
                    _chambered = value;
                }
            }
        }
        private bool _chambered;
        private bool _magInserted = true;

        /// <summary>
        /// A fire-mode variant drawn on its parent's model has no magazine of its own: it reads and moves the parent's. With
        /// the magazine out, switching to the variant drew the magazine again and fired without one (bug hunt 249).
        /// </summary>
        public AmmoState MagazineOf;

        public bool MagInserted
        {
            get => MagazineOf != null && !ReferenceEquals(MagazineOf, this) ? MagazineOf.MagInserted : _magInserted;
            set
            {
                if (MagazineOf != null && !ReferenceEquals(MagazineOf, this))
                {
                    MagazineOf.MagInserted = value;
                }
                else
                {
                    _magInserted = value;
                    if (!value)
                    {
                        _magLoose = false; // (out of the gun: a next one latches or not on its own)
                    }
                }
            }
        }

        /// <summary>
        /// The seated magazine is in but not latched (let go short of its click with UnderSeatedMagazineFalls on): it drops out at the
        /// next shot unless its base is tapped home.
        /// </summary>
        public bool MagLoose
        {
            get => Shared ? MagazineOf.MagLoose : _magLoose;
            set
            {
                if (Shared)
                {
                    MagazineOf.MagLoose = value;
                }
                else
                {
                    _magLoose = value;
                }
            }
        }
        private bool _magLoose;
        public bool SlideLocked
        {
            get => Shared ? MagazineOf.SlideLocked : _slideLocked;
            set
            {
                if (Shared)
                {
                    MagazineOf.SlideLocked = value;
                }
                else
                {
                    _slideLocked = value;
                }
            }
        }
        private bool _slideLocked;
        /// <summary>Break-action / revolver: open for loading (cannot fire). Shared with a fire-mode variant (one gun): its own, the variant fired from an open action, kept a
        /// hand-chambered round to itself, drew a half-open bolt shut (fire-mode scout, 2026-12-04).</summary>
        public bool Open
        {
            get => Shared ? MagazineOf.Open : _open;
            set
            {
                if (Shared)
                {
                    MagazineOf.Open = value;
                }
                else
                {
                    _open = value;
                }
            }
        }
        private bool _open;
        /// <summary>How far along its stroke a bolt, pump or lever was left open by hand (0: all the way, a gun put down open). Shared with a fire-mode variant (one gun): its own, the variant fired from an open action, kept a
        /// hand-chambered round to itself, drew a half-open bolt shut (fire-mode scout, 2026-12-04).</summary>
        public float BoltLeftAt
        {
            get => Shared ? MagazineOf.BoltLeftAt : _boltLeftAt;
            set
            {
                if (Shared)
                {
                    MagazineOf.BoltLeftAt = value;
                }
                else
                {
                    _boltLeftAt = value;
                }
            }
        }
        private float _boltLeftAt;
        /// <summary>A round put by hand into the open action (ChamberByHand): the action is back already, closing it keeps that round. Shared with a fire-mode variant (one gun): its own, the variant fired from an open action, kept a
        /// hand-chambered round to itself, drew a half-open bolt shut (fire-mode scout, 2026-12-04).</summary>
        public bool ChamberedOpen
        {
            get => Shared ? MagazineOf.ChamberedOpen : _chamberedOpen;
            set
            {
                if (Shared)
                {
                    MagazineOf.ChamberedOpen = value;
                }
                else
                {
                    _chamberedOpen = value;
                }
            }
        }
        private bool _chamberedOpen;
        /// <summary>Bolt / pump / lever left open by hand (manual actions do not spring shut).</summary>
        public bool BoltOpen
        {
            get => Shared ? MagazineOf.BoltOpen : _boltOpen;
            set
            {
                if (Shared)
                {
                    MagazineOf.BoltOpen = value;
                }
                else
                {
                    _boltOpen = value;
                }
            }
        }
        private bool _boltOpen;
        /// <summary>Machine gun feed cover lifted (cannot fire). Shared with a fire-mode variant on the same model (255.B6-3).</summary>
        public bool CoverOpen
        {
            get => Shared ? MagazineOf.CoverOpen : _coverOpen;
            set
            {
                if (Shared)
                {
                    MagazineOf.CoverOpen = value;
                }
                else
                {
                    _coverOpen = value;
                }
            }
        }
        private bool _coverOpen;
        /// <summary>Machine gun: the belt of the seated box lies on the feed tray (the cover was closed over it). Shared as the cover.</summary>
        public bool BeltLaid
        {
            get => Shared ? MagazineOf.BeltLaid : _beltLaid;
            set
            {
                if (Shared)
                {
                    MagazineOf.BeltLaid = value;
                }
                else
                {
                    _beltLaid = value;
                }
            }
        }
        private bool _beltLaid = true;
        /// <summary>The cover was lifted off a belt laid on the tray, and its box has stayed in since. Shared as the cover.</summary>
        private bool BeltLifted
        {
            get => Shared ? MagazineOf.BeltLifted : _beltLifted;
            set
            {
                if (Shared)
                {
                    MagazineOf.BeltLifted = value;
                }
                else
                {
                    _beltLifted = value;
                }
            }
        }
        private bool _beltLifted;
        /// <summary>Off the tray only because the cover is up: shut, it is laid again. A gun put down so comes back so.</summary>
        internal bool BeltOnlyLifted => BeltLifted;

        /// <summary>The belt as it lies now, to put back for a box that was taken and let go at once and never left the gun.</summary>
        internal void BeltState(out bool laid, out bool lifted)
        {
            laid = BeltLaid;
            lifted = BeltLifted;
        }

        internal void RestoreBelt(bool laid, bool lifted)
        {
            BeltLaid = laid;
            BeltLifted = lifted;
            Sync();
        }
        /// <summary>A bolt or pump gun fired: the case stays in the chamber until the action is worked.</summary>
        public bool SpentInChamber
        {
            get => Shared ? MagazineOf.SpentInChamber : _spentInChamber;
            set
            {
                if (Shared)
                {
                    MagazineOf.SpentInChamber = value;
                }
                else
                {
                    _spentInChamber = value;
                }
            }
        }
        private bool _spentInChamber;
        /// <summary>Break-action / revolver: fired cases still in the chambers (they fall out when it is opened). Shared with a fire-mode variant (one gun): its own, the variant fired from an open action, kept a
        /// hand-chambered round to itself, drew a half-open bolt shut (fire-mode scout, 2026-12-04).</summary>
        public int SpentCases
        {
            get => Shared ? MagazineOf.SpentCases : _spentCases;
            set
            {
                if (Shared)
                {
                    MagazineOf.SpentCases = value;
                }
                else
                {
                    _spentCases = value;
                }
            }
        }
        private int _spentCases;

        private int _expectedAmmo;

        public AmmoState(Weapon weapon, WeaponRigData rig)
        {
            Weapon = weapon;
            Rig = rig;
            AdoptWeaponAmmo();
        }

        // (A fire-mode variant's room is the physical gun's, as its count is: its own ammo setting could overfill or refuse the shared tube;
        // shell scout, 2026-12-04.)
        public int Capacity => Shared ? MagazineOf.Capacity : Partner != null ? Mathf.Max(1, Weapon.configuration.ammo - Partner.Capacity) : Mathf.Max(1, Weapon.configuration.ammo);

        /// <summary>
        /// Rounds the magazine or tube still takes. Without chamber +1 the chambered round counts in the capacity: shells and
        /// tube loading filled to capacity on top of it (9 in an 8-round gun; bug hunt 251.4).
        /// </summary>
        public int TubeRoom => Mathf.Max(0, Capacity - MagRounds - (!VRConfig.ChamberPlusOne.Value && Chambered ? 1 : 0));
        public int Loaded => (MagInserted || !UsesDetachableMag ? MagRounds : 0) + (Chambered ? 1 : 0);

        /// <summary>A fire-mode variant has no magazine path of its own, so it takes the parent's answer (task 249).</summary>
        public bool UsesDetachableMag => Shared ? MagazineOf.UsesDetachableMag : (Rig.Action == ActionType.SelfLoading || (Rig.Action == ActionType.Manual && Rig.MagazinePath != null));
        public bool UsesChamber => Rig.Action == ActionType.SelfLoading || Rig.Action == ActionType.Manual || Rig.Action == ActionType.ShellFed;
        /// <summary>The action cycles itself after a shot (feeds the next round).</summary>
        public bool SelfLoading => (Rig.Action == ActionType.SelfLoading || Rig.Action == ActionType.ShellFed) && !Rig.CyclesByHand;
        /// <summary>
        /// The next round is chambered without the hand after a shot: a self-loading action, or any action with assisted
        /// reloading (the game's own fire animation works a bolt or pump then; nothing racks it by hand).
        /// </summary>
        public bool CyclesItself => SelfLoading || VRConfig.ReloadNow != ReloadMode.Manual;
        public bool HasCover => Shared ? MagazineOf.HasCover : Rig.Hinge == HingeKind.FeedCover;
        /// <summary>Rounds can reach the chamber: a magazine is seated (or internal) and, on a belt-fed gun, the belt is laid.</summary>
        public bool FeedReady => (MagInserted || !UsesDetachableMag) && (!HasCover || BeltLaid && !CoverOpen);
        private bool LoadsDirectly => Rig.Action == ActionType.SingleShot || Rig.Action == ActionType.BreakOpen;
        public bool Participates => Rig.Action != ActionType.NoAmmo && Rig.Action != ActionType.Throwable && Rig.Action != ActionType.Melee;

        public int SpareAmmo
        {
            // (Never under 0 for a reserve that ends: the game's -1, a gun with no reserve that is never resupplied, came through as it
            // was, and a shell was handed out with -1 rounds in it; scout, 2026-11-11. One without end keeps its -2.)
            get => Weapon.spareAmmo < 0 && !Weapon.HasInfiniteSpareAmmo() ? 0 : Weapon.spareAmmo;
            set
            {
                if (!Weapon.HasInfiniteSpareAmmo()) // (an endless reserve keeps its -2: a self-check's write made it end; ammo scout)
                {
                    Weapon.spareAmmo = Mathf.Max(0, value);
                }
            }
        }

        public bool InfiniteSpare => Weapon.HasInfiniteSpareAmmo();

        /// <summary>
        /// The reserve as the displays show it: -1 for one without end (the game's -2), else the rounds, never under 0. The game's own -1 is a
        /// gun with no reserve that is never resupplied (<c>Weapon.AllowsResupply</c>), and the pouch and the wrist read every negative as
        /// without end: such a gun said "∞" (displays scout, 2026-11-08).
        /// </summary>
        public int ShownSpare => InfiniteSpare ? -1 : Mathf.Max(0, SpareAmmo);

        /// <summary>The trigger pull that sent the slide forward does not also fire: held until the trigger is let go. Shared with a fire-mode variant (one gun): its own, the variant fired from an open action, kept a
        /// hand-chambered round to itself, drew a half-open bolt shut (fire-mode scout, 2026-12-04).</summary>
        public bool HoldFireUntilTriggerUp
        {
            get => Shared ? MagazineOf.HoldFireUntilTriggerUp : _holdFireUntilTriggerUp;
            set
            {
                if (Shared)
                {
                    MagazineOf.HoldFireUntilTriggerUp = value;
                }
                else
                {
                    _holdFireUntilTriggerUp = value;
                }
            }
        }
        private bool _holdFireUntilTriggerUp;

        /// <summary>
        /// Until when a hand-worked action (a pump, a bolt) counts as on its way: renewed by each frame of a stroke past its closing line,
        /// so it ends by itself however the stroke ends (let go, dropped, switched).
        /// </summary>
        public float ActionMovingUntil
        {
            get => Shared ? MagazineOf.ActionMovingUntil : _actionMovingUntil;
            set
            {
                if (Shared)
                {
                    MagazineOf.ActionMovingUntil = value;
                }
                else
                {
                    _actionMovingUntil = value;
                }
            }
        }
        private float _actionMovingUntil = -1f; // (shared with a fire-mode variant as the chamber is: fire-mode scout, 2026-12-04)

        /// <summary>Whether the trigger can drop the hammer on a round right now.</summary>
        public bool CanFire
        {
            get
            {
                if (!Participates)
                {
                    return true;
                }
                if (HoldFireUntilTriggerUp || Time.unscaledTime < ActionMovingUntil)
                {
                    return false;
                }
                if (LoadsDirectly)
                {
                    return MagRounds > 0 && !Open;
                }
                // A belt-fed gun shut over no belt does not fire either (the counter already says OPEN COVER).
                return Chambered && !SlideLocked && !BoltOpen && !(HasCover && (CoverOpen || MagInserted && !BeltLaid));
            }
        }

        /// <summary>Takes over whatever the game currently thinks is loaded (spawn, resupply, scripts).</summary>
        // (The kept second pistol's rounds are in the game's count (PartnerLoaded) and not this one's: taken in too, they were counted twice; review evening.)
        public void AdoptWeaponAmmo() => AdoptCount(Mathf.Max(0, Weapon.ammo - (Partner == null ? Mathf.Max(0, _partnerPending) : 0)));

        /// <summary>Takes over <paramref name="ammo"/> rounds as loaded, as <see cref="AdoptWeaponAmmo"/> takes the game's count.</summary>
        internal void AdoptCount(int ammo)
        {
            if (Partner != null)
            {
                // Two pistols: half each (the second's at most its own magazine and chamber).
                int second = Mathf.Min(Partner.Capacity + 1, ammo / 2);
                Partner.Set(second);
                if (second <= 0 && Rig.LockOnEmpty && UsesChamber && !Rig.CyclesByHand)
                {
                    Partner.SlideLocked = true; // (an empty second pistol of a gun that locks open: caught back as the first is; wave 42)
                }
                ammo -= second;
            }
            if (Rig.Action == ActionType.SingleShot || !UsesChamber)
            {
                MagRounds = ammo;
                Chambered = false;
            }
            else
            {
                Chambered = ammo > 0;
                MagRounds = Mathf.Max(0, ammo - 1);
            }
            MagInserted = true;
            MagOwner._pouchAtSeat = 0; // (the game's own count: none of it pressed in from the pouch)
            SlideLocked = false;
            SpentInChamber = false;
            SpentCases = 0;
            Open = false;
            CoverOpen = false;
            BeltLaid = true;
            BeltLifted = false;
            BoltOpen = false;
            // Empty on a gun that locks open on empty (a dropped one picked up, a spawn): its slide starts caught back, as after
            // its last round, not free to go home without a round (264). Only a gun with a chamber: an override's lockOnEmpty on
            // a launcher or break action must not report its loaded rounds as none.
            if (!Chambered && Rig.LockOnEmpty && UsesChamber && !Rig.CyclesByHand)
            {
                SlideLocked = true;
            }
            Sync();
        }

        /// <summary>Called every frame: adopts outside changes to weapon.ammo, then re-asserts our value.</summary>
        public void Reconcile()
        {
            if (!Participates || Weapon == null) // (a weapon destroyed under its state: every frame's exception otherwise; ammo scout)
            {
                return;
            }
            if (Partner != null && Weapon.ammo > _expectedAmmo)
            {
                // A refill of an akimbo weapon (a resupply, assisted reloading): the second pistol's magazine takes its share first.
                int took = Partner.Refill((Weapon.ammo - _expectedAmmo + 1) / 2, VRConfig.ReloadNow != ReloadMode.Manual);
                _expectedAmmo += took;
            }
            if (Partner != null && VRConfig.ReloadNow != ReloadMode.Manual && SlideLocked && !Chambered && MagRounds > 0)
            {
                // Assisted: the first pistol's slide caught on an empty chamber goes home on the refilled magazine and chambers (its Loaded is unchanged; akimbo scenario scout).
                SlideLocked = false;
                MagRounds--;
                Chambered = true;
            }
            // (This pistol's own count: an akimbo weapon's game count holds the second pistol's rounds too.)
            int weaponAmmo = Weapon.ammo - PartnerLoaded, expectedOwn = _expectedAmmo - PartnerLoaded;
            if (weaponAmmo != expectedOwn)
            {
                if (weaponAmmo > expectedOwn)
                {
                    // Refilled from outside (an infinite-ammo mutator, a script, a resupply): only the rounds change.
                    // The mechanics stay as the player left them: a refill must never put an ejected magazine back
                    // into the gun or close an open cover or bolt. With no magazine in, or the gun open, it cannot
                    // take rounds at all right now, and the value below is simply re-asserted.
                    bool canTakeRounds = !(UsesDetachableMag && !MagInserted) && !Open && !(HasCover && CoverOpen);
                    if (canTakeRounds)
                    {
                        int before = MagRounds;
                        if (SlideLocked && !Chambered)
                        {
                            // Locked back on an empty chamber the game is told 0 (Sync) while the magazine holds rounds: the refill's
                            // rounds are added to them (set to the refill alone, rounds vanished or appeared; round 11).
                            MagRounds = Mathf.Clamp(MagRounds + (weaponAmmo - expectedOwn), 0, Capacity);
                        }
                        else
                        {
                            int chamber = UsesChamber && Chambered && Rig.Action != ActionType.SingleShot ? 1 : 0;
                            // (The chamber counts toward the capacity without chamber plus one, as in TubeRoom: an 8-round gun read 8+1.)
                            MagRounds = Mathf.Clamp(weaponAmmo - chamber, 0, Capacity - (VRConfig.ChamberPlusOne.Value ? 0 : chamber));
                        }
                        // (Rounds put in under the pouch's ones count as never fed from the top: the count of pouch rounds left
                        // runs from the seat's, and read a refill as rounds fed it kept pouch rounds already fired; review, 2026-12-05.)
                        MagOwner._roundsAtSeat += Mathf.Max(0, MagRounds - before);
                        Log.Debug($"{Weapon.name}: refilled externally {expectedOwn} -> {weaponAmmo}.");
                    }
                }
                else
                {
                    int lost = expectedOwn - weaponAmmo;
                    MagRounds = Mathf.Max(0, MagRounds - lost);
                    if (MagRounds == 0 && weaponAmmo <= 0)
                    {
                        Chambered = false;
                    }
                }
            }
            Sync();
        }

        public void Sync()
        {
            if (Weapon == null)
            {
                return; // (a destroyed gun: its animator threw in OnAmmoChanged; ammo scout)
            }
            if (!Participates)
            {
                // Not the mod's to count (no ammo of its own, thrown, melee): an infinite magazine's -1 was written as 0,
                // and a charge-time weapon with one never charged (the game starts the charge only with ammo -1 or above 0).
                return;
            }
            // Locked open nothing is chambered: the game is told no round is loaded, a fresh magazine in or not. Told the
            // magazine's rounds, many pistols' animators or scripts ran the slide forward on their own as the magazine went
            // in (the mwii-g17 family; user, 2026-10-16), while the gun still had to be released or racked.
            int loaded = (SlideLocked && !Chambered ? 0 : Loaded) + PartnerLoaded; // (an akimbo weapon's second pistol counted in)
            if (Weapon.ammo != loaded)
            {
                Weapon.ammo = loaded;
                Weapon.OnAmmoChanged();
            }
            _expectedAmmo = loaded;
        }

        /// <summary>Called after the game fired a round (Weapon.Shoot already decremented ammo).</summary>
        public void OnShot()
        {
            if (Weapon == null)
            {
                return; // (a destroyed gun: its animator threw in OnAmmoChanged; ammo scout)
            }
            if (!Participates)
            {
                return;
            }
            if (LoadsDirectly)
            {
                if (MagRounds > 0)
                {
                    SpentCases = Mathf.Min(SpentCases + 1, Capacity);
                }
                MagRounds = Mathf.Max(0, MagRounds - 1);
                Sync();
                return;
            }
            Chambered = false;
            ChamberedOpen = false; // (fired: the next round is the gun's own feed, not a hand-put one; review)
            // A bolt or pump left for the hand to work keeps its case. With assisted reloading a bolt gun is cycled by its
            // fire animation: it was never chambered again here, so from the second shot on every shot's round was put
            // back (endless ammo).
            SpentInChamber = !CyclesItself;
            if (CyclesItself)
            {
                if (FeedReady && MagRounds > 0)
                {
                    MagRounds--;
                    Chambered = true;
                }
                else if (Rig.LockOnEmpty && CatchHolds)
                {
                    SlideLocked = true;
                }
            }
            Sync();
        }

        /// <summary>Opened: the fired cases fall out of the chambers (how many there were; none the next time).</summary>
        public int TakeSpentCases()
        {
            int spent = SpentCases;
            SpentCases = 0;
            return spent;
        }

        /// <summary>
        /// A break-action shotgun opened: its live shells come out with the fired ones (user, 2026-10-22, the DOUBLE-BARREL:
        /// "the ammo wont even go out"), back into the reserve as a live round racked out of a chamber is.
        /// </summary>
        /// <returns>The live shells that came out.</returns>
        public int TakeLiveShells()
        {
            int live = MagRounds;
            if (live <= 0)
            {
                return 0;
            }
            MagRounds = 0;
            if (!VRConfig.LoseRoundOnRack.Value)
            {
                ReturnSpareCapped(live);
            }
            Sync();
            return live;
        }

        /// <returns>Rounds that were in the magazine.</returns>
        public int EjectMagazine() => EjectMagazine(out _);

        /// <summary>
        /// The magazine out of the gun with its rounds, and how many of them were pressed in from the pouch (no one's): the
        /// magazine made of it keeps that mark, or put away at the pouch they went to the reserve as if they had come out of it.
        /// </summary>
        public int EjectMagazine(out int pouch)
        {
            pouch = 0;
            if (!MagInserted || !UsesDetachableMag)
            {
                return 0;
            }
            int rounds = MagRounds;
            pouch = PouchRoundsIn;
            MagOwner._pouchAtSeat = 0;
            MagInserted = false;
            MagRounds = 0;
            BeltLaid = !HasCover;
            BeltLifted = false;
            Sync();
            return rounds;
        }

        /// <summary>
        /// Of the seated magazine's rounds, those pressed in from the pouch (no one's). They went in last, so they are fed first:
        /// counted down by the rounds fed since the seat (load pass: lost at the seat, they went to the reserve with the magazine
        /// pulled out and put away, a reserve out of nothing each time).
        /// </summary>
        public int PouchRoundsIn => MagInserted ? Mathf.Clamp(MagOwner._pouchAtSeat - Mathf.Max(0, MagOwner._roundsAtSeat - MagRounds), 0, MagRounds) : 0;
        private int _pouchAtSeat, _roundsAtSeat;
        /// <summary>Whose magazine this is: a fire-mode variant's is its parent's (<see cref="MagazineOf"/>).</summary>
        private AmmoState MagOwner => Shared ? MagazineOf : this;

        public void InsertMagazine(int rounds) => InsertMagazine(rounds, 0);

        /// <param name="rounds">The magazine's rounds.</param>
        /// <param name="pouch">Of <paramref name="rounds"/>, those pressed in from the pouch (MagazineProp.PouchRounds).</param>
        public void InsertMagazine(int rounds, int pouch)
        {
            if (MagInserted && MagRounds > 0)
            {
                // A magazine in while one is still in (two seat paths in one frame): the one it replaces keeps its rounds,
                // back to the reserve, or they were gone from the count (252 ae, RECON LRR's 29 -> 15).
                Log.Info($"A magazine went in over one still in ({MagRounds} rounds): those back to the reserve.");
                ReturnSpare(MagRounds - PouchRoundsIn);
                MagRounds = 0;
            }
            MagInserted = true;
            MagRounds = Mathf.Clamp(rounds, 0, Mathf.Max(0, Capacity - (!VRConfig.ChamberPlusOne.Value && Chambered ? 1 : 0)));
            // More than this weapon's magazine holds: the rest goes to the reserve, the pouch's rounds first (on top, the last in)
            // to none.
            pouch = Mathf.Clamp(pouch, 0, Mathf.Max(0, rounds));
            int over = Mathf.Max(0, rounds - MagRounds);
            ReturnSpare(Mathf.Max(0, over - pouch));
            MagOwner._pouchAtSeat = Mathf.Clamp(pouch - over, 0, MagRounds);
            MagOwner._roundsAtSeat = MagRounds;
            // A new box's belt still has to be laid on the feed tray under the cover. Without belt laying by hand, a box
            // seated under a cover already shut counts as laid, as shutting the cover over it would (nothing else would
            // ever lay it: the gun stayed dead, the counter asking to close a closed cover).
            BeltLaid = !HasCover || !VRConfig.BeltByHand.Value && !CoverOpen;
            BeltLifted = false;
            Sync();
        }

        public void SetOpen(bool open)
        {
            Open = open;
            Sync();
        }

        public void SetCoverOpen(bool open)
        {
            // (Or over the belt it was lifted off, the box never out: a look under the cover on a loaded gun left it dead, the counter
            // asking to open it again and lay a belt that had never gone anywhere; belt scout, 2026-11-05.)
            if (CoverOpen && !open && MagInserted && (!VRConfig.BeltByHand.Value || BeltLifted))
            {
                BeltLaid = true; // closing the cover over the belt
            }
            // Lifting the cover takes a belt laid by hand off the tray with its box: the strip is hidden with the cover open, so the
            // state has to say so too, or LAY BELT was never offered and the gun counted a belt it did not show (2026-10-19).
            if (!CoverOpen && open && HasCover && MagInserted && VRConfig.BeltByHand.Value)
            {
                BeltLifted = BeltLaid;
                BeltLaid = false;
            }
            CoverOpen = open;
            Sync();
        }

        /// <summary>The belt end laid on the feed tray (cover open, a box seated).</summary>
        public bool LayBelt()
        {
            if (!HasCover || !CoverOpen || !MagInserted || BeltLaid)
            {
                return false;
            }
            BeltLaid = true;
            Sync();
            return true;
        }

        /// <summary>A belt-fed gun's box stays put while the belt runs through the closed cover.</summary>
        // Shut over a box without its belt laid too: the box came out through the closed cover (255.B6-2). Firing stays gated
        // by CanFire and FeedReady.
        public bool BoxLocked => HasCover && MagInserted && !CoverOpen;

        /// <summary>Laying the belt is what comes next: a fresh box under the open cover. Not an empty one, nor a belt only lifted off, which the cover just shuts over.</summary>
        internal bool BeltToLay => HasCover && CoverOpen && MagInserted && !BeltLaid && !BeltLifted && MagRounds > 0;

        /// <summary>Pushes individual rounds into an internal magazine/tube.</summary>
        /// <returns>How many were accepted.</returns>
        public int LoadRounds(int count)
        {
            int room = TubeRoom;
            int accepted = Mathf.Clamp(count, 0, room);
            MagRounds += accepted;
            MagOwner._roundsAtSeat += accepted; // (as a refill: not fed, so no pouch round counted gone)
            Sync();
            return accepted;
        }

        /// <summary>Slide/bolt pulled fully back: the chambered round (if any) is ejected.</summary>
        /// <returns>True if a live round was ejected.</returns>
        public bool RackBack()
        {
            ChamberedOpen = false;
            SpentInChamber = false;
            bool ejected = Chambered;
            if (ejected)
            {
                Chambered = false;
                if (!VRConfig.LoseRoundOnRack.Value && !InfiniteSpare)
                {
                    ReturnSpareCapped(1); // capped like every other return: a full reserve grew by one per rack
                }
            }
            Sync();
            return ejected;
        }

        /// <summary>
        /// Slide/bolt goes forward: strips a round from the magazine if one is available. A slide that goes home chambers a
        /// round from the magazine (264): with none to chamber, a gun that locks open on empty stays caught back. Released
        /// with nothing chambered it went home unlocked; the empty animator held it back, and the next magazine (with rounds)
        /// sent it home without a round, so it went forward on its own and still needed a pull (user, 2026-10-18).
        /// A launcher, break action or revolver has no chamber apart from its rounds: one taken into the chamber left the
        /// rounds (which it fires from) one short, so a launcher reloaded in the free hand never fired again (scout, 2026-10-23).
        /// </summary>
        /// <param name="home">Brought home by the hand, or let go by its release: with nothing to chamber it goes home all the
        /// same, on an empty chamber (the user, 2026-11-11: "if the person grabs it and moves forward it goes forward again ...
        /// it stays forward but is empty but the person can also make it go back again"). Let go at the back it is caught, as
        /// before: the magazine's follower holds the catch up.</param>
        /// <returns>True if a round was chambered.</returns>
        public bool RackForward(bool home = false)
        {
            ChamberedOpen = false;
            SlideLocked = false;
            bool hasRound = UsesChamber && FeedReady && MagRounds > 0;
            if (hasRound && !Chambered)
            {
                MagRounds--;
                Chambered = true;
            }
            if (!Chambered && Rig.LockOnEmpty && UsesChamber && !Rig.CyclesByHand && !home && CatchHolds)
            {
                SlideLocked = true;
                Log.InfoOnce($"caught:{Rig.Key}", $"{Rig.Key}: the slide went back with no round to chamber (no magazine it can feed, or an empty one); it stays caught back until one can be chambered.");
            }
            Sync();
            return Chambered;
        }

        /// <summary>
        /// Something holds the slide's catch up when it comes back with nothing to chamber: the empty magazine's follower. With
        /// the magazine out there is none, and the slide runs home on the empty chamber (the last round fired with the magazine
        /// out, a rack of the bare gun): gun logic the mod had left out, the slide caught open with no magazine in (2026-11-11).
        /// A gun fed from inside (a fixed magazine, a clip's follower) or from a belt keeps its own catch.
        /// </summary>
        private bool CatchHolds => !UsesDetachableMag || MagInserted || Rig.EnBloc || HasCover;

        /// <summary>
        /// The slide or bolt forward on an empty chamber of a gun that locks open on empty (brought home by hand or by its release):
        /// the gun is shut and empty, its trigger clicks, and a pull of the slide catches it open again.
        /// </summary>
        public bool HomeOnEmpty => Participates && UsesChamber && !LoadsDirectly && Rig.LockOnEmpty && !Rig.CyclesByHand && !SlideLocked && !Chambered;

        /// <summary>
        /// The chamber lies open and empty for a round put in by hand: the slide or bolt back (caught open, or a bolt or pump left
        /// open), no round and no fired case in it. Not a gun loaded straight into its chambers (a break action, a revolver, a
        /// launcher: their rounds go in there already).
        /// </summary>
        public bool ChamberOpenEmpty => Participates && UsesChamber && !LoadsDirectly && Rig.Action != ActionType.SingleShot
                                        && !Chambered && !SpentInChamber && (SlideLocked || BoltOpen) && !(HasCover && !CoverOpen && !SlideLocked);

        /// <summary>Whether one more round has room in the gun by the chamber (without chamber plus one a full magazine is all it holds).</summary>
        public bool ChamberHasRoom => VRConfig.ChamberPlusOne.Value || MagRounds < Capacity;

        /// <summary>
        /// A round put into the open chamber by hand (the user, 2026-11-11: "make me able to load bullets into chambers of guns").
        /// The slide let go or the bolt pushed home then shuts on it, and takes none from the magazine.
        /// </summary>
        /// <returns>True if it went in.</returns>
        public bool ChamberByHand()
        {
            if (!ChamberOpenEmpty || !ChamberHasRoom)
            {
                return false;
            }
            Chambered = true;
            ChamberedOpen = true;
            Sync();
            return true;
        }

        /// <summary>How many rounds a fresh magazine taken from the pouch holds.</summary>
        public int RoundsForFreshMagazine()
        {
            int cap = Capacity;
            if (VRConfig.ChamberPlusOne.Value == false && Chambered)
            {
                cap = Mathf.Max(0, cap - 1);
            }
            return InfiniteSpare ? cap : Mathf.Min(cap, SpareAmmo);
        }

        /// <summary>
        /// Shells a shell-fed or break-action gun hands out of the pouch at a time: one, as they go in one by one, whatever
        /// chunks its flat reload loads. The largest allowed chunk that fit gave a double barrel authored to reload both at once
        /// nothing with one barrel empty ("FULL"), and two shells in the hand went in as one (user, 2026-10-22: "i cant put it
        /// back in one by one").
        /// </summary>
        public int ShellChunk()
        {
            int room = TubeRoom;
            int available = InfiniteSpare ? room : Mathf.Min(room, SpareAmmo);
            return Mathf.Min(1, available);
        }

        public void TakeSpare(int rounds)
        {
            // (Not from the game's -1, a gun never resupplied: written as 0 it lost that mark, and an ammo bag filled it after; ammo scout.)
            if (!InfiniteSpare && rounds > 0 && Weapon.spareAmmo >= 0)
            {
                SpareAmmo -= rounds;
            }
        }

        /// <summary>Rounds back into the reserve, never past the game's reserve limit (where resupply stops too).</summary>
        public void ReturnSpare(int rounds) => ReturnSpareCapped(rounds);

        /// <summary>
        /// Rounds coming back from a magazine left lying around, up to the weapon's reserve limit (where the game caps
        /// resupply): an ammo bag may have refilled the reserve in the meantime.
        /// </summary>
        public void ReturnSpareCapped(int rounds)
        {
            if (InfiniteSpare || rounds <= 0)
            {
                return;
            }
            int cap = Weapon != null && Weapon.configuration.spareAmmo > 0 ? Weapon.configuration.spareAmmo : int.MaxValue;
            // (From 0 on a gun with no reserve: its -1 is the game's no-resupply mark, and a returned magazine came back a round short.)
            SpareAmmo = Mathf.Max(SpareAmmo, (int)System.Math.Min(cap, (long)Mathf.Max(0, SpareAmmo) + rounds));
        }

        private long _counterKey = long.MinValue;
        /// <summary>
        /// Each text made once per state: a full-auto gun changed its count every 6-9 frames and built a new string each time,
        /// garbage collected in the middle of a fire fight (allocation hunt, 2026-10-24). A few dozen states a gun; capped.
        /// </summary>
        private readonly System.Collections.Generic.Dictionary<long, string> _counterTexts = new System.Collections.Generic.Dictionary<long, string>();
        private string _counterText = "";

        /// <summary>
        /// Everything the counter text depends on, exactly (rounds, capacity and flags each in their own bits: a mixed hash of
        /// them could name two states alike, and the text cached for one would show for the other).
        /// </summary>
        private long CounterKey()
        {
            long flags = (Chambered ? 1 : 0) | (MagInserted ? 2 : 0) | (SlideLocked ? 4 : 0) | (Open ? 8 : 0) | (CoverOpen ? 16 : 0)
                         | (BeltLaid ? 32 : 0) | (BoltOpen ? 64 : 0) | (Participates ? 128 : 0) | (VRConfig.BeltByHand.Value ? 256 : 0)
                         | (VRConfig.ReloadNow == ReloadMode.Manual ? 512 : 0) | (BeltLifted ? 1024 : 0);
            return ((long)(uint)MagRounds << 32) | ((long)(Capacity & 0xFFFFF) << 12) | flags;
        }

        public string CounterText()
        {
            long key = CounterKey();
            if (key != _counterKey)
            {
                _counterKey = key;
                if (!_counterTexts.TryGetValue(key, out _counterText))
                {
                    _counterText = BuildCounterText();
                    if (_counterTexts.Count < 256)
                    {
                        _counterTexts[key] = _counterText;
                    }
                }
            }
            return _counterText;
        }

        /// <summary>
        /// The number an animator's "loaded ammo" is given (HeldWeapon.HoldSlideLockPose): a belt gun's rounds in the box, the belt being what
        /// it draws by it; any other gun's count, or 0 with its slide locked back. Pure: the offline tests check it.
        /// </summary>
        internal static int AnimatorRounds(bool beltIn, int boxRounds, bool chambered, bool slideLocked, int gunAmmo) =>
            beltIn ? boxRounds + (chambered ? 1 : 0) : slideLocked ? 0 : gunAmmo;

        /// <summary>
        /// The same with the slide home on an empty chamber (<see cref="HomeOnEmpty"/>): told 1, not the gun's 0. Many pistols' animators
        /// hold the slide back at 0, and the slide brought home by hand stood open again in the picture while the gun counted it shut.
        /// </summary>
        internal static int AnimatorRoundsHome(bool beltIn, int boxRounds, bool chambered, bool slideLocked, int gunAmmo, bool homeOnEmpty) =>
            !beltIn && !slideLocked && homeOnEmpty && gunAmmo <= 0 ? 1 : AnimatorRounds(beltIn, boxRounds, chambered, slideLocked, gunAmmo);

        private string BuildCounterText()
        {
            if (!Participates)
            {
                return "";
            }
            if (Rig.Action == ActionType.SingleShot)
            {
                return Open ? "OPEN" : MagRounds > 0 ? "LOADED" : "EMPTY";
            }
            if (Rig.Action == ActionType.BreakOpen)
            {
                return Open ? $"OPEN {MagRounds}/{Capacity}" : MagRounds.ToString();
            }
            // (The cover's steps in manual reloading only: switched to assisted with the cover left open, the gun fired, as the game
            // reloads it there, under a counter saying LAY BELT; machine gun scout, 2026-11-03.)
            bool byHand = VRConfig.ReloadNow == ReloadMode.Manual;
            if (byHand && HasCover && CoverOpen)
            {
                // Without belt laying by hand, shutting the cover lays it: the hint is to shut it. As over a belt only lifted off. A box
                // fired empty has no belt to lay: it said LAY BELT with nothing to take (belt scout, 2026-11-05).
                if (MagInserted && MagRounds <= 0)
                {
                    return "BOX EMPTY";
                }
                return MagInserted && !BeltLaid && VRConfig.BeltByHand.Value && !BeltLifted ? "LAY BELT" : MagInserted ? "CLOSE COVER" : "COVER OPEN";
            }
            if (byHand && HasCover && MagInserted && !BeltLaid)
            {
                return "OPEN COVER"; // shut over no belt: it has to be opened (and the belt laid, or the cover shut again)
            }
            if (UsesDetachableMag && !MagInserted)
            {
                return Chambered ? "1 / NO MAG" : "NO MAG";
            }
            if (HomeOnEmpty && MagRounds <= 0)
            {
                return "EMPTY"; // (the slide home on nothing, an empty magazine in: it read "0")
            }
            string text = Chambered ? $"{MagRounds}+1" : MagRounds.ToString();
            if (SlideLocked)
            {
                text += " OPEN";
            }
            else if (BoltOpen && Chambered)
            {
                // A bolt let go part way: the gun does not fire, over a live round too, and the counter read "5+1" as if ready
                // while the trigger clicked dry (scout, 2026-11-11).
                text += " OPEN";
            }
            else if (!Chambered && MagRounds > 0)
            {
                text += " RACK";
            }
            return text;
        }
    }
}
