# Handover: where everything stands

The first builders were cut off by a usage limit. What they finished is in the tree and good; this file is everything they knew that the code does not say. Each source file starts with a summary comment, so skim those first.

## Agreements between areas

**Asset GUIDs.** `guid = md5("Assets/...path")`, lowercase hex, forward slashes; `Tools/meta/gen_meta.py` writes the `.meta` files. In a `.mat`: shader `{fileID: 4800000, guid, type: 3}`, texture `{fileID: 2800000, guid, type: 3}`.

**Textures.** `_A`, `_E` and icons are sRGB; `_N`, `_M`, `Textures/Ui/*` and `Materials/Fx/*` are linear. Normal maps are imported as plain textures and shaders read `n = rgb * 2 - 1`, +Y up. Props and Terrain: 1024, identical format per suffix, packed into texture arrays at start-up (layer = the number in `L<nn>`). Repeat everywhere, Clamp for Creatures, Ui and Icons.

**Models.** `GlbReader.Read(bytes, name)` -> `GlbModel`: `Nodes` (parents first: Name, Parent, Position/Rotation/Scale, ToModel, Mesh, Skin, Lod, IsCollider), `Meshes` (Positions, Normals, Tangents, Uv0, Uv1, Colors, Joints, Weights, Indices, Parts by material), `Skins`, `Skeleton` (a `SkeletonDef`). Already in Unity space (X mirrored, winding flipped, v up). `Skinning.Palette(skeleton, pose, into)` makes skinning matrices. It is strict and throws a readable `GlbException`. `Tools/dotnet/Presentation.Tests` loads every model in the project and also fails when more than 20 % of a non-Leaf mesh faces away from its normals: run it after exporting.

**Hands.** `PlayerPose.HandL/HandR` = centre of the palm, the point that slaps the ground, world space. Identity rotation = fingers +Z, back of the hand +Y, palm down, the same for both hands, so the thumb points to +X on the left hand and -X on the right. `Head` = midpoint between the eyes, +Z = gaze. A held item's +Y (up the handle) leaves on the thumb side, its +Z (cutting edge) = hand +Z, origin at the palm centre pushed 0.035 m towards the palm. CREATURES ships this as `ApeHands.ItemPose(bool left, Vector3 hand, Quaternion rot, out Vector3 pos, out Quaternion itemRot)` in `Presentation/Creatures/ApeHands.cs`; everyone calls that. Shoulder to palm is 0.87 m; beyond that the ape's arm stretches so the hand still lands on the tracked position.

**Interface drawing.** `UiVertex` channels, all Float32: POSITION = Position.xyz, TEXCOORD0 = Local, 1 = Shape, 2 = Atlas, 3 = Fill, 4 = Edge (float4; Fill and Edge are linear, straight alpha). Two triangles per element, list order, one submesh, faces the reader along -Z. Shader `Chum/Ui`: Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, ZTest LEqual, Cull Off, Transparent. Atlas `Textures/Ui/ui_atlas.png`, 2048, 8-bit SDF for glyphs *and* icons: `d = tex.r; a = saturate((d - 0.5) / max(fwidth(d), 1e-4) + 0.5)`. Panel, bar and ring are analytic from Local + Shape: rounded box, border just inside the edge in the Edge colour, glow = halo outside it (quads are grown, so |Local.xy| may exceed Local.zw). Ring: Local.zw outer radius, Shape.y thickness, Atlas.z fill 0..1 clockwise from 12 o'clock, the rest in Edge. Bar: Atlas.z fill from the left, the rest in Edge, Shape.x corner radius. Atlas.w = UiState bits, of which the shader needs only 16 (pulse): rgb *= 0.85 + 0.15 * sin(_Time.y * 4). `UiMeshBuilder.cs` documents the same thing. VR loads `Chum/Materials/Ui` (atlas in `_MainTex`), else `new Material(Shader.Find("Chum/Ui"))`, and owns the UiMeshData -> Mesh upload.

**Session, voice, sound** (compiling skeletons exist, the bodies are NET's). `Sessions.Solo / Host / HostLan / Join` return at once; watch `Status` and `StatusText`. `HostOptions.SavePath` = load on start, autosave, save on close. `await RelaySession.HostAsync(profile, config)`, `JoinAsync(profile, code)`; a `RelayException.Message` is the sentence to show; `RelaySession.IsAvailable` is false until the project is linked. `MicCapture.Create` (Session, Muted, PushToTalk, TalkHeld, State, Loudness). `VoiceHub.Create` + `Tick(session, ears, earsUnderwater)`. `SoundBank.Play/PlayHere/PlayOn/Loop`, `Ambience.Create` + `Tick(world, local, ears, now)` whose `HeartBeat` also drives haptics and visor, `EventAudio.Handle(e, world, localPlayer)` hooked to `EventPlayed`. Predictions up to `LastProcessedCommand` can be dropped.

**Saving and rejoining.** `ServerWorld.Save(Stream)` writes the whole world including players who left; `static ServerWorld.Load(Stream, WorldConfig)` throws only `InvalidDataException` on a bad file. `RemovePlayer` remembers inventory, recipes, vitals, pose, kills and deaths by name and drops no bag; `AddPlayer` with a remembered name that is not in use gives it all back, alive.

**Rafts under the player.** Whoever moves the rafts calls `MovingSurface.MoveTo(position, rotation, dt)` once per rendered frame, then `Physics.SyncTransforms()`, then `Player.FollowSurfaces()`; `Player.Update` runs at order -100. The player's rigidbody must not be interpolated. `Player.cs` is the official GorillaLocomotion with every change marked `CHUM:`; `Tools/dotnet/Game.Tests` proves that it moves like the original on solid ground.

**Shaders and materials.** Materials are created in code from one table, `Presentation/World/Materials.cs`, used by Unity and by the preview renderer; the `.mat` files are only a convenience. Global shader values come from `Presentation/World/WorldLook.cs`. Nothing may need the depth or opaque texture on Quest.

## State and what is left, in order

**SIM** - done: content tables, `WorldGen` (height field and placement), inventory and crafting rules, raft building, raft physics, swimming, player vitals, pose validation, join and leave, part of `MonsterBody`. `Chum.Core` does **not compile yet**: `ServerWorld` calls partials that do not exist, and everyone is blocked on that.
1. First, within minutes: make it compile. Missing: `TickHunt TickMonsters TickTethers TickItems TickStructures TickCrafting TickNodes TickFuses TickEnvironment Execute SpawnLoose loose SpawnStructure DestroyStructure RehomeItems CutTethersOf SpillBlood SpawnGift SetPhase ReleaseFromJaws RefundQueue NewContainer MournedBySwarm InitNodes InitEnvironment HearSplash CanReachContainer`, `Save`, `Load`. Empty bodies are fine for that step.
2. The hunt clock and director, the three monsters (senses, pack behaviour, lunges, bites and limbs, grabbing and swallowing, attacking rafts, fleeing, carcasses and butchering).
3. Every command: melee, throwing, tethers and reeling, gathering, pocketing and holsters, containers, crafting with stations and smash crafting, building, repairing, helm, sail, anchor, ballista, explosives, bait, eating, bandaging. Flotsam, structure fuel, day and weather.
4. `Presentation/Gore/GoreSim.cs` behind `Contracts/Gore.cs`, with the numbers in DESIGN.md "Gore": droplets, chunks, splats that ride on decks, gut ropes, water clouds; fed by `GameEvent`s, seeded, no allocation per frame. GFX draws it.
5. `Save`/`Load`. Tests: the safe window is kept, inventory never makes or loses items, all 30 recipes, raft splitting, save round trip, determinism, 8 bots for 10 simulated minutes without a NaN. A scripted bot that gathers, crafts, builds, sails, kills a Ripjaw, dies and respawns.

**NET** - done: transports (memory, LiteNetLib, discovery), wire formats, server and client worlds, sessions, session tests, picture-quality tests in progress. The last thing being fixed: objects that update at a low rate because they are far away froze between updates, and the test generator lost float precision.
1. Finish that; all of `Net.Tests` green (it needs SIM's step 1).
2. Voice: Opus over the session, jitter buffer, distance roll-off, muffled when either head is under water, dying gurgle, conch; microphone permission on Quest.
3. Relay room codes with Unity Transport and Services Multiplayer.
4. `Tools/audio/`: one compact synthesiser that writes every sound in ASSETS.md, plus the bodies of `SoundBank`, `Ambience`, `EventAudio`. Total size below about 25 MB; loops as `.ogg`.
5. `Server/`: the stand-alone .NET server. `Tools/dotnet/Bots`: eight clients over real UDP on localhost with loss, playing against that server and comparing worlds.

**CREATURES** - done: the sculpting toolkit `Tools/art/creatures/lib` (SDF sculpting, unwrap, bake, paint, GLB, ray-traced look-dev in `view.py`), `ripjaw` complete with LOD and textures, `hookmaw.py` begun.
1. `ape`, `ape_stumps`: the face of the game and the player's own hands and arms, so it comes first.
2. `Presentation/Creatures/`: `ApeHands`, `ApeAnimator : IApeAnimator` (two-bone arms to the tracked hands, body and legs that dangle and swim, jaw from voice loudness, blinking, lost limbs, dying, held in jaws), `MonsterAnimator : IMonsterAnimator` for all three (spine follows its path, tail beat from speed, jaw, eye tracking, guts dragging, death roll), plus a factory by model name. Pure C#, no allocation per frame, tests that hands land on their targets and that nothing goes NaN.
3. `hookmaw`, then the gore pieces with `gore_atlas` (24 names in `Contracts/Gore.cs`), the two carcass rib cages, then `leviathan`.

**WORLDART** - done: all 16 prop layers, 6 terrain sets, fonts and licences, `meshkit.cpp` (geometry helpers in C++, not used yet).
1. The 32 icons first: VR's text atlas needs them.
2. One shared mesh-builder module (ASSETS.md vertex rules, baked AO in vertex colour, `_COL`, `_LOD1`), then models in this order: raft cells and structures, palms, rocks and plants, items, camp and board frame, landmarks, coral and the rest.
3. A contact sheet per group in `Docs/renders/models/`, and `Presentation.Tests` green.

**GFX** - done: `GlbReader`, `Presentation/World` (sky, terrain chunks, sea mesh, world map, lights, shader globals), effect textures, and the preview renderer `Tools/preview/chumgl` (parses our real `.shader` files, compiles them with DXC, draws the frame the way URP does: cascades, bloom, ACES). It reads a folder with `scene.json` and `scene.bin`; nothing writes those yet and no lit picture exists yet.
1. Shaders in `Assets/Chum/Rendering/Shaders` (URP 17 HLSL, SRP Batcher and instancing friendly, `CHUM_QUEST` variant): Prop, Leaf, Terrain, Ocean from above and below, Sky, Creature (fur or skin, wounds, wetness, blood), Gore, Fx, Ui, Rope, Visor. `Materials.cs`.
2. `Tools/preview/ShotDump` (.NET: builds a `WorldState` or runs `ServerWorld`, then uses the same presentation code as the game) and `render.py --shot <name|all> --out <dir>`. The ten shots are listed below.
3. The Unity side: bodies for everything in `RenderingApi.cs`, `GlbImporter` and `TextureRules` in `Editor/Pipeline`, URP assets for Quest and Desktop made by an editor script.

**VR** - done: locomotion on moving rafts with tests, the interface toolkit in `Presentation/Ui` (painter, text, atlas, mesh builder, theme), `PackBoard`, `CraftBoard`, `CraftLedger`, `FloatGauge`, `Tools/uiatlas`.
1. The atlas as soon as the icons exist. The remaining boards: session board, wrist watch, build wheel, death card.
2. `Chum.Game`: bootstrap, rig (tracked controllers through the Input System and OpenXR, plus a keyboard-and-mouse rig for testing without a headset), swimming prediction with the same rules as the server, hands (grab, throw, swing, smash craft, holsters, pocketing, pack over the shoulder, climbing back out of the water), build ghost, paddle, sail, rudder, ballista; views for players, monsters, rafts, structures, items, tethers; haptics, comfort options, sound and voice hook-up.
3. `Assets/Scenes/Main.unity`, `ProjectSettings/`, and an editor script that finishes what cannot be written by hand (XR loader for PC and Android, URP asset, scripting backend, permissions) on first open and from a menu.

## The ten shots

`beach_day` camp beach in the morning, session board on the mast, palms, lagoon, two other apes. `raft_dusk` a proper raft under sail at sunset with a crew and a lantern. `hunted` at the surface, fins closing in, the raft edge just out of reach and a friend holding out a hand. `underwater` below the surface looking down: Ripjaws rising, light shafts, a Hookmaw's lure in the dark. `gore_death` an ape coming apart in the middle of the pack. `hunt` a harpooned Hookmaw breaching beside the raft, rope taut, ballista manned. `butcher` carcass alongside, knife in hand, deck covered. `pack_open` first person, pack board open with 3D items in the slots. `crafting` first person at the workbench, craft board open. `storm_night` the Leviathan rising over a small lantern-lit raft in rain and lightning.

## Hook-ups

The drawing code offers these calls; Chum.Game has to use them:
- `WorldView.Ready` turns true once the ground near the eye is drawn and solid; ground and scenery are built on worker threads, so hold the fade and the rig until then.
- Boards: place item models with `Chum.Presentation.ItemFit.OnBoard(element, boundsMin, boundsMax)` as the local matrix (the preview does). It makes them a flat relief leaning towards the reader; Ui.shader leans the numbers the same way. Without it icons drift off their cells towards the edges.
- `ChumMaterials.Wake(gameObject, 1)` lights the gland inside a burning lantern or lantern post; 0 puts it out.
- With the board 0.5 m ahead of the eyes, a player standing at arm's length of the workbench has the bench cutting through it: hang it a little higher or nearer when a bench is that close.
