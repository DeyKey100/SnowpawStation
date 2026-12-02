using UnityEngine;

/// <summary>Determines the material at the contact point, not the whole ground object.</summary>
internal static class FootprintSnowSurface
{
    public static bool ContainsSnow(RaycastHit hit)
    {
        if (hit.collider is TerrainCollider terrain)
        {
            TerrainData data = terrain.terrainData;
            if (data == null || data.alphamapLayers == 0) return false;
            Vector3 point = hit.point - terrain.transform.position;
            int x = Mathf.Clamp(Mathf.FloorToInt(point.x / data.size.x * data.alphamapWidth), 0, data.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt(point.z / data.size.z * data.alphamapHeight), 0, data.alphamapHeight - 1);
            float[,,] weights = data.GetAlphamaps(x, z, 1, 1);
            TerrainLayer[] layers = data.terrainLayers;
            float snow = 0f;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i] != null && (layers[i].name == "Layer_00_WinterSnowPrimary" ||
                    layers[i].name == "Layer_01_PackedSnowTrail")) snow += weights[0, 0, i];
            }
            return snow >= 0.5f;
        }

        Renderer renderer = hit.collider.GetComponent<Renderer>();
        if (renderer == null) return false;
        Material[] materials = renderer.sharedMaterials;
        int materialIndex = 0;
        // Ground contains both mountain and snow submeshes. Never mark rock as snow.
        if (materials.Length > 1)
        {
            if (!(hit.collider is MeshCollider meshCollider) || meshCollider.sharedMesh == null || hit.triangleIndex < 0)
                return false;
            Mesh mesh = meshCollider.sharedMesh;
            long index = (long)hit.triangleIndex * 3;
            long end = 0;
            materialIndex = -1;
            for (int i = 0; i < mesh.subMeshCount; i++)
            {
                end += mesh.GetIndexCount(i);
                if (index < end) { materialIndex = i; break; }
            }
        }
        if (materialIndex < 0 || materialIndex >= materials.Length || materials[materialIndex] == null) return false;
        string name = materials[materialIndex].name.Replace(" (Instance)", "");
        return name == "M_Env_SnowGround" || name == "M_Env_SnowBank" ||
            name == "Station_SnowSurface" || name == "Station_Snow";
    }
}
