using System.Collections.Generic;
using UnityEngine;

/// <summary>Determines the material at the contact point, not the whole ground object.</summary>
internal static class FootprintSnowSurface
{
    private static readonly Dictionary<TerrainData, bool[]> terrainSnowLayers = new();
    private static readonly Dictionary<Material, bool> materialIsSnow = new();
    private static readonly List<Material> materialBuffer = new(8);
    private const string Layer_00_WinterSnowPrimary = "Layer_00_WinterSnowPrimary";
    private const string Layer_01_PackedSnowTrail = "Layer_01_PackedSnowTrail";

    public static bool ContainsSnow(RaycastHit hit)
    {
        if (hit.collider is TerrainCollider terrain)
        {
            TerrainData data = terrain.terrainData;
            if (data == null || data.alphamapLayers == 0) return false;

            if (!terrainSnowLayers.TryGetValue(data, out bool[] isSnowLayer))
            {
                isSnowLayer = new bool[data.terrainLayers.Length];
                for (int i = 0; i < isSnowLayer.Length; i++)
                {
                    TerrainLayer layer = data.terrainLayers[i];
                    isSnowLayer[i] = layer != null && (layer.name == Layer_00_WinterSnowPrimary ||
                        layer.name == Layer_01_PackedSnowTrail);
                }
                terrainSnowLayers[data] = isSnowLayer;
            }

            Vector3 point = hit.point - terrain.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(point.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(point.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
            float snow = 0f;
            for (int i = 0; i < isSnowLayer.Length; i++)
            {
                if (isSnowLayer[i]) snow += weights[0, 0, i];
            }
            return snow >= 0.5f;
        }

        Renderer renderer = hit.collider.GetComponent<Renderer>();
        if (renderer == null) return false;

        int materialIndex = SubmeshIndexOf(hit);
        if (materialIndex < 0) return false;

        materialBuffer.Clear();
        renderer.GetSharedMaterials(materialBuffer);
        if (materialIndex >= materialBuffer.Count) return false;

        Material mat = materialBuffer[materialIndex];
        if (mat == null) return false;

        if (!materialIsSnow.TryGetValue(mat, out bool snowMat))
        {
            string name = mat.name.Replace(" (Instance)", "");
            snowMat = name == "M_Env_SnowGround" || name == "M_Env_SnowBank" ||
                name == "Station_SnowSurface" || name == "Station_Snow";
            materialIsSnow[mat] = snowMat;
        }
        return snowMat;
    }

    private static int SubmeshIndexOf(RaycastHit hit)
    {
        if (!(hit.collider is MeshCollider meshCollider) || meshCollider.sharedMesh == null || hit.triangleIndex < 0)
            return 0;

        Mesh mesh = meshCollider.sharedMesh;
        long index = (long)hit.triangleIndex * 3;
        long end = 0;
        for (int i = 0; i < mesh.subMeshCount; i++)
        {
            end += mesh.GetIndexCount(i);
            if (index < end) return i;
        }
        return -1;
    }

    /// <summary>Use to validate edge‑raycast results share the same ground patch.</summary>
    public static int GetSubmeshForCollider(RaycastHit hit)
    {
        return SubmeshIndexOf(hit);
    }
}