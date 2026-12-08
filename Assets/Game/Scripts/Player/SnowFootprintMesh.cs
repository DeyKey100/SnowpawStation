using System.Collections.Generic;
using UnityEngine;

public static class SnowFootprintMesh
{
    private const float MainPadInnerScale = 0.80f;
    private const float ToePadInnerScale = 0.86f;
    private const int ToeSegments = 8;

    private static readonly Vector2[] MainPadOutline =
    {
        new Vector2(-0.020f,  0.002f),
        new Vector2( 0.020f,  0.002f),
        new Vector2( 0.048f, -0.018f),
        new Vector2( 0.062f, -0.050f),
        new Vector2( 0.048f, -0.080f),
        new Vector2( 0.020f, -0.088f),
        new Vector2( 0.000f, -0.074f),
        new Vector2(-0.020f, -0.088f),
        new Vector2(-0.048f, -0.080f),
        new Vector2(-0.062f, -0.050f),
        new Vector2(-0.048f, -0.018f),
    };

    private static readonly Vector3[] BoundaryPoints =
    {
        new Vector3(-0.035f, 0f,  0.095f),
        new Vector3( 0.035f, 0f,  0.095f),
        new Vector3( 0.100f, 0f,  0.030f),
        new Vector3( 0.062f, 0f, -0.050f),
        new Vector3( 0.035f, 0f, -0.088f),
        new Vector3(-0.035f, 0f, -0.088f),
        new Vector3(-0.062f, 0f, -0.050f),
        new Vector3(-0.100f, 0f,  0.030f),
    };

    public static Mesh Create()
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var triangles = new List<int>();

        List<Vector2[]> pads = GetPadOutlines();
        for (int i = 0; i < pads.Count; i++)
        {
            float innerScale = i == 0 ? MainPadInnerScale : ToePadInnerScale;
            AddPolygon(pads[i], innerScale, vertices, colors, triangles);
        }

        var mesh = new Mesh { name = "LowPoly Snow Cat Paw" };
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    public static List<Vector2[]> GetPadOutlines()
    {
        return new List<Vector2[]>(5)
        {
            (Vector2[])MainPadOutline.Clone(),
            CreateOvalOutline(new Vector2(-0.078f, 0.026f), 0.020f, 0.027f, -28f),
            CreateOvalOutline(new Vector2(-0.031f, 0.066f), 0.021f, 0.029f, -10f),
            CreateOvalOutline(new Vector2( 0.031f, 0.066f), 0.021f, 0.029f,  10f),
            CreateOvalOutline(new Vector2( 0.078f, 0.026f), 0.020f, 0.027f,  28f),
        };
    }

    public static Vector3[] CreateBoundaryPoints()
    {
        return (Vector3[])BoundaryPoints.Clone();
    }

    private static Vector2[] CreateOvalOutline(Vector2 center, float radiusX, float radiusZ, float angleDegrees)
    {
        var outline = new Vector2[ToeSegments];
        float rad = angleDegrees * Mathf.Deg2Rad;
        float cos = Mathf.Cos(rad);
        float sin = Mathf.Sin(rad);
        for (int i = 0; i < ToeSegments; i++)
        {
            float theta = i * (2f * Mathf.PI) / ToeSegments;
            float lx = Mathf.Sin(theta) * radiusX;
            float lz = Mathf.Cos(theta) * radiusZ;
            float rx = lx * cos + lz * sin;
            float rz = -lx * sin + lz * cos;
            outline[i] = new Vector2(center.x + rx, center.y + rz);
        }
        return outline;
    }

    private static void AddPolygon(Vector2[] outline, float innerScale, List<Vector3> vertices, List<Color> colors, List<int> triangles)
    {
        Vector2 center = Vector2.zero;
        foreach (Vector2 p in outline) center += p;
        center /= outline.Length;
        int start = vertices.Count;
        // A narrow pale angular rim suggests pressed snow without deforming the terrain.
        for (int ring = 0; ring < 2; ring++)
        {
            float scale = ring == 0 ? 1f : innerScale;
            Color color = ring == 0 ? new Color(1.25f, 1.25f, 1.25f, 0.3f) : Color.white;
            foreach (Vector2 p in outline)
            {
                Vector2 v = Vector2.Lerp(center, p, scale);
                vertices.Add(new Vector3(v.x, 0f, v.y));
                colors.Add(color);
            }
        }

        int n = outline.Length;
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            triangles.AddRange(new[]
            {
                start + i, start + next, start + n + i,
                start + next, start + n + next, start + n + i,
            });
        }

        int centerIndex = vertices.Count;
        vertices.Add(new Vector3(center.x, 0f, center.y));
        colors.Add(Color.white);
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            triangles.AddRange(new[] { centerIndex, start + n + i, start + n + next });
        }
    }
}
