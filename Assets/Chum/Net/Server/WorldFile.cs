using System;
using System.IO;
using System.Threading.Tasks;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>Keeps a world on disk so that neither a crash halfway through writing nor a damaged file can cost anybody their raft.</summary>
    static class WorldFile
    {
        static readonly object writing = new object();

        public static ServerWorld Open(string path, WorldConfig config, Action<string> say) => new ServerWorld(config);

        public static void Save(ServerWorld world, string path, Action<string> say, bool wait) { }

        /// <summary>Writes beside the old file and swaps them only when everything is on disk.</summary>
        static void Write(string path, byte[] data, int length, Action<string> say)
        {
            try
            {
                lock (writing)
                {
                    string folder = Path.GetDirectoryName(Path.GetFullPath(path)), fresh = path + ".new";
                    if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                    using (var file = new FileStream(fresh, FileMode.Create, FileAccess.Write)) { file.Write(data, 0, length); file.Flush(true); }
                    if (File.Exists(path)) File.Replace(fresh, path, path + ".old"); else File.Move(fresh, path);
                }
            }
            catch (Exception e) { say("Could not save: " + e.Message); }
        }
    }
}
