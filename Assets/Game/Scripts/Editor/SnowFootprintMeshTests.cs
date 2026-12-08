#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public sealed class SnowFootprintMeshTests
{
    private Mesh createdMesh;

    [TearDown]
    public void TearDown()
    {
        if (createdMesh != null)
        {
            Object.DestroyImmediate(createdMesh);
            createdMesh = null;
        }
    }

    [Test]
    public void Create_BuildsFiveDistinctPads_WithUpwardNormalsAndMatchingColors()
    {
        List<Vector2[]> pads = SnowFootprintMesh.GetPadOutlines();
        Assert.That(pads.Count, Is.EqualTo(5));
        Assert.That(pads[0].Length, Is.EqualTo(11));
        for (int i = 1; i < pads.Count; i++)
        {
            Assert.That(pads[i].Length, Is.EqualTo(8));
        }

        createdMesh = SnowFootprintMesh.Create();
        Assert.That(createdMesh, Is.Not.Null);
        Assert.That(createdMesh.name, Is.EqualTo("LowPoly Snow Cat Paw"));

        Vector3[] vertices = createdMesh.vertices;
        Color[] colors = createdMesh.colors;
        int[] triangles = createdMesh.triangles;

        Assert.That(vertices.Length, Is.GreaterThan(0));
        Assert.That(colors.Length, Is.EqualTo(vertices.Length));
        Assert.That(triangles.Length, Is.GreaterThan(0));
        Assert.That(triangles.Length % 3, Is.EqualTo(0));

        for (int i = 0; i < vertices.Length; i++)
        {
            Assert.That(vertices[i].y, Is.EqualTo(0f).Within(0.0001f));
        }

        for (int t = 0; t < triangles.Length; t += 3)
        {
            Vector3 a = vertices[triangles[t]];
            Vector3 b = vertices[triangles[t + 1]];
            Vector3 c = vertices[triangles[t + 2]];
            Vector3 cross = Vector3.Cross(b - a, c - a);
            Assert.That(cross.magnitude, Is.GreaterThan(1e-8f), $"Degenerate triangle at index {t}");
            Assert.That(cross.normalized.y, Is.GreaterThan(0.999f), $"Triangle {t} normal does not point up");
        }
    }

    [Test]
    public void ToePads_FormSymmetricCatArcAheadOfMainPad()
    {
        List<Vector2[]> pads = SnowFootprintMesh.GetPadOutlines();
        Vector2 mainCenter = Centroid(pads[0]);
        Vector2 outerLeft = Centroid(pads[1]);
        Vector2 innerLeft = Centroid(pads[2]);
        Vector2 innerRight = Centroid(pads[3]);
        Vector2 outerRight = Centroid(pads[4]);

        Assert.That(outerLeft.y, Is.GreaterThan(mainCenter.y));
        Assert.That(innerLeft.y, Is.GreaterThan(mainCenter.y));
        Assert.That(innerRight.y, Is.GreaterThan(mainCenter.y));
        Assert.That(outerRight.y, Is.GreaterThan(mainCenter.y));

        Assert.That(innerLeft.y, Is.GreaterThan(outerLeft.y));
        Assert.That(innerRight.y, Is.GreaterThan(outerRight.y));

        Assert.That(Mathf.Abs(outerLeft.x), Is.GreaterThan(Mathf.Abs(innerLeft.x)));
        Assert.That(Mathf.Abs(outerRight.x), Is.GreaterThan(Mathf.Abs(innerRight.x)));

        Assert.That(outerLeft.x, Is.EqualTo(-outerRight.x).Within(0.0005f));
        Assert.That(outerLeft.y, Is.EqualTo(outerRight.y).Within(0.0005f));
        Assert.That(innerLeft.x, Is.EqualTo(-innerRight.x).Within(0.0005f));
        Assert.That(innerLeft.y, Is.EqualTo(innerRight.y).Within(0.0005f));
        Assert.That(mainCenter.x, Is.EqualTo(0f).Within(0.0005f));
    }

    [Test]
    public void PadOutlines_DoNotOverlap_LeavingVisibleSnowGaps()
    {
        List<Vector2[]> pads = SnowFootprintMesh.GetPadOutlines();
        for (int i = 0; i < pads.Count; i++)
        {
            for (int j = i + 1; j < pads.Count; j++)
            {
                foreach (Vector2 p in pads[i])
                {
                    Assert.That(IsPointInPolygon(p, pads[j]), Is.False, $"Pad {i} overlaps Pad {j}");
                }
                foreach (Vector2 p in pads[j])
                {
                    Assert.That(IsPointInPolygon(p, pads[i]), Is.False, $"Pad {j} overlaps Pad {i}");
                }

                float minDistance = MinimumPolygonDistance(pads[i], pads[j]);
                Assert.That(minDistance, Is.GreaterThanOrEqualTo(0.015f),
                    $"Gap between Pad {i} and Pad {j} is too small: {minDistance:F4} m");
            }
        }
    }

    [Test]
    public void BoundaryPoints_CoverPawBounds()
    {
        createdMesh = SnowFootprintMesh.Create();
        Vector3[] boundary = SnowFootprintMesh.CreateBoundaryPoints();

        Assert.That(boundary.Length, Is.EqualTo(8));
        float minX = float.PositiveInfinity;
        float maxX = float.NegativeInfinity;
        float minZ = float.PositiveInfinity;
        float maxZ = float.NegativeInfinity;

        for (int i = 0; i < boundary.Length; i++)
        {
            Assert.That(boundary[i].y, Is.EqualTo(0f).Within(0.0001f));
            minX = Mathf.Min(minX, boundary[i].x);
            maxX = Mathf.Max(maxX, boundary[i].x);
            minZ = Mathf.Min(minZ, boundary[i].z);
            maxZ = Mathf.Max(maxZ, boundary[i].z);
        }

        Bounds bounds = createdMesh.bounds;
        Assert.That(minX, Is.LessThanOrEqualTo(bounds.min.x + 0.005f));
        Assert.That(maxX, Is.GreaterThanOrEqualTo(bounds.max.x - 0.005f));
        Assert.That(minZ, Is.LessThanOrEqualTo(bounds.min.z + 0.005f));
        Assert.That(maxZ, Is.GreaterThanOrEqualTo(bounds.max.z - 0.005f));
    }

    private static Vector2 Centroid(Vector2[] poly)
    {
        Vector2 sum = Vector2.zero;
        for (int i = 0; i < poly.Length; i++) sum += poly[i];
        return sum / poly.Length;
    }

    private static bool IsPointInPolygon(Vector2 p, Vector2[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            Vector2 a = poly[i];
            Vector2 b = poly[j];
            if (((a.y > p.y) != (b.y > p.y)) &&
                (p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x))
            {
                inside = !inside;
            }
        }
        return inside;
    }

    private static float MinimumPolygonDistance(Vector2[] polyA, Vector2[] polyB)
    {
        float min = float.PositiveInfinity;
        for (int i = 0; i < polyA.Length; i++)
        {
            Vector2 a1 = polyA[i];
            Vector2 a2 = polyA[(i + 1) % polyA.Length];
            for (int j = 0; j < polyB.Length; j++)
            {
                Vector2 b1 = polyB[j];
                Vector2 b2 = polyB[(j + 1) % polyB.Length];
                min = Mathf.Min(min, SegmentToSegmentDistance(a1, a2, b1, b2));
            }
        }
        return min;
    }

    private static float SegmentToSegmentDistance(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2)
    {
        if (SegmentsIntersect(a1, a2, b1, b2)) return 0f;
        float d = PointToSegmentDistance(a1, b1, b2);
        d = Mathf.Min(d, PointToSegmentDistance(a2, b1, b2));
        d = Mathf.Min(d, PointToSegmentDistance(b1, a1, a2));
        d = Mathf.Min(d, PointToSegmentDistance(b2, a1, a2));
        return d;
    }

    private static float PointToSegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.sqrMagnitude;
        if (lenSq <= 1e-12f) return Vector2.Distance(p, a);
        float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
        return Vector2.Distance(p, a + ab * t);
    }

    private static bool SegmentsIntersect(Vector2 a1, Vector2 a2, Vector2 b1, Vector2 b2)
    {
        float d1 = Cross(b2 - b1, a1 - b1);
        float d2 = Cross(b2 - b1, a2 - b1);
        float d3 = Cross(a2 - a1, b1 - a1);
        float d4 = Cross(a2 - a1, b2 - a1);
        return ((d1 > 0f && d2 < 0f) || (d1 < 0f && d2 > 0f)) &&
               ((d3 > 0f && d4 < 0f) || (d3 < 0f && d4 > 0f));
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;
}
#endif
