using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Мастер маршрутов: собирает целый маршрут по ветке (главная дорога → ветка →
/// колонка → ветка → главная дорога) и кладёт его сплайном в сцену. Дальше узлы
/// можно свободно двигать: машина поедет по исправленному сплайну.
/// </summary>
public static class CarRouteTool
{
    private const float KnotSpacing = 5f;
    private const float SlotOffset = 2.6f;

    [MenuItem("Snowpaw/Маршруты/Создать маршрут по выбранной ветке", false, 20)]
    private static void CreateRouteForBranch()
    {
        var branch = FindBranch();
        if (branch == null)
        {
            EditorUtility.DisplayDialog("Маршрут", "Выбери в сцене ветку road1…3 (компонент SplineRoad) или подведи Scene View к ней.", "Ок");
            return;
        }

        var route = NpcCarRouteBuilder.BuildBranchTrip(branch);
        if (route == null || !route.IsValid)
        {
            EditorUtility.DisplayDialog("Маршрут", "Не удалось построить маршрут: в сцене нет Road/RoadCenterline.", "Ок");
            return;
        }

        CreateSpline("CarRoute_" + branch.name, SampleKnots(route, KnotSpacing));
    }

    /// <summary>Удалить старые маршруты и собрать по одному на каждую ветку.</summary>
    [MenuItem("Snowpaw/Маршруты/Пересоздать все маршруты", false, 21)]
    private static void RecreateAll()
    {
        foreach (var old in Object.FindObjectsByType<CarRouteSpline>(FindObjectsSortMode.None))
        {
            if (old != null)
            {
                Undo.DestroyObjectImmediate(old.gameObject);
            }
        }

        var branches = Object.FindObjectsByType<SplineRoad>(FindObjectsSortMode.None);
        int created = 0;
        foreach (var branch in branches)
        {
            if (branch == null)
            {
                continue;
            }

            var route = NpcCarRouteBuilder.BuildBranchTrip(branch);
            if (route == null || !route.IsValid)
            {
                continue;
            }

            CreateSpline("CarRoute_" + branch.name, SampleKnots(route, KnotSpacing), false);
            created++;
        }

        Debug.Log("CarRoute: пересоздано маршрутов — " + created + ".");
    }

    private static void CreateSpline(string objectName, List<Vector3> knots, bool frame = true)
    {
        var go = new GameObject(objectName);
        Undo.RegisterCreatedObjectUndo(go, "Car route");
        go.transform.SetParent(null, false);

        var container = go.AddComponent<SplineContainer>();
        var spline = new Spline();
        for (int i = 0; i < knots.Count; i++)
        {
            Vector3 prev = knots[Mathf.Max(0, i - 1)];
            Vector3 next = knots[Mathf.Min(knots.Count - 1, i + 1)];
            Vector3 dir = (next - prev) * 0.18f;
            Vector3 local = go.transform.InverseTransformPoint(knots[i]);
            spline.Add(new BezierKnot(local, -dir, dir));
        }

        container.Spline = spline;

        var route = go.AddComponent<CarRouteSpline>();
        route.lift = 0.02f;

        EditorSceneManager.MarkSceneDirty(go.scene);
        if (frame)
        {
            Selection.activeGameObject = go;
            var sceneView = SceneView.lastActiveSceneView;
            if (sceneView != null)
            {
                sceneView.FrameSelected();
                sceneView.Repaint();
            }
        }

        Debug.Log("CarRoute: создан " + go.name + " (" + knots.Count + " узлов). Тяни узлы сплайна в сцене.");
    }

    [MenuItem("Snowpaw/Маршруты/Выделить маршруты у выбранной колонки", false, 22)]
    private static void SelectRoutes()
    {
        var pump = FindPump();
        if (pump == null)
        {
            return;
        }

        Vector3 slot = FindSlot(pump);
        var found = new List<Object>();
        foreach (var route in Object.FindObjectsByType<CarRouteSpline>(FindObjectsSortMode.None))
        {
            if (route == null)
            {
                continue;
            }

            if ((route.transform.position - slot).sqrMagnitude < 10000f)
            {
                found.Add(route.gameObject);
            }
        }

        Selection.objects = found.ToArray();
    }

    private static List<Vector3> SampleKnots(NpcCarRoute route, float spacing)
    {
        var knots = new List<Vector3> { route.Points[0] };
        float carried = 0f;
        for (int i = 1; i < route.Points.Count; i++)
        {
            carried += Vector3.Distance(route.Points[i - 1], route.Points[i]);
            if (carried >= spacing)
            {
                knots.Add(route.Points[i]);
                carried = 0f;
            }
        }

        knots.Add(route.Points[route.Points.Count - 1]);
        return knots;
    }

    private static SplineRoad FindBranch()
    {
        var selected = Selection.activeGameObject;
        if (selected != null)
        {
            var onSelected = selected.GetComponent<SplineRoad>();
            if (onSelected != null)
            {
                return onSelected;
            }
        }

        var sceneView = SceneView.lastActiveSceneView;
        SplineRoad best = null;
        float bestDistance = float.MaxValue;
        foreach (var candidate in Object.FindObjectsByType<SplineRoad>(FindObjectsSortMode.None))
        {
            if (candidate == null)
            {
                continue;
            }

            float distance = sceneView != null ? Vector3.Distance(sceneView.pivot, candidate.transform.position) : 0f;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    private static Transform FindPump()
    {
        if (Selection.activeTransform != null && Selection.activeTransform.name.StartsWith("FuelPump"))
        {
            return Selection.activeTransform;
        }

        var sceneView = SceneView.lastActiveSceneView;
        Transform best = null;
        float bestDistance = float.MaxValue;
        foreach (var candidate in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
        {
            if (candidate == null || !candidate.name.StartsWith("FuelPump"))
            {
                continue;
            }

            float distance = sceneView != null
                ? Vector3.Distance(sceneView.pivot, candidate.position)
                : 0f;

            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = candidate;
            }
        }

        return best;
    }

    private static Vector3 FindSlot(Transform pump)
    {
        var west = pump.position + new Vector3(-SlotOffset, 0f, 0f);
        var east = pump.position + new Vector3(SlotOffset, 0f, 0f);
        west.y = pump.position.y;
        east.y = pump.position.y;

        var sceneView = SceneView.lastActiveSceneView;
        if (sceneView == null)
        {
            return west;
        }

        return Vector3.Distance(sceneView.pivot, east) < Vector3.Distance(sceneView.pivot, west) ? east : west;
    }
}
