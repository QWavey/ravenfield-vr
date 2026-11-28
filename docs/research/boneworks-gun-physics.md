# Boneworks / Bonelab gun physics: research notes

Date: 2026-11-28. Research only, no code changed.

## 1. What the local study already found

Source: `reports/agents/boneworks-2026-10-16/` (six files, about 19,700 words, read-only Haiku scouts working on decompiled IL2CPP stubs).

- **physics-hands.txt**: hands are Rigidbodies pulled toward the tracked controller pose each physics step. Force is capped per direction (six asymmetric limits in a muscle frame), torque is capped and shaped by a curve, and grip input scales force and swaps friction. There are safety layers (stuck detection, jerk reduction). Hands have explicit one-hand and two-hand states. Recoil is probably an impulse through the grip joints, damped by a shoulder anchor. The file is clear that all of this is inferred from member names, not from logic.
- **grips.txt**: grip classes (Grip, TargetGrip, GunGrip, HandGunGrip, ForcePullGrip), hover sphere discovery, primary and secondary grips, and release velocity from a history ring buffer.
- **guns.txt**: a slide state machine (RETURNED, PULLING, PULLED, LOCKED, RETURNING), hand racking by projecting the hand onto the slide axis, and a kick value (`kickForce`) with muzzle compensation.
- **magazines.txt**: sockets are trigger zones with squared thresholds, insertion progress is a single scalar with a damped velocity, and the hand is projected into insert-target space.
- **hand-poses.txt**: poses are grid-sampled per finger by radius, pitch, roll and yaw.
- **mods.txt**: a list of MelonLoader mods and the game methods they patch (OnFire, PullCartridge and similar).

Limits of the study: no numeric values survive, and every mechanism is a guess from names. Treat it as a map of where to look, not as a spec.

## 2. What the web confirms

Official material is thin. The Marrow SDK wiki (github.com/StressLevelZero/MarrowSDK/wiki) covers crates, zones, surfaces and impact properties, but I found no Gun, Grip or InteractableHost page in its index. ForcePull is documented only by a community tutorial (BugoBug), which says a force-pull grip needs a force-pull script and an interactable icon on the same object. The "GDC talk" I looked for was not found, and there were no Reddit threads in the results; the opinions below come from Steam forums and press.

**Body and hands**
- Brandon Laatsch on X: the Boneworks physics rig used 6 rigidbodies for the player, Bonelab added arms and a chest (11), and later Marrow added a spine and legs for 18 ([X post](https://x.com/BrandonJLa/status/2009741997897044046) (from search snippet, not opened)).
- Laatsch in UploadVR: the game is driven by three 6-DOF tracked devices, and "you can only accelerate your hands so fast" ([UploadVR](https://www.uploadvr.com/boneworks-body-vr-game-mechanic/)). This is a design argument for hand acceleration limits.
- Game Developer (Garst, March 2020): all objects have weight, the player is 82 kg, and jump height and push force derive from that mass. Laatsch says this "takes more code and more time" but makes systems compatible ([Game Developer](https://www.gamedeveloper.com/design/how-classical-game-mechanics-and-physics-converge-in-vr-hit-i-boneworks-i-)).
- Patch #5 (18 Jul 2024) on Steam: the elbow is placed closer to the real elbow so the hand can reach the grip pose, and there is "a fully physical body with spine, elbow and wrist constraints" ([Steam news](https://steamcommunity.com/app/1592190/allnews/)).
- Patch #4 (6 Jun 2024): "aiming guns, recoil", a physical neck, physical twist bones, and a "Shouldering pose added to tighten aiming and lean physics into shots" (same source).
- Patch 1.4 (Road to VR): the hand force solve was rewritten to use available force "more efficiently" for accelerating and braking, and stopping distance moved from 1D to 2D ([Road to VR](https://roadtovr.com/boneworks-update-1-4-announcement/)).
- The hexabody (community wiki): collision only on hands, head and a foot ball; the rest of the body is a sim driven by IK from the tracked devices ([1Marrow wiki](https://boneworks.fandom.com/wiki/1Marrow_Interaction_Engine), not fully retrieved).

**Guns, shoulder, recoil**
- The shouldering system is the most-discussed part. Players describe a "virtual rifle stock" that engages near the shoulder with two hands, plus aim smoothing that damps small intentional movement ([Steam: aim smoothing](https://steamcommunity.com/app/1592190/discussions/0/3395175706746481425/)).
- Patch #2 (20 Nov 2022): "Shouldering has been improved and will continue to be improved", and the neck was extended to stop held objects penetrating the torso.
- No official source describes the recoil formula. The "recoil" mention is only "improved" wording.

**Walls and collision**
- The 2020 UploadVR review says hands are "solid matter" that cannot pass through anything ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).
- No source I could open describes how a gun behaves when pushed into a wall. Assume it is rigidbody collision, but verify this before copying it.

## 3. Boneworks versus H3VR: what players say

Better in Boneworks (player opinion):
- Physical presence: weapons, hands and bodies collide with the world, and reloads are praised for physicality ("the pull of a charging handle", magazine pushes) ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).
- Ballistics and breadth: one commenter says Boneworks goes further on cartridges and penetration ([Steam: Boneworks vs H3VR](https://steamcommunity.com/app/1592190/discussions/0/3362523432283374367), search summary only, not opened).
- Guns used as tools (nudging a door with a barrel) ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).

Worse in Boneworks (player opinion, several Steam threads from 2022-2024):
- The shoulder lock and aim smoothing make large guns feel "awful", "sluggish and floaty" once shouldered with two hands. Players one-hand rifles to escape ([Steam: gun handling](https://steamcommunity.com/app/1592190/discussions/0/3370405530901593802/)).
- Rifle stocks clip the avatar's chest and elbows; pistols held with two hands drift left; there is no toggle for the virtual stock ([Steam: aiming](https://steamcommunity.com/app/1592190/discussions/0/3370405530906758471/)).
- Index grips are so sensitive they grab by accident ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).
- Two-handed weapons are often slower to use than pistols or knives ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).
- Weight without matching haptics is "awkward" ([UploadVR review](https://www.uploadvr.com/boneworks-review/)).

H3VR, per the same mix of sources:
- Praised for handling depth and steady updates. Players who want short sessions prefer it ([Steam: BW vs H3VR](https://steamcommunity.com/app/1592190/discussions/0/3362523432283374367)).
- Its two-hand stabilization is a virtual stock: when the stock is close enough to the shoulder, the gun pivots around the support hand, which reduces recoil. Pistols use a palm grip, which is weaker but still helps ([H3VR wiki, Gun Stabilization](https://h3vr.fandom.com/wiki/Gun_Stabilization), not retrieved in full).
- Criticized for slow reloads ("a pain") ([Steam](https://steamcommunity.com/app/1592190/discussions/0/3362523432283374367)).

Reading: the Boneworks lesson that players liked is weight, collision and physical reloads. The one they disliked is a hidden aim assist that overrides hand motion. H3VR's pivot-around-the-support-hand is a more transparent version of the same idea. The sample is small and anecdotal.

## 4. Feasibility for a Unity 2020.3 Ravenfield mod (kinematic hands)

Today the hand follows the controller exactly and the gun is parented to it, so nothing can sag, lag, collide or be knocked. The changes below are ordered by how much they change the code.

- Cheap (transform-level): a spring-damper gun offset, a sweep test for walls, a recoil impulse applied to an offset that decays.
- Medium: a gun Rigidbody linked to a target through ConfigurableJoint drives or manual AddForce; mass-dependent gains; a grip-strength break threshold.
- Expensive: a physical hand body and arm chain. Unity 2020.3 supports this, but the mod's hand-tracking and animation layer would need a rewrite and it will take real tuning.

Practical notes for Unity 2020.3:
- Run the spring in FixedUpdate, and interpolate for rendering.
- Cap per-frame hand velocity, because a tracked hand has limits too.
- Test with the autotest harness before anything else.

## 5. Top 10 Boneworks gun-physics ideas worth borrowing, with how to approximate each in a kinematic-hand mod

1. **Hand or grip as a damped spring toward the tracked pose, with a force cap.** Keep the visual hand exact. For the logical grip point, use a spring-damper with a maximum acceleration, so the gun lags and catches up. Start with a critically damped spring and tune it by feel.
2. **Weight lag and sag.** Give each gun a mass value. Scale the spring stiffness down and add a gravity sag term that grows with mass and with arm extension. Heavy guns lag and droop; light guns snap.
3. **Asymmetric per-direction limits.** Push, pull and sideways motion get different caps (for example, a pull is weaker than a push). Apply the caps in the hand's local frame.
4. **Recoil as an impulse that the arm absorbs.** Do not play a fixed kick. Add a velocity impulse to the gun target, then let the spring return it. Scale the amplitude by how well the gun is braced: two hands and a shoulder contact reduce it, one hand and no contact increase it.
5. **Two-hand weight sharing.** Blend the two grip targets with a dominance weight, and let the blend move the pivot. Use the blend to set how much of the recoil and sag each hand takes.
6. **Support-hand pivot (H3VR style) instead of a hard shoulder lock.** Pivot the gun around the support hand when the stock is near the shoulder. Make the effect a visible, tunable option. Boneworks players disliked the hidden version.
7. **Walls stop the gun.** Each frame, sweep the gun collider (or a small capsule at the grip) from its last position to the target. On a hit, stop at the contact point and let the hand rest there. This removes gun-through-wall clipping.
8. **Slide and magazine as constrained motion.** Model the slide as a 1D position along its axis, driven by hand projection while racking and by recoil while firing, with a lock state at empty. Insert the magazine with a single progress value that a damped curve drives, using the hand's projection on the insert axis.
9. **Impact haptics from impulses.** Map the collision impulse of the gun (or of the hand hitting geometry) to a controller haptic pulse, scaled by surface. Skip this if it is too noisy.
10. **Release and throw velocity from a history buffer.** Store the last few hand velocities, and on release use an average from a short delay before the release. This stops the gun from spiking when let go.

Start with 1, 2, 4 and 7. They change the feel most for the least risk. Items 5, 6 and 8 are worth it once the base spring feels right. Item 3 is a tuning detail for later.

## Sources

- [Laatsch on X, rigidbody counts 6 to 11 to 18](https://x.com/BrandonJLa/status/2009741997897044046)
- [Game Developer, Garst, March 2020](https://www.gamedeveloper.com/design/how-classical-game-mechanics-and-physics-converge-in-vr-hit-i-boneworks-i-)
- [UploadVR, Blood, Sweat and Physics](https://www.uploadvr.com/boneworks-body-vr-game-mechanic/)
- [UploadVR, Boneworks review](https://www.uploadvr.com/boneworks-review/)
- [Road to VR, Boneworks 1.4](https://roadtovr.com/boneworks-update-1-4-announcement/)
- [Road to VR, Bonelab rig update](https://roadtovr.com/bonelab-update-quest-3-enhancements/)
- [Bonelab Steam news (patches 2, 4, 5)](https://steamcommunity.com/app/1592190/allnews/)
- Steam threads (opened): [gun handling](https://steamcommunity.com/app/1592190/discussions/0/3370405530901593802/), [aim smoothing](https://steamcommunity.com/app/1592190/discussions/0/3395175706746481425/), [aiming some guns](https://steamcommunity.com/app/1592190/discussions/0/3370405530906758471/), Boneworks vs H3VR (search summary only)
- [Marrow SDK wiki](https://github.com/StressLevelZero/MarrowSDK/wiki/)
- [BugoBug Marrow SDK modding tutorial](https://bugobug.com/sdkmodding.html)
- [H3VR wiki, Gun Stabilization](https://h3vr.fandom.com/wiki/Gun_Stabilization)
- [Boneworks Patch 4 wiki](https://boneworks.fandom.com/wiki/Patch_4) (HTTP 402, not read; quotes taken from Steam)
- Local: `C:/Users/Flo/Downloads/NewApps/Ravenfield-VR/reports/agents/boneworks-2026-10-16/`

## Gaps

- No numeric spring, force or break values for Boneworks or Bonelab exist in any source I could open.
- The Marrow SDK Gun, Grip, Magazine and InteractableHost docs were not reachable.
- The GDC talk, Reddit threads and H3VR's engine-level implementation were not found.
- Recoil, slide and magazine details here are inferred from the local study and community reports, not from developer documents.
