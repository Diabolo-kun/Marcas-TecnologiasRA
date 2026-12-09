#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// Configura automáticamente las cartas generadas en Assets/Resources/Cartas/
/// como Sprites 2D nítidos (Point filter) al importarse en Unity.
/// </summary>
public class CartasSpriteImporter : AssetPostprocessor
{
    private void OnPreprocessTexture()
    {
        if (!assetPath.Replace("\\", "/").StartsWith("Assets/Resources/Cartas/"))
            return;

        TextureImporter importer = (TextureImporter)assetImporter;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.spritePixelsPerUnit = 100f;
    }
}
#endif
