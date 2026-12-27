# How the code fits together

What the source files do not say by themselves. Each of them starts with a summary, so skim those first; the rules of the game are in `DESIGN.md`, names and sizes of assets in `ASSETS.md`.

## The pieces

| Folder | What it is | Needs Unity |
|---|---|---|
| `Assets/Chum/Core` | The whole game as rules and numbers: world, monsters, rafts, crafting. The server steps it 30 times a second. | no |
| `Assets/Chum/Net` | Sessions, messages, prediction, voice packets. | no |
| `Assets/Chum/Presentation` | Everything that can be worked out about a picture without drawing it: poses, gore, water, sky, boards, models. | no |
| `Assets/Chum/Rendering` | Puts that on the screen: shaders, meshes, materials. | yes |
| `Assets/Chum/Voice`, `Audio`, `Relay` | Microphone and speakers, sounds, room codes. | yes |
| `Assets/Chum/Game` | The player: body, hands, boards, first steps. `Logic/` in it does not need Unity. | yes |
| `Server/` | A server without graphics for a world that is always on. | no |

Whoever hosts runs the server in their own headset; everybody, the host included, talks to it as a client. The same code draws the pictures in `Docs/critique` outside Unity.

## Agreements

**Asset GUIDs.** `guid = md5("Assets/...path")`, lowercase hex, forward slashes; `Tools/meta/gen_meta.py` writes the `.meta` files. In a `.mat`: shader `{fileID: 4800000, guid, type: 3}`, texture `{fileID: 2800000, guid, type: 3}`.

**Textures.** `_A`, `_E` and icons are sRGB; `_N`, `_M`, `Textures/Ui/*` and `Materials/Fx/*` are linear. Normal maps are imported as plain textures and shaders read `n = rgb * 2 - 1`, +Y up. Props and Terrain: 1024, identical format per suffix, packed into texture arrays at start-up (layer = the number in `L<nn>`). Repeat everywhere, Clamp for Creatures, Ui and Icons.

**Models.** `GlbReader.Read(bytes, name)` -> `GlbModel`: `Nodes` (parents first: Name, Parent, Position/Rotation/Scale, ToModel, Mesh, Skin, Lod, IsCollider), `Meshes` (Positions, Normals, Tangents, Uv0, Uv1, Colors, Joints, Weights, Indices, Parts by material), `Skins`, `Skeleton` (a `SkeletonDef`). Already in Unity space (X mirrored, winding flipped, v up). `Skinning.Palette(skeleton, pose, into)` makes skinning matrices. It is strict and throws a readable `GlbException`. `Tools/dotnet/Presentation.Tests` loads every model in the project and also fails when more than 20 % of a non-Leaf mesh faces away from its normals: run it after exporting. Every model has to be in `ModelNames`, which is what gets loaded before play, and every material name in it has to be known to `Materials.Everything`; tests check both.

**Hands.** `PlayerPose.HandL/HandR` = centre of the palm, the point that slaps the ground, world space. Identity rotation = fingers +Z, back of the hand +Y, palm down, the same for both hands, so the thumb points to +X on the left hand and -X on the right. `Head` = midpoint between the eyes, +Z = gaze. A held item's +Y (up the handle) leaves on the thumb side, its +Z (cutting edge) = hand +Z, origin at the palm centre pushed 0.035 m towards the palm. `ApeHands.ItemPose(left, hand, rot, item, out pos, out itemRot)` in `Presentation/Creatures/ApeHands.cs` works that out for each item: handles as above, while lumps, planks and coconuts lie against the palm with their surface, so the hand is around them and not inside them. Without the item it gives the plain handle grip. Everyone calls that. Shoulder to palm is 0.87 m; beyond that the ape's arm stretches so the hand still lands on the tracked position.

**Rafts under the player.** Whoever moves the rafts calls `MovingSurface.MoveTo(position, rotation, dt)` once per rendered frame, then `Physics.SyncTransforms()`, then `Player.FollowSurfaces()`; `Player.Update` runs at order -100. The player's rigidbody must not be interpolated. `Player.cs` is the official GorillaLocomotion with every change marked `CHUM:`; `Tools/dotnet/Game.Tests` proves that it moves like the original on solid ground.

**Shaders and materials.** Materials are created in code from one table, `Presentation/World/Materials.cs`, used by Unity and by the preview renderer; the `.mat` files are only a convenience. Global shader values come from `Presentation/World/WorldLook.cs`. Nothing may need the depth or opaque texture on Quest.

**Interface drawing.** `UiVertex` channels, all Float32: POSITION = Position.xyz, TEXCOORD0 = Local, 1 = Shape, 2 = Atlas, 3 = Fill, 4 = Edge (float4; Fill and Edge are linear, straight alpha). Two triangles per element, list order, one submesh, faces the reader along -Z. Shader `Chum/Ui`: Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off, ZTest LEqual, Cull Off, Transparent. Atlas `Textures/Ui/ui_atlas.png`, 2048, 8-bit SDF for glyphs *and* icons: `d = tex.r; a = saturate((d - 0.5) / max(fwidth(d), 1e-4) + 0.5)`. Panel, bar and ring are analytic from Local + Shape: rounded box, border just inside the edge in the Edge colour, glow = halo outside it (quads are grown, so |Local.xy| may exceed Local.zw). Ring: Local.zw outer radius, Shape.y thickness, Atlas.z fill 0..1 clockwise from 12 o'clock, the rest in Edge. Bar: Atlas.z fill from the left, the rest in Edge, Shape.x corner radius. Atlas.w = UiState bits, of which the shader needs only 16 (pulse): rgb *= 0.85 + 0.15 * sin(_Time.y * 4). `UiMeshBuilder.cs` documents the same thing. The game loads `Chum/Materials/Ui` (atlas in `_MainTex`), else `new Material(Shader.Find("Chum/Ui"))`, and owns the UiMeshData -> Mesh upload.

**Session, voice, sound**. `Sessions.Solo / Host / HostLan / Join` return at once; watch `Status` and `StatusText`. `HostOptions.SavePath` = load on start, autosave, save on close. `await RelaySession.HostAsync(profile, config)`, `JoinAsync(profile, code)`; a `RelayException.Message` is the sentence to show; `RelaySession.IsAvailable` is false until the project is linked. `MicCapture.Create` (Session, Muted, PushToTalk, TalkHeld, State, Loudness). `VoiceHub.Create` + `Tick(session, ears, earsUnderwater)`. `SoundBank.Play/PlayHere/PlayOn/Loop`, `Ambience.Create` + `Tick(world, local, ears, now)` whose `HeartBeat` also drives haptics and visor, `EventAudio.Handle(e, world, localPlayer)` hooked to `EventPlayed`. Predictions up to `LastProcessedCommand` can be dropped. Speech is encoded on another core: `MicCapture` hands its samples to `VoiceInputAside`, which gives the finished frames back on the main thread one or two frames later. The codec takes its work arrays from `Scratch` and returns them after each call, so talking makes next to no garbage.

**Saving and rejoining.** `ServerWorld.Save(Stream)` writes the whole world including players who left; `static ServerWorld.Load(Stream, WorldConfig)` throws only `InvalidDataException` on a bad file. `RemovePlayer` remembers inventory, recipes, vitals, pose, kills and deaths by name and drops no bag; `AddPlayer` with a remembered name that is not in use gives it all back, alive.

**Who may meet.** `Tuning.ProtocolVersion` goes up whenever the island, the rules or the messages change. Only equal versions can play together, and the board says so.

## A frame

1. `GameLoop.Update`: read the controls, step the session, move the rafts, then the body.
2. `GameLoop.LateUpdate`: hands, boards, lessons; `Views` poses everything; `WorldView.Render` draws sky, sea, ground, effects.
3. On other cores: the server's ticks, the colours of the sky (`WorldLook.Aside`), pieces of ground, encoding of speech.

At the start it stays dark until `WorldView.Ready`: the ground stands and `Warmup` has loaded and drawn one of everything, because the first time costs a visible jolt. `DarkCard` says so meanwhile. `FrameGuard` keeps a Quest at its pace by making the picture softer before it comes late. Far ground is drawn in blocks of sixteen tiles (`IslandMesh.Block`). `ContactShade` darkens decks and sand under whatever stands there.

Limits for a Quest 2, checked with the preview (`render.py --shot party --tier quest --verbose`): fewer than 180 draws and 600,000 triangles with eight apes on one raft and six monsters round it. It was 88 and 296,000 last time.
