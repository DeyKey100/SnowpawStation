using UnityEditor;
using UnityEngine;

/// <summary>
/// Запекает 3D-меш надписи «Начать новую игру» в ассет и применяет его
/// к дочернему узлу «Начать игру» в префабе MainMenuBook без смены имени узла
/// (имя сохраняется для привязки Avatar и анимаций перелистывания).
/// </summary>
public static class MainMenuBookTextBaker
{
    public const string MeshAssetPath = "Assets/Game/MainMenu/StartNewGameMesh.asset";
    public const string PrefabPath = "Assets/Game/MainMenu/MainMenuBook.prefab";

    [MenuItem("Tools/Snowpaw/Bake Main Menu Text")]
    public static void Bake()
    {
        Mesh generated = MainMenuTextMeshBuilder.CreateStartNewGameMesh();
        Mesh savedMesh = SaveOrUpdateMesh(generated, MeshAssetPath, MainMenuTextMeshBuilder.StartNewGameLabel);

        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            Transform startNode = FindChildByName(root.transform, "Начать игру");
            if (startNode == null)
            {
                Debug.LogError("[Snowpaw Station] Не найден узел «Начать игру» в " + PrefabPath + ".");
                return;
            }

            MeshFilter meshFilter = startNode.GetComponent<MeshFilter>();
            if (meshFilter != null)
            {
                meshFilter.sharedMesh = savedMesh;
                EditorUtility.SetDirty(meshFilter);
            }

            BoxCollider boxCollider = startNode.GetComponent<BoxCollider>();
            if (boxCollider != null)
            {
                boxCollider.center = savedMesh.bounds.center;
                boxCollider.size = new Vector3(
                    savedMesh.bounds.size.x,
                    Mathf.Max(savedMesh.bounds.size.y, 0.0114681525f),
                    Mathf.Max(savedMesh.bounds.size.z, 0.0076454305f));
                EditorUtility.SetDirty(boxCollider);
            }

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Snowpaw Station] Меш «Начать новую игру» запечён и применён к MainMenuBook.prefab.");
    }

    private static Mesh SaveOrUpdateMesh(Mesh generated, string path, string assetName)
    {
        generated.name = assetName;
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing == null)
        {
            AssetDatabase.CreateAsset(generated, path);
            return generated;
        }

        EditorUtility.CopySerialized(generated, existing);
        existing.name = assetName;
        EditorUtility.SetDirty(existing);
        Object.DestroyImmediate(generated);
        return existing;
    }

    private static Transform FindChildByName(Transform parent, string targetName)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == targetName)
            {
                return child;
            }
        }

        return null;
    }
}
