using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Строит полотно дороги вдоль SplineContainer.
/// Тянешь узлы сплайна в Scene view — меш перестраивается сам.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class SplineRoad : MonoBehaviour
{
    [Tooltip("Контейнер сплайна. Если пусто — берётся с этого же объекта.")]
    public SplineContainer container;

    [Tooltip("Ширина полотна в метрах")]
    public float width = 4.2f;

    [Tooltip("Сколько метров дороги на один тайл текстуры")]
    public float textureLength = 6f;

    [Tooltip("Приподнять полотно над землёй, чтобы не было z-файтинга")]
    public float lift = 0.22f;

    [Tooltip("Горб поперечника: 0 — плоско, 1 — небольшой горб по центру")]
    [Range(0f, 1f)] public float crown = 0.35f;

    [Tooltip("Сколько сегментов вдоль дороги (больше = плавнее и тяжелее)")]
    [Range(8, 400)] public int samples = 120;

    public Material material;
    public bool castShadows = false;

    MeshFilter _mf;
    MeshRenderer _mr;
    Mesh _mesh;
    bool _rebuildQueued;

    void OnEnable()
    {
        Cache();
        if (container == null) container = GetComponent<SplineContainer>();
        Spline.Changed += OnSplineChanged;
        Rebuild();
    }

    void OnDisable()
    {
        Spline.Changed -= OnSplineChanged;
    }

    void OnValidate()
    {
        Cache();
        QueueRebuild();
    }

    void Cache()
    {
        _mf = GetComponent<MeshFilter>();
        _mr = GetComponent<MeshRenderer>();
    }

    void OnSplineChanged(Spline spline, int index, SplineModification modification)
    {
        if (this == null) return;
        if (container != null && container.Spline == spline) QueueRebuild();
    }

    void QueueRebuild()
    {
#if UNITY_EDITOR
        if (_rebuildQueued) return;
        _rebuildQueued = true;
        UnityEditor.EditorApplication.delayCall += () =>
        {
            // Сцена могла выгрузиться между постановкой в очередь и отложенным вызовом.
            if (this == null) return;
            _rebuildQueued = false;
            Rebuild();
        };
#else
        Rebuild();
#endif
    }

    public void Rebuild()
    {
        if (_mf == null) Cache();
        if (container == null) container = GetComponent<SplineContainer>();
        if (container == null || container.Spline == null || container.Spline.Count < 2) return;
        if (_mf == null || _mr == null) return;

        var spline = container.Spline;
        int n = Mathf.Max(8, samples);
        float half = width * 0.5f;
        float tick = Mathf.Max(0.01f, textureLength);
        float[] offs = { -1f, 0f, 1f };
        float[] crownOffs = { 0f, 0.5f, 0f };

        var verts = new System.Collections.Generic.List<Vector3>(n * 3);
        var uvs = new System.Collections.Generic.List<Vector2>(n * 3);
        var tris = new System.Collections.Generic.List<int>((n - 1) * 6);
        var line = new System.Collections.Generic.List<Vector3>(n);

        for (int i = 0; i < n; i++)
        {
            float t = i / (float)(n - 1);
            Vector3 world = container.transform.TransformPoint(spline.EvaluatePosition(t));
            line.Add(transform.InverseTransformPoint(world));
        }

        float run = 0f;
        for (int i = 0; i < n; i++)
        {
            Vector3 p = line[i];
            Vector3 tng = line[Mathf.Min(n - 1, i + 1)] - line[Mathf.Max(0, i - 1)];
            tng.y = 0f;
            if (tng.sqrMagnitude < 0.0001f) tng = Vector3.forward;
            tng = tng.normalized;
            Vector3 nrm = new Vector3(-tng.z, 0f, tng.x).normalized;
            if (i > 0) run += Vector3.Distance(line[i - 1], p);

            for (int k = 0; k < 3; k++)
            {
                Vector3 q = p + nrm * (offs[k] * half);
                q.y = p.y + lift + crownOffs[k] * crown * 0.12f;
                verts.Add(q);
                uvs.Add(new Vector2(k * 0.5f, run / tick));
            }
        }

        for (int i = 0; i < n - 1; i++)
        {
            for (int k = 0; k < 2; k++)
            {
                int i0 = i * 3 + k;
                int i1 = i0 + 1;
                int i2 = i0 + 3;
                int i3 = i2 + 1;
                tris.Add(i0); tris.Add(i2); tris.Add(i1);
                tris.Add(i1); tris.Add(i2); tris.Add(i3);
            }
        }

        if (_mesh == null)
        {
            _mesh = new Mesh { name = "Road_" + name };
            _mesh.hideFlags = HideFlags.DontSave;
        }
        _mesh.Clear();
        _mesh.SetVertices(verts);
        _mesh.SetUVs(0, uvs);
        _mesh.SetTriangles(tris, 0);
        _mesh.RecalculateNormals();
        FixFacing(_mesh);
        _mesh.RecalculateNormals();
        _mesh.RecalculateTangents();
        _mesh.RecalculateBounds();

        _mf.sharedMesh = _mesh;
        if (material != null) _mr.sharedMaterial = material;
        _mr.shadowCastingMode = castShadows
            ? UnityEngine.Rendering.ShadowCastingMode.On
            : UnityEngine.Rendering.ShadowCastingMode.Off;
        _mr.receiveShadows = true;

#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(this);
#endif
    }

    static void FixFacing(Mesh m)
    {
        var ns = m.normals;
        var tr = m.triangles;
        for (int i = 0; i < tr.Length; i += 3)
        {
            Vector3 sum = ns[tr[i]] + ns[tr[i + 1]] + ns[tr[i + 2]];
            if (sum.y < 0f)
            {
                int tmp = tr[i + 1];
                tr[i + 1] = tr[i + 2];
                tr[i + 2] = tmp;
            }
        }
        m.triangles = tr;
    }
}
