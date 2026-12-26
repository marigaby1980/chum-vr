using System.IO;

namespace Chum.Core
{
    // Stand-in until saving is written.
    public sealed partial class ServerWorld
    {
        /// <summary>Writes the whole world, including players who left.</summary>
        public void Save(Stream into) { }

        /// <summary>Reads a saved world. Throws InvalidDataException when the file is damaged or from another version.</summary>
        public static ServerWorld Load(Stream from, WorldConfig config) => new ServerWorld(config);
    }
}
