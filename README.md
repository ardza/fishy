# Fishy (working title)

A silly low-poly co-op fishing game with Souls-style melee. Catch fish, yank them onto the beach and fight them. No guns. Built in **Unity 6.3** (Universal 3D / URP).

The world builds itself from code when you press Play: no scenes or prefabs to set up. The fishers and fish are rigged, animated models made in Blender by scripts in `Tools/Blender`, in a low-poly style: faceted clothes and scenery, smooth skin, big bulging eyes, muted natural colours, pine woods and an animated lake. (The older cartoon look with ink outlines can be switched back on with `Look.Outlines = true`.)

## Play the prototype

1. Copy the `Assets/Fishy` folder into your Unity project's `Assets` folder (drag it into the Project window, or copy it in File Explorer).
2. Wait for Unity to finish compiling (the spinner in the bottom-right corner).
3. Open any scene (the template's `SampleScene` is fine) and press **Play**.
4. The title screen opens. Pick your fisher and choose **Play** (or **Continue**). Press **H** in game to show the controls.

The first time, Unity takes a minute to import the character models in `Assets/Fishy/Resources`. If something in the look goes wrong (pink objects, invisible characters), check the Console and tell me what it says; the game falls back to simpler shapes and materials where it can.

The game builds itself when you press Play. To stop it building in a scene, add an empty GameObject named `FishyOff` to that scene.

## Controls

| Action | Keyboard and mouse | PS5 controller | Xbox controller |
| --- | --- | --- | --- |
| Move / camera | WASD / mouse | Left / right stick | Left / right stick |
| Swap rod and weapon | Q | Triangle | Y |
| Pick a fisher | 1, 2, 3 | - | - |
| **Rod mode** | | | |
| Aim | Hold right mouse | Hold L1 / L2 | Hold LB / LT |
| Charge and cast | Hold, then release left mouse | Hold, then release R2 | Hold, then release RT |
| Strike when the bobber dunks | Left mouse | R2 | RT |
| Reel | Hold left mouse | Hold R2 | Hold RT |
| Fight the pull | A / D (steer against it) | Left stick | Left stick |
| Yank a tired fish | Space | Cross | A |
| **Fight mode** | | | |
| Light attack | Left mouse | R1 | RB |
| Heavy attack | Hold left mouse | R2 | RT |
| Block | Right mouse | L1 | LB |
| Dodge roll | Space | Circle (or Cross) | B (or A) |
| Eat a snack (heal) | F | Square | X |
| Show controls | H | Create | View |
| Pause menu (settings, quit) | Esc | Options | Menu |

Options / Menu still opens the Bait Shack when you stand at its counter; anywhere else it pauses. **Goal:** beat Mawgrim, the Drowned King. Buy the Drowned Crown Lure at the Bait Shack, fish with it, and survive the fight on the sand.

The pause menu's settings (volume, music, camera speed, invert Y, rumble) are saved. In co-op the pause menu and shop don't stop time, since your friends are still playing.

**PS5 DualSense:** plug it in with USB or pair it over Bluetooth. On-screen prompts switch to PlayStation buttons as soon as you touch it, the controller rumbles on bites, line tension and hits, and the light bar glows your fisher's coat colour. Controllers need the new Input System, which the Universal 3D template uses by default.

## Online co-op

Co-op uses Unity Relay, so friends join with a short code and nobody has to touch their router.

- **Host:** choose **Host co-op** on the title screen (or in the pause menu). The invite code is copied for you; send it to your friends. It also shows in the top-right corner and in the pause menu.
- **Join:** choose **Join co-op**, type or paste the code (Ctrl+V), and press Enter.
- Everyone needs the **same build**. A friend on a different version is turned away with a message saying so.
- A fish someone hooks shows up for everyone. When it lands, pile in: anyone can hit it, it can bite any of you, and everyone gets the coins when it goes down. Fish still swimming around are only in your own game until someone hooks one.
- You see your friends' bobbers and fishing lines too.
- **Down, not out:** in co-op, a fish that beats you knocks you down for 20 seconds. A friend can stand next to you and hold the snack button (F / Square / X) to feed you back up; it doesn't use their snacks. Press dodge to give up and respawn; only then do your coins drop.

The Unity project must be linked to the Fishy Unity Cloud project (Edit > Project Settings > Services) with Relay turned on at cloud.unity.com.

**Testing two copies on one PC:** build with **Fishy > Build Windows (zip for friends)**, then run `Host co-op test.bat` and `Join co-op test.bat` from the build folder. Command-line options:

| Option | What it does |
| --- | --- |
| `-host` | Start hosting straight away (skips the title). The code is saved so `-join` on the same PC finds it. |
| `-join [CODE]` | Join straight away. With no code, uses the one the last `-host` on this PC saved. |
| `-local` | Skip Relay and connect on this PC (port 7777), with no internet. Use `-host -local` and `-join LOCAL`. |
| `-join 192.168.x.x` | Connect straight to a PC on your home network that runs `-host -local`. |
| `-profile NAME` | A separate sign-in and save slot. `-join` uses its own slot, so the two copies don't share progress. |

**Building for friends:** **Fishy > Build Windows (zip for friends)** builds the game, stamps a new version, and makes `Builds/Fishy-<version>.zip`. Send that zip; they unzip it and run `Fishy.exe`.

## How a catch works

1. **Cast.** Hold to charge, aim, let go.
2. **Wait.** Nibbles wiggle the bobber. Strike too early and the fish swims off.
3. **Hook it.** When the bobber dunks, click. Fast timing gives a "Perfect hook" and a more tired fish.
4. **Reel.** Keep the tension in the green: too slack and it wriggles off, too tight and the line snaps. Steer against the fish's pull. Reeling uses the same stamina as dodging.
5. **Yank and fight.** Yank a tired fish onto the sand. Small fish flop back toward the sea, so bonk them fast. Big ones stand up and fight with telegraphed lunges: dodge, then punish.

## Progression: the Bait Shack

Walk up to the orange shack and press **E** (Options on PS5, Menu on Xbox). The game pauses while you shop. Progress is saved between sessions.

- **Level Up (Souls-style):** spend coins on **Vigor** (health), **Endurance** (stamina) or **Strength** (damage). Each level costs more than the last.
- **Weapons:** upgrade each weapon from +1 to +5.
- **Rods** cast further. **Reels** reel faster for less stamina. **Lines** build tension slower, so they snap less. **Hooks** give a longer strike window, start fish more tired and attract bigger fish.
- **Hats and outfits:** Bucket Hat, Captain's Cap, Pirate Hat, Fish Hat, Propeller Cap, Crown, and coloured coats.
- **Boats:** listed as coming soon; they arrive with open-water fishing.
- **Lost coins:** when you die you drop all your coins where you fell, marked with a beam of light. Walk back to pick them up. Die again first and they're gone.

To wipe your save while testing, use **Edit > Clear All PlayerPrefs** in Unity.

## The fish

| Fish | Size | On land |
| --- | --- | --- |
| Pebble Perch | Small | Flops toward the sea |
| Grumpy Grouper | Medium | Fights: lunges after a red flash |
| Bruiser Bass | Large | Fights harder, hits harder, staggers less |

## The fishers

| Fisher | Weapon | Style |
| --- | --- | --- |
| The Harpooner | Rusty harpoon | Long reach, slower |
| The Gutter | Meat cleaver | Fast, cheap combos, short reach |
| The Anchor | Anchor greatsword | Huge, slow hits that stagger fish |

## Project layout

```
Assets/Fishy/Resources/Fishers/   Fisher_Harpooner/Gutter/Anchor.fbx (rigged, 16 animations each)
Assets/Fishy/Resources/Fish/      Fish_PebblePerch/GrumpyGrouper/BruiserBass.fbx
Assets/Fishy/Shaders/   FishyToon (toon + ink outline), FishyWater (waves, foam), FishySky
Assets/Fishy/Scripts/
  Core/      GameBootstrap (builds the world), World, GameState, GameInput, Toon, Look (sky, sea, clouds), Juice (hit words, sparks, shake)
  Player/    PlayerController, PlayerStats, PlayerCombat, ThirdPersonCamera, FisherBuilder, FisherAnimator (plays the clips)
  Fishing/   FishingRod (the catch state machine), Bobber, Splash
  Fish/      Fish (AI on the line and on land), FishSpec (fish stats), FishSpawner
  Progression/  Progression (levels, gear, save), Shop (Bait Shack menu), LostCoins
  UI/        HUD, UIDraw
Tools/Blender/   fisher_rig.py, fish_rig.py, weapon_models.py: rebuild the models and render previews
```

See [docs/DESIGN.md](docs/DESIGN.md) for the game design and roadmap.
