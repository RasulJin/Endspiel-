using UnityEditor;
using UnityEngine;

namespace Jam.Editor
{
    // Sounds (Assets/Resources/Audio): one-shots import mono, Vorbis 0.7, decompressed on load; loops (name ends in
    // "Loop") stream, with no padding added so they stay seamless.
    public class AudioImport : AssetPostprocessor
    {
        const string Folder = "Assets/Resources/Audio/";

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith(Folder)) return;
            var importer = (AudioImporter)assetImporter;
            string name = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool loop = name.EndsWith("Loop");
            importer.forceToMono = !loop;
            importer.loadInBackground = false;
            var s = importer.defaultSampleSettings;
            s.loadType = loop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.7f;
            importer.defaultSampleSettings = s;
        }
    }
}
