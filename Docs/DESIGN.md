# CHUM - game design

*Chum (n.): 1. a friend. 2. chopped meat thrown in the sea to attract something bigger.*

Multiplayer VR survival, 1-8 players. You are a small ape stranded on one tropical island in a very large ocean.
Everything that touches the water gets hunted. You move with the original Gorilla Locomotion: no legs, no stick, just hands.

## Pillars

1. **The water is death, and you get a moment.** Fall in and a clock starts. Good players get out. Everyone else gets eaten.
2. **Hands do everything.** Walk, climb, swim, paddle, clap rocks together to make an axe, rip a coconut off a tree.
3. **Overkill.** When something dies it does not fall over, it comes apart. Funny-horrible, never sadistic.
4. **Louder together.** Proximity voice is a tool and a risk: shouting near the water brings things.

## The loop

Wash ashore -> gather by hand -> smash together first tools -> lash a raft -> sail to the wreck / reef / stacks for better
materials -> hunt what hunts you -> build something that can fight back -> kill the Leviathan -> carry its heart to the peak.
Dying drops everything you carry in a floating **chum bag** and puts you back on the beach, all the way back.

## The water

Server-side, per player. `HuntMeter` goes 0 -> 1 over the safe window, then the biting starts.

| Phase | Meter | What the player gets |
|---|---|---|
| Splash | 0 - .15 | Impact splash, one low drum hit, everything within 45 m turns its head |
| Noticed | .15 - .6 | Dark shapes rise from below; slow heartbeat; controllers thump with it |
| Closing | .6 - 1 | Dorsal fins cut the surface in a tightening circle; heartbeat doubles; vignette |
| Swarm | > 1 | Lunges. A bite about every 0.75 s from alternating sides. Legs go first, then arms, then you |
| Cooling | falling | Out of the water. 14 dry seconds winds a full meter back down, so dipping in and out does not reset it |

Base window 6.5 s, x0.6 bleeding, x0.8 at night, x0.85 over deep water, never below 2.75 s. Water shallower than 1.1 m is
unreachable. The first bite must never land before the meter reaches 1: monsters pace their approach to arrive on time, and
if none are close the director brings a pack in from the dark so that it still happens. A chum bucket or raw meat thrown
nearby pulls the pack off you for its lifetime. **Anything** that drops in (stone, coconut, corpse, plank) draws a look.

**Getting out.** Hands push water like they push ground: palm speed through the water becomes thrust. At the surface, slapping
both hands down hard gives a **breach jump** of 5.6 m/s, minus 0.085 per kg carried. A full pack is an anchor, which is the one
real cost of hoarding. Raft edges and ladders can be grabbed from the water.

## Items

Weight in kg. Dur = uses before it breaks (0 = never). All tools also hit monsters.

| Item | Stack | Wt | Notes |
|---|---|---|---|
| Wood | 20 | 1.0 | fuel 40 s |
| PalmFiber | 40 | 0.1 | fuel 6 s |
| Stone | 20 | 1.2 | |
| Coconut | 8 | 0.8 | food 8, water 30 |
| SeaGrapes | 20 | 0.1 | food 6, water 8 |
| Obsidian | 20 | 0.6 | |
| ScrapMetal | 20 | 1.4 | |
| RawMeat | 12 | 0.7 | food 10, -6 health; bait |
| Bone | 20 | 0.5 | |
| Hide | 12 | 0.6 | |
| RipjawTooth | 30 | 0.1 | |
| Blubber | 12 | 0.8 | fuel 120 s |
| GlowGland | 5 | 0.4 | glows |
| LeviathanScale | 10 | 1.0 | |
| LeviathanFang | 4 | 1.5 | |
| LeviathanHeart | 1 | 6.0 | still beating; opens the ending |
| Rope | 20 | 0.2 | |
| Cloth | 10 | 0.2 | woven palm |
| Plank | 20 | 0.6 | |
| MetalIngot | 10 | 1.5 | |
| BlastGel | 10 | 0.4 | |

| Tool / weapon | Wt | Dur | Class | Power | Melee | Throw | Reach |
|---|---|---|---|---|---|---|---|
| StoneAxe | 1.6 | 60 | Chop, Slash | 1 | 14 | 10 | .42 |
| StonePick | 1.8 | 60 | Mine, Stab | 1 | 10 | 8 | .42 |
| BuildersHammer | 1.4 | 0 | Build | 1 | 8 | 6 | .36 |
| BoneKnife | 0.5 | 90 | Butcher, Stab, Slash | 2 | 16 | 12 | .28 |
| IronAxe | 2.2 | 220 | Chop, Slash | 2.2 | 26 | 16 | .48 |
| IronPick | 2.4 | 220 | Mine, Stab | 2.2 | 18 | 12 | .48 |
| Paddle | 1.2 | 0 | Paddle | 1 | 9 | 6 | .95 |
| Torch | 0.6 | 180 (seconds) | Light | 1 | 10 | 5 | .40 |
| Lantern | 0.9 | 0 | Light | 1 | 4 | 4 | .25 |
| GrappleHook | 1.4 | 40 | Throwable, Tethered | 1 | 8 | 12 | .25 |
| WoodenSpear | 1.3 | 30 | Stab, Throwable | 1 | 20 | 30 | 1.15 |
| BoneSpear | 1.4 | 60 | Stab, Throwable | 1 | 34 | 48 | 1.2 |
| Harpoon | 2.0 | 35 | Stab, Throwable, Tethered | 1 | 24 | 42 | 1.25 |
| IronHarpoon | 2.8 | 90 | Stab, Throwable, Tethered | 1 | 38 | 80 | 1.3 |
| FangBlade | 2.6 | 300 | Slash, Stab, Butcher | 3 | 90 | 60 | .85 |
| BoomCoconut (stack 4) | 0.9 | - | Explosive, Throwable | - | - | 170 blast, 4 m | - |
| ChumBucket (stack 2) | 2.2 | - | Bait, Throwable | - | - | lures 14 s | - |
| BallistaBolt (stack 12) | 0.8 | - | - | - | 12 | 230 from a ballista | - |

CookedMeat (stack 10, .6 kg): food 35, heal 8. Bandage (8, .1): heal 25, stops bleeding. RegrowthStew (3, .7): regrows every
lost limb, heal 40, food 20. HideSatchel (1.0): back, +8 slots. LeviathanPack (2.2): back, +16 slots. BoneArmor (5.0): body,
35 % less bite damage. FloatVest (0.8): body, +1.6 m/s breach. ConchShell (0.5): hold to your mouth, everyone within 260 m hears you.

## Recipes

Smash = clap these two held items together to craft on the spot, the rest comes out of the pack. Learned = first time you pick that up.

| Id | Makes | From | Station | s | Tab | Tier | Learned | Smash |
|---|---|---|---|---|---|---|---|---|
| 1 | Rope | PalmFiber 3 | - | 1.5 | Materials | 0 | PalmFiber | PalmFiber + PalmFiber |
| 2 | StoneAxe | Wood 1, Stone 1, PalmFiber 2 | - | 2 | Tools | 0 | Stone | Wood + Stone |
| 3 | StonePick | Wood 1, Stone 2, Rope 1 | - | 2.5 | Tools | 0 | Stone | Stone + Rope |
| 4 | BuildersHammer | Wood 2, Stone 1, Rope 1 | - | 2.5 | Tools | 0 | Rope | Wood + Wood |
| 5 | Torch | Wood 1, PalmFiber 2 | - | 1.5 | Survival | 0 | Wood | Wood + PalmFiber |
| 6 | WoodenSpear | Wood 2, Rope 1 | - | 2 | Weapons | 0 | Rope | Wood + Rope |
| 7 | Cloth | PalmFiber 5 | - | 2.5 | Materials | 0 | PalmFiber | |
| 8 | Bandage x2 | Cloth 1, SeaGrapes 2 | - | 2 | Survival | 0 | SeaGrapes | Cloth + SeaGrapes |
| 9 | Paddle | Wood 3, Rope 1 | - | 2.5 | Tools | 0 | Rope | |
| 10 | ChumBucket | Wood 2, RawMeat 3 | - | 2 | Weapons | 1 | RawMeat | Wood + RawMeat |
| 11 | CookedMeat | RawMeat 1 | Campfire | 6 | Survival | 0 | RawMeat | |
| 12 | RegrowthStew | GlowGland 1, CookedMeat 2, Coconut 1 | Campfire | 12 | Survival | 2 | GlowGland | |
| 13 | BlastGel x2 | Blubber 2, Obsidian 1 | Campfire | 8 | Materials | 2 | Blubber | |
| 14 | Plank x2 | Wood 1 | Workbench | 1.5 | Materials | 1 | Wood | |
| 15 | BoneKnife | Bone 2, Rope 1 | - | 2.5 | Tools | 1 | Bone | Bone + Rope |
| 16 | BoneSpear | Wood 2, Bone 2, RipjawTooth 3, Rope 1 | Workbench | 4 | Weapons | 1 | RipjawTooth | |
| 17 | Harpoon | Wood 2, Bone 1, RipjawTooth 4, Rope 4 | Workbench | 5 | Weapons | 1 | RipjawTooth | |
| 18 | GrappleHook | Bone 3, Rope 5 | Workbench | 5 | Tools | 1 | Bone | |
| 19 | HideSatchel | Hide 4, Rope 3 | Workbench | 6 | Gear | 1 | Hide | |
| 20 | BoneArmor | Bone 8, Hide 3, Rope 3 | Workbench | 8 | Gear | 2 | Bone | |
| 21 | FloatVest | Blubber 4, Hide 2, Rope 2 | Workbench | 6 | Gear | 2 | Blubber | |
| 22 | BoomCoconut x2 | Coconut 2, BlastGel 1, Rope 1 | Workbench | 4 | Weapons | 2 | BlastGel | Coconut + BlastGel |
| 23 | Lantern | GlowGland 1, ScrapMetal 1, Rope 1 | Workbench | 4 | Survival | 2 | GlowGland | |
| 24 | MetalIngot | ScrapMetal 2 | Forge | 5 | Materials | 2 | ScrapMetal | |
| 25 | IronAxe | MetalIngot 2, Wood 2, Rope 1 | Forge | 6 | Tools | 2 | MetalIngot | |
| 26 | IronPick | MetalIngot 2, Wood 2, Rope 1 | Forge | 6 | Tools | 2 | MetalIngot | |
| 27 | IronHarpoon | MetalIngot 2, Wood 2, Obsidian 2, Rope 5 | Forge | 8 | Weapons | 2 | MetalIngot | |
| 28 | BallistaBolt x4 | MetalIngot 1, Wood 2 | Forge | 5 | Weapons | 2 | MetalIngot | |
| 29 | FangBlade | LeviathanFang 1, MetalIngot 2, Hide 2 | Forge | 10 | Weapons | 3 | LeviathanFang | |
| 30 | LeviathanPack | LeviathanScale 4, HideSatchel 1, Rope 4 | Workbench | 10 | Gear | 3 | LeviathanScale | |

Rules: ingredients are taken when the job starts, returned in full on cancel (dropped at your feet if there is no room).
Crafting pulls from the pack, belt, then any stash chest within 6 m of the station. Stations need you within 3 m. Campfire and forge
must be lit. Finished items go to the pack, else the ground. Queue of 6. Worn tools can be repaired at a workbench for one of
their main material per 40 % durability (use the item on the bench). Known recipes survive death.

## Inventory

Hands 2, belt 4 (left hip, right hip, chest, back sling), pack 16 (+8 satchel, +16 leviathan pack), worn 2 (back, body).
- **Reach over a shoulder and grip**: the pack swings round and opens as a board floating in front of you. Items are little 3D
  models you can pluck out, drop back in, or stack. Trigger while holding a stack splits it in half. Push it away to close.
- **Pocketing**: let go of any item against your chest and it goes straight into the pack.
- **Holsters**: let go near a hip, chest or shoulder ring to hang it there; grip to draw.
- **Weight** is shown as how you will float: Buoyant (<8 kg), Steady (<16), Heavy (<26), Anchor (26+). It only matters in water.
- Dying drops hands, belt, pack and worn gear into a chum bag that floats where you died for 12 minutes, inside the feeding ground.

## Building

Hold the hammer: a wheel of blueprints appears on your other palm. Ghost is green when valid. Trigger places it and takes materials
straight from the pack (and chests in reach).

| Cell | Cost | HP | Carries | Mass |
|---|---|---|---|---|
| LogFloat | Wood 4, Rope 2 | 100 | 160 | 45 |
| PlankDeck (upgrade) | Plank 4, Rope 1 | 180 | 170 | 60 |
| IronHull (upgrade) | MetalIngot 2, Plank 2 | 420 | 190 | 95 |

| Structure | Cost | HP | Where | Does |
|---|---|---|---|---|
| Campfire | Stone 5, Wood 3 | 60 | both, centre | cook, light, warmth |
| Workbench | Wood 8, Stone 4, Rope 2 | 120 | both, centre | station |
| Forge | Stone 14, ScrapMetal 4, Hide 2 | 200 | both, centre | station, burns fuel |
| StashChest | Wood 8, Rope 2 | 120 | both, centre | 24 shared slots |
| Mast | Wood 6, Cloth 4, Rope 4 | 140 | raft, centre | sail: pull the rope to set |
| Rudder | Wood 4, Rope 2 | 80 | raft, edge | steer |
| Anchor | Stone 5, Rope 5 | 100 | raft, edge | hold position |
| Railing | Wood 2, Rope 1 | 50 | raft, edge | stops you sliding off |
| WallPanel | Plank 4 | 120 | both, edge | cover |
| Ladder | Wood 3, Rope 2 | 60 | raft, edge | climb out of the water |
| Ballista | Plank 6, MetalIngot 3, Rope 6, Bone 4 | 160 | raft, centre | 230 damage, tethered bolt |
| SpikeRam | Bone 5, Wood 3, Rope 2 | 120 | raft, edge | anything that bites that side takes 35 |
| LanternPost | Wood 2, Rope 1, GlowGland 1 | 60 | both, centre | light |
| RainCatcher | Cloth 4, Wood 4, Coconut 2 | 60 | both, centre | drinking water at sea |

Cells must share an edge. When a cell is destroyed, whatever is no longer connected to the largest piece breaks away as its own
raft. A raft with no cells is gone. Hammer blows repair 15 % for one Wood (one MetalIngot per 40 % on iron).

## Resource nodes

| Node | Needs | HP | Per quarter | On break | By hand | Regrow |
|---|---|---|---|---|---|---|
| PalmTree | Chop | 60 | Wood 1 | Wood 3, PalmFiber 3 | Coconut x2 (once per regrow) | 300 s |
| YoungPalm | Chop | 25 | - | Wood 2, PalmFiber 3 | - | 180 s |
| FiberBush | hands | 3 pulls | - | - | PalmFiber 2 per pull | 90 s |
| GrapeBush | hands | 3 pulls | - | PalmFiber 1 | SeaGrapes 2 per pull | 120 s |
| Boulder | Mine | 90 | Stone 2 | Stone 3 | - | 300 s |
| StonePile | hands | 2 pulls | - | - | Stone 2 per pull | 120 s |
| DriftwoodPile | hands | 3 pulls | - | - | Wood 2 per pull | 120 s |
| ObsidianVein | Mine | 120 | Obsidian 1 | Obsidian 3 | - | 420 s |
| ScrapHeap | Mine or Chop | 80 | ScrapMetal 1 | ScrapMetal 2, Rope 1 | - | 420 s |
| BonePile | hands | 4 pulls | - | - | Bone 2 per pull | 240 s |

Flotsam crates and barrels drift past the island on the current. Smash or open them for random loot.

## World

One fixed island. +Z is north. Units are metres.
- **Camp beach**, south, around (0, -88): wide white sand, a lagoon, the wreck's mast with the session board nailed to it, a cold
  campfire ring, room to build rafts. Players wash ashore here.
- **Jungle** in the middle, palms thick enough to swing through, a stream, fern hollows.
- **The Peak**, north, around (8, 48), about 34 m: bare black rock, a shallow crater with obsidian, and **the Idol**.
- **East cliffs**: 12 m drop straight into deep water. **West flats**: tide pools, driftwood, safe wading.
- Shelf 3-9 m deep to about r = 140, then **the Drop** to 60 m.
- **The Marigold**, a broken freighter on a reef around (250, -130): scrap metal. **Bone Reef** around (-170, -300): the ribs of a dead
  leviathan arching out of the water, bone piles. **The Stacks** around (-300, 190): obsidian needles.
- Beyond r = 620 the Leviathan simply comes for you.

## Monsters

| | Ripjaw | Hookmaw | Leviathan |
|---|---|---|---|
| Is | pack hunter: barracuda crossed with a piranha in bone armour | ambush hunter: anglerfish crossed with a great white and a crocodile | the thing at the bottom: a horned sea serpent |
| Length | 2.8 m | 9 m | 42 m |
| HP | 70 | 520 | 3600 |
| Cruise / rush | 3.5 / 11 m/s | 2.5 / 9.5 | 4 / 13 |
| Bite | 18, tears limbs | 45 then holds: 12/s, swallows after 4 s unless freed | swallows you whole |
| Rafts | nibbles edges when frustrated: 6 | 45 a bite, breaches to snatch people off the edge | 120 a bite; coils: 25/s to every cell it touches |
| Needs depth | 0.9 m | 3 m | 10 m |
| How many | 6 + 2 per player, packs of 5-9 | 1 per 2 players, 3 at most | 1, comes about every 10 minutes at sea or when you go too far |
| Weak spots | eyes x2.5, gills x2 | lure x2.5, eyes x2.5, inside the mouth x3 | gill sacs x2.5 when lit, eyes x2.5, inside the mouth x3 |
| Drops | RawMeat 3, Bone 2, RipjawTooth 3, Hide 1 | RawMeat 8, Bone 5, Hide 4, Blubber 4, GlowGland 1 | RawMeat 15, Bone 10, Blubber 10, LeviathanScale 6, LeviathanFang 2, LeviathanHeart 1 |

They see splashes, smell blood (90 m), and hear shouting. They lose interest in food they cannot reach after 12 s. Ripjaws flee under 25 % health unless
bleeding prey is close. Below 40 % a Hookmaw drags its own guts behind it. Every kill leaves a floating carcass: four stages of
butchering with a knife (or slowly with anything sharp), which also draws more of them. Swimming in the red cloud makes your window shorter.
A **boom coconut** swallowed by an open mouth detonates inside: instant kill for a Ripjaw, 600 for a Hookmaw, 900 for the Leviathan.
**Harpoons** stay in and pay out rope: reel it in, tie it to a cleat, or let a wounded Hookmaw tow your raft.

## Death

0 health: 5 seconds of **Dying**. The camera pulls back out of your body and you watch the swarm finish you. In the sea nothing is left whole:
most of the time two Ripjaws take the body between them, haul on it until it stretches, and rip it in two, at the waist or down the middle
(`ServerWorld.Remains.cs`); otherwise it is taken apart bite by bite. Whatever is within 28 m comes, and more out of the gloom if that is too
few. A Hookmaw may swallow you whole; on land and on a deck it happens at once. Then black, three
seconds, and you cough awake on the beach with full health, 60 food and water, no items, and a wrist card: *Ripjaws. You lasted 14:22.*
Losing arms while alive shortens that arm to a stump: you can still push off with it but not hold anything. Bandage the bleeding; stew regrows it.

## Gore (client-side, seeded so everyone sees the same mess)

- **Bite**: 60-120 droplets along the bite direction, a flap of meat, a cloud in the water (radius grows to 1.6 m over 6 s, fades over 40),
  a wound mark on the body. Limb torn: the limb becomes a chunk with a bone sticking out, the stump pumps arterial spurts in time with a failing heartbeat for 6 s.
- **Ape death**: head, both arms, legs, torso and pelvis separate along the pull directions of the nearest monsters, 10-16 meat chunks, ribs, a rope of
  intestines strung between the two biggest pieces, heart, eyes; 500 droplets; a 5 m cloud; the pack fights over the pieces for 10 s.
- **Monster hit**: spray, a permanent gash (up to 8) that shows raw flesh, chunk of hide. **Part lost**: fin, tail or lure spins away.
- **Monster death**: rupture along the belly, ribs, organs, 700 droplets, cloud 3x body width. **Boom coconut inside**: nothing left but rain.
- **Raft decks** hold splats that ride with the raft, streak downhill as it tilts, dry from arterial to brown over 3 minutes and wash off in rain.
- Visor: droplets land on the lens and slide off. Hands and arms stay bloody until washed in the sea (which you do not want to do).
- Settings: Overkill (default), Reduced, Off.

## Voice

Opus, 20 ms frames. Full volume to 2.5 m, silent at 28 m, natural rolloff. Muffled and bubbling when either head is underwater. The dying
gurgle. The dead are silent. A conch at your mouth carries 260 m. Talking louder than a normal voice within 12 m of the water counts as noise.

## Session board

No menu scene. The game starts solo on the beach, next to a big board with fat pokeable keys: HOST, JOIN (room code), LAN GAMES, NAME,
FUR, COMFORT (snap/smooth turn, vignette, grip toggle), GORE, MIC. Hosting or joining washes you ashore in that world.

## Performance targets

Quest 3 at 72 Hz, Quest 2 playable: under 180 draw calls, under 600k triangles, no full-screen passes, no depth-copy dependency. PC VR adds refraction,
bloom, longer shadows, more gore.
