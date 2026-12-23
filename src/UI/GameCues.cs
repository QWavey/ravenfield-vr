using HarmonyLib;
using RavenfieldVR.Core;
using RavenfieldVR.Input;
using RavenfieldVR.Rig;
using RavenfieldVR.Util;
using UnityEngine;

namespace RavenfieldVR.UI
{
    /// <summary>
    /// What the flat game tells at the edge of the screen or asks of the keyboard, told and answered in the headset (game parity, 2026-12-23):
    /// each was there on the monitor and nowhere for a VR player.
    /// </summary>
    internal static class GameCues
    {
        private static float _nextLook, _bleedSaidAt = -1000f;
        private static bool _bleeding;

        /// <summary>Once a frame from the rig.</summary>
        internal static void Update(VRRig rig)
        {
            if (Time.unscaledTime < _nextLook)
            {
                return;
            }
            _nextLook = Time.unscaledTime + 0.5f;
            // A battle's side with half the other's flags loses soldiers by the second: the flat game's arrow and flashing counter are on the match
            // bar, which in VR comes with the wrist look only.
            var battle = GameModeBase.activeGameMode as BattleMode;
            bool bleeding = battle != null && GameContext.InGame && !GameManager.gameOver && Time.time > battle.allowTicketBleedTime
                            && battle.bleedTeam >= 0 && battle.bleedTeam == GameManager.PlayerTeam();
            if (bleeding && !_bleeding && Time.unscaledTime - _bleedSaidAt > 60f)
            {
                _bleedSaidAt = Time.unscaledTime;
                UISystem.Instance?.Notice?.Show("Your team is losing soldiers by the minute: take back a flag.", 5f);
                foreach (VRHand hand in rig.Hands)
                {
                    if (hand != null && hand.Tracked)
                    {
                        hand.Haptic(0.12f, 80f, 0.5f);
                    }
                }
            }
            _bleeding = bleeding;
        }

        // ---- the hit marker over what was hit ---------------------------------------------------------

        private static Vector3 _hitAt;
        private static bool _moved;
        private static Vector3 _home;

        internal static void OnHit(Vector3 at) => _hitAt = at;

        /// <summary>
        /// The game's hit marker is a cross in the middle of the screen, where the flat gun points. The headset looks where it likes: the cross
        /// stood in the middle of the view while the shot had landed at its edge. Drawn over the place that was hit.
        /// </summary>
        internal static void PlaceHitMarker(IngameUI ui)
        {
            if (ui.hitmarker == null)
            {
                return;
            }
            RectTransform cross = ui.hitmarker.rectTransform;
            Transform frame = cross.parent;
            Camera eye = VRRig.Instance != null ? VRRig.Instance.Camera : null;
            if (!ui.hitmarker.enabled || eye == null || frame == null || _hitAt == Vector3.zero)
            {
                if (_moved)
                {
                    cross.localPosition = _home;
                    _moved = false;
                }
                return;
            }
            if (!_moved)
            {
                _home = cross.localPosition;
                _moved = true;
            }
            Vector3 from = eye.transform.position;
            Vector3 way = (_hitAt - from).normalized;
            float toward = Vector3.Dot(way, eye.transform.forward);
            var plane = new UnityEngine.Plane(frame.forward, frame.TransformPoint(_home));
            if (toward < 0.6f || !plane.Raycast(new Ray(from, way), out float distance) || distance > 50f)
            {
                cross.localPosition = _home; // (outside the view, a shot from the hip behind the shoulder: the middle, as in the flat game)
                return;
            }
            cross.position = from + way * distance;
        }
    }

    [HarmonyPatch(typeof(IngameUI), nameof(IngameUI.OnDamageDealt))]
    internal static class HitPlacePatch
    {
        private static void Prefix(DamageInfo info)
        {
            if (info.isPlayerSource)
            {
                GameCues.OnHit(info.point);
            }
        }
    }

    [HarmonyPatch(typeof(IngameUI), "LateUpdate")]
    internal static class HitMarkerPlacePatch
    {
        private static void Postfix(IngameUI __instance)
        {
            if (VRManager.Active)
            {
                GameCues.PlaceHitMarker(__instance);
            }
        }
    }

    /// <summary>
    /// The game's screen shake (a blast close by, a sword's heavy blow, a map's own quake) moves the flat camera, which the headset does not follow: a
    /// small, short turn of the view for it, the jolt a shot gives (VRRig.ShakeView: under a degree, never a shift, with its setting).
    /// </summary>
    [HarmonyPatch(typeof(PlayerFpParent), nameof(PlayerFpParent.ApplyScreenshake))]
    internal static class ScreenShakePatch
    {
        private static void Postfix(float magnitude)
        {
            if (VRManager.Active && VRRig.Instance != null && magnitude > 0f)
            {
                VRRig.Instance.ShakeView(Mathf.Clamp(magnitude / 6f, 0.3f, 2f));
            }
        }
    }

    /// <summary>A flag the player stands at taken for his team: a pulse in both hands (its words are on the HUD, and he may be looking down a sight).</summary>
    [HarmonyPatch(typeof(GameModeBase), nameof(GameModeBase.CapturePointChangedOwner))]
    internal static class FlagTakenPatch
    {
        private static void Postfix(CapturePoint capturePoint, bool initialOwner)
        {
            Actor me = GameContext.PlayerActor;
            if (!VRManager.Active || initialOwner || capturePoint == null || me == null || me.dead || VRRig.Instance == null
                || capturePoint.owner != me.team || Vector3.Distance(me.Position(), capturePoint.transform.position) > capturePoint.captureRange + 5f)
            {
                return;
            }
            foreach (VRHand hand in VRRig.Instance.Hands)
            {
                if (hand != null && hand.Tracked)
                {
                    hand.Haptic(0.09f, 120f, 0.5f);
                }
            }
        }
    }

    /// <summary>The Haunted mode's end: "PRESS ENTER TO RESTART", which no controller has. The trigger does it, and the screen says so.</summary>
    [HarmonyPatch(typeof(SpookOpsMode), "Update")]
    internal static class HauntedRestartPatch
    {
        private static float _shownAt = -1f;

        private static void Postfix(SpookOpsMode __instance)
        {
            bool shown = VRManager.Active && __instance.gameOver && __instance.gameEndPanel != null && __instance.gameEndPanel.activeSelf
                         && __instance.gameEndText != null && __instance.gameEndText.enabled;
            if (!shown)
            {
                _shownAt = -1f;
                return;
            }
            if (_shownAt < 0f)
            {
                _shownAt = Time.unscaledTime;
                __instance.gameEndText.text = __instance.gameEndText.text.Replace("PRESS ENTER TO RESTART", "PULL THE TRIGGER TO RESTART");
            }
            // (Not in its first second: he may still be shooting.)
            if (Time.unscaledTime - _shownAt > 1f && !GameContext.GameMenuOpen && VRInput.GetPressed(DigitalAction.Fire))
            {
                _shownAt = -1f;
                GameManager.RestartLevel();
            }
        }
    }

    /// <summary>A scene without a match (the campaign's lobby) is left with Escape: the menu button does it too, there is no player to open the pause menu.</summary>
    [HarmonyPatch(typeof(NoGameplayScene), nameof(NoGameplayScene.Update))]
    internal static class LobbyLeavePatch
    {
        private static void Postfix(NoGameplayScene __instance)
        {
            if (!VRManager.Active || !__instance.quitOnEscapePress || !VRInput.GetPressed(DigitalAction.Pause))
            {
                return;
            }
            if (Ravenfield.Campaign.CampaignState.HasActiveCampaign() && !Ravenfield.Campaign.CampaignState.IsInLobbyScene())
            {
                GameManager.ReturnToCampaignLobby();
            }
            else
            {
                GameManager.ReturnToMenu();
            }
        }
    }

    /// <summary>The killed-by picture's second line is the game's placeholder ("Info about stuff"): the gun he did it with.</summary>
    [HarmonyPatch(typeof(KillCamera), nameof(KillCamera.Show))]
    internal static class KilledWithPatch
    {
        private static void Prefix(Actor killer, ref string info)
        {
            if (VRManager.Active)
            {
                Weapon with = killer != null ? killer.activeWeapon : null;
                info = with != null && with.weaponEntry != null ? System.Text.RegularExpressions.Regex.Replace(with.weaponEntry.name ?? "", "<[^>]+>", "") : "";
            }
        }
    }

    /// <summary>
    /// The squad leader's kit reads its distance and opens its map at the point the kit is held at, not at the one the head looks at (up to 35 degrees
    /// apart: that far off the eye it still counts as aimed).
    /// </summary>
    [HarmonyPatch(typeof(SquadLeaderKit), "Raycast")]
    internal static class KitPointsPatch
    {
        private static bool Prefix(SquadLeaderKit __instance, ref RaycastHit hitInfo, ref bool __result)
        {
            Weapons.HeldWeapon held = VRManager.Active ? Weapons.WeaponSystem.Instance?.Held : null;
            if (held == null || !ReferenceEquals(held.Weapon, __instance) || held.Rig == null || held.Rig.GunBody == null)
            {
                return true;
            }
            var ray = new Ray(held.Rig.ToWorld(held.Rig.Data.MuzzlePoint), held.Rig.AimWorld);
            bool water = WaterLevel.Raycast(ray, out RaycastHit wet);
            __result = Physics.Raycast(ray, out hitInfo, 999999f, 1);
            if (water && (!__result || wet.distance < hitInfo.distance))
            {
                hitInfo = wet;
                __result = true;
            }
            return false;
        }
    }

    /// <summary>A cutscene's black bars on foot: the headset keeps the player's own view there (VRRig), and the bars lay over it with nothing cinematic between them.</summary>
    [HarmonyPatch(typeof(CinematicUI), nameof(CinematicUI.ShowPassepartout))]
    internal static class LetterboxPatch
    {
        private static bool Prefix() => !(VRManager.Active && GameContext.PlayerOnFoot);
    }

    /// <summary>
    /// The options' key page waits for a key once a bind is clicked, for ever with controllers only (its button greyed, "Press a button"): any
    /// button of theirs ends the wait, and he is told where theirs are changed. A keyboard's key still binds.
    /// </summary>
    [HarmonyPatch(typeof(SteelInputBinder), "Update")]
    internal static class RebindEndsPatch
    {
        private static SteelInputBinder _of;
        private static float _since;

        private static void Postfix(SteelInputBinder __instance)
        {
            if (!VRManager.Active || !__instance.waitingForRebind)
            {
                if (ReferenceEquals(_of, __instance))
                {
                    _of = null;
                }
                return;
            }
            if (!ReferenceEquals(_of, __instance))
            {
                _of = __instance;
                _since = Time.unscaledTime;
                return; // (the click that began it)
            }
            if (Time.unscaledTime - _since > 0.3f && AnyKeyPrompts.ControllerPressed())
            {
                __instance.CancelRebind();
                UISystem.Instance?.Notice?.Show("These are the keyboard's keys. The controllers' buttons: SteamVR, Settings, Controllers, Manage controller bindings.", 7f);
            }
        }
    }
}
