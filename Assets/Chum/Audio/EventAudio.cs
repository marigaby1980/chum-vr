using Chum.Core;
using UnityEngine;
using EventType = Chum.Core.EventType;

namespace Chum.Audio
{
    /// <summary>
    /// Turns game events into sound. Hook it to IClientSession.EventPlayed. What the rig already sounded when the wearer did it
    /// (going in, pulling at a bush, setting down a building, a refusal) is left out here.
    /// </summary>
    public static class EventAudio
    {
        /// <summary>localPlayer makes your own bites and gasps sound inside your head instead of across the water.</summary>
        public static void Handle(GameEvent e, WorldState world, byte localPlayer = 0)
        {
            var at = U(e.P); bool me = localPlayer != 0 && e.A == localPlayer;
            switch (e.Type)
            {
                case EventType.Splash:
                    if (localPlayer != 0 && e.B == localPlayer && e.A == 0) break;      // the rig played it the moment you went in
                    if (e.F < .45f) SoundBank.Play("splash_small", at, Mathf.Clamp(e.F * 2.4f, .25f, 1), 1.15f - e.F * .4f);
                    else SoundBank.Play("splash_big", at, Mathf.Clamp(.45f + e.F * .5f, 0, 1), Mathf.Clamp(1.12f - e.F * .12f, .55f, 1.1f));
                    break;
                case EventType.HuntPhaseChanged:
                    if (!me) break;
                    if (e.B == (int)HuntPhase.Splash) SoundBank.PlayHere("hunt_drum", .9f);
                    else if (e.B == (int)HuntPhase.Swarm) SoundBank.PlayHere("hunt_drum", 1, .8f);
                    break;

                // Players
                case EventType.PlayerBitten:
                {
                    var limbs = (LimbFlags)e.C; float size = Kind(world, e.B) == MonsterKind.Ripjaw ? 1 : .8f;
                    if (size == 1) Gore("ripjaw_snap", at, me, .7f);
                    Gore("bite_crunch", at, me, Mathf.Clamp(.55f + e.F * .012f, .6f, 1), size);
                    if (limbs != 0) { Gore("flesh_tear", at, me, 1, size); Gore("bone_snap", at, me, .8f); Gore("blood_spray", at, me, .8f); }
                    break;
                }
                case EventType.PlayerGrabbed: Gore("bite_crunch", Head(world, e.A, at), me, 1, .75f); SoundBank.Play("hookmaw_groan", Monster(world, e.B, at), .8f); break;
                case EventType.PlayerReleased: Gore("flesh_tear", Head(world, e.A, at), me, .6f); break;
                case EventType.PlayerDied: Death(e.Cause, at, me, (e.C & GameEvent.Fed) != 0); break;
                case EventType.CorpseBitten:
                {
                    Gore("bite_crunch", at, me, me ? 1 : .8f, .9f + .2f * (e.Seed & 15) / 15f);
                    if (e.C != 0) { Gore("flesh_tear", at, me, 1, .9f); Gore("bone_snap", at, me, .9f); if (((LimbFlags)e.C & LimbFlags.Torn) != 0) Gore("gib_splat", at, me); }
                    break;
                }
                case EventType.CorpseHeld: Gore("bite_crunch", at, me, 1, .8f); Gore("flesh_strain", at, me); break;      // three hauls, on the beat of Remains.Strain
                case EventType.CorpseHalved:
                {
                    Gore("flesh_tear", at, me, 1, .7f); Gore("flesh_tear", at, me, .9f, 1.15f); Gore("bone_snap", at, me, 1, .75f); Gore("gib_splat", at, me); Gore("blood_spray", at, me);
                    break;
                }
                case EventType.Swallowed:
                {
                    var throat = Monster(world, e.B, Head(world, e.A, at));
                    Gore("bite_crunch", throat, me, 1, .65f); Gore("drink", throat, me, 1, .42f); Gore("bone_snap", throat, me, .7f, .8f); break;    // a drink slowed down is exactly a gulp
                }
                case EventType.PlayerRespawned: Gore("respawn_gasp", at, me, me ? 1 : .7f); break;
                case EventType.LimbRegrown: { var h = Head(world, e.A, at); Gore("flesh_tear", h, me, .45f, 1.4f); Gore("bone_snap", h, me, .5f, 1.35f); break; }
                case EventType.ItemUsed: Used((ItemId)e.B, Head(world, e.A, at), me); break;

                // Monsters
                case EventType.MonsterHit: { var w = OnMonster(world, e.A, e.P); SoundBank.Play(e.F >= 45 ? "harpoon_hit" : "spear_hit", w, Mathf.Clamp(.5f + e.F * .012f, .5f, 1)); if (e.F > 15) SoundBank.Play("blood_spray", w, .6f); break; }
                case EventType.MonsterPartLost: { var w = OnMonster(world, e.A, e.P); SoundBank.Play("flesh_tear", w, 1, .9f); SoundBank.Play("bone_snap", w, 1, .8f); SoundBank.Play("gib_splat", w, .8f); break; }
                case EventType.MonsterDied:
                {
                    var k = Kind(world, e.A); SoundBank.Play(k == MonsterKind.Leviathan ? "leviathan_death" : k == MonsterKind.Hookmaw ? "hookmaw_death" : "ripjaw_death", at);
                    if (e.F > .2f) { SoundBank.Play("gib_splat", at, .6f + .4f * e.F); SoundBank.Play("blood_spray", at, .8f); }
                    break;
                }
                case EventType.MonsterRoar:
                {
                    var k = Kind(world, e.A); bool loud = e.F >= .6f; float v = Mathf.Clamp(.4f + .6f * e.F, .3f, 1);
                    SoundBank.Play(k == MonsterKind.Leviathan ? loud ? "leviathan_roar" : "leviathan_call" : k == MonsterKind.Hookmaw ? loud ? "hookmaw_roar" : "hookmaw_groan" : "ripjaw_hiss", Monster(world, e.A, at), k == MonsterKind.Leviathan ? 1 : v);
                    break;
                }
                case EventType.MonsterBreach: SoundBank.Play("breach_out", at, 1, Kind(world, e.A) == MonsterKind.Ripjaw ? 1.05f : .7f); break;
                case EventType.MonsterBurst: SoundBank.Play("explosion_underwater", at, .8f, 1.2f); SoundBank.Play("gib_splat", at); SoundBank.Play("gib_splat", at, .9f, .8f); SoundBank.Play("flesh_tear", at, 1, .8f); SoundBank.Play("bone_snap", at); break;
                case EventType.ButcherCut: { var w = OnMonster(world, e.A, e.P); SoundBank.Play("knife_cut", w); SoundBank.Play(e.C >= 4 ? "bone_snap" : "flesh_tear", w, .55f); break; }

                // The island
                case EventType.NodeHit: if (e.B != localPlayer || NodeSound(e.A) != "pull_fiber") SoundBank.Play(NodeSound(e.A), at, Mathf.Clamp(.6f + e.F * .02f, .6f, 1)); break;
                case EventType.NodeDepleted:
                    if (e.A < 0 || e.A >= WorldGen.Nodes.Count) break;
                    var node = WorldGen.Nodes[e.A]; string gone = NodeSound(e.A); at = U(node.Position);
                    if (node.Kind == NodeKind.PalmTree || node.Kind == NodeKind.YoungPalm) SoundBank.Play("tree_fall", at, 1, node.Kind == NodeKind.YoungPalm ? 1.3f : 1);
                    else { SoundBank.Play(gone, at, 1, .8f); if (gone == "mine_rock") SoundBank.Play("smash_craft", at, .8f, .8f); }
                    break;

                // Rafts and buildings
                case EventType.CellHit: SoundBank.Play(CellAt(world, e.A, e.B) == CellKind.IronHull ? "metal_hit" : "wood_break", at, Mathf.Clamp(.85f - e.F * .4f, .4f, .85f)); if (e.C != 0) SoundBank.Play("ripjaw_snap", at, .7f, .8f); break;
                case EventType.CellDestroyed: SoundBank.Play("wood_break", at, 1, .9f); SoundBank.Play("splash_small", at, .7f); break;
                case EventType.CellPlaced:
                    if (world.Rafts.TryGetValue(e.A, out var raft)) at = U(raft.ToWorld(GameEvent.UnpackCell(e.B).LocalCentre));
                    SoundBank.Play("hammer_place", at); if (e.C == (int)CellKind.IronHull) SoundBank.Play("metal_hit", at, .5f); break;
                case EventType.StructurePlaced: if (e.B != localPlayer) SoundBank.Play("hammer_place", world.Structures.TryGetValue(e.A, out var built) ? U(world.WorldPosition(built)) : at); break;
                case EventType.StructureDestroyed: SoundBank.Play("wood_break", at); if (e.B == (int)StructureKind.Forge || e.B == (int)StructureKind.SpikeRam || e.B == (int)StructureKind.Ballista) SoundBank.Play("metal_hit", at, .5f, .8f); break;
                case EventType.RaftSplit: { if (world.Rafts.TryGetValue(e.A, out var r)) at = U(r.Position); SoundBank.Play("wood_break", at, 1, .7f); SoundBank.Play("rope_snap", at, .9f); break; }
                case EventType.Explosion: SoundBank.Play(e.C == 1 ? "explosion_underwater" : "explosion", at, 1, Mathf.Clamp(1.25f - e.F * .04f, .75f, 1.2f)); if (e.C == 1) SoundBank.Play("splash_big", new Vector3(at.x, 0, at.z), 1, .7f); break;
                case EventType.ItemEmbedded: if (e.B == (int)AnchorKind.Raft) SoundBank.Play("hammer_place", at, .6f, 1.2f); else if (e.B == (int)AnchorKind.World) SoundBank.Play("hand_slap_sand", at, 1, .85f); break;    // flesh is MonsterHit's business
                case EventType.TetherSnapped: SoundBank.Play("rope_snap", at); break;

                // Your own news
                case EventType.PickedUp: SoundBank.PlayHere("pickup", .9f); break;
                case EventType.CraftFinished: SoundBank.PlayHere("craft_done"); break;
                case EventType.RecipeLearned: SoundBank.PlayHere("learn_recipe"); break;
                case EventType.BeaconLit: SoundBank.PlayHere("beacon_lit"); break;
                case EventType.ServerNotice: SoundBank.PlayHere("ui_poke", .6f); break;
            }
        }

        static void Death(DeathCause cause, Vector3 at, bool me, bool whole)
        {
            switch (cause)
            {
                case DeathCause.FellOffTheMap: case DeathCause.GaveUp: break;
                case DeathCause.Drowned: case DeathCause.Starved: case DeathCause.Thirst: case DeathCause.BledOut: Gore("gurgle_death", at, me, .8f); break;
                default:
                    if (!whole) Gore("gib_splat", at, me);   // a body still in one piece comes apart later, bite by bite
                    Gore("flesh_tear", at, me, 1, .85f); Gore("bone_snap", at, me); Gore("blood_spray", at, me);
                    if (cause != DeathCause.Explosion && cause != DeathCause.Leviathan) Gore("gurgle_death", at, me, .9f); break;
            }
        }

        static void Used(ItemId item, Vector3 at, bool me)
        {
            switch (item)
            {
                case ItemId.Coconut: Gore("drink", at, me); break;
                case ItemId.SeaGrapes: case ItemId.RawMeat: case ItemId.CookedMeat: Gore("eat", at, me); break;
                case ItemId.RegrowthStew: Gore("drink", at, me); Gore("eat", at, me, .6f, .8f); break;
                case ItemId.Bandage: Gore("bandage", at, me); break;
                case ItemId.ConchShell: SoundBank.Play("conch_blow", at); break;
                case ItemId.ChumBucket: SoundBank.Play("gib_splat", at, .9f); SoundBank.Play("blood_spray", at, .7f, .8f); break;
            }
        }

        /// <summary>What happens to you is heard through your own bones.</summary>
        static void Gore(string name, Vector3 at, bool me, float volume = 1, float pitch = 1) { if (me) SoundBank.PlayHere(name, volume, pitch); else SoundBank.Play(name, at, volume, pitch); }

        static string NodeSound(int node)
        {
            switch (node >= 0 && node < WorldGen.Nodes.Count ? WorldGen.Nodes[node].Kind : NodeKind.None)
            {
                case NodeKind.FiberBush: case NodeKind.GrapeBush: return "pull_fiber";
                case NodeKind.Boulder: case NodeKind.StonePile: case NodeKind.ObsidianVein: return "mine_rock";
                case NodeKind.ScrapHeap: return "metal_hit";
                case NodeKind.BonePile: return "bone_snap";
                default: return "chop_wood";
            }
        }

        static CellKind CellAt(WorldState w, int raft, int cell) => w.Rafts.TryGetValue(raft, out var r) && r.Cells.TryGetValue(GameEvent.UnpackCell(cell), out var c) ? c.Kind : CellKind.LogFloat;
        static MonsterKind Kind(WorldState w, int id) => w.Monsters.TryGetValue(id, out var m) ? m.Kind : MonsterKind.Ripjaw;
        static Vector3 Monster(WorldState w, int id, Vector3 otherwise) => w.Monsters.TryGetValue(id, out var m) ? U(m.Position) : otherwise;
        static Vector3 OnMonster(WorldState w, int id, System.Numerics.Vector3 p) => w.Monsters.TryGetValue(id, out var m) ? U(m.Position + System.Numerics.Vector3.Transform(p * m.Scale, m.Rotation)) : U(p);
        static Vector3 Head(WorldState w, int id, Vector3 otherwise) => w.Players.TryGetValue((byte)id, out var p) ? U(p.Pose.Head) : otherwise;
        static Vector3 U(System.Numerics.Vector3 v) => new Vector3(v.X, v.Y, v.Z);
    }
}
