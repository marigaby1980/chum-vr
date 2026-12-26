using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Chum.Core;

namespace Chum.Net
{
    /// <summary>Keeps a world on disk so that neither a crash halfway through writing nor a damaged file can cost anybody their raft.</summary>
    static class WorldFile
    {
        static readonly object writing = new object();
        static readonly Dictionary<string, long> written = new Dictionary<string, long>();
        static long order;

        /// <summary>The world saved at path, or the one before it if that is damaged, or a new one. Never throws because of a file.</summary>
        public static ServerWorld Open(string path, WorldConfig config, Action<string> say)
        {
            if (path == null) return new ServerWorld(config);
            foreach (string file in new[] { path, path + ".old" })
            {
                if (!File.Exists(file)) continue;
                try
                {
                    using var from = new MemoryStream(File.ReadAllBytes(file));
                    var world = ServerWorld.Load(from, config);
                    say(file == path ? $"The island of {Path.GetFileNameWithoutExtension(path)} is back" : "Went back to the save before that");
                    return world;
                }
                catch (Exception e) when (e is InvalidDataException || e is IOException || e is UnauthorizedAccessException)
                {
                    say($"{Path.GetFileName(file)} cannot be read: {e.Message}");
                    // Kept for a rescue attempt; writing the new world over it would be the end of it.
                    if (file == path) try { File.Copy(path, path + ".damaged", true); } catch (Exception) { }
                }
            }
            say("A new island");
            return new ServerWorld(config);
        }

        /// <summary>Takes the picture at once, on the calling thread; with wait false the slow part, the disk, happens in the background.</summary>
        public static void Save(ServerWorld world, string path, Action<string> say, bool wait)
        {
            var into = new MemoryStream(64 * 1024);
            try { world.Save(into); }
            catch (Exception e) { say("Could not save: " + e.Message); return; }
            long turn = Interlocked.Increment(ref order);
            byte[] data = into.GetBuffer(); int length = (int)into.Length;
            if (wait) Write(path, data, length, turn, say); else Task.Run(() => Write(path, data, length, turn, say));
        }

        /// <summary>Writes beside the old file and swaps them only when everything is on disk.</summary>
        static void Write(string path, byte[] data, int length, long turn, Action<string> say)
        {
            try
            {
                lock (writing)
                {
                    if (written.TryGetValue(path, out long last) && last > turn) return; // a newer save got here first
                    string folder = Path.GetDirectoryName(Path.GetFullPath(path)), fresh = path + ".new";
                    if (!string.IsNullOrEmpty(folder)) Directory.CreateDirectory(folder);
                    using (var file = new FileStream(fresh, FileMode.Create, FileAccess.Write)) { file.Write(data, 0, length); file.Flush(true); }
                    if (File.Exists(path)) File.Replace(fresh, path, path + ".old"); else File.Move(fresh, path);
                    written[path] = turn;
                }
            }
            catch (Exception e) { say("Could not save: " + e.Message); }
        }
    }
}
