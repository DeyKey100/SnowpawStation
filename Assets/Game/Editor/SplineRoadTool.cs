using UnityEditor;
using UnityEngine;
using UnityEngine.Splines;
using Unity.Mathematics;

/// <summary>
/// Меню для быстрой прокладки дорог сплайном.
/// </summary>
public static class SplineRoadTool
{
    const string DefaultMaterial = "Assets/Game/Environment/StationEnvironment/Materials/M_Env_Road.mat";

    [MenuItem("Snowpaw/Дороги/Создать сплайновую дорогу", false, 0)]
    public static void CreateSplineRoad()
    {
        var go = new GameObject("SplineRoad");
        Undo.RegisterCreatedObjectUndo(go, "Create spline road");
        go.transform.position = Vector3.zero;

        var sc = go.AddComponent<SplineContainer>();
        var spline = sc.Spline;
        if (spline == null)
        {
            spline = new Spline();
            sc.Spline = spline;
        }
        if (spline.Count == 0)
        {
            spline.Add(new BezierKnot(new float3(0f, 0f, 0f)));
            spline.Add(new BezierKnot(new float3(0f, 0f, 12f)));
            spline.Add(new BezierKnot(new float3(0f, 0f, 24f)));
        }

        var road = go.AddComponent<SplineRoad>();
        road.container = sc;
        var mat = AssetDatabase.LoadAssetAtPath<Material>(DefaultMaterial);
        if (mat != null) road.material = mat;
        road.Rebuild();

        Selection.activeGameObject = go;
        EditorGUIUtility.PingObject(go);
    }

    [MenuItem("Snowpaw/Дороги/Перестроить выделенные дороги", false, 20)]
    public static void RebuildSelected()
    {
        var roads = Selection.GetFiltered<SplineRoad>(SelectionMode.Editable | SelectionMode.Deep);
        foreach (var r in roads) r.Rebuild();
        Debug.Log("[SplineRoad] перестроено: " + roads.Length);
    }
}
