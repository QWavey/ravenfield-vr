using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using RavenfieldVR.Core;
using UnityEngine;

namespace RavenfieldVR.Weapons
{
    // (Filled by JsonUtility from the file, never in code: no "never assigned" warning for its fields.)
#pragma warning disable CS0649
    [Serializable]
    internal sealed class WeaponOverride
    {
        /// <summary>
        /// The weapon's name: its prefab name, its entry name or its display name, in any case, the "(Clone)" tag aside. A
        /// substring only with "contains": true (exact by default: "ak" reached "Akimbo" and every other gun with "ak" in its name).
        /// </summary>
        public string match = "";
        /// <summary>"true": match is a substring of any of the names. Off: the whole name only.</summary>
        public bool contains;
        /// <summary>SelfLoading, Manual, ShellFed, SingleShot, BreakOpen, Throwable, Melee or NoAmmo; empty keeps the detected one.</summary>
        public string action = "";
        /// <summary>Name of the magazine transform; empty keeps the detected one.</summary>
        public string magazine = "";
        /// <summary>Name of the slide/bolt/pump transform; empty keeps the detected one.</summary>
        public string slide = "";
        /// <summary>Slide travel in metres; 0 keeps the detected value.</summary>
        public float slideTravel;
        /// <summary>"true"/"false" to force slide lock on empty; empty keeps the detected value.</summary>
        public string lockOnEmpty = "";
        /// <summary>Metres the grip point is shifted along the barrel (+ forward) and up.</summary>
        public float gripForward;
        public float gripUp;
        /// <summary>Degrees of extra barrel pitch for this weapon only.</summary>
        public float pitch;
        /// <summary>"true"/"false": whether a fresh magazine can knock the seated one out; empty keeps the detected value.</summary>
        public string magKick = "";
    }

#pragma warning restore CS0649

    [Serializable]
    internal sealed class WeaponOverrideFile
    {
        public WeaponOverride[] weapons = new WeaponOverride[0];
    }

    /// <summary>
    /// Per-weapon corrections for mods the automatic analysis gets wrong, read from
    /// BepInEx/config/RavenfieldVR.weapons.json (created with an example entry on first run).
    /// </summary>
    public static class WeaponOverrides
    {
        private static WeaponOverrideFile _file;
        private static DateTime _loadedStamp;
        public static string FilePath => Path.Combine(Paths.ConfigPath, "RavenfieldVR.weapons.json");

        private static void EnsureLoaded()
        {
            try
            {
                string path = FilePath;
                if (!File.Exists(path))
                {
                    var example = new WeaponOverrideFile
                    {
                        weapons = new[]
                        {
                            new WeaponOverride { match = "example: put the whole weapon name here", action = "Manual", slide = "bolt", slideTravel = 0.09f }
                        }
                    };
                    File.WriteAllText(path, JsonUtility.ToJson(example, true));
                }
                DateTime stamp = File.GetLastWriteTimeUtc(path);
                if (_file != null && stamp == _loadedStamp)
                {
                    return;
                }
                bool changed = _file != null;
                // (Taken once the file is read: set before, a read refused for a moment (an editor or a virus scan holding the file) left no
                // overrides for the session; overrides scout. A file read but broken is still not read again until it is saved again.)
                string text = File.ReadAllText(path);
                _loadedStamp = stamp;
                WeaponOverrideFile read;
                try
                {
                    read = JsonUtility.FromJson<WeaponOverrideFile>(text) ?? new WeaponOverrideFile();
                }
                catch (Exception e)
                {
                    // Each broken save said (once a session before: a second slip went unsaid), and the overrides that loaded last
                    // kept (dropped, every weapon lost its corrections over one missing comma; round-7 scout).
                    Log.WarnOnce("overrides:" + stamp.Ticks, $"Could not read {path} ({e.Message}): "
                                 + (_file != null ? "the overrides read before stay until it is fixed." : "no overrides until it is fixed."));
                    _file = _file ?? new WeaponOverrideFile();
                    return;
                }
                WarnUnknownKeys(text);
                _file = read;
                _matchesChecked = false;
                if (changed)
                {
                    // Edited while the game runs: weapons not analysed yet this scene take it; the measured shapes of the hand
                    // volume and the stand-in go too (they sat in the old grip frame; bug hunt 251.14). A weapon already
                    // drawn this scene keeps its rig until the next scene (bug hunt 251.11: the log said otherwise).
                    WeaponAnalyzer.ClearCache();
                    GunVolume.ClearCache();
                    ShapeFit.ClearCache();
                    Log.Info("Weapon overrides changed: weapons analysed from now on (and every weapon from the next map) use them.");
                }
            }
            catch (Exception e)
            {
                Log.WarnOnce("overrides", "Could not read " + FilePath + ": " + e.Message);
                _file = _file ?? new WeaponOverrideFile(); // (the overrides read before kept, as for a broken save)
            }
        }

        private static readonly string[] KnownKeys =
        {
            "weapons", "match", "contains", "action", "magazine", "slide", "slideTravel", "lockOnEmpty", "gripForward", "gripUp", "pitch", "magKick"
        };

        // (A verbatim string: the escaped one closed its class with "\]", the regex never compiled, and the class's initializer
        // threw on first use, every weapon's analysis with it: the user's play of 2026-10-28 16:05.)
        private static readonly System.Text.RegularExpressions.Regex Key = new System.Text.RegularExpressions.Regex(@"""([^""\\]+)""\s*:");

        /// <summary>
        /// Keys the file has that no override field takes, said once each: the reader matches names exactly and skips the rest
        /// without a word, so "slidetravel" or "Match" did nothing and nothing said why (round-7 scout).
        /// </summary>
        private static void WarnUnknownKeys(string text)
        {
            foreach (System.Text.RegularExpressions.Match m in Key.Matches(text))
            {
                string key = m.Groups[1].Value;
                if (Array.IndexOf(KnownKeys, key) >= 0)
                {
                    continue;
                }
                string near = KnownKeys.FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));
                Log.WarnOnce("override-key:" + key, $"Weapon overrides: \"{key}\" is no setting of an override, so it is left out"
                             + (near != null ? $" (the name is \"{near}\", in that case)." : $" (they are: {string.Join(", ", KnownKeys.Skip(1).ToArray())})."));
            }
        }

        /// <summary>"true" / "false" in any case; empty is unset; anything else is said once.</summary>
        private static bool? Flag(string value, string match, string field)
        {
            if (string.IsNullOrEmpty(value))
            {
                return null;
            }
            if (string.Equals(value.Trim(), "true", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(value.Trim(), "false", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            Log.WarnOnce($"override-{field}:{value}", $"Weapon override '{match}': {field} '{value}' is neither true nor false.");
            return null;
        }

        public static void Apply(Weapon w, WeaponRigData d)
        {
            EnsureLoaded();
            if (_file.weapons == null)
            {
                return;
            }
            CheckMatches();
            foreach (WeaponOverride o in _file.weapons)
            {
                if (o == null || string.IsNullOrEmpty(o.match) || o.match.StartsWith("example") || !Names(w, o, d))
                {
                    continue;
                }
                if (!string.IsNullOrEmpty(o.action))
                {
                    // Any case ("manual", "Manual"); a name that is no action is said, not dropped silently.
                    string action = Array.Find(Enum.GetNames(typeof(ActionType)), n => string.Equals(n, o.action.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (action != null)
                    {
                        d.Action = (ActionType)Enum.Parse(typeof(ActionType), action);
                        // Cycled by hand as the overridden action is (as the analysis decides it): a gun made Manual kept
                        // cycling by itself, one made SelfLoading still asked for a hand on every shot (85-agent review).
                        d.CyclesByHand = d.Action == ActionType.Manual
                                         || d.Action == ActionType.ShellFed && w.configuration != null && !WeaponAnalyzer.AuthoredAuto(w) && w.configuration.cooldown >= 0.45f;
                    }
                    else
                    {
                        Log.WarnOnce("override-action:" + o.action, $"Weapon override '{o.match}': '{o.action}' is no action ({string.Join(", ", Enum.GetNames(typeof(ActionType)))}).");
                    }
                }
                // A name with no such part is said, as an action that is none is (a typo did nothing without a word), and the
                // detected part is kept whole: the slide's companions were cleared before the name was looked up, so a misspelt
                // slide left the detected one moving without them (bug hunt, 2026-10-22).
                if (!string.IsNullOrEmpty(o.magazine))
                {
                    Transform t = FindChild(w.transform, o.magazine);
                    if (t != null)
                    {
                        d.MagazinePath = WeaponRig.PathOf(w.transform, t);
                    }
                    else
                    {
                        Log.WarnOnce("override-magazine:" + o.match + ":" + o.magazine, $"Weapon override '{o.match}': {w.name} has no part named '{o.magazine}' (magazine); the detected one is kept.");
                    }
                }
                if (!string.IsNullOrEmpty(o.slide))
                {
                    Transform t = FindChild(w.transform, o.slide);
                    if (t != null)
                    {
                        // The analysed companions belonged to the analysed slide.
                        d.SlideCompanionPaths.Clear();
                        d.SlideCompanionRest.Clear();
                        d.PumpBoltCompanion = false;
                        d.SlidePath = WeaponRig.PathOf(w.transform, t);
                        d.SlideRestLocal = t.localPosition;
                    }
                    else
                    {
                        Log.WarnOnce("override-slide:" + o.match + ":" + o.slide, $"Weapon override '{o.match}': {w.name} has no part named '{o.slide}' (slide); the detected one is kept.");
                    }
                }
                if (o.slideTravel > 0.3f)
                {
                    // (Bounded: "9" for 0.09 put the stroke metres from the gun; patches scout.)
                    Log.WarnOnce("override-travel:" + o.match, $"Weapon override '{o.match}': slideTravel {o.slideTravel} m is longer than any gun's stroke (up to 0.3); the detected stroke is kept.");
                }
                else if (o.slideTravel > 0f)
                {
                    // Along the analysed stroke; back along the bore when none was measured (a zero stroke kept the override at 0).
                    Vector3 stroke = d.SlideTravel.sqrMagnitude > 1e-8f ? d.SlideTravel.normalized : -d.AimAxis.normalized;
                    d.SlideTravel = stroke * o.slideTravel;
                }
                else if (o.slideTravel < 0f)
                {
                    // Reported as every other invalid value here (it was dropped without a word).
                    Log.WarnOnce("override-travel:" + o.match, $"Weapon override '{o.match}': slideTravel {o.slideTravel} is not a length (metres, above 0); the detected stroke is kept.");
                }
                bool? lockOnEmpty = Flag(o.lockOnEmpty, o.match, "lockOnEmpty");
                if (lockOnEmpty.HasValue)
                {
                    d.LockOnEmpty = lockOnEmpty.Value;
                }
                bool? magKick = Flag(o.magKick, o.match, "magKick");
                if (magKick.HasValue)
                {
                    d.MagKickable = magKick.Value;
                }
                if (Mathf.Abs(o.gripForward) <= 0.5f && Mathf.Abs(o.gripUp) <= 0.5f)
                {
                    d.GripPoint += d.AimAxis * o.gripForward + d.Up * o.gripUp;
                }
                else
                {
                    // (Bounded as slideTravel: half a metre is past any grip; patches scout.)
                    Log.WarnOnce("override-grip:" + o.match, $"Weapon override '{o.match}': gripForward {o.gripForward} / gripUp {o.gripUp} m reach past the gun (up to 0.5); the detected grip is kept.");
                }
                if (o.pitch != 0f)
                {
                    Quaternion q = Quaternion.AngleAxis(-o.pitch, Vector3.Cross(d.Up, d.AimAxis));
                    d.AimAxis = q * d.AimAxis;
                    d.Up = q * d.Up;
                }
                d.Notes += "override(" + o.match + ") ";
            }
        }

        private static bool _matchesChecked;

        /// <summary>
        /// Once per file: an override whose match names no installed weapon is said, with the weapons it is part of. A match is the
        /// whole name since 2026-10-19 ("contains": true for a part), and a file written before with "ak" or "mosin" stopped
        /// doing anything without a word (review, 2026-10-20).
        /// </summary>
        private static void CheckMatches()
        {
            if (_matchesChecked || WeaponManager.instance == null || WeaponManager.instance.allWeapons == null || WeaponManager.instance.allWeapons.Count == 0)
            {
                return;
            }
            _matchesChecked = true;
            foreach (WeaponOverride o in _file.weapons)
            {
                if (o == null || string.IsNullOrEmpty(o.match) || o.match.StartsWith("example") || o.contains)
                {
                    continue;
                }
                string match = o.match.Trim();
                var near = new List<string>();
                bool any = false;
                foreach (WeaponManager.WeaponEntry e in WeaponManager.instance.allWeapons)
                {
                    if (e == null)
                    {
                        continue;
                    }
                    Weapon pw = e.prefab != null ? e.prefab.GetComponent<Weapon>() : null;
                    string[] names = { e.name, e.prefab != null ? e.prefab.name : null, pw != null ? pw.displayName : null };
                    if (names.Any(n => Same(n, match)))
                    {
                        any = true;
                        break;
                    }
                    if (near.Count < 5 && names.Any(n => n != null && n.IndexOf(match, StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        near.Add(e.name);
                    }
                }
                if (!any)
                {
                    Log.WarnOnce("override-nomatch:" + match, $"Weapon override '{match}' names no weapon (a match is the whole name; add \"contains\": true for a part of it)"
                                 + (near.Count > 0 ? ": it is part of " + string.Join(", ", near) + "." : "."));
                }
            }
        }

        /// <summary>
        /// Whether an override names this weapon: exactly, against its prefab, entry or display name (the "(Clone)" tag dropped, as
        /// WeaponAnalyzer.KeyOf does), or as a substring of any of them behind "contains" (2026-10-19: a short word hit unrelated guns).
        /// </summary>
        private static bool Names(Weapon w, WeaponOverride o, WeaponRigData d = null)
        {
            string match = o.match.Trim().ToLowerInvariant();
            if (match.Length == 0)
            {
                return false; // a blank match names no weapon (it would match every blank name, and with "contains" every weapon)
            }
            string entry = w.weaponEntry != null ? w.weaponEntry.name : null;
            if (entry == null && d != null && d.Key != null && d.Key.IndexOf('#') > 0)
            {
                // (A prefab analysed in the menu's warm-up has no entry of its own: its name is the key's first part. A match by entry
                // name never applied there, and the drawn gun took the warmed rig uncorrected; overrides scout, 2026-12-01.)
                entry = d.Key.Substring(0, d.Key.IndexOf('#'));
            }
            if (o.contains)
            {
                // (The "(Clone)" tag dropped here too: "clone" or "(c" named every spawned gun and none of their prefabs; round-7 scout.)
                return ((w.name ?? "").Replace("(Clone)", "") + " " + entry + " " + w.displayName).ToLowerInvariant().Contains(match);
            }
            return Same(w.name, match) || Same(entry, match) || Same(w.displayName, match);
        }

        private static bool Same(string name, string match) =>
            string.Equals((name ?? "").Replace("(Clone)", "").Trim(), match, StringComparison.OrdinalIgnoreCase);

        private static Transform FindChild(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (string.Equals(t.name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return t;
                }
            }
            return null;
        }
    }
}
