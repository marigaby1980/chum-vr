# Round 1: who fixes what

The findings themselves, with positions and the exact fix, are in CRITIQUE.md (cited as image/number). Lowest scores first; all five are 3, so the order is the critic's: gore, then what repeats across images, then the pack. Nothing under KEEP may get worse.

## Gore and effects
Owns Presentation/Gore, the shaders Gore, Guts, Splat, Blood, Fx, Foam, Motes and ChumCreature.hlsl, the blood part of ChumCore.hlsl, GoreView.cs, FxView.cs and where the effects are simulated, and the ten scenes (ShotDump/Shots.cs, Populate.cs).
1. Gore reads: gore_death/1 2 4, butcher/1 (hide stays on at least half, real wounds with fat, muscle and ribs), butcher/2 5 6
2. Splashes and bubbles: hunt/1, storm_night/1, underwater/2
3. Scenes: hunted/1 4, hunt/3, underwater/3 4, butcher/3 (hands touch and grip; the hands themselves come from Bodies)

## Sea, sky and light
Owns the shaders Ocean, ChumOcean.hlsl, Sky, Clouds, Terrain, Leaf, Prop, Rain, Shafts and the rest of ChumCore.hlsl, WorldLook, SceneLights, WorldView.cs, Tools/preview/chumgl.
1. Clouds without the dot grid, no crumbs: beach_day/1, raft_dusk/5 (begun in Sky.shader, not judged yet)
2. Under water: the bright surface everywhere, one fog colour, no line: underwater/1 6, gore_death/3 6
3. Sea: the raft sits in it with real foam (raft_dusk/2), hunted/3 5, hunt/6
4. Light: raft_dusk/1 4, storm_night/2 3 4 5, gore_death/5, hunted/6
5. Sand near the hands: beach_day/2; fur at a distance: beach_day/4 (tell Gore and effects before touching ChumCreature.hlsl)

## Bodies: ape, hands, monsters (Tools/art/creatures, Presentation/Creatures)
1. Hands: open, spread, readable fingers and a thumb by default; a real grip on handles; hunted/2, butcher/3
2. Arms: elbows out and up, thickness kept through the bend, one fur colour: beach_day/3; wrists: pack_open/6
3. Ripjaw mouth with ivory teeth and red gums: underwater/5; chrome strip on the back: gore_death/5
4. Hookmaw: lure sits on its stalk (hunt/2), jaw with cheek and throat (hunt/4). The final bake is newer than the picture: look first.

## Boards
Owns Presentation/Ui, Ui.shader and Chum.Game.
0. Four hook-ups agreed with the drawing code, still missing in Chum.Game: see CODE.md, "Agreements" and "A frame"
1. Icons, counts and bars stay in their slots: pack_open/1
2. Load card with numbers and a pointer: pack_open/2; contrast: pack_open/3; body map: pack_open/4; item card: pack_open/5
3. Hands never cover controls: crafting/2; card states, pill, names: crafting/3 4 5; held items hidden: crafting/6
4. Camp board readable from two metres, CLOSE GAME small and clear: beach_day/5

## Props (Tools/art/world)
1. Spear icons that differ at a glance: crafting/1
2. Loot that reads as meat and blubber: butcher/4; knife gets bloody (with Looks): butcher/6
3. Log bark along the grain: raft_dusk/3; chest bands: hunt/5; pinhole in cliff_a
4. Undergrowth on the borders of the hill: beach_day/6 (the scatter lists, not the shaders)
