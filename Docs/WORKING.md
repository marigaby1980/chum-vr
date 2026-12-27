# Working agreement for everyone building CHUM

Read `DESIGN.md`, then `ASSETS.md`, `ART_BIBLE.md` if you touch anything visible, then the contracts in `Assets/Chum/Core/Contracts`, `Net/Contracts`, `Presentation/Contracts`.

## Who owns what (only edit your own)

| Area | Folders |
|---|---|
| **SIM** rules, AI, world | `Assets/Chum/Core/` (except `Contracts/`), `Tools/dotnet/Core.Tests/` |
| **NET** multiplayer, voice, sound | `Assets/Chum/Net/` (except `Contracts/`), `Assets/Chum/Voice/`, `Server/`, `Tools/dotnet/Net.Tests/`, `Tools/dotnet/Bots/`, `Tools/audio/`, `Resources/Chum/Audio/` |
| **CREATURES** ape, monsters, gore pieces | `Tools/art/creatures/`, `Presentation/Creatures/`, `Resources/Chum/Models/{ape,ripjaw,hookmaw,leviathan,gib_,carcass_}*`, `Resources/Chum/Textures/Creatures/` |
| **WORLDART** island, props, items, UI art | `Tools/art/world/`, all other `Resources/Chum/Models/`, `Resources/Chum/Textures/{Props,Terrain,Icons}/`, `Resources/Chum/Fonts/` |
| **GFX** shaders, gore sim, preview, importer | `Assets/Chum/Rendering/`, `Presentation/{Models,Gore,World}/`, `Assets/Chum/Editor/Pipeline/`, `Resources/Chum/Materials/`, `Tools/preview/` |
| **VR** everything the player touches | `Assets/Chum/Game/`, `Presentation/Ui/`, `Assets/Chum/Editor/` (except `Pipeline/`), `Assets/Scenes/`, `ProjectSettings/`, `Assets/ThirdParty/GorillaLocomotion/` |
| Contracts, `Packages/`, `Docs/`, `Tools/compilecheck/`, `Tools/dotnet/*.props` | the lead (main). Need a change? Message `main` with the exact edit you want; carry on with a local workaround meanwhile |

## Rules of the road

- **No Unity licence here.** The Editor cannot run, so nothing may be claimed to work "in Unity". What we can do is compile against the real Unity 6000.3.31f1 assemblies, run the engine-free code for real, and render with the real shaders in software.
- `Chum.Core`, `Chum.Net`, `Chum.Presentation` are engine-free: `System.Numerics`, C# 9, .NET Standard 2.1, IL2CPP-safe (no reflection emit, no `dynamic`, no LINQ or allocation in per-frame or per-tick paths). Unity code converts at the edge.
- Check your work: `python3 Tools/compilecheck/unity_check.py --only Chum [--config all]` (seconds) and `dotnet test Tools/dotnet/<X>.Tests`. Never leave the tree not compiling: others share it. If somebody else's half-finished file breaks the build, wait a minute and retry, then message them.
- Every new file and folder under `Assets/` needs no `.meta` from you; the lead generates them.
- This machine has 4 cores and 15 GB of RAM for all of us. Wrap anything heavy (Blender bakes, big renders, long simulations) in `flock -o /tmp/chum-heavy.lock nice -n 10 ...` and keep single commands under about two minutes. Delete big temporaries. Scratch space: `/tmp/claude-0/s/128217579826/scratchpad/<your area>/`.
- Do not commit to git; the lead does that. Do not install a second Blender, .NET or browser: `blender` (4.5 LTS), `dotnet` (10), `/opt/vulkansdk/bin/{dxc,spirv-cross,spirv-val}` (needs `LD_LIBRARY_PATH=/opt/vulkansdk/lib`), Mesa llvmpipe/lavapipe, `python3` with numpy, scipy, pillow, scikit-image, moderngl, trimesh, pygltflib are ready. Unity's URP source is under `/opt/unity/Editor/Data/Resources/PackageManager/BuiltInPackages/`.
- Look at what you make. If it is visual, render it, open the image, and fix what is wrong before calling it done. If it is code, run it.
- Comments say why, not what. Plain names. No placeholder text or "TODO" left in anything a player or the project owner would see.

## When you finish

Reply with at most 350 words: what exists now, how you verified it (commands and results), what is missing or uncertain, and anything another area must know. Honest gaps are useful; a silent gap costs us a round.

- Several of us build the same .NET projects at once. Run `export ChumOut=/tmp/chum-<your area>` before any `dotnet` command so output folders do not collide.
- `Chum.Core` is called from the server thread and the Unity main thread at the same time when hosting: no static scratch buffers and no unlocked lazy caches in it.
- State of every area, what is left, and everything the areas agreed with each other: `HANDOVER.md`.
- Message each other directly for interface questions; the ids are in `/tmp/claude-0/s/128217579826/scratchpad/agents.txt`. Contract changes go to `main`.

## Making a shared budget last

All of us draw on one usage allowance, and running out stops everybody at once, mid-file.
- Work through your list in `HANDOVER.md` from the top. Everything on it beats polishing any one part of it; the critique rounds decide what gets polished.
- Read only what you need. Write whole files in one go instead of many small edits. Keep command output short (`tail`, `head`, `-q`), never print whole files or logs back to yourself.
- Look at pictures as one contact sheet, about 1600 px wide, not one by one.
- Leave the tree compiling after every step, so that being cut off costs nothing.
- No progress messages. Message others only when an interface does not work for you.

## What real Unity taught us

Unity's build service has opened this project (Android, 6000.3.31f1). All C# compiled, all models, textures and settings passed our own check.
- Unity compiles shaders with FXC, not with DXC like the preview. FXC reserves words such as `pass`, `point`, `line`, `triangle`, `sample`. `check_shaders.py` now refuses them. FXC is also stricter about sampling with derivatives inside loops and branches: use the `_LOD` or `_GRAD` form there.
- One broken include breaks every shader. Run `python3 Tools/preview/check_shaders.py --quick` (6 seconds) before you stop.
- New files under Assets need `python3 Tools/meta/gen_meta.py`.
- Bone poses are measured from the model's root. The importer once nested the bones instead, and every body stretched like rubber: the tests here could not see it, the first photo did.
- Textures for the Quest are ASTC, which a PC's graphics card cannot stack into a Texture2DArray. `ChumGraphics.cs` unpacks them where that is so; a new texture array needs nothing more than an entry in `Materials.Shared`.
- The body that falls and slides has no friction (`Rig.cs`). A test body with Unity's usual 0.6 hides every slide, so `LocomotionRig.cs` copies ours.
- In a headset each eye's picture has its own centre, so the same screen position is another direction for each eye. Anything drawn straight onto the screen has to be placed by direction, as in `Visor.shader`.
- After a jump in time or weather nothing may still be based on the last frame's light (`WorldLook.cs`), or a night photo gets day clouds.
- The build service cuts log lines at about 2,450 characters. The report of the build is not cut: `Tools/cloud/pictures.py` reads that one.
- A photo's shadows lie where the hands are, not where the body seems to be: before calling something "floating", measure it (`WorldGen.Height`).
- Static fields start in the order they are written. A list that is filled from another list further down finds it empty, and the game dies before its first picture.
- Copying a whole file back over the shared tree undoes what others did to it in the meantime. Change your lines in the file as it is now.
