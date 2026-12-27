# Third-party material

Everything in the game that somebody else made, with its licence and where it came from.

## World textures

`Tools/art/world/textures.py` uses these scans as raw material for relief and pattern. Colour, simplification and most of the visible shapes are our own; no scan ships as it was downloaded.
Layers not listed (wood_endgrain, rope, obsidian, cloth, leaf, flesh, coconut_husk) are generated from scratch. `Tools/art/world/fetch_sources.py` downloads the originals.

| Source | Licence | Page | Goes into |
|---|---|---|---|
| ambientCG Wood062 | CC0 1.0 | https://ambientcg.com/view?id=Wood062 | L01 driftwood |
| ambientCG Wood050 | CC0 1.0 | https://ambientcg.com/view?id=Wood050 | L03 plank |
| ambientCG Rock058 | CC0 1.0 | https://ambientcg.com/view?id=Rock058 | L05 rock |
| ambientCG Rock062 | CC0 1.0 | https://ambientcg.com/view?id=Rock062 | L06 rock_mossy |
| ambientCG Rock022 | CC0 1.0 | https://ambientcg.com/view?id=Rock022 | terrain cliff |
| ambientCG Metal056C | CC0 1.0 | https://ambientcg.com/view?id=Metal056C | L08 rusted_metal |
| ambientCG Metal064 | CC0 1.0 | https://ambientcg.com/view?id=Metal064 | L08 rusted_metal |
| ambientCG Metal021 | CC0 1.0 | https://ambientcg.com/view?id=Metal021 | L09 forged_iron |
| ambientCG Leather014 | CC0 1.0 | https://ambientcg.com/view?id=Leather014 | L11 hide |
| ambientCG Ground060 | CC0 1.0 | https://ambientcg.com/view?id=Ground060 | L10 bone |
| ambientCG Ground093C | CC0 1.0 | https://ambientcg.com/view?id=Ground093C | terrain sand |
| ambientCG Ground055S | CC0 1.0 | https://ambientcg.com/view?id=Ground055S | terrain sand, wet_sand |
| ambientCG Ground068 | CC0 1.0 | https://ambientcg.com/view?id=Ground068 | terrain jungle_soil |
| ambientCG Grass007 | CC0 1.0 | https://ambientcg.com/view?id=Grass007 | terrain grass |
| Poly Haven palm_tree_bark | CC0 1.0 | https://polyhaven.com/a/palm_tree_bark | L00 palm_bark |
| Poly Haven rock_boulder_cracked | CC0 1.0 | https://polyhaven.com/a/rock_boulder_cracked | L08 rusted_metal |
| Poly Haven brown_mud_leaves_01 | CC0 1.0 | https://polyhaven.com/a/brown_mud_leaves_01 | terrain jungle_soil |
| Poly Haven marble_cliff_03 | CC0 1.0 | https://polyhaven.com/a/marble_cliff_03 | terrain cliff |
| Poly Haven coral_mud_01 | CC0 1.0 | https://polyhaven.com/a/coral_mud_01 | terrain reef |
| Poly Haven coral_fort_wall_01 | CC0 1.0 | https://polyhaven.com/a/coral_fort_wall_01 | terrain reef |

## Fonts

| File | Font | Licence | Page |
|---|---|---|---|
| `Fonts/Title.ttf` | Rubik Wet Paint Regular, (c) 2020 The Rubik Filtered Project Authors | SIL OFL 1.1, text in `Fonts/OFL-RubikWetPaint.txt` | https://fonts.google.com/specimen/Rubik+Wet+Paint |
| `Fonts/Bold.ttf` | Rubik Bold, (c) 2015 The Rubik Project Authors | SIL OFL 1.1, text in `Fonts/OFL-Rubik.txt` | https://fonts.google.com/specimen/Rubik |
| `Fonts/Body.ttf` | Rubik Medium, (c) 2015 The Rubik Project Authors | SIL OFL 1.1, text in `Fonts/OFL-Rubik.txt` | https://fonts.google.com/specimen/Rubik |

## Test data

| File | What it is | Licence |
|---|---|---|
| `Tools/dotnet/Net.Tests/Data/speech.wav` | Computer voice (Flite, voice "slt") reading a line written for this project; used by the voice tests only, not in the game | Flite is under a BSD-style licence |

## Code

| What | Used for | Licence | Origin |
|---|---|---|---|
| Gorilla Locomotion, (c) Another Axiom | Walking, climbing and jumping with the hands. Changed; every change is marked `CHUM:`, the originals are in `Original~/` | MIT, text in `Assets/ThirdParty/GorillaLocomotion/LICENSE.txt` | https://github.com/Another-Axiom/GorillaLocomotion |
| LiteNetLib, (c) Ruslan Pyrch | Games on the local network and on a server of your own | MIT, text in `Assets/ThirdParty/LiteNetLib/LICENSE.txt` | https://github.com/RevenantX/LiteNetLib |
| Concentus, a C# port of Opus | Packing voices | BSD-style, text and names in `Assets/ThirdParty/Concentus/LICENSE.txt` | https://github.com/lostromb/concentus |
| Unity packages | Rendering, headsets, input, online rooms | Unity Companion License and the Unity Terms of Service | `Packages/manifest.json` |
