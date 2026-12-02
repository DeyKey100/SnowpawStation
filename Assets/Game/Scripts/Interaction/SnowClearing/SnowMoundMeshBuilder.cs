using UnityEngine;

/// <summary>
/// Строит и обновляет процедурный меш сугроба для <see cref="SnowPileInteractable"/>.
/// </summary>
internal static class SnowMoundMeshBuilder
{
    private const string MoundMeshName = "SnowPile_Mound_v3";

    public static void EnsureMesh(MeshFilter filter, int moundSegments, int moundRings, bool forceRebuild = false)
    {
        if (filter == null)
        {
            return;
        }

        Mesh current = filter.sharedMesh;
        if (!forceRebuild && current != null && current.name == MoundMeshName)
        {
            return;
        }

        Mesh moundMesh = CreateMoundMesh(moundSegments, moundRings);
        moundMesh.name = MoundMeshName;
        filter.sharedMesh = moundMesh;
    }

    private static Mesh CreateMoundMesh(int moundSegments, int moundRings)
    {
        int segments = Mathf.Clamp(moundSegments, 8, 24);
        int rings = Mathf.Clamp(moundRings, 2, 6);
        int vertexCount = rings * segments + 2;
        Vector3[] vertices = new Vector3[vertexCount];
        Vector2[] uv = new Vector2[vertexCount];
        int[] triangles = new int[rings * segments * 6];

        int vertexIndex = 0;
        for (int ring = 0; ring < rings; ring++)
        {
            float normalizedHeight = (float)ring / rings;
            float domeHeight = Mathf.Sin(normalizedHeight * Mathf.PI * 0.5f);
            float height = Mathf.Lerp(-0.5f, 0.5f, domeHeight);
            float radius = 0.5f * Mathf.Sqrt(Mathf.Max(0f, 1f - domeHeight * domeHeight));

            for (int segment = 0; segment < segments; segment++)
            {
                float angle = segment * Mathf.PI * 2f / segments;
                float irregularity = 1f + 0.035f * Mathf.Sin(segment * 3.17f + ring * 1.41f);
                vertices[vertexIndex] = new Vector3(
                    Mathf.Cos(angle) * radius * irregularity,
                    height,
                    Mathf.Sin(angle) * radius * irregularity);
                uv[vertexIndex] = new Vector2(segment / (float)segments, domeHeight);
                vertexIndex++;
            }
        }

        int topIndex = rings * segments;
        vertices[topIndex] = new Vector3(0f, 0.5f, 0f);
        uv[topIndex] = new Vector2(0.5f, 1f);

        int bottomCenterIndex = topIndex + 1;
        vertices[bottomCenterIndex] = new Vector3(0f, -0.5f, 0f);
        uv[bottomCenterIndex] = new Vector2(0.5f, 0f);

        int triangleIndex = 0;

        // Боковые грани: обход даёт нормали наружу.
        for (int ring = 0; ring < rings - 1; ring++)
        {
            int currentRingStart = ring * segments;
            int nextRingStart = (ring + 1) * segments;
            for (int segment = 0; segment < segments; segment++)
            {
                int nextSegment = (segment + 1) % segments;
                triangles[triangleIndex++] = currentRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + nextSegment;
                triangles[triangleIndex++] = currentRingStart + segment;
                triangles[triangleIndex++] = nextRingStart + nextSegment;
                triangles[triangleIndex++] = currentRingStart + nextSegment;
            }
        }

        // Верхняя крышка: полюс -> следующий сегмент -> текущий, нормали смотрят вверх (+Y).
        int topRingStart = (rings - 1) * segments;
        for (int segment = 0; segment < segments; segment++)
        {
            int nextSegment = (segment + 1) % segments;
            triangles[triangleIndex++] = topIndex;
            triangles[triangleIndex++] = topRingStart + nextSegment;
            triangles[triangleIndex++] = topRingStart + segment;
        }

        // Нижняя крышка: нормали смотрят вниз (-Y), чтобы меш был замкнутым.
        for (int segment = 0; segment < segments; segment++)
        {
            int nextSegment = (segment + 1) % segments;
            triangles[triangleIndex++] = bottomCenterIndex;
            triangles[triangleIndex++] = segment;
            triangles[triangleIndex++] = nextSegment;
        }

        Mesh mesh = new Mesh
        {
            vertices = vertices,
            triangles = triangles,
            uv = uv
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
