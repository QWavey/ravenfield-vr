<p align="center"><img src="docs/images/banner.jpg" alt="Ravenfield VR" width="100%"></p>

# <img src="docs/images/icon.png" alt="" width="40" align="top"> Ravenfield VR

A VR mod for Ravenfield on Steam, played through SteamVR. It is made and tested on a Quest 3 (Steam Link, Air Link, Link cable, or Virtual Desktop in SteamVR mode). Index, Vive and Reverb G2 controllers have default bindings too.

## What it does

- **Your hands hold the gun.** It fires where the barrel points. Each weapon's own finger pose wraps your hand round its grip, or you can use the weapon's own first-person arms, moved to your controllers.
- **Every gun reloads by hand,** modded ones included: magazines slide along the well, slides, bolts, charging handles and pumps follow your hand, break-actions and revolvers open, machine guns have feed covers and belts.
- **Each action has its own sound** (magazine out, magazine in, rack, slam home), cut from the gun's own reload audio.
- **Recoil depends on how you hold it:** one hand, two hands, shouldered, or rested on something solid. Heavy guns lag a quick lift, and a long gun held out one-handed tires your arm.
- **Grenades** have a pin you pull and you throw them with your arm. Melee weapons, guns and fists hit what you swing them into.
- **Soldiers can be grabbed,** dragged, thrown, used as a shield or disarmed.
- **Scopes** get a magnified lens you look through, on weapons that only had a flat overlay.
- **Menus** sit on panels you point at. The HUD floats in front of you.
- **Vehicles:** cars have a steering wheel you turn, tanks and APCs a real cabin you sit inside, mounted guns swing on their handles.
- **Climbing by hand,** a sandbox mode, Steam multiplayer, LAN, and 2 to 4 player splitscreen.

## Install

1. Close Ravenfield.
2. Download `RavenfieldVR-Setup-<version>.exe` from the newest [release](https://github.com/QWavey/ravenfield-vr/releases) and run it. It finds Ravenfield in your Steam libraries and installs the mod.
3. Put on the headset, press Play on Ravenfield in Steam and choose **Play in VR**.

Setup also adds a **Ravenfield VR** item to your Steam library, with its own banner and icon, that starts straight in VR.

- **Update:** run the newer Setup. **Advanced: install another version from GitHub…** at the bottom of Setup installs any published version, older ones too.
- **Uninstall:** run Setup and press Uninstall. Everything it replaced comes back from `Ravenfield/RavenfieldVR-backup/`, and Steam's launch options and library are put back as they were.
- **No Setup?** The release zip has `install.cmd` and `uninstall.cmd`. Start the game with `RavenfieldVR-Launcher.exe` in the game folder.
- **Flat friends:** `RavenfieldMultiplayer-<version>.zip` is the same mod with VR off, for playing together with someone who has no headset.

Setup checks a download before it touches the game, says **Downgrade** when you pick an older version, and offers **Repair** after an install that stopped part way. If Steam is running and something in its settings has to change, Setup asks to close Steam for a moment. It never closes Steam when there is nothing to change.

The launcher remembers your choice when you tick "Start this way from now on". Hold **Shift** while pressing Play to choose again. `-vr` forces VR, `-novr` forces the monitor.

## First minutes

- **Height** is set a moment after you first spawn, so stand up straight. "Calibrate now" on the settings panel redoes it. Playing seated: turn on "Seated play" and calibrate sitting down.
- **Settings panel:** double-click the left stick.
- **Gun angle:** if guns feel tilted in your hand, change "Gun pitch" on the panel.

## Controls

Quest Touch, right-handed. Change anything in SteamVR under **Settings → Controllers → Manage controller bindings → Ravenfield**. Left-handed: set "Weapon hand: Left" and restart, and the bindings mirror.

| Input | On foot | In a vehicle |
| --- | --- | --- |
| Right trigger | Fire | Fire the mounted weapon |
| Left trigger | Use: enter a vehicle, ladder, interact | Hold 1 s (the hand on your seat's side): get out |
| Grips | Grab: foregrip, magazine, slide, bolt, cover, pin, holsters, pouch, things on the ground, a soldier. On an empty hand: a fist | Steering wheel, flight stick, throttle lever |
| Left stick | Move. Click: sprint. Double-click: VR settings. Hold: scoreboard | Steer and throttle. Click: next seat |
| Right stick | Turn. Up: jump. Flick down: crouch. Hold down: prone. Click: next weapon. Hold click: kick | Helicopter and plane stick |
| A | Slide or bolt release, grenade pin. With the slide forward: fire mode. Twice: slow motion | Countermeasures. Hold: auto-hover |
| B | Drop the magazine, open a break-action or revolver | Reload a mounted gun |
| X | Squad order (hold, point, let go). Twice: pause menu | |
| Y | Squad map. Hold: pause menu. Twice: loadout | |
| Menu (≡) | SteamVR's dashboard (pauses the match) | |

In the game's own menus the trigger is the left mouse button and B the right one.

More by hand:

- **Holsters:** long guns on your back, pistols under your arms, grenades and kits at your belt. Reach there with your weapon hand and grip.
- **Night vision:** grip with your off hand at the side of your head.
- **Map:** turn the back of your off-hand wrist toward your face. Health and ammo show on the wrist.
- **Aim** by bringing the sights to your eye. Crouch in real life to crouch.
- **Magnifier:** grip it with your free hand and push it sideways.
- **Akimbo pistols:** the second pistol goes into your free hand (grip it where it hangs beside the first). Each trigger fires its own pistol; B drops the gun hand's magazine and the free hand's Y (or X on the right) drops the other's while it holds that pistol. To reload with both hands full, hold the empty pistol's magazine well against the pouch; or let go of the second pistol and push a magazine into it by hand.
- **Squad hand signs:** free hand at your shoulder, held half a second. A flat hand pointing sends the squad, a fist tells it to stay.

## Reloading

The counter on the side of your gun shows its state: `28+1`, `RACK`, `OPEN`, `NO MAG`, `CLOSE COVER`. The pouch on your belt shows what the gun takes and how many spares you have.

**Magazines**

1. Press B, or pull the magazine out with your off hand. A dropped magazine keeps its rounds, so you can pick it up and use it again.
2. Grip at your pouch (off-hand hip) for a fresh one.
3. Bring it to the well. It locks onto the well's line, and you push it home.
4. If the slide locked back, press A, rack it, or slam the magazine in hard.

A fresh magazine pushed hard into the base of the seated one knocks the old one out. A magazine fits its own gun and that gun's variants.

**Other actions**

- **Bolt, lever and pump guns:** pull back and push forward by hand for every round.
- **Tube shotguns:** shells go in one at a time at the loading port.
- **Break-actions and revolvers:** B opens them, shells go in from the pouch, a flick of the wrist closes them.
- **M1 GARRET (en-bloc clip):** push a full clip into the open action and the bolt closes by itself.
- **Machine guns:** lift the feed cover, swap the box, lay the belt on the tray, close the cover and rack.
- **Launchers:** take a round from the pouch and push it in at the front, tail first.
- **Grenades:** pull the pin with your other hand, or press A. Hold the trigger, throw, and let go of the trigger at the end of the throw. Thrown with the pin in, it is a dud.

A slide or bolt eased back part way shows the round in the chamber. The gun is stopped by walls and can rest on a sandbag. A stock in your shoulder takes part of the kick.

Prefer the game's own reloads? Set `ReloadMode` to `Assisted` (in the `Weapons` section of the config) and B plays the normal reload.

## Soldiers

Reach for a soldier with an empty hand and grip. He goes limp in your hand: drag him, slam him into things, or throw him. Hard impacts hurt him and whoever he hits.

- **Human shield:** hold him up in front of you.
- **His gun:** knock it aside with your hand, grip under it to pull its magazine, or grip it elsewhere to take it.
- **From behind:** grip his head and turn your wrist hard.
- **Strapped grenade:** pull a grenade's pin and let it go on his body, then throw him away.

## Climbing and vehicles

**Climbing:** squeeze an empty hand against a wall, ledge or rock and it holds on. Pull down to rise, push away to let go. You keep the pull's speed, so a heave over a ledge lands you on it.

**Getting in and out:** grip a vehicle for half a second with an empty hand. To get out, hold the trigger of the hand on your seat's side for a second.

- **Cars and Humvees:** grab the steering wheel with one or both hands. You can draw your own weapon from the driver's seat and shoot one-handed.
- **Mounted guns** (gun nests, jeep and tank roof MGs): take them by their handles. They swing round their pivot and stay where you let go. An empty one is reloaded by its cocking handle.
- **Tanks, APCs and armour:** you sit inside the hull. A periscope shows the outside. Crank the handwheels or use the right stick to aim, press the red button to fire. With manual reloading you load the cannon yourself: a shell from the rack into the breech.
- **Helicopters and planes:** grab the flight stick and the throttle or collective lever, or use the sticks.

A light tunnel darkens the edge of your view while a vehicle turns fast (Settings, Comfort).

## Sandbox

Sandbox is a game mode next to Point Match and Battle. You start alone, with a spawn tool in your hand and the sandbox panel on the menu button.

- **The tool:** point at the ground and pull the trigger to place soldiers or vehicles. Point at a soldier to change what he does.
- **Soldiers:** side, behaviour (normal, never shoots, stand still, frozen, follow me), weapons, health, how many.
- **Weapons:** every weapon of the game and your mods, one press to hold it.
- **World:** pause, clear the field, remove what you made, save a layout for this map.
- **You:** no damage, flying, refill health and ammo.

## Multiplayer

The main menu asks **Single player** or **Multiplayer** each time the game starts.

- **Online over Steam:** host as Public, Friends only or by invitation, and join from the list or a friend's invite. No open ports needed.
- **LAN:** games on your network show up by themselves.
- **Splitscreen:** 2 to 4 players at one PC, side by side or in quarters, with keyboards, mice and Xbox-style controllers. With VR the headset is player 1.
- Everyone needs the same mod version, and the map if it is a workshop map.
- Vehicles, turrets, flags and the score are shared. The other player moves as he does in VR: hands, head, the gun where he holds it.
- Hand a friend a magazine by letting go of it at his hand.
- Voice chat is off by default (Settings, Display). Your name and voice are hidden from the enemy team unless you turn them on.

Multiplayer is new. It has been tested with a friend over Steam.

## Graphics

Pick **Low, Medium, High or Ultra** in the launcher or on the settings panel. "Game" leaves graphics to the game's own options. In VR every shadow and light is drawn once per eye, so:

- Low has no shadows, Medium short hard shadows, High soft shadows, Ultra long shadows with 4x MSAA.
- Ghosting or things doubling in front of you means the frame rate is below the headset's. Pick a lower preset, or turn on **Hold the frame rate**, which lowers the costliest settings while frames are late.
- Your wrist shows how many frames kept the headset's rate and the GPU time per frame. If the GPU time is low but frames are still late, the processor is the limit: lower the bot count.

## Settings

Everything is in `Ravenfield/BepInEx/config/com.qwavey.ravenfieldvr.cfg`, and most of it is also on the in-headset panel. "More settings" at its top (`ShowAdvanced`) adds four more tabs (Controls, Gear, View, Speed).

| Setting | Default | What it does |
| --- | --- | --- |
| `GraphicsPreset` | Medium | Low, Medium, High, Ultra or Game |
| `RenderScale` | 1.0 | Resolution on top of SteamVR's own |
| `HoldFrameRate` | off | Lowers the costliest settings while frames are late |
| `Hands` | VRHands | Or WeaponArms: the weapon's own first-person arms |
| `TurnMode` / `SnapTurnAngle` | Snap / 30 | |
| `HolsterLayout` | Standard | Or Classic: pistols on the hips, gear on the chest |
| `GripToHoldWeapon` | on | Off: a gun stays in your hand until you holster it |
| `MagazinePouch` | OffHandHip | Also Chest, DominantHip, OffHandChest |
| `MagazineInsertHelp` | Normal | Exact, Normal or Easy |
| `MagazineDetent` | on | A magazine's last few millimetres take a firm push or a tap |
| `ChamberByHand` | on | A single round into the open chamber by hand |
| `TwoHandRecoilReduction` | 0.4 | How much a second hand tames recoil |
| `WeaponWeight` / `ArmFatigue` | on / on | Long guns held one-handed droop and tire the arm |
| `RealGunPhysics` | on | Each gun hangs, swings and kicks by its real weight and cartridge |
| `SlowMotionHands` | Normal | Normal: your hands keep your speed. Slowed: they slow with the world |
| `GrenadePins` | on | Off: every throw is live |
| `BeltByHand` | on | Off: the belt lays itself when the cover closes |
| `FireSelector` | on | Semi/auto switching |
| `EnemyWeaponDrops` | on | Fallen soldiers drop their weapon |
| `ExplosionDirt` | on | Dirt on your view from close explosions |
| `BodyShadow` | off | Your own soldier's shadow |
| `PostProcessing` | off | The game's colour grading and bloom in the headset (costs frame rate) |
| `HudDistance` / `HudHorizontalFov` | 4 m / 72° | Where the HUD sits and how wide it is |

## Modded weapons

Each gun's parts are worked out from its own animations: what moves when it fires, what moves in the reload, where the mod's hands hold it. If a gun still behaves oddly, add an entry to `BepInEx/config/RavenfieldVR.weapons.json`:

```json
{ "weapons": [ { "match": "mosin", "contains": true, "action": "Manual", "slide": "bolt", "slideTravel": 0.09, "pitch": -4 } ] }
```

`match` is the weapon's name; `"contains": true` matches part of it. `action` is one of `SelfLoading`, `Manual`, `ShellFed`, `SingleShot`, `BreakOpen`, `Throwable`, `Melee`, `NoAmmo`. `magazine` and `slide` take part names from the weapon. `pitch` and `gripUp` turn the gun in your hand. `magKick` allows or forbids knocking a magazine out with a fresh one.

Starting the game with `-rfvr-selftest` writes `BepInEx/RavenfieldVR-weapon-report.txt`: how each weapon's parts and sounds were found.

## Troubleshooting

- **Steam offers a big screen, or the view fights a flat window.** That is SteamVR's Desktop Theater. In Steam: right-click Ravenfield, Properties, General, untick "Use Desktop Game Theatre while SteamVR is active".
- **The game opens on the monitor only.** A box on the screen says why. **Try again (F6)** works when starting SteamVR or connecting the headset fixes it. More detail is in `BepInEx/LogOutput.log`, on lines starting with `[Ravenfield VR]`.
- **"Unity did not register the 'OpenVR Display' subsystem".** A game update or "Verify integrity of game files" removed the runtime files. Run Setup again.
- **Controls do nothing.** Restart SteamVR, then the game. Or pick "Ravenfield VR default" in SteamVR's bindings for Ravenfield.
- **A weapon sits wrong in the hand.** Use "Gun pitch", or a weapon entry (above).
- **Windows Defender flags Setup as `Wacapew.A!ml`.** That was a false positive on releases up to 1.10.0, which had no version information or icon. Use the latest release. If one still flags, allow it in Windows Security and report it at <https://www.microsoft.com/en-us/wdsi/filesubmission>.

## Known limitations

- Image effects a mod puts straight on the game's camera are not copied to the headset. The game's own night vision is.
- Third-person vehicle cameras and the death camera turn only around the vertical axis.
- Ravenscript mods that draw their own screen UI get the same floating HUD as the game's.
- Weapons with no animator get their parts by name only.
- Materials whose shader the graphics card cannot run (magenta) are swapped for the game's own or a plain one.

## Building from source

No .NET SDK needed:

```powershell
./tools/fetch-deps.ps1     # BepInEx, OpenVR XR plugin, Roslyn compiler (into tools/)
./build.ps1 -Package       # builds against your installed game: dist/, the zips, the launcher and Setup.exe
./install.ps1
```

`build.ps1` publicizes the game's assemblies into `build/refs` for compiling only; nothing from the game is redistributed. Setup runs unattended too: `--install [--game DIR] [--no-steam-option]`, `--uninstall [--keep-settings]`.

Checks:

- `powershell -File tools/tests/run-tests.ps1`: the offline tests, no game needed.
- `ravenfield.exe -map island2023 -nointro -rfvr-autotest [-vr] [-rfvr-quick]`: plays a match by itself, fires and reloads every weapon and writes `BepInEx/RavenfieldVR-autotest.txt`.
- `-rfvr-perf` measures the mod's cost per frame. `python tools/frame_report.py` turns the log's frame rate lines into a table.

<sub>Banner and icon: the headset is "Meta Quest 3" by Elin (ElinHohler on Sketchfab), CC BY 4.0 (http://creativecommons.org/licenses/by/4.0/), rendered on Ravenfield's soldier. Ravenfield is © SteelRaven7. Third-party parts: [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).</sub>
