#if UNITY_EDITOR
using UnityEngine;
using UnityEditor;
using System.IO;

public class SpriteToPNG
{
    [MenuItem("Tools/Exportar Todos los Sprites a PNG (RGB 8-bits)")]
    static void ExportAllSprites()
    {
        Object selectedObject = Selection.activeObject;
        if (selectedObject == null || !(selectedObject is Texture2D))
        {
            EditorUtility.DisplayDialog("Error", "Por favor, selecciona una imagen (Texture2D) en la ventana Project.", "OK");
            return;
        }

        string path = AssetDatabase.GetAssetPath(selectedObject);
        Texture2D texture = selectedObject as Texture2D;

        // Asegurar que la textura tenga Read/Write habilitado temporalmente
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        bool readWriteWasEnabled = true;

        if (importer != null)
        {
            if (!importer.isReadable)
            {
                readWriteWasEnabled = false;
                importer.isReadable = true;
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }
        }

        // Seleccionar carpeta de destino
        string folderPath = EditorUtility.OpenFolderPanel("Selecciona carpeta de destino", "Assets", "");
        if (string.IsNullOrEmpty(folderPath)) return;

        // Cargar todos los sub-assets (los sprites recortados de la hoja)
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(path);
        int count = 0;

        foreach (Object subAsset in subAssets)
        {
            if (subAsset is Sprite sprite)
            {
                Texture2D newText = ExtractSpriteTextureRGB24(sprite);
                if (newText != null)
                {
                    byte[] bytes = newText.EncodeToPNG();
                    string fullPath = Path.Combine(folderPath, sprite.name + ".png");
                    File.WriteAllBytes(fullPath, bytes);
                    Object.DestroyImmediate(newText);
                    count++;
                }
            }
        }

        // Restaurar la configuración original de Read/Write si estaba desactivada
        if (importer != null && !readWriteWasEnabled)
        {
            importer.isReadable = false;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        }

        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("¡Listo!", $"Se han exportado {count} sprites en formato RGB de 8 bits correctamente.", "OK");
    }

    static Texture2D ExtractSpriteTextureRGB24(Sprite sprite)
    {
        Rect rect = sprite.rect;
        Texture2D sourceTex = sprite.texture;

        try
        {
            Color[] pixels = sourceTex.GetPixels((int)rect.x, (int)rect.y, (int)rect.width, (int)rect.height);

            // Crear textura en formato RGB24 (8 bits por canal: R, G, B sin canal Alpha)
            Texture2D newText = new Texture2D((int)rect.width, (int)rect.height, TextureFormat.RGB24, false);

            // Opcional: Rellenar las zonas transparentes con blanco para Vuforia (evita bordes negros)
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 1.0f)
                {
                    // Mezclar con fondo blanco (1, 1, 1) según la opacidad del píxel
                    float alpha = pixels[i].a;
                    pixels[i].r = pixels[i].r * alpha + 1.0f * (1.0f - alpha);
                    pixels[i].g = pixels[i].g * alpha + 1.0f * (1.0f - alpha);
                    pixels[i].b = pixels[i].b * alpha + 1.0f * (1.0f - alpha);
                }
            }

            newText.SetPixels(pixels);
            newText.Apply();
            return newText;
        }
        catch
        {
            return null;
        }
    }
}
#endif
