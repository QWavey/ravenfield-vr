using HarmonyLib;
using Lua.Proxy;
using Lua.Wrapper;
using RavenfieldVR.Core;
using RavenfieldVR.Rig;
using RavenfieldVR.UI;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.Input
{
    /// <summary>
    /// What a mod's script asks of the mouse and of the player's view, answered from the headset (game parity, 2026-12-23): a window of its own with
    /// hit-tests on Input.mousePosition read the desktop's cursor, parked wherever the mouse was left, and "what is he looking at" came from the
    /// HUD's frame, which follows the head a moment late and up to 35 degrees off.
    /// </summary>
    internal static class ScriptPointer
    {
        /// <summary>
        /// The laser on a panel as the mouse on the screen that panel was made for: its place across the panel, in pixels from the bottom left.
        /// </summary>
        internal static bool Mouse(out Vector3 pixels)
        {
            pixels = Vector3.zero;
            VRInputModule laser = VRInputModule.Live;
            if (!VRManager.Active || laser == null || !laser.HasHit || laser.HitCanvas == null)
            {
                return false;
            }
            Canvas root = laser.HitCanvas.rootCanvas != null ? laser.HitCanvas.rootCanvas : laser.HitCanvas;
            var rt = (RectTransform)root.transform;
            return Pixels(rt.InverseTransformPoint(laser.HitPoint), rt.rect, Screen.width, Screen.height, out pixels);
        }

        /// <summary>A place on a canvas (its local units) as a screen's pixel.</summary>
        internal static bool Pixels(Vector2 local, Rect rect, float width, float height, out Vector3 pixels)
        {
            pixels = Vector3.zero;
            if (!(rect.width > 0f) || !(rect.height > 0f))
            {
                return false;
            }
            pixels = new Vector3((local.x - rect.xMin) / rect.width * width, (local.y - rect.yMin) / rect.height * height, 0f);
            return true;
        }

        /// <summary>The laser's buttons as the mouse's while it is on a panel: the trigger the left one, B the right one, as on the game's own menus.</summary>
        internal static bool Button(int button, int kind)
        {
            VRInputModule laser = VRInputModule.Live;
            if (!VRManager.Active || laser == null || !laser.HasHit || button < 0 || button > 1)
            {
                return false;
            }
            DigitalAction action = button == 0 ? laser.PointerHand == VRInput.GunHand ? DigitalAction.Fire : DigitalAction.Use : DigitalAction.MagRelease;
            return kind == 0 ? VRInput.GetHeld(action) : kind == 1 ? VRInput.GetPressed(action) : VRInput.GetReleased(action);
        }
    }

    [HarmonyPatch(typeof(InputProxy), nameof(InputProxy.mousePosition), MethodType.Getter)]
    internal static class ScriptMousePositionPatch
    {
        private static void Postfix(ref Vector3Proxy __result)
        {
            if (ScriptPointer.Mouse(out Vector3 pixels))
            {
                __result = Vector3Proxy.New(pixels);
            }
        }
    }

    [HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetMouseButton))]
    internal static class ScriptMouseHeldPatch
    {
        private static void Postfix(int button, ref bool __result) => __result |= ScriptPointer.Button(button, 0);
    }

    [HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetMouseButtonDown))]
    internal static class ScriptMouseDownPatch
    {
        private static void Postfix(int button, ref bool __result) => __result |= ScriptPointer.Button(button, 1);
    }

    [HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetMouseButtonUp))]
    internal static class ScriptMouseUpPatch
    {
        private static void Postfix(int button, ref bool __result) => __result |= ScriptPointer.Button(button, 2);
    }

    /// <summary>
    /// A script that reads Unity's own axes and buttons ("Horizontal", "Fire1"), as many a mod's vehicle or gadget does, rather than the game's keys:
    /// the controllers never move those, and its control did nothing. They get what the game's own keys of the same meaning get.
    /// </summary>
    internal static class ScriptAxes
    {
        internal static float Axis(string name)
        {
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "horizontal": return SteelInput.GetAxis(SteelInput.KeyBinds.Horizontal);
                case "vertical": return SteelInput.GetAxis(SteelInput.KeyBinds.Vertical);
                default: return 0f;
            }
        }

        internal static bool Key(string name, out SteelInput.KeyBinds bind)
        {
            bind = SteelInput.KeyBinds.Fire;
            switch ((name ?? "").Trim().ToLowerInvariant())
            {
                case "fire1": return true;
                case "fire2": bind = SteelInput.KeyBinds.Aim; return true;
                case "jump": bind = SteelInput.KeyBinds.Jump; return true;
                default: return false;
            }
        }
    }

    [HarmonyPatch]
    internal static class ScriptAxisPatches
    {
        [HarmonyPostfix, HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetAxis))]
        private static void Axis(string axisName, ref float __result) => Fill(axisName, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetAxisRaw))]
        private static void AxisRaw(string axisName, ref float __result) => Fill(axisName, ref __result);

        [HarmonyPostfix, HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetButton))]
        private static void Held(string buttonName, ref bool __result) =>
            __result |= VRManager.Active && ScriptAxes.Key(buttonName, out SteelInput.KeyBinds bind) && SteelInput.GetButton(bind);

        [HarmonyPostfix, HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetButtonDown))]
        private static void Down(string buttonName, ref bool __result) =>
            __result |= VRManager.Active && ScriptAxes.Key(buttonName, out SteelInput.KeyBinds bind) && SteelInput.GetButtonDown(bind);

        [HarmonyPostfix, HarmonyPatch(typeof(InputProxy), nameof(InputProxy.GetButtonUp))]
        private static void Up(string buttonName, ref bool __result) =>
            __result |= VRManager.Active && ScriptAxes.Key(buttonName, out SteelInput.KeyBinds bind) && SteelInput.GetButtonUp(bind);

        private static void Fill(string name, ref float result)
        {
            if (VRManager.Active && Mathf.Abs(result) < 0.01f)
            {
                result = ScriptAxes.Axis(name);
            }
        }
    }

    /// <summary>
    /// "Is it reloading", asked by a script (a mod's HUD, its own sounds): yes too while the gun in hand has its magazine out or its action open. The
    /// game's own flag is never set by hands, so such a mod saw no reload at all.
    /// </summary>
    [HarmonyPatch(typeof(WWeapon), nameof(WWeapon.IsReloading))]
    internal static class ScriptReloadingPatch
    {
        private static void Postfix(Weapon weapon, ref bool __result)
        {
            if (__result || weapon == null || !VRManager.Active || weapon.user == null || weapon.user != GameContext.PlayerActor || Weapons.WeaponSystem.Instance == null)
            {
                return;
            }
            Weapons.AmmoState state = Weapons.WeaponSystem.Instance.StateFor(weapon, create: false);
            __result = state != null && state.Participates && (state.UsesDetachableMag && !state.MagInserted || state.Open);
        }
    }

    /// <summary>A script's ray from the player's camera: from his eyes, where he looks (a use prompt named the thing beside the one he saw).</summary>
    [HarmonyPatch(typeof(WPlayerCamera), nameof(WPlayerCamera.GetCameraRay))]
    internal static class ScriptCameraRayPatch
    {
        private static void Postfix(Camera camera, ref Ray __result)
        {
            VRRig rig = VRRig.Instance;
            FpsActorController player = GameContext.Player;
            if (VRManager.Active && rig != null && rig.Head != null && player != null && camera != null && camera == player.fpCamera
                && (rig.Mode == RigMode.OnFoot || rig.Mode == RigMode.Anchored))
            {
                __result = new Ray(rig.Head.position, rig.Head.forward);
            }
        }
    }

    /// <summary>
    /// Watching a match: the trigger follows the soldier looked at, B lets him go (the flat game's left and right click: there was no way to pick one).
    /// </summary>
    [HarmonyPatch(typeof(SpectatorCamera), "LateUpdate")]
    internal static class SpectatorPickPatch
    {
        private static void Prefix(SpectatorCamera __instance)
        {
            VRRig rig = VRRig.Instance;
            if (!VRManager.Active || rig == null || rig.Head == null || GameContext.GameMenuOpen)
            {
                return;
            }
            if (VRInput.GetPressed(DigitalAction.Fire))
            {
                if (Physics.Raycast(rig.Head.position, rig.Head.forward, out RaycastHit hit) && !hit.collider.gameObject.isStatic)
                {
                    __instance.target = hit.collider.transform;
                    __instance.lastParentPosition = __instance.target.position;
                    VRInput.Haptic(VRInput.GunHand, 0.04f, 160f, 0.5f);
                }
            }
            else if (VRInput.GetPressed(DigitalAction.MagRelease))
            {
                __instance.target = null;
            }
        }
    }
}
