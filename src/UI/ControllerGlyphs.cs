using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using Valve.VR;

namespace RavenfieldVR.UI
{
    /// <summary>
    /// The game's own key prompts ("Respawn", "Change Fire Mode", "Use Finisher", a map's "Open the door") with the controllers' buttons on their
    /// keycaps, by the player's own SteamVR bindings: they showed the keyboard's keys, which nobody in a headset can press (game parity, 2026-12-23).
    /// </summary>
    internal static class ControllerGlyphs
    {
        private static readonly Dictionary<DigitalAction, string> Names = new Dictionary<DigitalAction, string>();
        private static float _namedAt = -100f;

        /// <summary>What a player with controllers does for a key of the game's; null where there is nothing (the keyboard's key stays).</summary>
        internal static string For(SteelInput.KeyBinds bind)
        {
            switch (bind)
            {
                case SteelInput.KeyBinds.Fire: return Button(DigitalAction.Fire, "RIGHT TRIGGER");
                case SteelInput.KeyBinds.Use: return Button(DigitalAction.Use, "LEFT TRIGGER");
                case SteelInput.KeyBinds.Reload: return Button(DigitalAction.MagRelease, "B");
                case SteelInput.KeyBinds.FireMode:
                case SteelInput.KeyBinds.NextScope:
                case SteelInput.KeyBinds.PreviousScope: return Button(DigitalAction.FireMode, "HOLD A");
                case SteelInput.KeyBinds.AutoHover: return Button(DigitalAction.FireMode, "HOLD A");
                case SteelInput.KeyBinds.Countermeasures: return Button(DigitalAction.SlideRelease, "A");
                case SteelInput.KeyBinds.Sprint: return Button(DigitalAction.Sprint, "LEFT STICK CLICK");
                case SteelInput.KeyBinds.Kick: return Button(DigitalAction.Kick, "HOLD RIGHT STICK");
                case SteelInput.KeyBinds.NextWeapon:
                case SteelInput.KeyBinds.PreviousWeapon: return Button(DigitalAction.WeaponNext, "RIGHT STICK CLICK");
                case SteelInput.KeyBinds.OpenLoadout: return Button(DigitalAction.Loadout, "Y TWICE");
                case SteelInput.KeyBinds.SquadLeaderKit: return Button(DigitalAction.Map, "Y");
                case SteelInput.KeyBinds.Call: return Button(DigitalAction.Squad, "X");
                case SteelInput.KeyBinds.Slowmotion: return Button(DigitalAction.SlowMotion, "A TWICE");
                case SteelInput.KeyBinds.TogglePauseMenu: return Button(DigitalAction.Pause, "HOLD Y");
                case SteelInput.KeyBinds.Scoreboard:
                case SteelInput.KeyBinds.PeekScoreboard:
                case SteelInput.KeyBinds.Map: return "LOOK AT WRIST";
                case SteelInput.KeyBinds.Jump: return "STICK UP";
                case SteelInput.KeyBinds.Crouch: return "STICK DOWN";
                case SteelInput.KeyBinds.Prone: return "HOLD STICK DOWN";
                case SteelInput.KeyBinds.Goggles: return "GRIP AT TEMPLE";
                case SteelInput.KeyBinds.Aim: return "SIGHTS UP";
                case SteelInput.KeyBinds.AimX:
                case SteelInput.KeyBinds.AimY: return "GUN HAND";
                case SteelInput.KeyBinds.Horizontal:
                case SteelInput.KeyBinds.Vertical:
                case SteelInput.KeyBinds.CarSteer:
                case SteelInput.KeyBinds.CarThrottle: return "LEFT STICK";
                case SteelInput.KeyBinds.HeliPitch:
                case SteelInput.KeyBinds.HeliRoll:
                case SteelInput.KeyBinds.PlanePitch:
                case SteelInput.KeyBinds.PlaneRoll: return "RIGHT STICK";
                case SteelInput.KeyBinds.HeliThrottle:
                case SteelInput.KeyBinds.HeliYaw:
                case SteelInput.KeyBinds.PlaneThrottle:
                case SteelInput.KeyBinds.PlaneYaw: return "LEFT STICK";
                case SteelInput.KeyBinds.Weapon1:
                case SteelInput.KeyBinds.Weapon2:
                case SteelInput.KeyBinds.Weapon3:
                case SteelInput.KeyBinds.Weapon4:
                case SteelInput.KeyBinds.Weapon5: return "HOLSTER";
                default: return null;
            }
        }

        /// <summary>The button an action is on, asked of SteamVR (the player may have changed it), or the standard one's name while it does not say.</summary>
        private static string Button(DigitalAction action, string standard)
        {
            if (Time.unscaledTime - _namedAt > 20f) // (changed in SteamVR's own screen while the game runs)
            {
                Names.Clear();
                _namedAt = Time.unscaledTime;
            }
            if (!Names.TryGetValue(action, out string name))
            {
                name = Ask(action);
                Names[action] = name;
            }
            return name ?? standard;
        }

        private static string Ask(DigitalAction action)
        {
            try
            {
                ulong handle = VRInput.HandleOf(action);
                CVRInput input = OpenVR.Input;
                if (handle == 0 || input == null)
                {
                    return null;
                }
                var found = new InputBindingInfo_t[4];
                uint count = 0;
                EVRInputError err = input.GetActionBindingInfo(handle, found, (uint)Marshal.SizeOf(typeof(InputBindingInfo_t)), ref count);
                return err == EVRInputError.None && count > 0 ? Name(found[0].rchDevicePathName, found[0].rchInputPathName, found[0].rchSlotName) : null;
            }
            catch (Exception e)
            {
                Log.ExceptionOnce("ControllerGlyphs.Ask", e);
                return null;
            }
        }

        /// <summary>"RIGHT TRIGGER", "HOLD A", "Y TWICE" from SteamVR's paths ("/user/hand/right", "/input/trigger", "long"); null when they say nothing.</summary>
        internal static string Name(string device, string input, string slot)
        {
            string part = Last(input);
            if (part.Length == 0)
            {
                return null;
            }
            bool left = Last(device) == "left", right = Last(device) == "right";
            string button;
            bool sided = true, clicked = false;
            switch (part)
            {
                case "thumbstick":
                case "joystick": button = "STICK"; clicked = true; break;
                case "trackpad": button = "PAD"; clicked = true; break;
                case "application_menu":
                case "system": button = "MENU"; break;
                case "a":
                case "b": button = part.ToUpperInvariant(); sided = left; break; // (the right hand's, but on controllers with one in each)
                case "x":
                case "y": button = part.ToUpperInvariant(); sided = right; break;
                default: button = part.Replace('_', ' ').ToUpperInvariant(); break;
            }
            string whole = (sided && left ? "LEFT " : sided && right ? "RIGHT " : "") + button;
            switch (Last(slot))
            {
                case "long":
                case "held": return "HOLD " + whole;
                case "double": return whole + " TWICE";
                default: return clicked ? whole + " CLICK" : whole;
            }
        }

        private static string Last(string path)
        {
            path = (path ?? "").Trim().TrimEnd('/');
            return path.Substring(path.LastIndexOf('/') + 1).ToLowerInvariant();
        }

        /// <summary>Two words one over the other, more on as many lines as keep each short: a keycap is square.</summary>
        internal static string OnKeycap(string name) => name.Replace(' ', '\n');
    }

    [HarmonyPatch(typeof(KeyboardGlyphGenerator), nameof(KeyboardGlyphGenerator.UpdateBindGlyph))]
    internal static class ControllerGlyphPatch
    {
        private static bool Prefix(KeyboardGlyphGenerator __instance, SteelInput.KeyBinds bind, KeyboardGlyphGenerator.GlyphElements target)
        {
            string name = VRManager.Active ? ControllerGlyphs.For(bind) : null;
            if (name == null || target.label == null || target.mainGraphic == null)
            {
                return true;
            }
            target.Hide();
            target.ShowMainGraphic(__instance.database.keySmall);
            target.label.resizeTextForBestFit = true; // (one letter as large as the game's; two or three words made to fit the key)
            target.label.resizeTextMinSize = 5;
            target.label.resizeTextMaxSize = 16;
            target.label.lineSpacing = 0.85f;
            target.ShowLabel(ControllerGlyphs.OnKeycap(name));
            return false;
        }
    }
}
