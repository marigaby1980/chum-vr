using Chum.Core;

namespace Chum.Audio
{
    /// <summary>Turns game events into sound. Hook it to IClientSession.EventPlayed.</summary>
    public static class EventAudio
    {
        /// <summary>localPlayer makes your own bites and gasps sound inside your head instead of across the water.</summary>
        public static void Handle(GameEvent e, WorldState world, byte localPlayer = 0) { }
    }
}
