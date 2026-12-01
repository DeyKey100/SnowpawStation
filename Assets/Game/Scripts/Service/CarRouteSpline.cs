using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Ручной маршрут машины: один сплайн на всю поездку (главная дорога → своя
/// ветка → колонка → та же ветка → главная дорога). Если такой объект проходит
/// рядом с колонкой, он заменяет автоматический маршрут из NpcCarRouteBuilder,
/// и его можно свободно править в редакторе.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(SplineContainer))]
public sealed class CarRouteSpline : MonoBehaviour
{
    [Tooltip("Подъём маршрута над сплайном, м. 0.02 хватает, чтобы не спорить с дорогой.")]
    [Min(0f)]
    public float lift = 0.02f;

    /// <summary>Насколько близко сплайн должен проходить к колонке, чтобы его взяли.</summary>
    private const float MatchRadius = 3.5f;

    private SplineContainer Container => GetComponent<SplineContainer>();

    private bool HasSpline
    {
        get
        {
            var c = Container;
            return c != null && c.Spline != null && c.Spline.Count > 1;
        }
    }

    /// <summary>Точка сплайна в мире: t = 0 — начало, t = 1 — конец.</summary>
    public Vector3 WorldPoint(float t)
    {
        var c = Container;
        return c.transform.TransformPoint(c.Spline.EvaluatePosition(Mathf.Clamp01(t)));
    }

    /// <summary>Ручной маршрут, который проходит рядом с колонкой.</summary>
    public static CarRouteSpline Find(Vector3 slot)
    {
        var all = Object.FindObjectsByType<CarRouteSpline>(FindObjectsSortMode.None);
        CarRouteSpline best = null;
        float bestDistance = MatchRadius * MatchRadius;

        foreach (var candidate in all)
        {
            if (candidate == null || !candidate.HasSpline)
            {
                continue;
            }

            const int steps = 120;
            for (int i = 0; i <= steps; i++)
            {
                float distance = (candidate.WorldPoint(i / (float)steps) - slot).sqrMagnitude;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = candidate;
                }
            }
        }

        return best;
    }

    /// <summary>
    /// Превратить сплайн в целую поездку. Машина едет по сплайну как он нарисован,
    /// а останавливается там, где сплайн проходит у колонки.
    /// </summary>
    public NpcCarRoute BuildTrip(Vector3 slot)
    {
        if (!HasSpline)
        {
            return null;
        }

        const int samples = 240;
        var control = new List<Vector3>(samples + 1);
        for (int i = 0; i <= samples; i++)
        {
            control.Add(WorldPoint(i / (float)samples) + Vector3.up * lift);
        }

        var route = new NpcCarRoute();
        route.Build(control, 1f);
        if (!route.IsValid)
        {
            return null;
        }

        route.StopDistance = Mathf.Clamp(route.NearestDistance(slot), 0.5f, route.TotalLength - 0.5f);
        return route;
    }
}
