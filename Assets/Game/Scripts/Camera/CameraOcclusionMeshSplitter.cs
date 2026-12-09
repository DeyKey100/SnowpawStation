using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Разбивает составной статичный меш (например, заправку со столбами и навесом
/// или единый меш четырёх топливных колонок) на отдельные дочерние объекты по частям
/// на этапе инициализации. Это позволяет делать полупрозрачной только ту конкретную
/// колонку или столб, которые реально перекрывают камеру игрока, не затрагивая остальные.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-50)]
public sealed class CameraOcclusionMeshSplitter : MonoBehaviour
{
    [SerializeField, Min(0f), Tooltip("Допустимый зазор в мировых метрах для объединения соседних островов меша в одну деталь (0 — только топологически связанные части).")]
    private float mergeGap;

    [SerializeField, Min(0f), Tooltip("Плоские части ниже этой высоты у земли (например, бордюры островков) помечаются как игнорируемые для прозрачности.")]
    private float ignoreFlatGroundHeight = 0.15f;

    [SerializeField, Tooltip("Максимальная мировая высота верха плоской части, чтобы считать её напольной/бордюром.")]
    private float flatGroundMaxY = 1.0f;

    [SerializeField, Tooltip("Дополнительные рендереры (например, светильники stat_lamp), которые нужно привязать только к верхней крыше/навесу, а не к столбам.")]
    private Renderer[] linkedRoofRenderers = Array.Empty<Renderer>();

    private readonly List<GameObject> generatedParts = new List<GameObject>();
    private readonly List<Mesh> generatedMeshes = new List<Mesh>();

    public bool IsSplit => generatedParts.Count > 0;
    public int PartCount => generatedParts.Count;
    public IReadOnlyList<GameObject> GeneratedParts => generatedParts;

    public void Configure(float mergeGapMeters, float flatGroundHeight = 0.15f, params Renderer[] roofLinked)
    {
        mergeGap = Mathf.Max(0f, mergeGapMeters);
        ignoreFlatGroundHeight = Mathf.Max(0f, flatGroundHeight);
        linkedRoofRenderers = roofLinked ?? Array.Empty<Renderer>();
    }

    private void Awake()
    {
        SplitNow();
    }

    private void OnDestroy()
    {
        for (int i = 0; i < generatedMeshes.Count; i++)
        {
            Mesh mesh = generatedMeshes[i];
            if (mesh == null)
            {
                continue;
            }

            if (Application.isPlaying)
            {
                Destroy(mesh);
            }
            else
            {
                DestroyImmediate(mesh);
            }
        }

        generatedMeshes.Clear();
        generatedParts.Clear();
    }

    /// <summary>
    /// Разбивает исходный меш на независимые дочерние детали. Идемпотентен.
    /// </summary>
    public bool SplitNow()
    {
        if (generatedParts.Count > 0)
        {
            return true;
        }

        MeshFilter filter = GetComponent<MeshFilter>();
        MeshRenderer sourceRenderer = GetComponent<MeshRenderer>();
        if (filter == null || sourceRenderer == null || filter.sharedMesh == null)
        {
            return false;
        }

        Mesh sourceMesh = filter.sharedMesh;
        if (!sourceMesh.isReadable)
        {
            Debug.LogWarning(
                $"[{nameof(CameraOcclusionMeshSplitter)}] Меш '{sourceMesh.name}' на '{name}' недоступен для чтения (Read/Write выключен) — разбиение пропущено.",
                this);
            return false;
        }

        int subMeshCount = sourceMesh.subMeshCount;
        if (subMeshCount <= 0)
        {
            return false;
        }

        Vector3[] vertices = sourceMesh.vertices;
        if (vertices == null || vertices.Length == 0)
        {
            return false;
        }

        Vector3[] normals = sourceMesh.normals;
        Vector4[] tangents = sourceMesh.tangents;
        Vector2[] uv = sourceMesh.uv;
        Vector2[] uv2 = sourceMesh.uv2;
        Color[] colors = sourceMesh.colors;

        int[][] subMeshTriangles = new int[subMeshCount][];
        int totalTriIndices = 0;
        for (int s = 0; s < subMeshCount; s++)
        {
            subMeshTriangles[s] = sourceMesh.GetTriangles(s);
            totalTriIndices += subMeshTriangles[s].Length;
        }

        if (totalTriIndices < 3)
        {
            return false;
        }

        Matrix4x4 localToWorld = transform.localToWorldMatrix;
        Vector3[] worldPositions = new Vector3[vertices.Length];
        int[] weldedIds = new int[vertices.Length];
        Dictionary<Vector3Int, int> weldMap = new Dictionary<Vector3Int, int>(vertices.Length);
        int uniquePositions = 0;

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 worldPos = localToWorld.MultiplyPoint3x4(vertices[i]);
            worldPositions[i] = worldPos;
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(worldPos.x * 1000f),
                Mathf.RoundToInt(worldPos.y * 1000f),
                Mathf.RoundToInt(worldPos.z * 1000f));
            if (!weldMap.TryGetValue(key, out int id))
            {
                id = uniquePositions++;
                weldMap.Add(key, id);
            }

            weldedIds[i] = id;
        }

        int[] vertexParent = new int[uniquePositions];
        for (int i = 0; i < uniquePositions; i++)
        {
            vertexParent[i] = i;
        }

        for (int s = 0; s < subMeshCount; s++)
        {
            int[] tris = subMeshTriangles[s];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int a = weldedIds[tris[t]];
                int b = weldedIds[tris[t + 1]];
                int c = weldedIds[tris[t + 2]];
                Union(vertexParent, a, b);
                Union(vertexParent, b, c);
            }
        }

        Dictionary<int, int> rootToIsland = new Dictionary<int, int>();
        List<Bounds> islandBounds = new List<Bounds>();

        for (int s = 0; s < subMeshCount; s++)
        {
            int[] tris = subMeshTriangles[s];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];
                int root = Find(vertexParent, weldedIds[i0]);

                if (!rootToIsland.TryGetValue(root, out int islandIndex))
                {
                    islandIndex = islandBounds.Count;
                    rootToIsland.Add(root, islandIndex);
                    Bounds b = new Bounds(worldPositions[i0], Vector3.zero);
                    b.Encapsulate(worldPositions[i1]);
                    b.Encapsulate(worldPositions[i2]);
                    islandBounds.Add(b);
                }
                else
                {
                    Bounds b = islandBounds[islandIndex];
                    b.Encapsulate(worldPositions[i0]);
                    b.Encapsulate(worldPositions[i1]);
                    b.Encapsulate(worldPositions[i2]);
                    islandBounds[islandIndex] = b;
                }
            }
        }

        int islandCount = islandBounds.Count;
        if (islandCount <= 1)
        {
            return false;
        }

        int[] islandParent = new int[islandCount];
        for (int i = 0; i < islandCount; i++)
        {
            islandParent[i] = i;
        }

        if (mergeGap > 0f)
        {
            for (int i = 0; i < islandCount; i++)
            {
                Bounds expandedA = islandBounds[i];
                expandedA.Expand(mergeGap);
                for (int j = i + 1; j < islandCount; j++)
                {
                    Bounds expandedB = islandBounds[j];
                    expandedB.Expand(mergeGap);
                    if (expandedA.Intersects(expandedB))
                    {
                        Union(islandParent, i, j);
                    }
                }
            }
        }

        Dictionary<int, int> islandRootToCluster = new Dictionary<int, int>();
        List<List<int>[]> clusterSubMeshes = new List<List<int>[]>();
        List<Bounds> clusterBounds = new List<Bounds>();

        for (int i = 0; i < islandCount; i++)
        {
            int root = Find(islandParent, i);
            if (!islandRootToCluster.TryGetValue(root, out int clusterIndex))
            {
                clusterIndex = clusterSubMeshes.Count;
                islandRootToCluster.Add(root, clusterIndex);

                List<int>[] subLists = new List<int>[subMeshCount];
                for (int s = 0; s < subMeshCount; s++)
                {
                    subLists[s] = new List<int>();
                }

                clusterSubMeshes.Add(subLists);
                clusterBounds.Add(islandBounds[i]);
            }
            else
            {
                Bounds merged = clusterBounds[clusterIndex];
                merged.Encapsulate(islandBounds[i]);
                clusterBounds[clusterIndex] = merged;
            }
        }

        int clusterCount = clusterSubMeshes.Count;
        if (clusterCount <= 1)
        {
            return false;
        }

        for (int s = 0; s < subMeshCount; s++)
        {
            int[] tris = subMeshTriangles[s];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t];
                int i1 = tris[t + 1];
                int i2 = tris[t + 2];
                int islandIndex = rootToIsland[Find(vertexParent, weldedIds[i0])];
                int clusterIndex = islandRootToCluster[Find(islandParent, islandIndex)];

                List<int> targetList = clusterSubMeshes[clusterIndex][s];
                targetList.Add(i0);
                targetList.Add(i1);
                targetList.Add(i2);
            }
        }

        MeshCollider sourceCollider = GetComponent<MeshCollider>();
        bool copyCollider = sourceCollider != null && sourceCollider.enabled;
        Material[] sharedMaterials = sourceRenderer.sharedMaterials;

        bool hasNormals = normals != null && normals.Length == vertices.Length;
        bool hasTangents = tangents != null && tangents.Length == vertices.Length;
        bool hasUv = uv != null && uv.Length == vertices.Length;
        bool hasUv2 = uv2 != null && uv2.Length == vertices.Length;
        bool hasColors = colors != null && colors.Length == vertices.Length;

        int roofPartIndex = -1;
        float bestElevatedArea = -1f;
        int fallbackHighestIndex = -1;
        float fallbackHighestY = float.MinValue;

        for (int c = 0; c < clusterCount; c++)
        {
            Mesh partMesh = BuildClusterMesh(
                $"{sourceMesh.name}_Part_{c}",
                clusterSubMeshes[c],
                vertices,
                hasNormals ? normals : null,
                hasTangents ? tangents : null,
                hasUv ? uv : null,
                hasUv2 ? uv2 : null,
                hasColors ? colors : null,
                out int triIndexCount);

            if (partMesh == null)
            {
                continue;
            }

            generatedMeshes.Add(partMesh);

            GameObject partGo = new GameObject($"{name}_Part_{c}");
            partGo.layer = gameObject.layer;
            partGo.tag = gameObject.tag;
            Transform partTransform = partGo.transform;
            partTransform.SetParent(transform, false);
            partTransform.localPosition = Vector3.zero;
            partTransform.localRotation = Quaternion.identity;
            partTransform.localScale = Vector3.one;

            MeshFilter partFilter = partGo.AddComponent<MeshFilter>();
            partFilter.sharedMesh = partMesh;

            MeshRenderer partRenderer = partGo.AddComponent<MeshRenderer>();
            partRenderer.sharedMaterials = sharedMaterials;
            partRenderer.shadowCastingMode = sourceRenderer.shadowCastingMode;
            partRenderer.receiveShadows = sourceRenderer.receiveShadows;
            partRenderer.lightProbeUsage = sourceRenderer.lightProbeUsage;
            partRenderer.reflectionProbeUsage = sourceRenderer.reflectionProbeUsage;
            partRenderer.renderingLayerMask = sourceRenderer.renderingLayerMask;
            partRenderer.motionVectorGenerationMode = sourceRenderer.motionVectorGenerationMode;

            if (copyCollider && triIndexCount >= 3)
            {
                MeshCollider partCollider = partGo.AddComponent<MeshCollider>();
                partCollider.sharedMaterial = sourceCollider.sharedMaterial;
                partCollider.convex = sourceCollider.convex;
                partCollider.isTrigger = sourceCollider.isTrigger;
                partCollider.sharedMesh = partMesh;
            }

            Bounds worldBounds = clusterBounds[c];
            if (ignoreFlatGroundHeight > 0f &&
                worldBounds.size.y <= ignoreFlatGroundHeight &&
                worldBounds.max.y <= flatGroundMaxY)
            {
                CameraOcclusionTarget ignoreTarget = partGo.AddComponent<CameraOcclusionTarget>();
                ignoreTarget.Configure(true);
            }

            int createdIndex = generatedParts.Count;
            generatedParts.Add(partGo);

            if (worldBounds.min.y > 2.0f)
            {
                float horizontalArea = worldBounds.size.x * worldBounds.size.z;
                if (horizontalArea > bestElevatedArea)
                {
                    bestElevatedArea = horizontalArea;
                    roofPartIndex = createdIndex;
                }
            }

            if (worldBounds.center.y > fallbackHighestY)
            {
                fallbackHighestY = worldBounds.center.y;
                fallbackHighestIndex = createdIndex;
            }
        }

        if (generatedParts.Count <= 1)
        {
            return false;
        }

        if (linkedRoofRenderers != null && linkedRoofRenderers.Length > 0)
        {
            int chosenRoof = roofPartIndex >= 0 ? roofPartIndex : fallbackHighestIndex;
            if (chosenRoof >= 0 && chosenRoof < generatedParts.Count)
            {
                GameObject roofGo = generatedParts[chosenRoof];
                CameraOcclusionTarget roofTarget = roofGo.GetComponent<CameraOcclusionTarget>();
                if (roofTarget == null)
                {
                    roofTarget = roofGo.AddComponent<CameraOcclusionTarget>();
                }

                roofTarget.Configure(false, linkedRoofRenderers);
            }
        }

        sourceRenderer.enabled = false;
        if (sourceCollider != null)
        {
            sourceCollider.enabled = false;
        }

        return true;
    }

    private static Mesh BuildClusterMesh(
        string meshName,
        List<int>[] subLists,
        Vector3[] srcVertices,
        Vector3[] srcNormals,
        Vector4[] srcTangents,
        Vector2[] srcUv,
        Vector2[] srcUv2,
        Color[] srcColors,
        out int totalTriIndices)
    {
        totalTriIndices = 0;
        for (int s = 0; s < subLists.Length; s++)
        {
            totalTriIndices += subLists[s].Count;
        }

        if (totalTriIndices < 3)
        {
            return null;
        }

        Dictionary<int, int> remap = new Dictionary<int, int>();
        List<Vector3> dstVertices = new List<Vector3>();
        List<Vector3> dstNormals = srcNormals != null ? new List<Vector3>() : null;
        List<Vector4> dstTangents = srcTangents != null ? new List<Vector4>() : null;
        List<Vector2> dstUv = srcUv != null ? new List<Vector2>() : null;
        List<Vector2> dstUv2 = srcUv2 != null ? new List<Vector2>() : null;
        List<Color> dstColors = srcColors != null ? new List<Color>() : null;

        int[][] dstTris = new int[subLists.Length][];
        for (int s = 0; s < subLists.Length; s++)
        {
            List<int> srcIndices = subLists[s];
            int[] mapped = new int[srcIndices.Count];
            for (int i = 0; i < srcIndices.Count; i++)
            {
                int oldIndex = srcIndices[i];
                if (!remap.TryGetValue(oldIndex, out int newIndex))
                {
                    newIndex = dstVertices.Count;
                    remap.Add(oldIndex, newIndex);
                    dstVertices.Add(srcVertices[oldIndex]);
                    dstNormals?.Add(srcNormals[oldIndex]);
                    dstTangents?.Add(srcTangents[oldIndex]);
                    dstUv?.Add(srcUv[oldIndex]);
                    dstUv2?.Add(srcUv2[oldIndex]);
                    dstColors?.Add(srcColors[oldIndex]);
                }

                mapped[i] = newIndex;
            }

            dstTris[s] = mapped;
        }

        Mesh mesh = new Mesh
        {
            name = meshName,
            hideFlags = HideFlags.DontSave
        };

        if (dstVertices.Count > 65535)
        {
            mesh.indexFormat = IndexFormat.UInt32;
        }

        mesh.SetVertices(dstVertices);
        if (dstNormals != null)
        {
            mesh.SetNormals(dstNormals);
        }

        if (dstTangents != null)
        {
            mesh.SetTangents(dstTangents);
        }

        if (dstUv != null)
        {
            mesh.SetUVs(0, dstUv);
        }

        if (dstUv2 != null)
        {
            mesh.SetUVs(1, dstUv2);
        }

        if (dstColors != null)
        {
            mesh.SetColors(dstColors);
        }

        mesh.subMeshCount = subLists.Length;
        for (int s = 0; s < subLists.Length; s++)
        {
            mesh.SetTriangles(dstTris[s], s, false);
        }

        mesh.RecalculateBounds();
        return mesh;
    }

    private static int Find(int[] parent, int x)
    {
        while (parent[x] != x)
        {
            parent[x] = parent[parent[x]];
            x = parent[x];
        }

        return x;
    }

    private static void Union(int[] parent, int a, int b)
    {
        int ra = Find(parent, a);
        int rb = Find(parent, b);
        if (ra != rb)
        {
            parent[ra] = rb;
        }
    }
}
