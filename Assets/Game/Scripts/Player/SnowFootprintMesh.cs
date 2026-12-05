using System.Collections.Generic;
using UnityEngine;

internal static class SnowFootprintMesh
{
    public static Mesh Create()
    {
        var vertices = new List<Vector3>();
        var colors = new List<Color>();
        var triangles = new List<int>();
        // Hard-edged toe and separate heel, 14 x 26 cm. No soft decal texture.
        AddPolygon(new[] {
            new Vector2(-0.045f, 0.13f), new Vector2(0.045f, 0.13f),
            new Vector2(0.07f, 0.095f), new Vector2(0.06f, -0.015f),
            new Vector2(-0.06f, -0.015f), new Vector2(-0.07f, 0.095f)
        }, vertices, colors, triangles);
        AddPolygon(new[] {
            new Vector2(-0.05f, -0.045f), new Vector2(0.05f, -0.045f),
            new Vector2(0.05f, -0.11f), new Vector2(0.03f, -0.13f),
            new Vector2(-0.03f, -0.13f), new Vector2(-0.05f, -0.11f)
        }, vertices, colors, triangles);
        var mesh = new Mesh { name = "LowPoly Snow Sole" };
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddPolygon(Vector2[] outline, List<Vector3> vertices, List<Color> colors, List<int> triangles)
    {
        Vector2 center = Vector2.zero;
        foreach (Vector2 p in outline) center += p;
        center /= outline.Length;
        int start = vertices.Count;
        // A narrow pale angular rim suggests pressed snow without deforming the terrain.
        for (int ring = 0; ring < 2; ring++)
        {
            foreach (Vector2 p in outline)
            {
                Vector2 v = Vector2.Lerp(center, p, ring == 0 ? 1f : 0.78f);
                vertices.Add(new Vector3(v.x, 0f, v.y));
                colors.Add(ring == 0 ? new Color(1.25f, 1.25f, 1.25f, 0.3f) : Color.white);
            }
        }
        int n = outline.Length;
        for (int i = 0; i < n; i++)
        {
            int next = (i + 1) % n;
            triangles.AddRange(new[] { start + i, start + next, start + n + i,
                start + next, start + n + next, start + n + i });
        }
        for (int i = 1; i < n - 1; i++)
            triangles.AddRange(new[] { start + n, start + n + i, start + n + i + 1 });
    }
}
