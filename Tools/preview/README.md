# Tools/preview: seeing the game without Unity

There is no Unity licence on the build machine, so this draws the game's own frame in software. Nothing is painted over:
the shaders are the `.shader` files from `Assets/Chum/Rendering/Shaders`, the models, animators, boards, gore, waves and light
come from `Chum.Core` and `Chum.Presentation`, and URP's own include files are used unchanged.

    python3 render.py --shot all --out <folder> --size 1600x1000 --samples 4 --sheet
    python3 render.py --shot beach_day --out <folder> --tier quest
    python3 render.py --shot butcher --out <folder> --vary "stage=1" "stage=3 wound=0.2" --sheet
    python3 check_shaders.py            every variant of every shader; --quick for one per tier

1. `ShotDump/` (.NET) sets up a `WorldState`, runs the last seconds before the picture and writes `scene.json` plus buffers.
   The shots are in `Shots.cs`; every number read with `Get("name", ...)` can be changed with `--set` or `--vary`.
2. `chumgl/compile.py` compiles the HLSL with DXC to SPIR-V and turns that into GLSL.
3. `chumgl/frame.py` does what URP does in a frame: shadow cascades, opaque and depth copies, transparents, bloom, tone curve.

What it does not show: Unity's own import, build and frame timing, compression of textures, and the lens distortion of a headset.
`Assets/Chum/Rendering/WorldView.cs` is the Unity counterpart of `ShotDump/Stage.cs`; change both together.
