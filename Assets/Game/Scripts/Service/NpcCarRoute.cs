using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Маршрут машины по дорогам: плотная ломаная, разложенная по длине.
/// Один маршрут — одна целая поездка: главная дорога → своя ветка → остановка
/// у колонки → та же ветка дальше → главная дорога. Машина нигде не съезжает
/// на чужую дорогу и не разворачивается.
/// </summary>
public sealed class NpcCarRoute
{
    public readonly List<Vector3> Points = new List<Vector3>();
    private float[] cumulative;

    public float TotalLength { get; private set; }

    /// <summary>Путь до остановки у колонки: середина маршрута, а не его конец.</summary>
    public float StopDistance { get; set; }

    public bool IsValid => Points.Count > 1 && TotalLength > 1f;
    public Vector3 Start => Points[0];
    public Vector3 End => Points[Points.Count - 1];

    public void Clear()
    {
        Points.Clear();
        cumulative = null;
        TotalLength = 0f;
        StopDistance = 0f;
    }

    /// <summary>
    /// Пересобрать ломаную: контрольные точки сглаживаются и прореживаются
    /// до шага spacing, чтобы движение по длине было равномерным.
    /// </summary>
    public void Build(List<Vector3> control, float spacing = 1f)
    {
        Clear();
        if (control == null || control.Count < 2)
        {
            return;
        }

        spacing = Mathf.Max(0.35f, spacing);

        // Контрольные точки приходят с разным шагом (ветка — 0.1 м, дорога —
        // 1.2 м). Catmull-Rom на таком неравномерном шаге даёт петли, поэтому
        // сначала пересэмплируем всё в равномерную ломаную.
        control = Resample(control, 1f);

        Points.Add(control[0]);
        for (int i = 0; i < control.Count - 1; i++)
        {
            Vector3 p0 = control[Mathf.Max(0, i - 1)];
            Vector3 p1 = control[i];
            Vector3 p2 = control[i + 1];
            Vector3 p3 = control[Mathf.Min(control.Count - 1, i + 2)];
            float heightFrom = p1.y;
            float heightTo = p2.y;
            p0.y = p1.y = p2.y = p3.y = 0f;

            float span = Vector3.Distance(p1, p2);
            if (span < 0.05f)
            {
                // Совпадающие точки на стыке участков дают нулевые касательные
                // и петлю в Catmull-Rom — просто пропускаем такой отрезок.
                continue;
            }

            int steps = Mathf.Clamp(Mathf.CeilToInt(span / spacing), 2, 64);
            for (int k = 1; k <= steps; k++)
            {
                float t = k / (float)steps;
                Vector3 point = CatmullRom(p0, p1, p2, p3, t);
                point.y = Mathf.Lerp(heightFrom, heightTo, t);
                if (Vector3.Distance(Points[Points.Count - 1], point) >= spacing * 0.6f)
                {
                    Points.Add(point);
                }
            }
        }

        if (Points.Count < 2)
        {
            return;
        }

        // Мягкое сглаживание готовой ломаной: на стыках дороги и ветки
        // остаются микропереломы, из-за которых машина дёргает рулём.
        for (int pass = 0; pass < 4; pass++)
        {
            for (int i = 1; i < Points.Count - 1; i++)
            {
                Vector3 average = (Points[i - 1] + Points[i] * 2f + Points[i + 1]) * 0.25f;
                average.y = Points[i].y;
                Points[i] = average;
            }
        }

        cumulative = new float[Points.Count];
        cumulative[0] = 0f;
        for (int i = 1; i < Points.Count; i++)
        {
            cumulative[i] = cumulative[i - 1] + Vector3.Distance(Points[i - 1], Points[i]);
        }

        TotalLength = cumulative[cumulative.Length - 1];
    }

    /// <summary>Точка и направление движения на расстоянии distance от начала.</summary>
    public Vector3 Sample(float distance, out Vector3 tangent)
    {
        tangent = Vector3.forward;
        if (Points.Count < 2)
        {
            return Points.Count == 1 ? Points[0] : Vector3.zero;
        }

        distance = Mathf.Clamp(distance, 0f, TotalLength);
        int index = System.Array.BinarySearch(cumulative, distance);
        if (index < 0)
        {
            index = ~index;
        }

        index = Mathf.Clamp(index, 1, Points.Count - 1);
        int prev = index - 1;
        float segLength = cumulative[index] - cumulative[prev];
        float t = segLength > 0.0001f ? (distance - cumulative[prev]) / segLength : 0f;

        Vector3 position = Vector3.Lerp(Points[prev], Points[index], t);
        Vector3 direction = Points[index] - Points[prev];
        direction.y = 0f;
        if (direction.sqrMagnitude > 0.0001f)
        {
            tangent = direction.normalized;
        }

        return position;
    }

    /// <summary>Путь по дуге до точки маршрута, ближайшей к заданной позиции.</summary>
    public float NearestDistance(Vector3 position)
    {
        if (Points.Count == 0 || cumulative == null)
        {
            return 0f;
        }

        float best = 0f;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < Points.Count; i++)
        {
            float d = (Points[i] - position).sqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = cumulative[i];
            }
        }

        return best;
    }

    /// <summary>Пересэмплирование ломаной с равномерным шагом (высота сохраняется).</summary>
    private static List<Vector3> Resample(List<Vector3> source, float step)
    {
        List<Vector3> result = new List<Vector3>();
        if (source == null || source.Count == 0)
        {
            return result;
        }

        float total = 0f;
        for (int i = 1; i < source.Count; i++)
        {
            total += Vector3.Distance(source[i - 1], source[i]);
        }

        result.Add(source[0]);
        int segment = 0;
        float segmentStart = 0f;
        for (float d = step; d < total; d += step)
        {
            while (segment < source.Count - 2 && segmentStart + Vector3.Distance(source[segment], source[segment + 1]) < d)
            {
                segmentStart += Vector3.Distance(source[segment], source[segment + 1]);
                segment++;
            }

            float span = Vector3.Distance(source[segment], source[segment + 1]);
            if (span < 0.0001f)
            {
                continue;
            }

            result.Add(Vector3.Lerp(source[segment], source[segment + 1], (d - segmentStart) / span));
        }

        result.Add(source[source.Count - 1]);
        return result;
    }

    private static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        // Центростремительный Catmull-Rom (alpha = 0.5): точки маршрута стоят
        // неравномерно (плотные сэмплы дороги и редкие узлы поворота), и
        // равномерный вариант на таком стыке даёт петлю с обратным ходом.
        float t0 = 0f;
        float t1 = t0 + Mathf.Sqrt(Mathf.Max(Vector3.Distance(p0, p1), 1e-4f));
        float t2 = t1 + Mathf.Sqrt(Mathf.Max(Vector3.Distance(p1, p2), 1e-4f));
        float t3 = t2 + Mathf.Sqrt(Mathf.Max(Vector3.Distance(p2, p3), 1e-4f));

        float u = Mathf.Lerp(t1, t2, t);
        float d0 = Mathf.Max(t1 - t0, 1e-5f);
        float d1 = Mathf.Max(t2 - t1, 1e-5f);
        float d2 = Mathf.Max(t3 - t2, 1e-5f);

        Vector3 a1 = ((t1 - u) * p0 + (u - t0) * p1) / d0;
        Vector3 a2 = ((t2 - u) * p1 + (u - t1) * p2) / d1;
        Vector3 a3 = ((t3 - u) * p2 + (u - t2) * p3) / d2;

        float e0 = Mathf.Max(t2 - t0, 1e-5f);
        float e1 = Mathf.Max(t3 - t1, 1e-5f);

        Vector3 b1 = ((t2 - u) * a1 + (u - t0) * a2) / e0;
        Vector3 b2 = ((t3 - u) * a2 + (u - t1) * a3) / e1;

        return ((t2 - u) * b1 + (u - t1) * b2) / d1;
    }
}

/// <summary>
/// Сборка маршрута по реальным дорогам сцены. Маршрут идёт ровно по осям:
/// центральная линия главной дороги → своя ветка (её ось) → остановка →
/// та же ветка дальше → главная дорога.
/// </summary>
public static class NpcCarRouteBuilder
{
    /// <summary>Сколько метров машина едет по главной дороге до ветки.</summary>
    public const float RoadLead = 26f;

    /// <summary>Уезжаем дальше, чем приезжаем: машина скрывается из виду.</summary>
    public const float DepartureLead = 58f;

    /// <summary>Сколько метров едем по дороге, прежде чем начать перестроение на ветку.</summary>
    private const float JunctionLead = 6f;

    private static List<Vector3> roadPoints;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        roadPoints = null;
        roadLengths = null;
        roadLength = 0f;
    }

    private static float[] roadLengths;
    private static float roadLength;

    /// <summary>Сбросить кэш дорог (смена сцены).</summary>
    public static void ResetCache()
    {
        roadPoints = null;
        roadLengths = null;
        roadLength = 0f;
    }

    /// <summary>
    /// Полная поездка к колонке: главная дорога → своя ветка → колонка →
    /// та же ветка → главная дорога. Ручной сплайн из сцены главнее.
    /// </summary>
    public static NpcCarRoute Trip(Vector3 slot)
    {
        CarRouteSpline authored = CarRouteSpline.Find(slot);
        if (authored != null)
        {
            NpcCarRoute route = authored.BuildTrip(slot);
            if (route != null)
            {
                return route;
            }
        }

        return AutoTrip(slot);
    }

    /// <summary>Маршрут для одной ветки (для редактора и для автосборки).</summary>
    public static NpcCarRoute BuildBranchTrip(SplineRoad branch)
    {
        if (branch == null || !TryGetRoad(out List<Vector3> road, out float[] lengths, out float total))
        {
            return null;
        }

        NpcCarRoute route = Assemble(branch, road, lengths, total);
        if (route != null)
        {
            // У редакторского маршрута остановки нет — её считают по колонке.
            route.StopDistance = route.TotalLength * 0.5f;
        }

        return route;
    }

    public static NpcCarRoute AutoTrip(Vector3 slot)
    {
        if (!TryGetRoad(out List<Vector3> road, out float[] lengths, out float total))
        {
            return null;
        }

        if (!PickBranchForSlot(slot, out SplineRoad branch))
        {
            return null;
        }

        NpcCarRoute route = Assemble(branch, road, lengths, total);
        if (route == null)
        {
            return null;
        }

        route.StopDistance = Mathf.Clamp(route.NearestDistance(slot), 0.5f, route.TotalLength - 0.5f);
        return route;
    }

    /// <summary>
    /// Собрать маршрут по ветке: дорога → съезд → ветка от южного конца к
    /// северному → выезд → дорога. Оба съезда сглажены кривой Эрмита.
    /// </summary>
    private static NpcCarRoute Assemble(SplineRoad branch, List<Vector3> road, float[] lengths, float total)
    {
        if (branch == null || branch.container == null || branch.container.Spline == null)
        {
            return null;
        }

        // Южный конец ветки — тот, что ближе к точке появления машины.
        float tSouth = BranchPoint(branch, 1f).z >= BranchPoint(branch, 0f).z ? 1f : 0f;
        float tNorth = 1f - tSouth;
        Vector3 south = BranchPoint(branch, tSouth);
        Vector3 north = BranchPoint(branch, tNorth);

        float southS = ClosestOnRoad(south, out _);
        float northS = ClosestOnRoad(north, out _);

        float spawnS = Mathf.Clamp(southS - RoadLead, 0f, total);
        float preS = Mathf.Clamp(southS - JunctionLead, 0f, total);
        float postS = Mathf.Clamp(northS + JunctionLead, 0f, total);
        float endS = Mathf.Clamp(northS + DepartureLead, 0f, total);

        List<Vector3> control = new List<Vector3>();

        // 1. Главная дорога до съезда.
        List<Vector3> roadIn = RoadSegment(road, lengths, spawnS, preS);
        if (roadIn.Count < 2)
        {
            return null;
        }

        control.AddRange(roadIn);

        // 2. Съезд на ветку: стык дорога-ветка сглаживается кривой Эрмита,
        //    иначе на нём получается излом почти на 70 градусов.
        Vector3 pre = roadIn[roadIn.Count - 1];
        float gapIn = Vector3.Distance(pre, south);
        Vector3 branchIn = (BranchPoint(branch, Mathf.Clamp01(tSouth + (tNorth - tSouth) * 0.05f)) - south).normalized;
        AppendBlend(control, pre, RoadTangent(road, lengths, preS) * gapIn, south, branchIn * gapIn);

        // 3. Сама ветка: от южного конца к северному, ровно по её оси.
        control.AddRange(BranchSegment(branch, tSouth, tNorth));

        // 4. Выезд с ветки на дорогу.
        Vector3 post = PointOnRoad(road, lengths, postS);
        float gapOut = Vector3.Distance(north, post);
        Vector3 branchOut = (north - BranchPoint(branch, Mathf.Clamp01(tNorth + (tSouth - tNorth) * 0.05f))).normalized;
        AppendBlend(control, north, branchOut * gapOut, post, RoadTangent(road, lengths, postS) * gapOut);

        // 5. Главная дорога на север, до точки исчезновения.
        List<Vector3> roadOut = RoadSegment(road, lengths, postS, endS);
        for (int i = 1; i < roadOut.Count; i++)
        {
            control.Add(roadOut[i]);
        }

        NpcCarRoute route = new NpcCarRoute();
        route.Build(control);
        return route.IsValid ? route : null;
    }

    /// <summary>Ближайшая к колонке ветка: маршрут должен идти по своей дороге.</summary>
    private static bool PickBranchForSlot(Vector3 slot, out SplineRoad branch)
    {
        branch = null;
        float best = float.MaxValue;

        foreach (SplineRoad candidate in Object.FindObjectsByType<SplineRoad>(FindObjectsSortMode.None))
        {
            if (candidate == null || candidate.container == null || candidate.container.Spline == null)
            {
                continue;
            }

            const int steps = 120;
            for (int i = 0; i <= steps; i++)
            {
                Vector3 point = BranchPoint(candidate, i / (float)steps);
                float score = (point - slot).sqrMagnitude;
                if (score < best)
                {
                    best = score;
                    branch = candidate;
                }
            }
        }

        return branch != null;
    }

    private static Vector3 BranchPoint(SplineRoad branch, float t)
    {
        Vector3 local = branch.container.Spline.EvaluatePosition(Mathf.Clamp01(t));
        Vector3 world = branch.container.transform.TransformPoint(local);
        world.y += branch.lift;
        return world;
    }

    private static bool TryGetRoad(out List<Vector3> points, out float[] lengths, out float total)
    {
        if (roadPoints != null && roadPoints.Count > 2)
        {
            points = roadPoints;
            lengths = roadLengths;
            total = roadLength;
            return true;
        }

        roadPoints = new List<Vector3>();
        GameObject road = GameObject.Find("Road");
        Transform centerline = road != null ? road.transform.Find("RoadCenterline") : null;
        if (centerline == null)
        {
            points = null;
            lengths = null;
            total = 0f;
            return false;
        }

        for (int i = 0; i < centerline.childCount; i++)
        {
            roadPoints.Add(centerline.GetChild(i).position);
        }

        roadLengths = new float[roadPoints.Count];
        for (int i = 1; i < roadPoints.Count; i++)
        {
            roadLengths[i] = roadLengths[i - 1] + Vector3.Distance(roadPoints[i - 1], roadPoints[i]);
        }

        roadLength = roadLengths[roadLengths.Length - 1];
        points = roadPoints;
        lengths = roadLengths;
        total = roadLength;
        return roadPoints.Count > 2;
    }

    /// <summary>Ближайшая точка главной дороги: возвращает пройденный путь s.</summary>
    private static float ClosestOnRoad(Vector3 position, out Vector3 point)
    {
        point = position;
        if (!TryGetRoad(out List<Vector3> road, out float[] lengths, out _))
        {
            return 0f;
        }

        float bestS = 0f;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < road.Count; i++)
        {
            float d = (road[i] - position).sqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                bestS = lengths[i];
                point = road[i];
            }
        }

        return bestS;
    }

    /// <summary>Точка на оси главной дороги по пройденному пути s.</summary>
    private static Vector3 PointOnRoad(List<Vector3> road, float[] lengths, float s)
    {
        if (road == null || road.Count < 2)
        {
            return Vector3.zero;
        }

        s = Mathf.Clamp(s, 0f, lengths[lengths.Length - 1]);
        int index = 1;
        while (index < lengths.Length - 1 && lengths[index] < s)
        {
            index++;
        }

        float span = lengths[index] - lengths[index - 1];
        float t = span > 0.0001f ? (s - lengths[index - 1]) / span : 0f;
        return Vector3.Lerp(road[index - 1], road[index], t);
    }

    /// <summary>Направление оси дороги в точке s (в сторону роста s).</summary>
    private static Vector3 RoadTangent(List<Vector3> road, float[] lengths, float s)
    {
        Vector3 a = PointOnRoad(road, lengths, s - 2f);
        Vector3 b = PointOnRoad(road, lengths, s + 2f);
        Vector3 tangent = b - a;
        tangent.y = 0f;
        return tangent.sqrMagnitude > 0.0001f ? tangent.normalized : Vector3.forward;
    }

    /// <summary>Участок оси главной дороги от sFrom до sTo в порядке движения.</summary>
    private static List<Vector3> RoadSegment(List<Vector3> road, float[] lengths, float sFrom, float sTo)
    {
        List<Vector3> segment = new List<Vector3>();
        bool forward = sTo >= sFrom;
        float from = Mathf.Min(sFrom, sTo);
        float to = Mathf.Max(sFrom, sTo);

        int steps = Mathf.Max(2, Mathf.CeilToInt((to - from) / 1.0f));
        for (int i = 0; i <= steps; i++)
        {
            float s = Mathf.Lerp(from, to, i / (float)steps);
            segment.Add(PointOnRoad(road, lengths, s));
        }

        if (!forward)
        {
            segment.Reverse();
        }

        return segment;
    }

    /// <summary>
    /// Плавный переход между двумя участками (кубическая кривая Эрмита):
    /// убирает излом там, где машина съезжает с дороги на ветку или обратно.
    /// </summary>
    private static void AppendBlend(List<Vector3> list, Vector3 from, Vector3 fromTangent, Vector3 to, Vector3 toTangent)
    {
        float length = Vector3.Distance(from, to);
        if (length < 0.05f)
        {
            return;
        }

        int steps = Mathf.Max(4, Mathf.CeilToInt(length / 1.0f));
        for (int i = 1; i <= steps; i++)
        {
            float s = i / (float)steps;
            float s2 = s * s;
            float s3 = s2 * s;
            Vector3 point = (2f * s3 - 3f * s2 + 1f) * from
                          + (s3 - 2f * s2 + s) * fromTangent
                          + (-2f * s3 + 3f * s2) * to
                          + (s3 - s2) * toTangent;
            list.Add(point);
        }
    }

    /// <summary>Участок оси ветки от tFrom до tTo в порядке движения.</summary>
    private static List<Vector3> BranchSegment(SplineRoad branch, float tFrom, float tTo)
    {
        List<Vector3> segment = new List<Vector3>();
        float length = Mathf.Max(branch.container.Spline.GetLength(), 1f);
        int steps = Mathf.Max(8, Mathf.CeilToInt(length / 1.0f));
        for (int i = 0; i <= steps; i++)
        {
            segment.Add(BranchPoint(branch, Mathf.Lerp(tFrom, tTo, i / (float)steps)));
        }

        return segment;
    }
}
