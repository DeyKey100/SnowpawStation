using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Запекает процедурные меши, пиксель-арт текстуру и PSX-материал дровника в Assets/Game/Resources/WoodShed.
/// </summary>
public static class WoodShedAssetBaker
{
    private const string FolderPath = "Assets/Game/Resources/WoodShed";
    private const string AtlasPath = FolderPath + "/WoodShed_Atlas.png";
    private const string MaterialPath = FolderPath + "/WoodShed_Material.mat";
    private const string FrameMeshPath = FolderPath + "/WoodShed_FrameMesh.asset";
    private const string LogRoundMeshPath = FolderPath + "/WoodShed_LogRoundMesh.asset";
    private const string LogSplitMeshPath = FolderPath + "/WoodShed_LogSplitMesh.asset";

    [MenuItem("Tools/Snowpaw/Bake WoodShed Assets")]
    public static void BakeAssets()
    {
        Directory.CreateDirectory(FolderPath);

        // 1. Запекаем 128x128 PNG атлас и настраиваем Point-импорт без сжатия.
        Texture2D generatedAtlas = WoodShedAssets.CreateAtlasTexture();
        byte[] pngBytes = generatedAtlas.EncodeToPNG();
        Object.DestroyImmediate(generatedAtlas);
        File.WriteAllBytes(AtlasPath, pngBytes);

        AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(AtlasPath) is TextureImporter importer)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Point;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.isReadable = true;
            importer.SaveAndReimport();
        }

        Texture2D importedAtlas = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);

        // 2. Создаём или обновляем PSX-материал.
        Shader shader = Shader.Find("Snowpaw/PSX Lit Vertex Snap");
        if (shader == null)
        {
            Material reference = AssetDatabase.LoadAssetAtPath<Material>("Assets/Game/Resources/ShopGoods/canister_Material.mat");
            if (reference != null)
            {
                shader = reference.shader;
            }
        }
        if (shader == null)
        {
            shader = Shader.Find("Universal Render Pipeline/Lit");
        }

        Material existingMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (existingMat == null)
        {
            existingMat = new Material(shader) { name = "WoodShed_Material" };
            ConfigureBakedMaterial(existingMat, shader, importedAtlas);
            AssetDatabase.CreateAsset(existingMat, MaterialPath);
        }
        else
        {
            ConfigureBakedMaterial(existingMat, shader, importedAtlas);
            EditorUtility.SetDirty(existingMat);
        }

        // 3. Создаём или обновляем 3 lowpoly-меша с сохранением GUID.
        SaveOrUpdateMesh(WoodShedAssets.CreateFrameMesh(), FrameMeshPath, "WoodShed_FrameMesh");
        SaveOrUpdateMesh(WoodShedAssets.CreateLogRoundMesh(), LogRoundMeshPath, "WoodShed_LogRoundMesh");
        SaveOrUpdateMesh(WoodShedAssets.CreateLogSplitMesh(), LogSplitMeshPath, "WoodShed_LogSplitMesh");

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        WoodShedAssets.ResetCache();

        Debug.Log("[Snowpaw Station] Ассеты дровника запечены в " + FolderPath + ".");
    }

    private static void ConfigureBakedMaterial(Material mat, Shader shader, Texture2D atlas)
    {
        mat.shader = shader;
        if (mat.HasProperty("_BaseMap")) { mat.SetTexture("_BaseMap", atlas); }
        if (mat.HasProperty("_MainTex")) { mat.SetTexture("_MainTex", atlas); }
        if (mat.HasProperty("_BaseColor")) { mat.SetColor("_BaseColor", Color.white); }
        if (mat.HasProperty("_Color")) { mat.SetColor("_Color", Color.white); }
        if (mat.HasProperty("_Metallic")) { mat.SetFloat("_Metallic", 0f); }
        if (mat.HasProperty("_Smoothness")) { mat.SetFloat("_Smoothness", 0.15f); }
        if (mat.HasProperty("_SnapRows")) { mat.SetFloat("_SnapRows", 400f); }
    }

    private static void SaveOrUpdateMesh(Mesh generated, string path, string assetName)
    {
        generated.name = assetName;
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(generated, path);
        }
        else
        {
            EditorUtility.CopySerialized(generated, existing);
            existing.name = assetName;
            EditorUtility.SetDirty(existing);
            Object.DestroyImmediate(generated);
        }
    }
}
