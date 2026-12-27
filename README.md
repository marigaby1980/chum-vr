# CHUM

A survival game for VR headsets, for up to eight players. You are an ape on a tropical island in a very large ocean, and whatever drops into that ocean gets eaten. You walk on your hands, collect wood and stone, lash rafts together, and hunt the things that hunt you.

![A raft at dusk](Docs/photos/raft.jpg)

| | |
|---|---|
| ![The island](Docs/photos/island.jpg) | ![The pack](Docs/photos/pack.jpg) |

These are photos of the game running in Unity, taken by Unity's build service.

## How it plays

- **The water is death, and you get a moment.** Fall in and a clock starts: about six seconds before the first bite, less at night, while you bleed, or far out. Slap both hands down on the surface to leap out. A full pack makes you heavy, and heavy apes do not leap.
- **Hands do everything.** Walk, climb, swim, paddle, knock a stone against a stick to make an axe, pull a coconut off its tree.
- **Overkill.** Nothing here just falls over. How much of it you see is a setting: Overkill, Reduced or Off.
- **Louder together.** You hear people as if they stood there, up to 28 metres away. Shouting near the water brings visitors.
- **All the way back.** When you die, everything you carried floats where you died, and you wake up on the beach.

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

On a PC the game also runs without a headset: W A S D and the mouse, clicks to grab, X to knock things together, Tab for the pack, C for crafting.

## Getting it onto a Quest without a PC

Unity's build service makes the game file (an .apk) out of this repository. The file then has to get onto the headset, and there are two ways that need only a phone.

**1. Get the game file.** Sign in at [cloud.unity.com](https://cloud.unity.com), open the project, then Build Automation. Pick the newest successful build of the configuration for the Quest and download the .apk to your phone.

**2a. Through Meta, for you and your friends.** Meta lets you upload a game for invited testers only; it does not appear in the store.
1. Make a developer organisation and an app page in the [Meta developer dashboard](https://developers.meta.com/vr/resources/publish-create-app/). Meta asks for proof of identity: one admin shows a government ID, or a company verifies itself ([details](https://developers.meta.com/vr/resources/publish-organization-verification/)).
2. Upload the .apk to a test channel, for example Alpha ([how](https://developers.meta.com/vr/resources/publish-upload-overview/)). Meta does not say whether every phone browser can do this; if yours cannot, ask for the desktop version of the page.
3. Invite people by e-mail or with a link, yourself included: a channel starts out empty ([how](https://developers.meta.com/vr/resources/publish-release-channels-add-users/)). Testers have to be 18 or older.
4. Everyone accepts the invitation and installs the game from their phone or in the headset. Later versions arrive as normal updates.

**2b. By cable from an Android phone.** Switch on [developer mode](https://developers.meta.com/vr/documentation/android-apps/enable-developer-mode/) for the headset (this also needs a verified developer account), connect the phone with a USB-C cable and install the .apk with an app such as SideQuest. This works for one headset at a time and does not update itself.

## Playing together

One player presses HOST on the board and reads the six-character code out loud, everybody else presses JOIN and types it. The host's headset runs the island, so the island is there while the host is. Players on the same Wi-Fi find each other under LAN GAMES without a code. For a world that is always on there is a server without graphics in `Server/`.

## Working on it

- Unity 6000.3.31f1, Universal Render Pipeline, OpenXR. Open the folder, let it import, choose **Chum > Set up project**, press Play.
- The build service needs one setting: the pre-export method `Chum.Editor.CloudBuild.PreExport`. It sets the project up, checks it, numbers the build and links it to your Unity project, which room codes need.
- Rules, network and presentation do not depend on Unity: `dotnet test Tools/dotnet/Core.Tests`, `Net.Tests`, `Presentation.Tests` and `Game.Tests` run anywhere.
- Start reading with [Docs/DESIGN.md](Docs/DESIGN.md), then [Docs/ASSETS.md](Docs/ASSETS.md) and [Docs/WORKING.md](Docs/WORKING.md). [Docs/critique](Docs/critique) shows how the look of the game changed from round to round.

## Whose work is in it

Movement is [Gorilla Locomotion](https://github.com/Another-Axiom/GorillaLocomotion) by Another Axiom, published under the MIT licence; our changes are marked `CHUM:` and the originals lie next to them. This game has nothing to do with Another Axiom or Gorilla Tag and uses none of their art. Everything else that somebody else made is listed in [Docs/THIRD_PARTY.md](Docs/THIRD_PARTY.md).
