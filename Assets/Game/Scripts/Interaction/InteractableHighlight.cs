using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Тонкая жёлтая обводка по граням предмета, с которым пора повзаимодействовать.
/// Рисуется поверх пикселизированного кадра (после BayerDitherFeature) с проверкой
/// глубины сцены, чтобы грани были толщиной ~1.6 px и не раздувались до пиксельных блоков.
/// Включается снаружи через <see cref="SetHighlighted"/>; пульсирует полным включением и выключением.
/// </summary>
[DisallowMultipleComponent]
public sealed class InteractableHighlight : MonoBehaviour
{
    private const string OutlineResourceName = "InteractableOutline";
    private const string OutlineShaderName = "Snowpaw/Interactable Outline";
    private const float FadeOutSpeed = 4f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LineWidthId = Shader.PropertyToID("_LineWidthPx");
    private static readonly int DepthBiasId = Shader.PropertyToID("_DepthBias");

    [Header("Edge Outline")]
    [SerializeField] private Color glowColor = new Color(1f, 0.90f, 0.22f, 1f);
    [Tooltip("Толщина линии по граням в пикселях (для 1080p).")]
    [SerializeField, Range(0.8f, 4f)] private float lineWidthPixels = 1.6f;
    [Tooltip("Сдвиг линии к камере (метры), чтобы грань не утопала в поверхности.")]
    [SerializeField, Range(0.002f, 0.03f)] private float depthBias = 0.012f;
    [Tooltip("Минимальный угол между гранями для обводки ребра.")]
    [SerializeField, Range(5f, 89f)] private float creaseAngle = 25f;
    [Tooltip("Полный цикл пульсации (сек): включение → горит → выключение → пауза в выключенном состоянии.")]
    [SerializeField, Min(0.4f)] private float pulsePeriod = 1.6f;
    [Tooltip("Сколько циклов включения/выключения проиграть перед отключением (0 — бесконечно).")]
    [SerializeField, Min(0)] private int maxCycles = 2;

    [Tooltip("Части с таким текстом в имени не подсвечиваются (например, крюк на стене).")]
    [SerializeField] private string[] excludeNameParts = new string[0];

    private sealed class Part
    {
        public MeshRenderer Renderer;
        public Mesh EdgeMesh;
    }

    private struct DrawItem
    {
        public Mesh Mesh;
        public Matrix4x4 Matrix;
        public Color Color;
        public float Alpha;
        public float LineWidthPx;
        public float DepthBias;
    }

    private struct EdgeKey : IEquatable<EdgeKey>
    {
        public readonly int A;
        public readonly int B;

        public EdgeKey(int v0, int v1)
        {
            if (v0 < v1)
            {
                A = v0;
                B = v1;
            }
            else
            {
                A = v1;
                B = v0;
            }
        }

        public bool Equals(EdgeKey other) => A == other.A && B == other.B;
        public override int GetHashCode() => (A * 397) ^ B;
    }

    private struct EdgeAccum
    {
        public Vector3 PosA;
        public Vector3 PosB;
        public Vector3 Normal1;
        public Vector3 Third1;
        public Vector3 Normal2;
        public Vector3 Third2;
        public int TriCount;
    }

    private static readonly List<InteractableHighlight> ActiveHighlights = new List<InteractableHighlight>();
    private static readonly List<DrawItem> FrameDraws = new List<DrawItem>();
    private static bool hookSubscribed;
    private static Material sharedMaterial;
    private static EdgeHighlightPass sharedPass;

    private readonly List<Part> parts = new List<Part>();
    private bool built;
    private bool wanted;
    private float pulseTimer;

    public bool IsHighlighted => wanted;
    public float CurrentAlpha { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        if (hookSubscribed)
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            hookSubscribed = false;
        }

        ActiveHighlights.Clear();
        FrameDraws.Clear();
        if (sharedMaterial != null)
        {
            DestroyImmediate(sharedMaterial);
            sharedMaterial = null;
        }

        sharedPass = null;
    }

    /// <summary>Части с этим текстом в имени не получат обводку.</summary>
    public void SetExcludedNameParts(params string[] nameParts)
    {
        excludeNameParts = nameParts ?? new string[0];
    }

    /// <summary>Задать число циклов включения/выключения перед автоотключением (0 — бесконечно).</summary>
    public void SetMaxCycles(int cycles)
    {
        maxCycles = Mathf.Max(0, cycles);
    }

    /// <summary>Включить/выключить пульсирующую обводку. instant — сразу на пик яркости или сразу погасить.</summary>
    public void SetHighlighted(bool value, bool instant = false)
    {
        if (value && !built)
        {
            Build();
        }

        bool changed = wanted != value;
        wanted = value;
        if (value)
        {
            if (changed || instant)
            {
                pulseTimer = instant ? 0.35f * Mathf.Max(0.4f, pulsePeriod) : 0f;
                CurrentAlpha = EvaluatePulse(pulseTimer);
            }
        }
        else if (instant)
        {
            CurrentAlpha = 0f;
        }
    }

    private void OnEnable()
    {
        if (!ActiveHighlights.Contains(this))
        {
            ActiveHighlights.Add(this);
        }

        UpdateRenderHook();
    }

    private void OnDisable()
    {
        CurrentAlpha = 0f;
        ActiveHighlights.Remove(this);
        UpdateRenderHook();
    }

    private void Update()
    {
        if (wanted)
        {
            pulseTimer += Time.deltaTime;
            float period = Mathf.Max(0.4f, pulsePeriod);
            if (maxCycles > 0 && pulseTimer >= maxCycles * period)
            {
                wanted = false;
                CurrentAlpha = 0f;
                return;
            }

            CurrentAlpha = EvaluatePulse(pulseTimer);
        }
        else if (CurrentAlpha > 0f)
        {
            CurrentAlpha = Mathf.MoveTowards(CurrentAlpha, 0f, FadeOutSpeed * Time.deltaTime);
        }
    }

    private void OnDestroy()
    {
        ActiveHighlights.Remove(this);
        UpdateRenderHook();

        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].EdgeMesh != null)
            {
                Destroy(parts[i].EdgeMesh);
            }
        }

        parts.Clear();
    }

    private float EvaluatePulse(float timer)
    {
        float phase = Mathf.Repeat(timer / Mathf.Max(0.4f, pulsePeriod), 1f);
        if (phase < 0.25f)
        {
            return Mathf.SmoothStep(0f, 1f, phase / 0.25f);
        }

        if (phase < 0.48f)
        {
            return 1f;
        }

        if (phase < 0.73f)
        {
            return Mathf.SmoothStep(1f, 0f, (phase - 0.48f) / 0.25f);
        }

        return 0f;
    }

    private void Build()
    {
        built = true;

        MeshRenderer[] renderers = GetComponentsInChildren<MeshRenderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            MeshRenderer mr = renderers[i];
            if (mr == null || IsExcluded(mr.name) ||
                !mr.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
            {
                continue;
            }

            float mirrorSign = ComputeMirrorSign(mr.transform.localToWorldMatrix);
            Mesh edgeMesh = BuildEdgeMesh(filter.sharedMesh, creaseAngle, mirrorSign);
            if (edgeMesh == null)
            {
                continue;
            }

            parts.Add(new Part
            {
                Renderer = mr,
                EdgeMesh = edgeMesh
            });
        }
    }

    private static float ComputeMirrorSign(Matrix4x4 matrix)
    {
        Vector3 x = matrix.GetColumn(0);
        Vector3 y = matrix.GetColumn(1);
        Vector3 z = matrix.GetColumn(2);
        return Vector3.Dot(Vector3.Cross(x, y), z) < 0f ? -1f : 1f;
    }

    private static Mesh BuildEdgeMesh(Mesh source, float creaseDeg, float mirrorSign)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector4> tangents = new List<Vector4>();
        List<Vector4> uvs = new List<Vector4>();
        List<int> indices = new List<int>();

        if (!source.isReadable)
        {
            AppendBoundsEdges(source.bounds, mirrorSign, verts, normals, tangents, uvs, indices);
        }
        else
        {
            Vector3[] srcVertices = source.vertices;
            int[] mergedIds = MergePositions(srcVertices);
            Dictionary<EdgeKey, EdgeAccum> edges = new Dictionary<EdgeKey, EdgeAccum>();

            for (int s = 0; s < source.subMeshCount; s++)
            {
                int[] tris = source.GetTriangles(s);
                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    Vector3 p0 = srcVertices[i0];
                    Vector3 p1 = srcVertices[i1];
                    Vector3 p2 = srcVertices[i2];

                    Vector3 cross = Vector3.Cross(p1 - p0, p2 - p0);
                    if (cross.sqrMagnitude < 1e-10f)
                    {
                        continue;
                    }

                    Vector3 normal = cross.normalized;
                    AccumulateEdge(edges, srcVertices, mergedIds, i0, i1, i2, normal);
                    AccumulateEdge(edges, srcVertices, mergedIds, i1, i2, i0, normal);
                    AccumulateEdge(edges, srcVertices, mergedIds, i2, i0, i1, normal);
                }
            }

            float cosThreshold = Mathf.Cos(creaseDeg * Mathf.Deg2Rad);
            foreach (KeyValuePair<EdgeKey, EdgeAccum> pair in edges)
            {
                EdgeAccum e = pair.Value;
                bool isBoundary = e.TriCount == 1;
                if (!isBoundary && Vector3.Dot(e.Normal1, e.Normal2) >= cosThreshold)
                {
                    continue;
                }

                Vector3 c1 = OrientThirdPoint(e.PosA, e.PosB, e.Third1, e.Normal1);
                Vector3 c2 = isBoundary ? c1 : OrientThirdPoint(e.PosA, e.PosB, e.Third2, e.Normal2);
                AppendEdgeQuad(e.PosA, e.PosB, c1, c2, mirrorSign, verts, normals, tangents, uvs, indices);
            }
        }

        if (verts.Count == 0)
        {
            return null;
        }

        Mesh mesh = new Mesh
        {
            name = $"{source.name}_EdgeOutline"
        };
        if (verts.Count > 65535)
        {
            mesh.indexFormat = IndexFormat.UInt32;
        }

        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetTangents(tangents);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(indices, 0, true);
        mesh.bounds = source.bounds;
        return mesh;
    }

    private static int[] MergePositions(Vector3[] vertices)
    {
        int[] ids = new int[vertices.Length];
        Dictionary<Vector3Int, int> map = new Dictionary<Vector3Int, int>(vertices.Length);
        int nextId = 0;

        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 v = vertices[i];
            Vector3Int key = new Vector3Int(
                Mathf.RoundToInt(v.x * 10000f),
                Mathf.RoundToInt(v.y * 10000f),
                Mathf.RoundToInt(v.z * 10000f));

            if (!map.TryGetValue(key, out int id))
            {
                id = nextId++;
                map.Add(key, id);
            }

            ids[i] = id;
        }

        return ids;
    }

    private static void AccumulateEdge(
        Dictionary<EdgeKey, EdgeAccum> edges,
        Vector3[] vertices,
        int[] mergedIds,
        int vA,
        int vB,
        int vOpp,
        Vector3 normal)
    {
        int idA = mergedIds[vA];
        int idB = mergedIds[vB];
        if (idA == idB)
        {
            return;
        }

        EdgeKey key = new EdgeKey(idA, idB);
        if (!edges.TryGetValue(key, out EdgeAccum accum))
        {
            accum = new EdgeAccum
            {
                PosA = idA < idB ? vertices[vA] : vertices[vB],
                PosB = idA < idB ? vertices[vB] : vertices[vA],
                Normal1 = normal,
                Third1 = vertices[vOpp],
                TriCount = 1
            };
            edges.Add(key, accum);
            return;
        }

        if (accum.TriCount == 1)
        {
            accum.Normal2 = normal;
            accum.Third2 = vertices[vOpp];
        }

        accum.TriCount++;
        edges[key] = accum;
    }

    private static Vector3 OrientThirdPoint(Vector3 a, Vector3 b, Vector3 c, Vector3 desiredNormal)
    {
        Vector3 cross = Vector3.Cross(b - a, c - a);
        return Vector3.Dot(cross, desiredNormal) < 0f ? a - (c - a) : c;
    }

    private static void AppendBoundsEdges(
        Bounds bounds,
        float mirrorSign,
        List<Vector3> verts,
        List<Vector3> normals,
        List<Vector4> tangents,
        List<Vector4> uvs,
        List<int> indices)
    {
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        Vector3[] c =
        {
            new Vector3(min.x, min.y, min.z),
            new Vector3(max.x, min.y, min.z),
            new Vector3(max.x, min.y, max.z),
            new Vector3(min.x, min.y, max.z),
            new Vector3(min.x, max.y, min.z),
            new Vector3(max.x, max.y, min.z),
            new Vector3(max.x, max.y, max.z),
            new Vector3(min.x, max.y, max.z)
        };

        AppendBoundsEdge(c[0], c[1], c[2], c[4], Vector3.down, Vector3.back, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[1], c[2], c[0], c[5], Vector3.down, Vector3.right, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[2], c[3], c[1], c[6], Vector3.down, Vector3.forward, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[3], c[0], c[2], c[7], Vector3.down, Vector3.left, mirrorSign, verts, normals, tangents, uvs, indices);

        AppendBoundsEdge(c[4], c[5], c[6], c[0], Vector3.up, Vector3.back, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[5], c[6], c[4], c[1], Vector3.up, Vector3.right, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[6], c[7], c[5], c[2], Vector3.up, Vector3.forward, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[7], c[4], c[6], c[3], Vector3.up, Vector3.left, mirrorSign, verts, normals, tangents, uvs, indices);

        AppendBoundsEdge(c[0], c[4], c[1], c[3], Vector3.back, Vector3.left, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[1], c[5], c[2], c[0], Vector3.right, Vector3.back, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[2], c[6], c[3], c[1], Vector3.forward, Vector3.right, mirrorSign, verts, normals, tangents, uvs, indices);
        AppendBoundsEdge(c[3], c[7], c[0], c[2], Vector3.left, Vector3.forward, mirrorSign, verts, normals, tangents, uvs, indices);
    }

    private static void AppendBoundsEdge(
        Vector3 a,
        Vector3 b,
        Vector3 t1,
        Vector3 t2,
        Vector3 n1,
        Vector3 n2,
        float mirrorSign,
        List<Vector3> verts,
        List<Vector3> normals,
        List<Vector4> tangents,
        List<Vector4> uvs,
        List<int> indices)
    {
        Vector3 c1 = OrientThirdPoint(a, b, t1, n1);
        Vector3 c2 = OrientThirdPoint(a, b, t2, n2);
        AppendEdgeQuad(a, b, c1, c2, mirrorSign, verts, normals, tangents, uvs, indices);
    }

    private static void AppendEdgeQuad(
        Vector3 a,
        Vector3 b,
        Vector3 c1,
        Vector3 c2,
        float mirrorSign,
        List<Vector3> verts,
        List<Vector3> normals,
        List<Vector4> tangents,
        List<Vector4> uvs,
        List<int> indices)
    {
        int baseIndex = verts.Count;

        verts.Add(a);
        normals.Add(c1);
        tangents.Add(new Vector4(c2.x, c2.y, c2.z, -1f));
        uvs.Add(new Vector4(b.x, b.y, b.z, 1f * mirrorSign));

        verts.Add(a);
        normals.Add(c1);
        tangents.Add(new Vector4(c2.x, c2.y, c2.z, 1f));
        uvs.Add(new Vector4(b.x, b.y, b.z, 1f * mirrorSign));

        verts.Add(b);
        normals.Add(c1);
        tangents.Add(new Vector4(c2.x, c2.y, c2.z, -1f));
        uvs.Add(new Vector4(a.x, a.y, a.z, -1f * mirrorSign));

        verts.Add(b);
        normals.Add(c1);
        tangents.Add(new Vector4(c2.x, c2.y, c2.z, 1f));
        uvs.Add(new Vector4(a.x, a.y, a.z, -1f * mirrorSign));

        indices.Add(baseIndex);
        indices.Add(baseIndex + 1);
        indices.Add(baseIndex + 2);
        indices.Add(baseIndex);
        indices.Add(baseIndex + 2);
        indices.Add(baseIndex + 3);
    }

    private bool IsExcluded(string objectName)
    {
        if (excludeNameParts == null)
        {
            return false;
        }

        for (int i = 0; i < excludeNameParts.Length; i++)
        {
            string part = excludeNameParts[i];
            if (!string.IsNullOrEmpty(part) &&
                objectName.IndexOf(part, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void UpdateRenderHook()
    {
        bool shouldHook = ActiveHighlights.Count > 0;
        if (shouldHook == hookSubscribed)
        {
            return;
        }

        if (shouldHook)
        {
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }
        else
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        }

        hookSubscribed = shouldHook;
    }

    private static Material GetSharedMaterial()
    {
        if (sharedMaterial != null)
        {
            return sharedMaterial;
        }

        Shader shader = Resources.Load<Shader>(OutlineResourceName);
        if (shader == null)
        {
            shader = Shader.Find(OutlineShaderName);
        }

        if (shader == null)
        {
            Debug.LogWarning($"[Snowpaw Station] Не найден шейдер обводки '{OutlineShaderName}'.");
            return null;
        }

        sharedMaterial = new Material(shader)
        {
            name = "InteractableEdgeOutline_Shared",
            hideFlags = HideFlags.HideAndDontSave
        };
        return sharedMaterial;
    }

    private static void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
    {
        if (cam == null || (cam.cameraType != CameraType.Game && cam.cameraType != CameraType.SceneView))
        {
            return;
        }

        FrameDraws.Clear();
        int cullingMask = cam.cullingMask;

        for (int h = 0; h < ActiveHighlights.Count; h++)
        {
            InteractableHighlight highlight = ActiveHighlights[h];
            if (highlight == null || !highlight.isActiveAndEnabled || highlight.CurrentAlpha <= 0.002f)
            {
                continue;
            }

            for (int p = 0; p < highlight.parts.Count; p++)
            {
                Part part = highlight.parts[p];
                if (part.Renderer == null || part.EdgeMesh == null ||
                    !part.Renderer.enabled || !part.Renderer.gameObject.activeInHierarchy)
                {
                    continue;
                }

                if ((cullingMask & (1 << part.Renderer.gameObject.layer)) == 0)
                {
                    continue;
                }

                FrameDraws.Add(new DrawItem
                {
                    Mesh = part.EdgeMesh,
                    Matrix = part.Renderer.localToWorldMatrix,
                    Color = highlight.glowColor,
                    Alpha = highlight.CurrentAlpha,
                    LineWidthPx = highlight.lineWidthPixels,
                    DepthBias = highlight.depthBias
                });
            }
        }

        if (FrameDraws.Count == 0)
        {
            return;
        }

        Material material = GetSharedMaterial();
        if (material == null)
        {
            return;
        }

        UniversalAdditionalCameraData cameraData = cam.GetUniversalAdditionalCameraData();
        if (cameraData == null || cameraData.scriptableRenderer == null)
        {
            return;
        }

        if (sharedPass == null)
        {
            sharedPass = new EdgeHighlightPass
            {
                renderPassEvent = (RenderPassEvent)((int)RenderPassEvent.AfterRenderingPostProcessing + 10)
            };
        }

        sharedPass.Setup(material, FrameDraws);
        cameraData.scriptableRenderer.EnqueuePass(sharedPass);
    }

    private sealed class EdgeHighlightPass : ScriptableRenderPass
    {
        private sealed class PassData
        {
            public readonly List<DrawItem> Items = new List<DrawItem>();
            public Material Material;
            public MaterialPropertyBlock Block;
        }

        private readonly List<DrawItem> pendingItems = new List<DrawItem>();
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private Material material;

        public void Setup(Material sharedMat, List<DrawItem> items)
        {
            material = sharedMat;
            pendingItems.Clear();
            pendingItems.AddRange(items);
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (material == null || pendingItems.Count == 0)
            {
                return;
            }

            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            if (!resourceData.activeColorTexture.IsValid())
            {
                return;
            }

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Interactable Edge Highlight", out var passData))
            {
                passData.Items.Clear();
                passData.Items.AddRange(pendingItems);
                passData.Material = material;
                passData.Block = block;

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                if (resourceData.activeDepthTexture.IsValid())
                {
                    TextureDesc colorDesc = renderGraph.GetTextureDesc(resourceData.activeColorTexture);
                    TextureDesc depthDesc = renderGraph.GetTextureDesc(resourceData.activeDepthTexture);
                    if (colorDesc.width == depthDesc.width &&
                        colorDesc.height == depthDesc.height &&
                        colorDesc.msaaSamples == depthDesc.msaaSamples)
                    {
                        builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Read);
                    }
                }

                builder.SetRenderFunc(static (PassData data, RasterGraphContext rgContext) =>
                {
                    for (int i = 0; i < data.Items.Count; i++)
                    {
                        DrawItem item = data.Items[i];
                        if (item.Mesh == null)
                        {
                            continue;
                        }

                        Color color = item.Color;
                        color.a *= item.Alpha;
                        data.Block.SetColor(BaseColorId, color);
                        data.Block.SetFloat(LineWidthId, item.LineWidthPx);
                        data.Block.SetFloat(DepthBiasId, item.DepthBias);
                        rgContext.cmd.DrawMesh(item.Mesh, item.Matrix, data.Material, 0, 0, data.Block);
                    }
                });
            }
        }

#pragma warning disable CS0618
        [Obsolete("Compatibility mode fallback for URP without RenderGraph.", false)]
        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null || pendingItems.Count == 0)
            {
                return;
            }

            CommandBuffer cmd = CommandBufferPool.Get("Interactable Edge Highlight");
            for (int i = 0; i < pendingItems.Count; i++)
            {
                DrawItem item = pendingItems[i];
                if (item.Mesh == null)
                {
                    continue;
                }

                Color color = item.Color;
                color.a *= item.Alpha;
                block.SetColor(BaseColorId, color);
                block.SetFloat(LineWidthId, item.LineWidthPx);
                block.SetFloat(DepthBiasId, item.DepthBias);
                cmd.DrawMesh(item.Mesh, item.Matrix, material, 0, 0, block);
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
#pragma warning restore CS0618
    }
}
