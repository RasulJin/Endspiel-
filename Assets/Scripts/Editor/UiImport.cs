using UnityEditor;
using UnityEngine;

namespace Jam.Editor
{
    // The interface's pieces (Assets/Resources/Ui, drawn by Tools/ui_art.py): sharp, no compression, no mipmaps.
    public class UiImport : AssetPostprocessor
    {
        void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Ui/")) return;
            var i = (TextureImporter)assetImporter;
            i.mipmapEnabled = false;
            i.alphaIsTransparency = true;
            i.wrapMode = TextureWrapMode.Clamp;
            i.textureCompression = TextureImporterCompression.Uncompressed;
        }
    }
}
