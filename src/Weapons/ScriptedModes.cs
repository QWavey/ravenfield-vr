using RavenfieldVR.Core;
using System;
using System.Collections.Generic;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    /// <summary>
    /// The name of the mode a weapon's own fire-mode script has just gone to, on the gun's counter as the mod's selector says its own ("SEMI",
    /// "AUTO"): a script's switch said nothing but a faint pulse, and on a three-mode rifle nobody knew which it was on. From the common script's
    /// list (its data's FIREMODE_MODES, "AUTO BURST SEMI") counted on from the mode it was in, set right by whether the gun is automatic now.
    /// </summary>
    internal static class ScriptedModes
    {
        private const float ReadAfter = 0.12f; // (the script sees the key at its next Update, and sets the gun's configuration then)
        private static readonly Dictionary<int, int> At = new Dictionary<int, int>(); // weapon instance -> place in its list
        private static Weapon _waiting;
        private static float _readAt;
        private static bool _autoBefore;

        /// <summary>The key was tapped (<see cref="WeaponSystem.HandleFireModePress"/>, or a switch put back): its mode is said in a moment.</summary>
        internal static void Tapped(Weapon weapon)
        {
            if (weapon == null || weapon.configuration == null)
            {
                return;
            }
            string[] list = List(weapon);
            int id = weapon.GetInstanceID();
            if (list.Length > 0)
            {
                if (!At.TryGetValue(id, out int at))
                {
                    if (At.Count > 200)
                    {
                        At.Clear(); // (guns of matches long over)
                    }
                    at = Start(list, weapon.configuration.auto);
                }
                At[id] = (at + 1) % list.Length;
            }
            _waiting = weapon;
            _autoBefore = weapon.configuration.auto;
            _readAt = Time.unscaledTime + ReadAfter;
        }

        /// <summary>Once a frame.</summary>
        internal static void Update(WeaponSystem system)
        {
            if (_waiting == null || Time.unscaledTime < _readAt)
            {
                return;
            }
            Weapon weapon = _waiting;
            _waiting = null;
            if (system.Held == null || system.Held.Weapon != weapon || weapon.configuration == null)
            {
                return;
            }
            string[] list = List(weapon);
            bool auto = weapon.configuration.auto;
            string said = null;
            if (list.Length > 0 && At.TryGetValue(weapon.GetInstanceID(), out int at))
            {
                at = Agree(list, at, auto);
                At[weapon.GetInstanceID()] = at;
                said = list[at];
            }
            else if (auto != _autoBefore)
            {
                said = auto ? "AUTO" : "SEMI";
            }
            if (said != null)
            {
                system.FlashMessage(said);
            }
        }

        private static string[] List(Weapon weapon)
        {
            var data = weapon.GetComponent<Ravenfield.Mods.Data.DataContainer>();
            string modes = data != null && data.HasString("FIREMODE_MODES") ? data.GetString("FIREMODE_MODES") : null;
            return modes == null ? Array.Empty<string>() : modes.ToUpperInvariant().Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);
        }

        /// <summary>Where in its list a gun begins: at AUTO when it is automatic, else at its first mode that is not.</summary>
        internal static int Start(string[] list, bool auto) => Agree(list, 0, auto);

        /// <summary>The place counted to, or the nearest after it that fits what the gun does now: AUTO is automatic, every other mode is not (a burst is the script's own).</summary>
        internal static int Agree(string[] list, int at, bool auto)
        {
            for (int k = 0; k < list.Length; k++)
            {
                int i = (at + k) % list.Length;
                if (list[i] == "AUTO" == auto)
                {
                    return i;
                }
            }
            return at % list.Length;
        }
    }
}
