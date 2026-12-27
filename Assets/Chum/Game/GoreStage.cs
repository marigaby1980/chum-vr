using Chum.Core;
using Chum.Presentation;
using Chum.Rendering;
using UnityEngine;

namespace Chum.Game
{
    /// <summary>Hooks the gore simulation to the session, the picture and the player's gore setting.</summary>
    public sealed class GoreStage
    {
        readonly GoreView view;
        public GoreStage(Transform parent) { view = GoreView.Create(parent); }
        public void Forget() { }
        public void Handle(in GameEvent e, WorldState world) { }
        public void Step(WorldState world, double now, float dt, GoreLevel level, WorldView water) { if (view.gameObject.activeSelf != (level != GoreLevel.Off)) view.gameObject.SetActive(level != GoreLevel.Off); }
    }
}
