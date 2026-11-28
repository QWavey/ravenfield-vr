# Mod gun feel today (baseline for H3VR and Boneworks comparison)

Read-only scout, 2026-11-28. No code was edited. Line numbers are from the current tree.

## 1. Recoil

- **What it does:** each shot adds an impulse to a critically damped spring on the gun's offset (`_recoilPos`, `_recoilRot`). The gun rotates about its grip (muzzle climb, random yaw) and is pushed back along the bore. Settle takes about a quarter second. The spring is softer for a long gun held one-handed (stiffness 90 vs 150). Offsets are clamped to 12 cm and 25 degrees.
- **Files:** `src/Weapons/HeldWeapon.cs` `OnShot` (~1654), `ShotKick` (~1788), `StepRecoil` (~1932), placement in `BeforeRender` (~2090).
- **Key settings:** `Weapons/RecoilStrength` (1.0, range 0-3), `Weapons/TwoHandRecoilReduction` (0.4), `Comfort/ViewShake` (0.3, a short camera jolt per shot).
- **Per-class table** (`HeldWeapon.Handling`, ~1159): one-hand multiplier, droop in degrees, follow rate. Pistol 1.15 / 0 / 60. MG 2.6 / 11 / 7. Launcher 1.6 / 8 / 8. Shotgun 2.2 / 6 / 12. SMG 1.5 / 3 / 22. Rifle 1.9 / 5 / 14. Two-handed is the baseline; a shouldered gun gets 0.75 (0.9 for a launcher); a gun laid on a solid surface gets 0.5; braced against a vehicle, 0.7.
- **Limits:** the kick is one generic model with per-class constants. Nothing is authored per gun. Haptics are one short pulse per shot. There is no load on the support hand, and no cheek or stock contact beyond a 12 cm distance test on the shoulder pocket.

## 2. Two-handed aiming

- **What it does:** with the support hand on the handguard (Foregrip role), the gun's aim is slerped toward a frame built from the palm-to-palm vector. Blend eases in over about 0.2 s. It applies only when the support hand is ahead of the grip and 3-8 cm apart.
- **Files:** `HeldWeapon.cs` `BeforeRender` (~2010-2045); `ReloadInteractions.cs` `TakeHandguard` (~1021); `Supported` property (line 61).
- **Key setting:** `Weapons/TwoHandedAiming` (true). Pistols never take the two-hand steer.
- **Limits:** the support hand steers the barrel but does not carry any of the gun's weight. Pulling the gun away from the support hand lets go at 60 cm (Task 206). The gun pivots about the grip hand, not between hands.

## 3. Weight, inertia and lag

- **What it does, two parts.** (a) Droop: unsupported long guns sag by a fixed number of degrees and trail the wrist with a follow rate. Supported guns track exactly. (b) Inertia: a spring on the hand's acceleration over about 50 ms, with a dead band under 1.2 m/s^2. Lag is capped at 8 cm. The muzzle pitches with the hand's upward acceleration. Supported and shouldered guns are about 2.2x stiffer. Pistols have no lag.
- **Files:** `HeldWeapon.cs` `StepInertia` (~1073), inertia constants (~1120-1150), droop block (~2060-2075).
- **Key setting:** `Weapons/WeaponWeight` (true). Off gives exact tracking.
- **Limits:** this is a tuned spring, not a rigid body with mass and centre of mass. The gun does not sag when the hand is still, so the sensation of holding weight is only the droop angle. The gun never trails more than 8 cm. A snap turn carries the trail with it (~2060).

## 4. Physical collisions of the held gun

- **What it does:** a physics stand-in (`GunCollider`, `GunProxyBody`) shaped from the gun's meshes. It chases the hand by velocity. It is 2 kg, capped at 25 m/s. A wall or the ground stops it and the gun is drawn at the stopped pose. It comes back when the hand is freed. Loose props under 30 kg are pushed by it, and the push is capped at gun speed plus 1 m/s. A body held in the other hand is pressed at 1.5 m/s. If the hand gets 45 cm past the stand-in, it jumps back to the hand.
- **Files:** `src/Weapons/GunCollider.cs` (`GunProxyBody` ~1460-1560, mass at ~698), `HeldWeapon.cs` `BeforeRender` (~2100-2130). Knocks are haptic and capped at four a second.
- **Key setting:** `Weapons/WeaponWorldCollision` (true, the gun is stopped by the world). Off: the gun always follows the hand.
- **Limits:** the 45 cm jump is a visible pop. The stand-in is a box approximation, so a thin barrel can read as pass-through. The hand itself still goes through the wall; only the gun is held back.

## 5. Slides, bolts and charging handles

- **What it does:** the slide or handle is grabbed in a rack zone (a rear-half zone for slides, a knob-sized zone for bolts). It is followed along its stroke. Releasing it runs the spring home. Pushing it home by hand chambers a round, and a fast push jolts the gun harder (`Nudge`, dip 10 deg/s). Bolt action lifts its handle 60 degrees before the pull. Slide release (`ReleaseSlide`) runs the slide home, and the trigger does the same (`TriggerReleasesSlide`). A magazine slam can also release a locked slide (`MagSlapReleasesSlide`).
- **Files:** `src/Weapons/ReloadInteractions.Slide.cs` (rack zone ~60-90, bolt lift ~95-200, home-by-hand ~356-405, `ReleaseSlide` ~507).
- **Key settings:** `Weapons/TriggerReleasesSlide` (true), `Weapons/MagSlapReleasesSlide` (true), `Weapons/ChamberByHand` (true).
- **Limits:** the slide has no spring force. It moves exactly where the hand moves it, with no detent or resistance. "Slam" versus "ease" is a velocity threshold that changes sound and nudge strength, not a feel of resistance.

## 6. Magazines, chambering and press check

- **Insert:** a magazine rides a rail into its well. A lateral and an angle window apply at the well mouth (`MagazineInsertHelp`: Exact, Normal, Easy). Normal is 3.5 cm and 35 degrees. Easy is 60% wider and 50% more angle, and it draws the magazine home itself at a quarter of the way in. `ReloadInteractions.Magazines.cs` (~670-700).
- **Detent:** the last few millimetres need a firm push or a tap on the base (`MagazineDetent`, true). A tap is 0.45 m/s. A loose magazine waits in the well until tapped home. (`UpdateDetent` ~148.)
- **Release and drop:** the release drops the magazine with its rounds (`ReturnRoundsOnMagDrop`). A palmed tactical reload is supported (`MagazinePalming`).
- **Mag kick:** a strike-and-push on the magazine that knocks the old one out (`TryMagKick` ~1104-1196).
- **Pouch:** `Weapons/MagazinePouch` (OffHandHip), reach 3 m via `MagazineReach` for a dropped magazine.
- **Chamber by hand:** one round through the ejection port, with the slide caught back (`ChamberByHand`).
- **Press check:** the chambered round shows in the port when the slide is eased back part way (`ReloadInteractions.cs` ~1163, `Casings.cs` ~640). It is visual, and the round is not moved by a deliberate tap.
- **Limits:** there is no spring force on the magazine, no spring-loaded follower feel, and no tactile friction. Detent and tap are the only "click".

## 7. Hand poses, grip snapping and haptics

- **Poses:** `src/Rig/HandPoses.cs` is a library of about 33 poses (PistolGrip, RifleGrip, Handguard, BoltHandle, ChargingHandle, Pump, RifleMagazine, PistolMagazine, and others). The fingers close by a fixed amount per pose.
- **Grip snap:** when a grip is taken, the glove eases to the weapon's own pose in 80 ms (`HandModel.cs` ~919). The 80 ms ease can read as a small pop when the grip is taken.
- **Haptics:** a pulse per shot (`Dominant.Haptic`, ~0.03 s, 180 Hz; a launcher is heavier). Two-handed adds an off-hand pulse. Racking, pushing home, a magazine seating, a knock, and a detent each get a short pulse. Strength is `Controls/HapticStrength` (1.0). `VRInput.Haptic` raises very short pulses to about 45 ms on Touch controllers.
- **Limits:** every haptic is a one-shot pulse with a fixed frequency. There is no continuous haptic for slide travel, friction or a magazine sliding in.

## 8. Mechanical sounds

- **Events:** `MechSound` (`src/Weapons/SoundVoices.cs` line 8): MagOut, MagIn, SlideBack, SlideForward, DryFire, Holster, ShellIn, Pouch, PinPull, Spoon, Casing, MagKnock, MagLip, Selector, CoverOpen, CoverShut, BeltOn, BeltOff, HandGrab.
- **Source:** game audio only, by policy (`src/Weapons/GameSounds.cs`, `WeaponSounds.cs`, `SoundDonors.cs`). Nothing is synthesised. Clips are cut and played through the mod's 3D voices.
- **Limits:** sounds are tied to events, not to how far or how hard the hand moves a part. A slide's sound is picked by its stroke speed. Some guns lack the game clip for an event, and then they are silent.

## Open items in docs/Tasks.md touching gun feel

- 238 (recoil felt by gun): code done 2026-10-16, not signed off.
- 208 (Boneworks-like weight and force): code done, not signed off.
- 211 (view shake by gun): code done, to measure.
- 139 and 157 (racking visibly moves the part): partly verified, 246 still lists 123 guns where the part does not come back with the hand.
- 204 (machine gun weight and delay): code done.
- 266 (RPG shake with real hands): partly fixed.
- 282 onward (bug hunt, scope steadying): open.

## Gaps most likely to matter vs H3VR and Boneworks

- The support hand steers the barrel but carries none of the gun's weight, so there is no sense of the gun resting between hands.
- Recoil is a generic spring per class; no per-gun feel, and no muzzle-rise shaped by the sight picture.
- Shoulder bracing is a 12/15 cm distance test with a 0.75 multiplier, not a stock-to-cheek contact.
- Weight is a tuned spring on hand acceleration, so a still gun never sags and the sense of mass is only the droop angle.
- Slides and bolts have no spring force or detent; the hand moves them freely, so there is no resistance to feel.
- Magazines have no follower or friction; the detent and a tap are the only click.
- Haptics are one-shot pulses; no continuous haptic for travel, friction or seating.
- The 45 cm jump-back of a held-back gun is a visible pop, and the hand still passes through walls.
- The 80 ms grip snap can read as a pop when a grip is taken.
- Press check is visual only; no tactile tap-and-look cue.
- Shot and class constants are hand-tuned, and 238 and 208 were never signed off in a headset.
- Sounds are event-based, so a slow slide and a fast slide do not differ in tone or resistance.
