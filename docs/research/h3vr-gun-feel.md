# H3VR gun feel: research notes

Research for the Ravenfield VR mod. Scope: how *Hot Dogs, Horseshoes & Hand Grenades* (H3VR, RUST LTD / Anton Hand) makes its guns feel right, and what players praise. No code was changed.

**Confidence key.** "Documented" means an official or modder API page states it. "Inferred" means a field or behaviour is read from a name, a mod changelog, or a player report. Mechanics marked inferred need in-game checking before we copy them.

## 1. Recoil

- **Per-gun profile object.** Every firearm carries an `FVRFireArmRecoilProfile` ScriptableObject. The modding wiki says the profile is "a set of number fields" and that every firearm requires one, assigned to both recoil slots of the weapon's main script. [Documented: wiki] https://h3vr-modding.github.io/wiki/creating/implementing/the_basics.html
- **Field set (names only, no docs).** The API page lists 25 public floats, bools and Vector4s. Grouped by meaning: rotation kick and recovery (`VerticalRotPerShot`, `VerticalRotRecovery`, `MaxVerticalRot`, and the `Horizontal*` equivalents); linear translation (`XYLinearPerShot`, `XYLinearRecovery`, `XYLinearMax`, `ZLinearPerShot`, `ZLinearRecovery`, `ZLinearMax`), which covers the backwards push and the sideways shift; mass drift (`MassDriftIntensity`, `MassDriftRecoveryFactor`, `MaxMassDriftMagnitude`, `MaxMassMaxRotation`, `MassDriftFactors`); and `IsConstantRecoil`. [Documented: names; semantics inferred] https://h3vr-modding.github.io/docs/api/FistVR.FVRFireArmRecoilProfile.html
- **Bipod variants.** Every rotation limit has a `_Bipodded` twin (`MaxVerticalRot_Bipodded`, `HorizontalRotPerShot_Bipodded`, and so on). This points to a separate, lower-kick profile when the gun is rested on a support. [Inferred from names]
- **Grip-dependent recovery.** Three Vector4 fields, `RecoveryStabilizationFactors_None`, `_Foregrip` and `_Twohand`, set how fast the muzzle settles for each grip state. This is the code-level basis for "two hands and a stock settle faster." The page does not explain the four vector components. [Documented: names; semantics inferred] https://h3vr-modding.github.io/docs/api/FistVR.FVRFireArmRecoilProfile.html
- **Stock and brace.** The Options panel lets the player choose a physical gunstock or a virtual stock. [Documented: player-facing] https://h3vr.fandom.com/wiki/Frequently_Asked_Questions
- **One-handed penalty.** A Steam/Reddit player describes guns as having no weight, no trigger resistance, and little first-shot recoil, with stabilisation only when two hands are used. This is player description, not a measured number. [Player report] https://pol1.lr.ggtyler.dev/r/H3VR/comments/1jzts4x/why_can_i_hipfire_with_pistols (search snippet; page not fetched in full)
- **Community recoil mods.** `UniversalRecoilControl` (Niko666) and `ExtraRecoilData` (Dinorush) exist. ExtraRecoilData can either rotate the base random recoil toward a preset pattern or leave it untouched. Neither page documents the vanilla field semantics. [Mod docs] https://thunderstore.io/c/h3vr/p/Niko666/UniversalRecoilControl/required ; https://github.com/Dinorush/ExtraRecoilData/wiki

**Mechanic to copy (inferred):** split the kick into a rotation part and a translation part, each with its own per-shot, recovery and max value. Scale by grip state. Give a rested profile its own smaller values.

## 2. Two-handed aiming and foregrip

- **Grip state is a first-class input.** The recovery fields above are keyed on none / foregrip / two-hand. So the game does not just reduce recoil globally when a second hand is present; it changes settle speed per grip state. [Documented: names]
- **Pivot.** Two-handed guns point where the head points. A Reddit commenter says two-handed firearms "tend to point where your skull is pointing," which suggests the second hand locks the gun to the head rather than letting it hang on the dominant hand alone. [Player report] (same thread as above)
- **Loose grip.** Players report that one-handed reloads and aiming are the hard path, and that a second hand stabilises. No source describes a loose-grip sway model. [Gap]
- **Stock-to-shoulder.** The FAQ treats the stock as either a physical prop or a virtual stock. Bracing mechanics are not documented in the sources I could reach. [Gap]
- **Hand-stacking on long guns.** A Potatoes' Soup changelog says two-hand stabilisation now works even when the other hand holds another item. That means the stabiliser checks the second hand's grip state, not just whether it is empty. [Mod changelog] https://thunderstore.io/c/h3vr/p/Potatoes/Potatoes_Soup/v/7.0.1/

## 3. Slide, bolt and charging handle

- **Bolt is its own object.** `ClosedBoltWeapon` derives from `FVRFireArm` and exposes bolt, trigger and fire-selector transforms with interpolation styles. The handle is a separate `ClosedBoltHandle` that knows its owning weapon. So the handle is grabbable on its own, and the weapon reads its travel. [Documented: API] https://h3vr-modding.github.io/docs/api/FistVR.ClosedBoltWeapon.html ; https://h3vr-modding.github.io/docs/api/FistVR.ClosedBoltHandle.html
- **Hover-to-grab.** Potatoes' Soup adds "hold the grip on the empty hand, hover over a bolt, and it grabs automatically." This implies the base game needs a deliberate grab on the handle. [Mod changelog] https://thunderstore.io/c/h3vr/p/Potatoes/Potatoes_Soup/v/7.1.0/
- **Rack speed affects ejection.** Potatoes' Soup makes ejection speed depend on how fast the slide is racked, and the option can be turned off. This suggests the base game does not tie ejection to rack speed. [Mod changelog] https://thunderstore.io/c/h3vr/p/Potatoes/Potatoes_Soup/v/7.0.1/
- **Bolt release sound bug.** A Steam thread reports the M16, M4 and Honey Badger play the wrong sound on bolt release, while the charging handle plays correctly. Players asked for a bolt release on the gun hand. [Player report] (Steam H3VR discussions; exact thread URL not captured in search)
- **Lock release.** A community mod lets a joystick press release a locked bolt on all lockable guns (G3SG1, AUG, MP5). That tells us the base game expects the release on a hand control, not a button on the gun. [Mod] (search snippet)
- **Slide release accidents.** A Steam thread reports pressing the mag release also released the slide, so the two controls are close together. [Player report] (search snippet)
- **Pull distance, slide stop, short stroking, slam forward:** not documented in any source I could reach. [Gap]

## 4. Magazines

- **Physical reloads are the default.** The FAQ and PC Gamer describe slotting magazines by hand as a skill. A Steam commenter says reloads feel good because you have to seat the magazine properly, not because of an artificial delay. [Press/player description] https://www.pcgamer.com/watch-a-vr-gunslingers-incredible-trick-reloads
- **Physics-based reload toggle.** The Simulation settings have a "physics based reload" option. Turning it off makes magazines snap into place if roughly aligned, but fast motion can clip them through the gun. [Documented in player thread] https://steamcommunity.com/app/450540/discussions/0/3114781060459655263
- **Insertion zone and alignment.** Players report that some guns need the magazine held in a very specific, sometimes odd position. Reload feel varies a lot per gun. The P90 and Jackhammer are called especially hard. [Player report] (same thread)
- **Alignment complaint.** One Steam thread says controller alignment feels "off" compared with shouldering a real weapon, and the poster hoped a workshop mod would fix it. [Player report] (search snippet)
- **Mag release button.** Not documented in detail. [Gap]
- **Speed loading, quickbelts, mag pouches.** No source found. [Gap]

## 5. Chambering and rounds

- **Single-round loading.** The game makes you chamber rounds by hand, as in the PC Gamer description. [Player report] https://www.pcgamer.com/watch-a-vr-gunslingers-incredible-trick-reloads
- **Lever action.** A Steam discussion praises flexible handling: pump the back hand, tilt it, or mix both. Cycling is quick that way. [Player report] (search snippet)
- **Press-check, round ejection and round types.** Not documented in any source I could reach. [Gap]
- **Cartridge model (H3VR2, inferred for H3VR).** The Unity interview says H3VR2 builds cartridges from projectile mass, pressure curves and component data. Whether the original works the same way is not stated. [Developer article, sequel] https://unity.com/blog/rust-ltd-hot-dogs-horseshoes-hand-grenades-2

## 6. Hand poses, highlights and haptics

- **Hand poses per gun.** The Unity article mentions custom inspectors for setting up hand poses on a new gun, with no detail. The Road to VR shotgun piece argues reloads need custom hand poses and an interaction that is "generous" rather than precise. That piece is about Arizona Sunshine 2, not H3VR. [Developer article] https://roadtovr.com/inside-xr-design-best-shotguns-in-vr-what-makes-them-great-feedback/
- **Haptics.** The Road to VR piece says rumble should be localised to the hand that acts (the pump hand), not the trigger hand. Applied to H3VR as an idea only. [Design article] (same)
- **Interaction highlight.** Not documented. [Gap]
- **Targeting feedback.** The Road to VR piece says the enemy's reaction must match the weapon's sound and recoil, or the gun feels weak whatever its tuning. [Design article] (same)

## 7. Sound and weight

- **Sound carries feel.** The Road to VR piece says the pump sound combines crunch, clack and metallic tones, aiming at the *feeling* of the action rather than realism. [Design article] (same)
- **Bolt sound mapping.** The bolt-release bug above shows sounds are tied to the action of each gun, so a wrong mapping is noticeable. [Player report]
- **Weight.** Players say the guns have no weight and no trigger resistance. [Player report] (see section 1)
- **Physics budget.** The H3VR Wiki says the game is more CPU than GPU heavy, which is consistent with a per-part simulation. The FAQ says PS4 lacks the CPU for H3's physics. [Documented] https://h3vr.fandom.com/wiki/Frequently_Asked_Questions
- **Developer principle.** Anton Hand said that if the simulation had to be simplified to run on standalone hardware, it was not worth doing. [Developer interview] https://vr.org/articles/h3vr2-hot-dogs-horseshoes-hand-grenades-2-quest-steam (search snippet)
- **Sequel's principle (H3VR2).** Parts "effectively exist in their own universes," with forces and impulses passed between systems; real spring constants and masses feed the simulation; wrong masses make the gun fail to cycle. [Developer interview] https://unity.com/blog/rust-ltd-hot-dogs-horseshoes-hand-grenades-2 . Quote (Hand): "If those values are wrong, the firearm in the simulation doesn't cycle correctly."

## 8. Known complaints and weaker areas

- **Magazine seating is hard.** Magazines slam into the well or clip through, and some guns need odd positions. Most-cited pain point. [Player reports]
- **Reload difficulty varies wildly.** P90 and Jackhammer are called especially hard. [Player report]
- **Bolt sound mismatch** on M16, M4 and Honey Badger, and a missing gun-hand bolt release. [Player report]
- **Alignment.** Controller alignment feels off compared with a real shouldered weapon. [Player report]
- **Repetition.** A review aggregator says the game often becomes repetitive after one to two hours. Secondary source. https://vaporlens.app/app/450540/hot_dogs_horseshoes_hand_grenades
- **Accidental slide release** near the mag release. [Player report]
- **Original H3VR ballistics compromises.** The H3VR2 interview says the team "had to make compromises around that" in the first game, and some simulation work was invisible to players and did not improve gameplay. [Developer interview]

## Sources not reached

- The Reddit thread on two-controller rifle aiming (r/virtualreality) failed to fetch (certificate error). Its content is not used here.
- No official Hand devlog videos or the H3VR Steam announcements were reached. The modding wiki and API pages were the strongest sources.

## Top 12 things that make H3VR guns feel good

1. **Physical, skill-based reloads.** Magazines and rounds are seated by hand, and players say the effort is what makes it satisfying.
2. **Per-gun recoil profiles** with separate rotation and translation kicks, so each gun has its own character.
3. **Grip-state recovery.** Two hands and a stock settle the muzzle faster than one hand; the code keys on none / foregrip / two-hand.
4. **Bipod-specific kick values**, so resting a gun changes how it behaves rather than just suppressing recoil.
5. **Real parts with real masses and springs** (H3VR2 makes this explicit), so bolts and springs behave as the numbers say.
6. **Handles as their own grabbable objects** tied to the weapon, so you rack the handle rather than a button.
7. **Ejection tied to the action** (in mods; the base game does this with the bolt), so shells visibly confirm a cycle.
8. **Lever action flexibility**: pump, tilt or mix, with a quick cycle.
9. **Sound matched to each action**, including the bolt and charging handle as distinct events.
10. **Per-gun hand poses** and generous interaction zones, so a grip is easy to make.
11. **Haptics on the acting hand**, not the trigger hand, so feedback sits where the mechanism is.
12. **Reactions that match the gun's weight.** Targets respond to impacts in step with the sound and recoil, so the gun feels strong.

**Caveat on the ranking:** items 1, 2, 3 and 6 are supported by documentation or repeated player reports. Items 4, 9 and 10 rest on single sources or field names. Items 5, 7, 11 and 12 are inferred from the H3VR2 interview, mod changelogs, or a sister game's design article, so verify them in our own mod before relying on them.
