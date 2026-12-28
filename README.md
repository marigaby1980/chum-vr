# CHUM

A survival game for VR headsets, for up to eight players. You are an ape on a tropical island in a very large ocean, and whatever drops into that ocean gets eaten. You walk on your hands, collect wood and stone, lash rafts together, and hunt the things that hunt you.

![A raft at dusk](Docs/photos/raft.jpg)

| | |
|---|---|
| ![The island](Docs/photos/island.jpg) | ![The pack](Docs/photos/pack.jpg) |
| ![Under water](Docs/photos/deep.jpg) | ![The camp at night](Docs/photos/night.jpg) |

These are photos of the game running in Unity, taken by Unity's build service.

## How it plays

- **The water is death, and you get a moment.** Fall in and a clock starts: about six seconds before the first bite, less at night, while you bleed, or far out. Slap both hands down on the surface to leap out. A full pack makes you heavy, and heavy apes do not leap.
- **Hands do everything.** Walk, climb, swim, paddle, knock a stone against a stick to make an axe, pull a coconut off its tree.
- **Overkill.** Nothing here just falls over. How much of it you see is a setting: Overkill, Reduced or Off.
- **Louder together.** You hear people as if they stood there, up to 28 metres away. Shouting near the water brings visitors.
- **All the way back.** When you die, everything you carried floats where you died, and you wake up on the beach.

## The first minutes

A card on your wrist takes you through it: walk on your hands, help yourself to what lies about, open the pack, make an axe, collect what a raft takes, make a hammer, build the raft, bring your friends. After that you are on your own, and the horizon is full of teeth.

## Controls in the headset

| What | How |
|---|---|
| Walk, run, climb | Plant your hands and push off, as in Gorilla Tag. There is no walking stick. |
| Turn | Right stick, in steps or smoothly |
| Pick up, hold | Grip |
| Make a first tool | Wood in one hand, stone in the other, knock them together |
| Open the pack | Reach over a shoulder and squeeze the grip |
| Hang something on your belt, chest or back | Let go of it there |
| Split a stack in your hand, place a building | Trigger |
| Leap out of the water | Slap both hands down on the surface |
| Play together, name, fur, comfort, gore, microphone | Poke the keys on the big board in the camp |

## On a PC

There is a Windows version too, played with keyboard and mouse, and it joins the same games as the headsets: W A S D and the mouse, clicks to grab, X to knock things together, Tab for the pack, C for crafting. Esc shows all the keys, sets how fast the mouse turns you, and quits. Unzip it and start `chum.exe`. Windows may warn that the publisher is unknown (**More info**, then **Run anyway**) and may ask whether the game can use the network (allow it on private networks).

## Getting it onto a Quest

Unity's build service makes the game file (an .apk) out of this repository. No PC is needed for that.

**1. Get the file.** Whoever runs the Unity project can make a share link for a build: it opens without signing in, on a phone or in the headset's own browser, and works for two weeks unless they choose otherwise. Or sign in at [cloud.unity.com](https://cloud.unity.com), open the project, then Build Automation, and download the newest successful build of the configuration for the Quest.

**2. Put it on the headset.** Switch on [developer mode](https://developers.meta.com/vr/documentation/android-apps/enable-developer-mode/) for the headset and sideload the .apk, for example with SideQuest from a PC, a Mac or an Android phone with a USB-C cable. A newer version installs over the older one. The game then sits in the headset's library under "Unknown sources".

**Everybody needs the same version.** Players with different versions cannot meet; the game says so when somebody tries. The version stands at the bottom of the board in the camp.

**Or through Meta, for a bigger group.** Meta lets you upload a game for invited testers only, and later versions then arrive as normal updates. It does not appear in the store.
1. Make a developer organisation and an app page in the [Meta developer dashboard](https://developers.meta.com/vr/resources/publish-create-app/). Meta asks for proof of identity ([details](https://developers.meta.com/vr/resources/publish-organization-verification/)).
2. Upload the .apk to a test channel, for example Alpha ([how](https://developers.meta.com/vr/resources/publish-upload-overview/)).
3. Invite people by e-mail or with a link, yourself included: a channel starts out empty ([how](https://developers.meta.com/vr/resources/publish-release-channels-add-users/)). Testers have to be 18 or older.

## Playing together

Up to eight. One player presses HOST on the board in the camp and reads the six-character code out loud, everybody else presses JOIN and types it. Players on the same Wi-Fi find each other under LAN GAMES without a code.

The host's headset runs the island. **When the host takes the headset off, it goes to sleep and everybody else drops out**, so the one with the fullest battery should host. For a world that is always on there is a server without graphics in `Server/`.

## If you test it

The small line at the bottom of the board is meant for you, for example `72 of 72 fps, slowest 64, 2 jolts · picture 90 % · 48 ms · version 0.9.12`:

| Part | Means |
|---|---|
| 72 of 72 fps | Pictures per second right now, and how many the headset wants |
| slowest 64 | The same in the worst ten seconds since you started |
| 2 jolts | How often the picture visibly stood still |
| picture 90 % | How sharp it is drawn. The game lowers this before it lets the picture stutter |
| 48 ms | How long your actions take to reach the host's headset and come back |

Look at it after a fight on the water, not right after starting.

## Working on it

- Unity 6000.3.31f1, Universal Render Pipeline, OpenXR. Open the folder, let it import, choose **Chum > Set up project**, press Play.
- The build service needs one setting: the pre-export method `Chum.Editor.CloudBuild.PreExport`. It sets the project up, checks it, numbers the build and links it to your Unity project, which room codes need.
- Rules, network and presentation do not depend on Unity: `dotnet test Tools/dotnet/Core.Tests`, `Net.Tests`, `Presentation.Tests` and `Game.Tests` run anywhere.
- Start reading with [Docs/DESIGN.md](Docs/DESIGN.md), then [Docs/CODE.md](Docs/CODE.md), [Docs/ASSETS.md](Docs/ASSETS.md) and [Docs/WORKING.md](Docs/WORKING.md). [Docs/critique](Docs/critique) shows how the look of the game changed from round to round.

## Whose work is in it

Movement is [Gorilla Locomotion](https://github.com/Another-Axiom/GorillaLocomotion) by Another Axiom, published under the MIT licence; our changes are marked `CHUM:` and the originals lie next to them. This game has nothing to do with Another Axiom or Gorilla Tag and uses none of their art. Everything else that somebody else made is listed in [Docs/THIRD_PARTY.md](Docs/THIRD_PARTY.md).
