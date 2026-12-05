using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>The second pistol's rounds: its magazine, its chamber, its slide held back on empty.</summary>
    internal sealed class AkimboAmmo
    {
        public readonly int Capacity;
        public int MagRounds;
        public bool Chambered;
        public bool MagInserted = true;
        public bool SlideLocked;

        public AkimboAmmo(int capacity)
        {
            Capacity = Mathf.Max(1, capacity);
        }

        public int Loaded => (MagInserted ? MagRounds : 0) + (Chambered ? 1 : 0);
        public bool CanFire => Chambered && !SlideLocked;

        /// <summary>Loaded with <paramref name="loaded"/> rounds, a magazine in (a spawn, a resupply).</summary>
        public void Set(int loaded)
        {
            loaded = Mathf.Clamp(loaded, 0, Capacity + 1);
            Chambered = loaded > 0;
            MagRounds = Mathf.Max(0, loaded - 1);
            MagInserted = true;
            SlideLocked = false;
        }

        /// <summary>Rounds from outside (a refill): into its magazine, up to its room. Returns what it took.</summary>
        public int Refill(int rounds, bool assisted = false)
        {
            if (!MagInserted || rounds <= 0)
            {
                return 0;
            }
            int took = Mathf.Min(rounds, Mathf.Max(0, Capacity - MagRounds));
            MagRounds += took;
            if (assisted && !Chambered && MagRounds > 0)
            {
                SlideLocked = false; // (assisted: the game's fire cycles the action, so a slide caught on an empty chamber goes home on a refill; akimbo scenario scout)
            }
            if (!Chambered && !SlideLocked && MagRounds > 0)
            {
                MagRounds--;
                Chambered = true;
            }
            return took;
        }

        public void OnShot(bool lockOnEmpty)
        {
            Chambered = false;
            if (MagInserted && MagRounds > 0)
            {
                MagRounds--;
                Chambered = true;
            }
            else if (lockOnEmpty && MagInserted)
            {
                // (Only with a magazine in, whose follower holds the catch up, as the gun hand's pistol (AmmoState.CatchHolds): the last
                // round fired with the magazine out, the slide runs home on the empty chamber; gun pass, 2026-12-05.)
                SlideLocked = true;
            }
        }
    }
}
