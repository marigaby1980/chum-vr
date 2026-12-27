using UnityEditor;
using UnityEngine;

namespace Chum.Audio.Editor
{
    /// <summary>
    /// How the sounds are stored in the build. Left to itself Unity would unpack forty seconds of stereo sea into memory; the
    /// loops stay packed instead, and the short ones use the format that costs a headset next to nothing to play.
    /// </summary>
    sealed class SoundImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Chum/Resources/Chum/Audio/")) return;
            var i = (AudioImporter)assetImporter; bool loop = assetPath.EndsWith(".ogg"); var s = i.defaultSampleSettings;
            s.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = loop ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM; s.quality = .6f; s.preloadAudioData = true;
            i.defaultSampleSettings = s; i.loadInBackground = false;
        }
    }
}
