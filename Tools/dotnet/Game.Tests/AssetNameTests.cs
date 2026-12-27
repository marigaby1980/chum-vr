using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Chum.Presentation;
using Xunit;

namespace Chum.Tests
{
    /// <summary>The names in the code against the files on disk: what Unity's own test will ask, without Unity.</summary>
    public sealed class AssetNameTests
    {
        static readonly string root = Root(), chum = Path.Combine(root, "Assets/Chum/Resources/Chum");
        static string Root([CallerFilePath] string me = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(me), "../../.."));
        static bool Model(string n) => File.Exists(Path.Combine(chum, "Models", n + ".glb"));
        static bool Sound(string n) => new[] { n + ".ogg", n + ".wav", n + "_1.ogg", n + "_1.wav" }.Any(f => File.Exists(Path.Combine(chum, "Audio", f)));
        static void Nothing(IEnumerable<string> missing) => Assert.Equal("", string.Join(" ", missing));

        [Fact] public void Models_exist() => Nothing(AssetNames.Models().Where(n => !Model(n)));
        [Fact] public void Sounds_exist() => Nothing(AssetNames.Sounds(root).Where(n => !Sound(n)));
        [Fact] public void Everything_else_exists() { var atlas = new UiFontAtlas(File.ReadAllBytes(Path.Combine(chum, "Textures/Ui/ui_metrics.bytes"))); Nothing(AssetNames.Any(root).Where(n => !Sound(n) && !Model(n) && !atlas.TryIcon(n, out _))); }
    }
}
