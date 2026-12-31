# Design

## Pitch

Co-op fishing where every catch ends in a fight. The world and the heroes are goofy cartoons; the fighting is Souls-style: stamina, telegraphed attacks, dodge rolls, punish windows. Melee only, no guns.

## Look

- **World and fishers:** silly, bright cartoon. Round shapes, thick-feeling colours, googly eyes, squash and stretch.
- **Boss fish (later):** the joke is contrast. Boss fish are hyper-detailed and deadly serious, the only realistic thing in a cartoon world. They are expensive to make, so they come after the core loop feels good.
- **Built from code:** characters are Unity primitives (sphere head, capsule body, rounded boots), so no artist is needed to prototype.

## Core loop: How to Fish's unlocks plus Souls-style levels

1. Fish regular fish on an island.
2. Earn coins from every catch.
3. Spend them at the Bait Shack, mixing both kinds of progression:
   - **Souls-style:** level Vigor, Endurance and Strength; upgrade weapons +1 to +5; drop your coins when you die and go back for them.
   - **Unlock everything:** rods, reels, lines, hooks, weapons, hats, outfits and boats.
4. Hunt the island's boss fish.
5. Beat it to unlock the next island.

No heavy campaign. A light, silly story can tie the islands together (for example, a legendary fish that wronged your village).

## Combat rules

- One stamina bar pays for reeling, swinging, blocking and dodging, so the fishing and the fight share a resource.
- Every enemy attack has a tell (the fish flashes red and rears back), then a lunge, then a cooldown that is the punish window.
- Heavy hits break poise and stagger fish.
- Dodge rolls have invincibility frames.

## Solo and co-op

- Solo must work. Co-op is the main draw, balanced around 1 to 4 players.
- Co-op idea: one friend reels while the others stand ready; when the fish lands, everyone piles in.

## Built so far (prototype)

- Beach and sea built from code, three playable fishers (keys 1-3), third-person camera.
- The full catch: cast with physics, nibbles, bite timing with perfect hooks, tension reeling with left/right pulls, yank onto the sand.
- Three fish types; small ones flop back toward the sea, big ones fight with telegraphed lunges and poise.
- Melee: light and heavy attacks, block, dodge roll, snacks, death and respawn.
- Cartoon HUD, Souls-style health bar for fish that fight back, pop-up messages.
- Keyboard/mouse, PS5 DualSense (PlayStation prompts, rumble, light bar) and Xbox controllers.
- Bait Shack shop with saved progression: stat levels, weapon upgrades, rods, reels, lines, hooks, hats, outfits, boats (coming soon), and Souls-style lost coins.

## Roadmap

1. **Feel pass** (after first play-test): tune numbers in `FishSpec`, `WeaponStats`, `FishingRod` and `PlayerStats`.
2. **More to unlock:** new weapons beyond each fisher's own (frying pan, oar...), bait types, more hats and outfits.
3. **Sound and juice:** splashes, bonks, reel clicks, screen shake.
4. **First boss fish:** a hyper-detailed, serious boss with a multi-phase fight.
5. **Boats:** fight from a boat and in open water.
6. **Online co-op:** Netcode for GameObjects; start host/client with physics owned by the host.
7. **More islands.**
