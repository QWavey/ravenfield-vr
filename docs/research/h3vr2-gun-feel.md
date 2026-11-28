# H3VR 2 gun feel vs H3VR 1 (research, as of 2026-11-28)

## Status and scope

H3VR 2 (Hot Dogs, Horseshoes & Hand Grenades 2, RUST LTD / Anton Hand) launched on Meta Quest 3 and Quest 3S on 2026-11-12 at $39.99. The Steam (PC VR) version has no firm date; Steam shows "To be announced" and the developer points to the second half of 2027. This note covers the Quest 3 version only, plus pre-launch developer statements.

Coverage is thin on the mechanics the brief asks about. No source describes recoil, two-handed or stock behavior, or ejection in detail. Charging and magazine handling are only covered at the level of "you need both hands" and "magazines must be aligned." Treat everything below as either developer-stated (confirmed by the developer) or review/player impression.

## Confirmed by the developer (Unity case study, dated 2026-09-25)

- Firearm components run in "very bespoke internal simulations." The team manages how forces and impulses pass between those systems and the wider scene.
- Spring constants and component masses are entered as data, and cycling depends on them: "If those values are wrong, the firearm in the simulation doesn't cycle correctly." Real-world spring constants and dimensions can be fed in directly.
- Cartridges carry pressure-curve data and component properties (for example projectile mass) instead of hand-tuned "magic gameplay numbers."
- Ballistics run on ECS and Burst for large numbers of projectiles. Sub-step sampling was added for more accurate collision, air resistance, and penetration across materials.
- PhysX use is described as "fairly restrained." Physics hulls prefer primitives and use convex meshes only where needed.
- The team built hand poses for each new gun with a custom inspector.
- The team has a sound expert on staff. No audio system detail is given.
- Developer-stated background: H3VR had over 10 years in Early Access, and H3VR 2 spent almost six months on architecture and tooling before content.

## Confirmed by reviews (Quest 3 version)

- **Reloading and chambering:** UploadVR (Mike Johnson, 2026-11-12) says the player removes the spent magazine by hand, aligns the new magazine, and chambers a round. A misaligned magazine "catches on the handle and twists both the gun and the hand." The review calls reloading "cumbersome" until mastered and says each new gun means relearning the process.
- **Two hands:** Road to VR (2026-11-12, score 9.5) says "you'll need both hands to load and rack any given weapon." The same review lists "two hands required" as an accessibility feature.
- **Safety and cocking:** The reviewer had to switch the safety off before cocking. Road to VR describes "multiple (and unique) steps to reload, chamber, fire, and unload."
- **Magazines and restocking:** Spent magazines can be dropped and lost. Reloading stations are the only place to restock ammunition.
- **Grabbing:** Most guns can be grabbed several ways. A force grab pulls items from a distance or off the ground, and UploadVR describes a telekinetic grab for items too low to reach.
- **Body physics:** Door buttons can be pressed with the gun tip, the back of the gun, or the hand.
- **Collision and damage:** The enemies (Sosigs) are ragdolls, and melee and bullet hits "take noticeable bites out of them."
- **Polish:** UploadVR reports no bugs or performance hitches in play.

## Not confirmed (gaps)

- **Recoil model:** Not described in any source found.
- **Stocks and shouldering:** Not described for H3VR 2. For H3VR 1, the options panel has a physical-stock setting and a virtual stock; one Reddit comment says "gunrig mode" aiming is preferred over normal aiming. These come from search snippets only.
- **Slide, bolt, and charging handle:** Only the "cock" step is mentioned. Its mechanics are not described.
- **Ejection and jamming:** Not described. A search snippet attributed to a Good Virtual Reality review says gun jamming is not in the launch version and is on the roadmap. I could not open that review to confirm.
- **Haptics and sound:** Not described.
- **Hand physics vs kinematic hands:** The sources do not say whether hands are physically simulated or tracked. The door-button and ragdoll details suggest some physical contact.
- **Left-handed play:** Not in launch, according to a developer Q&A quoted in search snippets.

## Opinion and framing

- Developer: the ragdolls are "probably our greatest use of physics" (Hand). The collider tool "has saved the team hundreds, if not thousands, of hours." Research is "closer to real-life gunsmithing."
- Reviewers: "the guns are still modeled to a standard the rest of VR has never really tried to match" (Evan Marcus, Road to VR). Gunplay is the "only time H3VR2 takes itself remotely seriously" (UploadVR).
- Player impression: the early learning curve is "part of the experience" and muscle memory develops at the range.

## What is actually new vs H3VR 1

Per sources, H3VR 2 keeps the original's manual-handling identity. The clearest new thing is the simulation architecture: component-level simulation driven by real spring and mass data, cartridge data-driven ballistics, and a per-gun hand pose tool. Reviews say gunplay carries over from H3VR "to heart." I did not find a source that lists a specific handling change from H3VR 1 to H3VR 2.

## Ranked list: what H3VR 2 does that a kinematic-hand Unity VR gun mod could copy

1. **Data-driven spring and mass for slide and bolt cycling.** Cycling comes out of real spring constants and masses, not a scripted animation, so a wrong value visibly breaks the gun. This is the most copyable idea.
2. **Require two hands to load and rack.** Reviewers call this the defining gunplay rule, and it forces the player to use both hands for every manipulation.
3. **Magazine alignment with a catch and twist.** A misaligned magazine snags on the handle and turns the gun and hand. A mod can get the same effect with a snap-on trigger and a twist constraint instead of a snap-to-socket.
4. **Per-gun hand poses from an authoring tool.** Each gun gets a grip pose set in an inspector, which is the cheapest route to convincing hands on a kinematic rig.
5. **Multi-step manual manipulation.** Separate safety, cock, chamber and unload steps, each with its own check, make the gun feel like a machine rather than a button.
6. **Primitive colliders, convex hulls only where needed.** Keeps physics cheap and predictable, and the tooling saved the team large amounts of time.
7. **Force grab for items out of reach.** A quality-of-life grab that keeps a physical-hand model from becoming frustrating when items are on the floor.
8. **Sub-stepped bullet sampling for collision and penetration.** Improves hit accuracy and thin-geometry hits, and the team cites it directly.

## Sources

- Unity case study, "How RUST LTD built the deep firearm simulation for Hot Dogs, Horseshoes & Hand Grenades 2" (dated 2026-09-25): https://unity.com/blog/rust-ltd-hot-dogs-horseshoes-hand-grenades-2
- UploadVR review, Mike Johnson, 2026-11-12: https://www.uploadvr.com/hot-dogs-horseshoes-hand-grenades-2-review-some-sense-of-humor-required/
- Road to VR review, 2026-11-12, score 9.5: https://roadtovr.com/hot-dogs-horsehoes-2-review-quest-steam-vr/
- Road to VR announcement, 2026-05-06: https://www.roadtovr.com/h3vr-2-quest-steam-release-date-trailer/
- vr.org launch article (Quest $39.99, Steam second half 2027): https://vr.org/articles/h3vr2-quest-launch-39-99-pc-vr-second-half-2027
- vr.org H3VR2 explainer: https://vr.org/h3vr2
- Steam discussion on H3VR 1 reloads and foregrip behavior (search snippet only, not opened): https://steamcommunity.com/app/450540/discussions/0/4844275132580291882
- Steam discussion on H3VR 1 gunrig mode (search snippet only): https://steamcommunity.com/app/555160/discussions/0/4629230582747976163
- Reference: Good Virtual Reality review on gun jamming (cited in a search snippet, not opened): not verified
