using HarmonyLib;
using RavenfieldVR.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace RavenfieldVR.Rig
{
    /// <summary>
    /// Getting hit, the VR way. The game shows damage as a flat full-screen vignette and a rotating arrow on a screen
    /// canvas, which in the headset is a red picture hanging in front of you. In VR those are hidden; instead, as approved
    /// (Tasks 209 F, G; drawn by <see cref="LensEffects"/>): a red glow on the side the hit came from, in both eyes and
    /// stronger in the nearer one, for half a second, with a short buzz in the hand on that side; and at low health a red
    /// edge pulsing with a heartbeat while the colour drains from the view (a grey veil). All of it gone when healed.
    /// </summary>
    public sealed class DamageFeedback
    {
        public static DamageFeedback Instance { get; private set; }

        private const float Distance = 0.26f;

        private float _lowHealth;
        private float _lastHp = -1f; // (last frame's health of a living body; -1 when dead or not yet read: a respawn is not a heal)
        private float _vignetteAt = -10f, _directionAt = -10f;
        /// <summary>The grey veil that drains the colour from the view at low health (Tasks 209 G).</summary>
        private readonly GameObject _veil;
        private readonly Material _veilMaterial;
        private float _beatPhase;

        public DamageFeedback(Transform head)
        {
            Instance = this;
            // A grey veil over the whole view: mixed toward grey, the world loses its colour.
            _veil = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _veil.name = "Low Health Veil";
            Object.Destroy(_veil.GetComponent<Collider>());
            _veil.layer = 5;
            _veil.transform.SetParent(head, false);
            _veil.transform.localPosition = new Vector3(0f, 0f, Distance + 0.01f);
            // To 60 degrees out from the middle, so both eyes are covered to the view's edge (2.4 stopped at 46-52 degrees).
            _veil.transform.localScale = new Vector3(3.6f, 3.6f, 1f) * Distance;
            _veilMaterial = new Material(Shader.Find("Sprites/Default")) { renderQueue = 4000, color = new Color(0.32f, 0.32f, 0.33f, 0f) };
            var vr = _veil.GetComponent<MeshRenderer>();
            vr.sharedMaterial = _veilMaterial;
            vr.shadowCastingMode = ShadowCastingMode.Off;
            vr.receiveShadows = false;
            _veil.SetActive(false);
        }

        /// <summary>Autotest: the share of health to show (-1: the player's own).</summary>
        internal static float TestHealthShare = -1f;

        /// <summary>
        /// Set while the game handles damage that came from no direction (a damage zone, a script): its arrow then points
        /// "right" (atan2 of nothing), and the glow and the buzz would go to the right.
        /// </summary>
        internal static bool NoDirection;

        /// <summary>The game's damage vignette (a hit).</summary>
        public void OnVignette(float intensity, float duration)
        {
            _vignetteAt = Time.unscaledTime;
        }

        private Input.Hand _directionHand;
        private float _directionBuzzAt = -10f;

        /// <summary>The game's hit-direction arrow: angle in the view (0 in front, 90 to the left).</summary>
        public void OnHitDirection(float angle, bool balanceOnly)
        {
            _directionAt = Time.unscaledTime;
            if (NoDirection)
            {
                LensEffects.Instance?.Hit(180f, balanceOnly); // from no side: glows from below, no hand buzzes alone
                return;
            }
            LensEffects.Instance?.Hit(angle, balanceOnly);
            // A short buzz in the hand on the side it came from (angle 90 = from the left).
            float side = -Mathf.Sin(angle * Mathf.Deg2Rad);
            VRRig rig = VRRig.Instance;
            if (rig != null && !balanceOnly && Mathf.Abs(side) > 0.3f)
            {
                _directionHand = side > 0f ? Input.Hand.Right : Input.Hand.Left;
                _directionBuzzAt = Time.unscaledTime;
                rig.Hand(_directionHand).Haptic(0.07f, 70f, Mathf.Clamp01(0.4f + Mathf.Abs(side) * 0.5f));
            }
        }

        public void OnDamage(float damage)
        {
            if (damage <= 0.5f)
            {
                return;
            }
            float amp = Mathf.Clamp(0.25f + damage / 60f, 0.25f, 1f);
            VRRig rig = VRRig.Instance;
            if (rig != null)
            {
                // Just after a hit from one side, that hand keeps its own buzz and the other gets a softer one: the even buzz
                // on both laid over it and the side could not be felt (85-agent review).
                bool sided = Time.unscaledTime - _directionBuzzAt < 0.15f;
                foreach (VRHand h in rig.Hands)
                {
                    if (sided && h.Side == _directionHand)
                    {
                        continue;
                    }
                    h.Haptic(0.06f + amp * 0.08f, 55f, sided ? amp * 0.5f : amp);
                }
            }
        }

        private Weapon _refillOf;
        private int _refillSpare = -1;
        private float _refillAt = -10f;

        /// <summary>
        /// A teammate's ammo box or a crate filling the gun in hand: two light taps in the free hand (only the game's sound told it, and the count on
        /// the wrist for one who looks). Not a magazine put back in its pouch: that comes from a hand that holds one.
        /// </summary>
        private void FeelRefill(Actor actor)
        {
            Weapon w = actor != null && !actor.dead ? actor.activeWeapon : null;
            int spare = w != null ? w.spareAmmo : -1;
            int magazine = w != null && w.configuration != null ? Mathf.Max(1, w.configuration.ammo) : 1;
            VRHand free = VRRig.Instance != null ? VRRig.Instance.Off : null;
            if (w != null && ReferenceEquals(w, _refillOf) && _refillSpare >= 0 && spare > _refillSpare && spare - _refillSpare >= Mathf.Min(magazine, 5)
                && !w.reloading && Time.unscaledTime - _refillAt > 1f && free != null && free.Tracked && free.Role == HandRole.Free && free.Held == null
                && !Util.GameContext.GameMenuOpen)
            {
                _refillAt = Time.unscaledTime;
                free.Haptic(0.03f, 160f, 0.35f);
            }
            _refillOf = w;
            _refillSpare = spare;
        }

        public void Update()
        {
            float now = Time.unscaledTime;
            // A vignette the game showed without its arrow (none known for the player: Actor.Damage shows both): from below.
            if (now - _vignetteAt > 0.1f && _vignetteAt > _directionAt + 0.25f)
            {
                _vignetteAt = -10f;
                LensEffects.Instance?.Hit(180f, false);
            }
            Actor actor = Util.GameContext.PlayerActor;
            float healthShare = actor != null && !actor.dead && actor.maxHealth > 0f ? actor.health / actor.maxHealth : 1f;
            // A heal (a medipack's pulse, a teammate's kit: 30 at a time) felt once in the free hand, soft and short, as the hit is felt in both.
            if (actor != null && !actor.dead && _lastHp >= 0f && actor.health > _lastHp + 5f && !Util.GameContext.GameMenuOpen)
            {
                VRRig healRig = VRRig.Instance;
                VRHand healFree = healRig != null ? healRig.Off : null;
                if (healFree != null && healFree.Tracked)
                {
                    healFree.Haptic(0.05f, 80f, 0.25f);
                }
            }
            _lastHp = actor != null && !actor.dead ? actor.health : -1f;
            FeelRefill(actor);
            if (TestHealthShare >= 0f)
            {
                healthShare = TestHealthShare;
            }
            // (Held in a pause: the veil beat on behind the menu.)
            float dt = GameManager.IsPaused() ? 0f : Time.unscaledDeltaTime;
            // Below half health, fully at a quarter; eased in and out over a second or two.
            _lowHealth = Mathf.MoveTowards(_lowHealth, Mathf.Clamp01((0.5f - healthShare) * 4f), dt);
            // The heartbeat: a double beat, faster the lower the health (70 to 110 a minute).
            float phaseBefore = _beatPhase;
            _beatPhase = (_beatPhase + dt * Mathf.Lerp(70f, 110f, _lowHealth) / 60f) % 1f;
            HeartbeatInHand(actor, phaseBefore);
            float beat = Mathf.Exp(-Mathf.Pow((_beatPhase - 0.08f) / 0.05f, 2f)) + 0.6f * Mathf.Exp(-Mathf.Pow((_beatPhase - 0.3f) / 0.05f, 2f));
            bool alive = actor != null && !actor.dead;
            if (!alive)
            {
                _lowHealth = 0f; // (dead counts as full health, so it eased out over a second: the red edge came back on the new body; effects scout)
            }
            // screen_effects.py G at the beat's peak, a little under it between beats.
            LensEffects.Instance?.SetLowHealth(alive ? _lowHealth * (0.6f + 0.4f * Mathf.Clamp01(beat)) : 0f);
            bool veil = _lowHealth > 0.01f && alive;
            if (_veil.activeSelf != veil)
            {
                _veil.SetActive(veil);
            }
            if (veil)
            {
                _veilMaterial.color = new Color(0.32f, 0.32f, 0.33f, 0.3f * _lowHealth * (0.9f + 0.1f * beat));
            }
        }

        /// <summary>
        /// The heartbeat in the hand (invention, 2026-12-08, wave 54): the double beat the red edge beats with, felt in the free hand as
        /// the phase passes each peak, a lub and a softer dub, stronger as the health falls. Held in a pause (the phase does not move).
        /// </summary>
        private void HeartbeatInHand(Actor actor, float phaseBefore)
        {
            // The cursor on (scoreboard, loadout, squad map, menu) holds the beat in the hand too, as VehicleFeel's hum is (wave 55)
            if (_lowHealth <= 0.05f || actor == null || actor.dead || Util.GameContext.GameMenuOpen || VRConfig.HeartbeatInHand == null || !VRConfig.HeartbeatInHand.Value)
            {
                return;
            }
            VRRig rig = VRRig.Instance;
            VRHand free = rig != null ? rig.Off : null;
            if (free == null || !free.Tracked)
            {
                return;
            }
            if (BeatCrossed(phaseBefore, _beatPhase, 0.08f))
            {
                free.HapticTell(0.03f, 60f, 0.15f + 0.25f * _lowHealth);
            }
            else if (BeatCrossed(phaseBefore, _beatPhase, 0.3f))
            {
                free.HapticTell(0.02f, 60f, 0.1f + 0.15f * _lowHealth);
            }
        }

        // ---- near misses felt (invention, 2026-12-08) -----------------------------------------------------------------------------
        // The game plays a crack for each enemy bullet that passes within 15 m (FpsActorController.BulletFlyby): the hand on the side it
        // passed gets a short sharp tick with it, sharper the nearer, so the side the fire comes from is felt as well as heard.

        private float _flybyAt = -10f;

        /// <summary>The tick's strength for a pass <paramref name="distance"/> metres from the head (0.45 close, 0.1 at 6 m and past).</summary>
        internal static float FlybyStrength(float distance) => float.IsNaN(distance) ? 0f : Mathf.Lerp(0.45f, 0.1f, Mathf.Clamp01(distance / 6f));

        /// <summary>A bullet passed close (the game's fly-by): the hand on its side ticks (one a twentieth of a second: a burst stays a burst).</summary>
        public void OnFlyby(Vector3 position)
        {
            VRRig rig = VRRig.Instance;
            // (Not for a dead body or with a menu open, as the heartbeat: fire at the corpse was felt on the death screen; wave 58.)
            if (rig == null || rig.Head == null || VRConfig.NearMissInHand == null || !VRConfig.NearMissInHand.Value || GameManager.IsPaused()
                || Util.GameContext.GameMenuOpen || Util.GameContext.PlayerActor == null || Util.GameContext.PlayerActor.dead
                || Time.unscaledTime - _flybyAt < 0.05f || !(position.sqrMagnitude < 1e12f))
            {
                return;
            }
            Vector3 from = position - rig.Head.position;
            float side = Vector3.Dot(from, rig.Head.right);
            VRHand hand = rig.Hand(side >= 0f ? Input.Hand.Right : Input.Hand.Left);
            if (hand == null || !hand.Tracked)
            {
                return;
            }
            _flybyAt = Time.unscaledTime;
            hand.HapticTell(0.015f, 250f, FlybyStrength(from.magnitude));
        }

        /// <summary>The beat's phase passed <paramref name="peak"/> from <paramref name="before"/> to <paramref name="now"/> (a wrap past 1 too).</summary>
        internal static bool BeatCrossed(float before, float now, float peak) => now >= before ? before < peak && now >= peak : before < peak || now >= peak;

        public void Destroy()
        {
            if (_veil != null)
            {
                Object.Destroy(_veil);
            }
            if (_veilMaterial != null)
            {
                Object.Destroy(_veilMaterial); // not the veil's own: each VR restart left one behind (rig hunt, 2026-10-21)
            }
            if (Instance == this)
            {
                Instance = null;
            }
        }
    }

    /// <summary>In VR the flat damage vignette and arrow are hidden; their triggers drive <see cref="DamageFeedback"/>.</summary>
    [HarmonyPatch(typeof(DamageUI), "LateUpdate")]
    internal static class DamageUiHidePatch
    {
        private static void Postfix(DamageUI __instance)
        {
            if (!VRManager.Active || DamageFeedback.Instance == null)
            {
                return;
            }
            if (__instance.damageVignette != null)
            {
                __instance.damageVignette.enabled = false;
            }
            if (__instance.damageIndicator != null)
            {
                __instance.damageIndicator.enabled = false;
            }
        }
    }

    /// <summary>A bullet passed close to the player (the game's crack): felt in the hand on its side (DamageFeedback.OnFlyby).</summary>
    [HarmonyPatch(typeof(FpsActorController), nameof(FpsActorController.BulletFlyby))]
    internal static class BulletFlybyPatch
    {
        private static void Postfix(Vector3 position)
        {
            if (VRManager.Active)
            {
                try
                {
                    DamageFeedback.Instance?.OnFlyby(position);
                }
                catch (System.Exception e)
                {
                    Log.ExceptionOnce("FpsActorController.BulletFlyby (VR)", e);
                }
            }
        }
    }

    [HarmonyPatch(typeof(DamageUI), nameof(DamageUI.ShowVignette))]
    internal static class DamageUiVignettePatch
    {
        private static void Postfix(float intensity, float duration)
        {
            if (VRManager.Active)
            {
                try
                {
                    DamageFeedback.Instance?.OnVignette(intensity, duration);
                }
                catch (System.Exception e)
                {
                    Log.ExceptionOnce("DamageUI.ShowVignette (VR)", e);
                }
            }
        }
    }

    [HarmonyPatch(typeof(DamageUI), nameof(DamageUI.ShowDamageIndicator))]
    internal static class DamageUiIndicatorPatch
    {
        private static void Postfix(float angle, bool onlyBalanceDamage)
        {
            if (VRManager.Active)
            {
                try
                {
                    DamageFeedback.Instance?.OnHitDirection(angle, onlyBalanceDamage);
                }
                catch (System.Exception e)
                {
                    Log.ExceptionOnce("DamageUI.ShowDamageIndicator (VR)", e);
                }
            }
        }
    }

    [HarmonyPatch(typeof(FpsActorController), nameof(FpsActorController.ReceivedDamage))]
    internal static class PlayerDamagePatch
    {
        private static void Prefix(Vector3 direction)
        {
            DamageFeedback.NoDirection = direction.sqrMagnitude < 1e-6f;
        }

        private static void Postfix(float damage)
        {
            DamageFeedback.NoDirection = false; // the arrow (inside the game's handler) has been shown
            if (VRManager.Active)
            {
                try
                {
                    DamageFeedback.Instance?.OnDamage(damage);
                }
                catch (System.Exception e)
                {
                    // Inside the game's own damage handling: a feedback error must not cut it short.
                    Log.ExceptionOnce("FpsActorController.ReceivedDamage (VR)", e);
                }
            }
        }
    }
}
