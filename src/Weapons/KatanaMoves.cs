using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Util;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// The game's katana by hand: its moves are on keys a VR player had no way to press (game parity, 2026-12-23). The free hand made a fist is the
    /// flat game's aim key while it is held (sheathed: the dash; drawn: bullets turned aside), and the magazine button its reload key (the
    /// finisher, once its rage is full); its ring stays on the HUD. Read by the input bridge and the HUD.
    /// </summary>
    internal static class KatanaMoves
    {
        private static Weapon _asked;
        private static bool _is;

        /// <summary>Whether this weapon is a katana (looked up once per weapon in the hand).</summary>
        internal static bool Held(Weapon weapon)
        {
            if (!(weapon is MeleeWeapon))
            {
                return false;
            }
            if (!ReferenceEquals(weapon, _asked))
            {
                _asked = weapon;
                _is = weapon.GetComponentInChildren<Katana>(true) != null || weapon.GetComponentInParent<Katana>() != null;
            }
            return _is;
        }
    }

    /// <summary>
    /// A map's own weapon pickup puts its gun in a slot, and the one that was there is gone, magazine and rounds with it: the flat game has no other
    /// way. Here it goes to the ground at the player's feet first, as one swapped for a gun picked up by hand does. The same gun again is a refill.
    /// </summary>
    [HarmonyPatch(typeof(WeaponPickup), "GiveEntryToActor")]
    internal static class MapPickupPatch
    {
        private static void Prefix(WeaponPickup __instance, Actor actor)
        {
            if (!VRManager.Active || actor == null || actor != GameContext.PlayerActor)
            {
                return;
            }
            int slot = (int)__instance.slot;
            Weapon current = slot >= 0 && slot < actor.weapons.Length ? actor.weapons[slot] : null;
            if (current == null || current.weaponEntry == null || current.weaponEntry.prefab == null || ReferenceEquals(current.weaponEntry, __instance.entry)
                || current.ammo <= 0 && current.spareAmmo <= 0)
            {
                return;
            }
            Log.Guard("Map pickup", () => WeaponSystem.Instance?.Drops?.PutAtFeet(current, actor, out bool _));
        }
    }
}
