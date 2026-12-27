using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Chum.Editor.Pipeline
{
    /// <summary>
    /// Tools/meta/gen_meta.py writes the import settings of every picture it knows. This gives a picture that arrives without them the same
    /// ones, and checks what a .meta file cannot promise: layers of one texture array must agree in size, or the array cannot be put together.
    /// </summary>
    public sealed class TextureRules : AssetPostprocessor
    {
        const string Root = "Assets/Chum/Resources/Chum/"; const int LayerSize = 1024;
        public override uint GetVersion() => 1;
        bool Ours => assetPath.StartsWith(Root, StringComparison.Ordinal);
        bool Layer => assetPath.Contains("/Textures/Props/") || assetPath.Contains("/Textures/Terrain/");

        void OnPreprocessTexture()
        {
            if (!Ours || !assetImporter.importSettingsMissing) return;
            var t = (TextureImporter)assetImporter; string name = Path.GetFileNameWithoutExtension(assetPath); int size = Layer ? LayerSize : 2048;
            bool normal = name.EndsWith("_N", StringComparison.Ordinal), mask = name.EndsWith("_M", StringComparison.Ordinal), ui = assetPath.Contains("/Textures/Ui/"), icon = assetPath.Contains("/Textures/Icons/"), creature = assetPath.Contains("/Textures/Creatures/");
            var s = new TextureImporterSettings(); t.ReadTextureSettings(s); s.textureType = ui ? TextureImporterType.SingleChannel : TextureImporterType.Default; if (ui) s.singleChannelComponent = TextureImporterSingleChannelComponent.Red;
            // Normal maps stay plain linear pictures: the shaders unpack them themselves, and Unity's own kind would swap the channels on some platforms.
            s.sRGBTexture = !(normal || mask || ui || assetPath.Contains("/Materials/Fx/")); s.mipmapEnabled = true; s.readable = false; s.filterMode = FilterMode.Trilinear; s.aniso = ui || icon ? 1 : 8; s.wrapMode = ui || icon || creature ? TextureWrapMode.Clamp : TextureWrapMode.Repeat; s.alphaIsTransparency = icon;
            t.SetTextureSettings(s); t.maxTextureSize = size; t.textureCompression = ui ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ; if (ui) return;
            // Four noises that have nothing to do with each other: no block format can hold that, and blood on the glass, which blows it up, shows every block.
            if (assetPath.EndsWith("/Fx/noise.png", StringComparison.Ordinal)) { t.textureCompression = TextureImporterCompression.Uncompressed; On(t, "Standalone", TextureImporterFormat.RGBA32, size); On(t, "Android", TextureImporterFormat.RGBA32, size); return; }
            On(t, "Standalone", TextureImporterFormat.BC7, size); On(t, "Android", normal ? TextureImporterFormat.ASTC_5x5 : TextureImporterFormat.ASTC_6x6, size);
        }

        static void On(TextureImporter t, string platform, TextureImporterFormat format, int size) => t.SetPlatformTextureSettings(new TextureImporterPlatformSettings { name = platform, overridden = true, format = format, maxTextureSize = size, textureCompression = TextureImporterCompression.CompressedHQ, compressionQuality = 50 });

        void OnPostprocessTexture(Texture2D made)
        {
            if (Ours && Layer && (made.width != LayerSize || made.height != LayerSize)) context.LogImportError(assetPath + " is " + made.width + " x " + made.height + ". Every texture in this folder has to be " + LayerSize + " x " + LayerSize + ", because they are stacked into one array.");
        }
    }
}
