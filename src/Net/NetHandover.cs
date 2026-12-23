using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Net
{
    /// <summary>
    /// A magazine handed to the friend (invention 3 of 2026-11-14: ammo from the partner, not the pouch): let go of a loaded magazine at
    /// another PC's VR player's hand (where his hands are is known here, from his pose) while he holds a gun it fits, and it is his: it
    /// goes from this hand, and his PC adds its rounds to that gun's reserve (kind <see cref="NetGame.GiveRounds"/>).
    /// </summary>
    internal static class NetHandover
    {
        /// <summary>How near his palm the magazine must be let go (m).</summary>
        private const float Reach = 0.2f;

        private static readonly NetWriter Out = new NetWriter(160);

        /// <summary>
        /// A loaded magazine let go by this player's hand: given to the friend whose hand it is at, if one is there with a gun it fits.
        /// True: it is his now (the caller takes it out of the world).
        /// </summary>
        internal static bool TryGive(Weapons.MagazineProp mag) => TryGive(mag, Reach, false);

        /// <summary>A magazine thrown to him counts as caught within this of his palms or the middle of his chest (m).</summary>
        private const float CatchReach = 0.35f;
        private static readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Weapons.MagazineProp, float>> Thrown =
            new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<Weapons.MagazineProp, float>>();

        /// <summary>
        /// A magazine thrown by this player's hand: looked after for two seconds, and his friend's when it flies within his reach. Only one let
        /// go at his very hand was given; one tossed to him flew past and lay on this PC's ground, unseen on his (journeys, 2026-12-22).
        /// </summary>
        internal static void Watch(Weapons.MagazineProp mag)
        {
            Thrown.Add(new System.Collections.Generic.KeyValuePair<Weapons.MagazineProp, float>(mag, Time.time + 2f));
        }

        /// <summary>Once a frame in a shared match.</summary>
        internal static void UpdateThrown()
        {
            for (int i = Thrown.Count - 1; i >= 0; i--)
            {
                Weapons.MagazineProp mag = Thrown[i].Key;
                bool over = mag == null || mag.Go == null || !mag.IsDropped || Time.time > Thrown[i].Value;
                if (!over && TryGive(mag, CatchReach, true))
                {
                    mag.Destroy("caught by a friend");
                    over = true;
                }
                if (over)
                {
                    Thrown.RemoveAt(i);
                }
            }
        }

        private static bool TryGive(Weapons.MagazineProp mag, float reach, bool chest)
        {
            NetSession session = NetGame.SessionNow;
            if (mag == null || mag.Go == null || mag.Rounds <= mag.PouchRounds || session == null || session.State != NetState.Connected || session.PlayerCount < 2
                || !NetGame.InMatchNow)
            {
                return false;
            }
            string entry = EntryOf(mag.WeaponKey, '#');
            if (entry.Length == 0)
            {
                return false;
            }
            Vector3 at = mag.Go.transform.position;
            foreach (NetGame.Remote r in NetGame.RemoteValues)
            {
                Actor a = r.Actor;
                NetAvatar.Pose p = r.Pose;
                if (r.Id != 0 || a == null || a.dead || p == null || !p.Fresh || session.Player(r.Owner) == null || EntryOf(r.Weapon, '\u001F') != entry)
                {
                    continue; // (a player still in the game, alive, with his hands told and the same gun in them: to one who had left, the send went nowhere and the magazine was gone; handover scout)
                }
                Vector3 origin = a.Position();
                if ((origin + p.LeftNow - at).sqrMagnitude > reach * reach && (origin + p.RightNow - at).sqrMagnitude > reach * reach
                    && !(chest && (origin + Vector3.up * 1.2f - at).sqrMagnitude < reach * reach))
                {
                    continue;
                }
                Out.Reset();
                Out.String(entry, 120);
                Out.VarInt(mag.Rounds - mag.PouchRounds); // (the pouch's rounds are no one's: no reserve gets them, a friend's neither; wave 42)
                Out.Bool(false); // (a handover, not rounds given back)
                session.SendTo(r.Owner, NetGame.GiveRounds, Out, true);
                Log.Info($"Multiplayer: a magazine of {entry} ({mag.Rounds} rounds) handed to {r.Name}.");
                UI.UISystem.Instance?.Notice?.Show($"Magazine handed to {r.Name}.", 2f);
                return true;
            }
            return false;
        }

        /// <summary>Another player handed this player a magazine: its rounds into the reserve of the gun it fits.</summary>
        internal static void Take(byte sender, ref NetReader r)
        {
            string entry = r.String(120);
            int rounds = r.VarInt();
            bool back = r.Remaining > 0 && r.Bool();
            if (rounds <= 0 || rounds > 1000)
            {
                return;
            }
            int taken = Put(entry, rounds, sender, back);
            if (!back && taken < rounds)
            {
                // What did not fit (no such gun now, a full or endless reserve, dead): back to the giver, once (the magazine was gone
                // from his hand and its rounds with it; inventions review, 2026-11-14).
                NetSession session = NetGame.SessionNow;
                // (Only while the giver is still in: left, his number may be a newcomer's, who got the rounds; net scout.)
                if (session != null && session.State == NetState.Connected && session.Player(sender) != null)
                {
                    Out.Reset();
                    Out.String(entry, 120);
                    Out.VarInt(rounds - taken);
                    Out.Bool(true);
                    session.SendTo(sender, NetGame.GiveRounds, Out, true);
                }
            }
        }

        /// <summary>Rounds into the reserve of this player's gun of that entry (the one in his hands first): how many it took.</summary>
        private static int Put(string entry, int rounds, byte sender, bool back)
        {
            Actor me = LocalPlayer.actor;
            if (me == null || me.dead || me.weapons == null)
            {
                return 0;
            }
            Weapon fits = null;
            foreach (Weapon w in me.weapons)
            {
                if (w != null && w.weaponEntry != null && w.weaponEntry.name == entry && (fits == null || w == me.activeWeapon))
                {
                    fits = w;
                }
            }
            // (Not an endless reserve, nor one the game never fills (-1, or no reserve at all in its configuration).)
            if (fits == null || fits.HasInfiniteSpareAmmo() || fits.spareAmmo < 0 || fits.configuration == null || fits.configuration.spareAmmo <= 0)
            {
                return 0;
            }
            int cap = fits.configuration.spareAmmo;
            int before = fits.spareAmmo;
            fits.spareAmmo = Mathf.Min(before + rounds, Mathf.Max(cap, before));
            int took = fits.spareAmmo - before;
            if (took <= 0)
            {
                return 0;
            }
            NetPlayer from = NetGame.SessionNow?.Player(sender);
            string name = from != null && from.Info != null && !string.IsNullOrEmpty(from.Info.Name) ? from.Info.Name : "Your friend";
            UI.UISystem.Instance?.Notice?.Show(back ? $"{name} had no room for it: {took} rounds back in your reserve." : $"{name} handed you a magazine (+{took} rounds).", 3f);
            if (!back) // (nothing is caught when the rounds come back)
            {
                Weapons.WeaponSystem.Instance?.Sounds?.Play(Weapons.MechSound.MagIn, me.Position(), 0.6f); // (the catch heard: the game's own magazine sound, at him)
            }
            if (VRManager.Active && Rig.VRRig.Instance != null)
            {
                foreach (Rig.VRHand hand in Rig.VRRig.Instance.Hands)
                {
                    if (hand != null && hand.Tracked)
                    {
                        hand.Haptic(0.04f, 110f, 0.5f); // (felt in every tracked hand: the hand it reached is not known here)
                    }
                }
            }
            return took;
        }

        /// <summary>The weapon entry's name in a key ("name#prefab" here, "name&lt;sep&gt;workshop id" over the line).</summary>
        private static string EntryOf(string key, char separator)
        {
            if (string.IsNullOrEmpty(key))
            {
                return "";
            }
            int cut = key.IndexOf(separator);
            return cut >= 0 ? key.Substring(0, cut) : key;
        }
    }
}
