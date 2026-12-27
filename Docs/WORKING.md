# Working on CHUM

## Checks

None of these needs Unity or a headset.

| What | How | Takes |
|---|---|---|
| Rules, network, pictures, game loop | `dotnet test Tools/dotnet/Core.Tests`, `Net.Tests`, `Presentation.Tests`, `Game.Tests` | up to a minute and a half each |
| Does Unity's compiler accept it? | `python3 Tools/compilecheck/unity_check.py --only Chum --config all` | seconds |
| Shaders | `python3 Tools/preview/check_shaders.py --quick` | seconds |
| Eight players over a bad line | `dotnet run --project Tools/dotnet/Bots -c Release -- --seconds 45 --bots 8 --loss 3 --delay 40 --jitter 20` | a minute |
| How much of a frame our own code takes | `dotnet run --project Tools/dotnet/Perf -c Release -- --seconds 25` | half a minute |
| What a pixel costs, by material | `python3 Tools/preview/shader_cost.py` | seconds |
| A look at it | `python3 Tools/preview/render.py --shot raft_dusk --out /tmp/a` (`--tier quest` for the headset's version, `all` for all ten) | ten seconds a picture |
| Metas for new files | `python3 Tools/meta/gen_meta.py` | seconds |

Two builds at once need separate output folders: `export ChumOut=/tmp/chum-something`.

The ten pictures the look is judged by: `beach_day` camp beach in the morning, session board on the mast, palms, lagoon, two other apes. `raft_dusk` a proper raft under sail at sunset with a crew and a lantern. `hunted` at the surface, fins closing in, the raft edge just out of reach and a friend holding out a hand. `underwater` below the surface looking down: Ripjaws rising, light shafts, a Hookmaw's lure in the dark. `gore_death` an ape coming apart in the middle of the pack. `hunt` a harpooned Hookmaw breaching beside the raft, rope taut, ballista manned. `butcher` carcass alongside, knife in hand, deck covered. `pack_open` first person, pack board open with 3D items in the slots. `crafting` first person at the workbench, craft board open. `storm_night` the Leviathan rising over a small lantern-lit raft in rain and lightning.

## Rules

- `Core`, `Net` and `Presentation` stay free of Unity: `System.Numerics`, C# 9, .NET Standard 2.1, nothing that IL2CPP cannot do, and no allocation in what runs every frame or tick.
- When somebody hosts, the server's thread and Unity's main thread are in `Core` at the same time: no shared scratch memory there and no caches without a lock.
- Look at what you make. A picture that nobody opened proves nothing.
- Comments say why, not what.
- A change to a shader that should not be seen: render before and after at the same moment and compare the numbers of the pictures, not the impression.

## Building in the cloud

Unity Build Automation builds the game file from this repository. The configuration needs the pre-export method `Chum.Editor.CloudBuild.PreExport`, which sets the project up, checks it, numbers the build and links it to the Unity project given by the environment variable `CHUM_UNITY_PROJECT` (room codes need that). With Play Mode tests switched on it also takes photos of the running game and prints them into the log; `Tools/cloud/pictures.py` gets them out.

## What real Unity taught us

- Unity compiles shaders with FXC, not with DXC like the preview. FXC reserves words such as `pass`, `point`, `line`, `triangle`, `sample`; `check_shaders.py` refuses them. It is also stricter about sampling with derivatives inside loops and branches: use the `_LOD` or `_GRAD` form there. One broken include breaks every shader.
- Bone poses are measured from the model's root. The importer once nested the bones instead, and every body stretched like rubber: the tests could not see it, the first photo did.
- A model whose material nobody knows is drawn without one. `Materials.Everything` has to name them all.
- Textures for the Quest are ASTC, which a PC's graphics card cannot stack into a Texture2DArray. `ChumGraphics.cs` unpacks them where that is so; a new texture array needs nothing more than an entry in `Materials.Shared`.
- The body that falls and slides has no friction (`Rig.cs`). A test body with Unity's usual 0.6 hides every slide, so `LocomotionRig.cs` copies ours.
- In a headset each eye's picture has its own centre, so the same screen position is another direction for each eye. Anything drawn straight onto the screen has to be placed by direction, as in `Visor.shader`.
- Nothing solid may be thrown close to the eyes: what is a detail on a monitor fills a headset (`GoreSim.cs` keeps it away).
- After a jump in time or weather nothing may still be based on the last frame's light (`WorldLook.cs`), or a night photo gets day clouds.
- The build service cuts log lines at about 2,450 characters, and it writes its own notes about the build only after the pre-export method has run.
- A photo's shadows lie where the hands are, not where the body seems to be: before calling something "floating", measure it (`WorldGen.Height`).
- Static fields start in the order they are written. A list that is filled from another list further down finds it empty, and the game dies before its first picture.
- A test that waits for another core has to wait for the work, not for a number of tries: on a busy machine the tries are used up first.
