using System.Collections.Generic;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Делает полупрозрачными объекты между целью камеры (PlayerCapsule/CameraTarget)
/// и основной камерой, а также объекты, в которые камера попадает вплотную
/// (навес и столбы заправки, колонки, подъехавшие машины и т.д.).
/// Используется вместо жёсткого подтягивания камеры CinemachineDeoccluder,
/// чтобы камера свободно проходила сквозь преграды и не упиралась в персонажа.
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(200)]
public sealed class CameraOcclusionFader : MonoBehaviour
{
    private const int HitBufferSize = 32;
    private const float AlphaDoneEpsilon = 0.001f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int LegacyColorId = Shader.PropertyToID("_Color");
    private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
    private static readonly int BlendId = Shader.PropertyToID("_Blend");
    private static readonly int PreserveSpecularId = Shader.PropertyToID("_BlendModePreserveSpecular");
    private static readonly int AlphaToMaskId = Shader.PropertyToID("_AlphaToMask");
    private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
    private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
    private static readonly int SrcBlendAlphaId = Shader.PropertyToID("_SrcBlendAlpha");
    private static readonly int DstBlendAlphaId = Shader.PropertyToID("_DstBlendAlpha");
    private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");
    private static readonly int AlphaClipId = Shader.PropertyToID("_AlphaClip");
    private static readonly int CutoffId = Shader.PropertyToID("_Cutoff");

    private sealed class MaterialSlot
    {
        public Material ClonedMaterial;
        public int ColorPropertyId;
        public Color OriginalColor;
        public bool HasAlphaClip;
        public float OriginalCutoff;
    }

    private sealed class FadedEntry
    {
        public Material[] OriginalMaterials;
        public Material[] FadeMaterials;
        public MaterialSlot[] Slots;
        public float CurrentAlpha;
        public float UnoccludedTimer;
        public bool OccludedThisFrame;
    }

    [Header("Цели")]
    [SerializeField, Tooltip("Цель слежения камеры (обычно PlayerCapsule/CameraTarget). Если пусто — определится автоматически.")]
    private Transform target;

    [SerializeField, Tooltip("Камера, от позиции которой проверяются перекрытия. Если пусто — Camera.main.")]
    private Camera targetCamera;

    [Header("Слои и проверки")]
    [SerializeField, Tooltip("Слои геометрии, способной перекрывать обзор камеры.")]
    private LayerMask occlusionLayers = 3; // Default | TransparentFX

    [SerializeField, Tooltip("Смещение точки прицела по вертикали от target к корпусу персонажа (метры).")]
    private float targetVerticalOffset = -0.25f;

    [SerializeField, Min(0.05f), Tooltip("Радиус сферы проверки луча между персонажем и камерой.")]
    private float castRadius = 0.30f;

    [SerializeField, Min(0.05f), Tooltip("Радиус сферы проверки коллайдеров непосредственно вокруг камеры.")]
    private float cameraOverlapRadius = 0.45f;

    [SerializeField, Min(0f), Tooltip("Отступ вокруг цели, чтобы не делать прозрачными объекты прямо у точки слежения в спину камеры.")]
    private float targetClearance = 0.35f;

    [SerializeField, Min(10f), Tooltip("Коллайдеры крупнее этого размера по X или Z считаются ландшафтом и не затемняются.")]
    private float maxTerrainDimension = 80f;

    [Header("Прозрачность")]
    [SerializeField, Range(0.02f, 0.8f), Tooltip("Целевая альфа перекрывающих объектов.")]
    private float fadedAlpha = 0.15f;

    [SerializeField, Min(0.1f), Tooltip("Скорость перехода в полупрозрачность (ед./с).")]
    private float fadeOutSpeed = 10f;

    [SerializeField, Min(0.1f), Tooltip("Скорость возврата к полной непрозрачности (ед./с).")]
    private float fadeInSpeed = 6f;

    [SerializeField, Min(0f), Tooltip("Задержка перед началом возврата непрозрачности (с), чтобы не мерцало на границе.")]
    private float restoreDelay = 0.08f;

    private readonly RaycastHit[] hitBuffer = new RaycastHit[HitBufferSize];
    private readonly Collider[] overlapBuffer = new Collider[HitBufferSize];
    private readonly HashSet<Renderer> occludedRenderers = new HashSet<Renderer>();
    private readonly Dictionary<Renderer, FadedEntry> tracked = new Dictionary<Renderer, FadedEntry>();
    private readonly List<Renderer> keysBuffer = new List<Renderer>();
    private readonly List<Renderer> cleanupBuffer = new List<Renderer>();

    private CinemachineCamera vcam;
    private Transform cachedPlayerRoot;

    public int ActiveFadedCount => tracked.Count;

    public void SetTargets(Transform followTarget, Camera cam)
    {
        target = followTarget;
        targetCamera = cam;
        cachedPlayerRoot = null;
    }

    private void Awake()
    {
        vcam = GetComponent<CinemachineCamera>();
        ResolveTargets();
    }

    private void OnDisable()
    {
        RestoreAllImmediate();
    }

    private void OnDestroy()
    {
        RestoreAllImmediate();
    }

    private void LateUpdate()
    {
        StepOcclusion(Time.deltaTime);
    }

    /// <summary>
    /// Выполняет один шаг проверки перекрытий и обновления прозрачности материалов.
    /// Вынесено в публичный метод для детерминированного тестирования в EditMode.
    /// </summary>
    public void StepOcclusion(float deltaTime)
    {
        PruneDestroyedEntries();
        occludedRenderers.Clear();

        if (!IsCameraDrivingView() || !ResolveTargets())
        {
            UpdateTrackedEntries(Mathf.Max(0f, deltaTime));
            return;
        }

        CollectOccludedRenderers();
        UpdateTrackedEntries(Mathf.Max(0f, deltaTime));
    }

    /// <summary>Мгновенно возвращает исходные материалы всем объектам и уничтожает временные копии.</summary>
    public void RestoreAllImmediate()
    {
        keysBuffer.Clear();
        foreach (Renderer renderer in tracked.Keys)
        {
            keysBuffer.Add(renderer);
        }

        for (int i = 0; i < keysBuffer.Count; i++)
        {
            Renderer renderer = keysBuffer[i];
            if (tracked.TryGetValue(renderer, out FadedEntry entry))
            {
                RestoreAndDisposeEntry(renderer, entry);
            }
        }

        tracked.Clear();
        occludedRenderers.Clear();
    }

    private bool IsCameraDrivingView()
    {
        if (IntroCutscene.IsPlaying)
        {
            return false;
        }

        if (vcam == null)
        {
            vcam = GetComponent<CinemachineCamera>();
        }

        if (vcam == null)
        {
            return true;
        }

        CinemachineBrain brain = CinemachineCore.FindPotentialTargetBrain(vcam);
        return brain == null ||
               brain.ActiveVirtualCamera == null ||
               ReferenceEquals(brain.ActiveVirtualCamera, vcam);
    }

    private bool ResolveTargets()
    {
        if (target == null)
        {
            if (vcam != null && vcam.Follow != null)
            {
                target = vcam.Follow;
            }
            else
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                if (player != null)
                {
                    Transform camTarget = player.transform.Find("CameraTarget");
                    target = camTarget != null ? camTarget : player.transform;
                    cachedPlayerRoot = player.transform.root;
                }
            }
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (cachedPlayerRoot == null && target != null)
        {
            Transform root = target.root;
            if (root != null && root.CompareTag("Player"))
            {
                cachedPlayerRoot = root;
            }
        }

        return target != null && targetCamera != null;
    }

    private void CollectOccludedRenderers()
    {
        Vector3 camPos = targetCamera.transform.position;
        Vector3 focusPos = target.position + Vector3.up * targetVerticalOffset;
        Vector3 toCam = camPos - focusPos;
        float distance = toCam.magnitude;

        if (distance > targetClearance + 0.05f)
        {
            Vector3 dirToCam = toCam / distance;

            // От цели к камере: ловит преграды на линии обзора, даже если камера внутри коллайдера.
            int forwardHits = Physics.SphereCastNonAlloc(
                focusPos,
                castRadius,
                dirToCam,
                hitBuffer,
                distance,
                occlusionLayers,
                QueryTriggerInteraction.Ignore);
            AccumulateHits(forwardHits);

            // От камеры к цели: ловит внешнюю грань объекта со стороны камеры (крыша навеса, фасад магазина).
            float reverseDistance = Mathf.Max(0.05f, distance - targetClearance);
            int reverseHits = Physics.SphereCastNonAlloc(
                camPos,
                castRadius,
                -dirToCam,
                hitBuffer,
                reverseDistance,
                occlusionLayers,
                QueryTriggerInteraction.Ignore);
            AccumulateHits(reverseHits);
        }

        // Проверка непосредственно вокруг камеры (когда камера вошла внутрь корпуса машины, столба или навеса).
        int overlapCount = Physics.OverlapSphereNonAlloc(
            camPos,
            cameraOverlapRadius,
            overlapBuffer,
            occlusionLayers,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < overlapCount; i++)
        {
            ProcessCollider(overlapBuffer[i]);
            overlapBuffer[i] = null;
        }
    }

    private void AccumulateHits(int hitCount)
    {
        for (int i = 0; i < hitCount; i++)
        {
            ProcessCollider(hitBuffer[i].collider);
            hitBuffer[i] = default;
        }
    }

    private void ProcessCollider(Collider col)
    {
        if (ShouldIgnoreCollider(col))
        {
            return;
        }

        CollectRenderersFromCollider(col);
    }

    private bool ShouldIgnoreCollider(Collider col)
    {
        if (col == null || !col.enabled || col.isTrigger)
        {
            return true;
        }

        if (col is TerrainCollider || col is CharacterController)
        {
            return true;
        }

        Transform colTransform = col.transform;
        Transform root = colTransform.root;
        if (root != null)
        {
            if (cachedPlayerRoot != null && root == cachedPlayerRoot)
            {
                return true;
            }

            if (root.CompareTag("Player"))
            {
                return true;
            }
        }

        CameraOcclusionTarget occlusionTarget = col.GetComponentInParent<CameraOcclusionTarget>();
        if (occlusionTarget != null && occlusionTarget.IgnoreOcclusion)
        {
            return true;
        }

        Vector3 boundsSize = col.bounds.size;
        if (boundsSize.x > maxTerrainDimension || boundsSize.z > maxTerrainDimension)
        {
            return true;
        }

        return false;
    }

    private void CollectRenderersFromCollider(Collider col)
    {
        Renderer[] childRenderers = col.GetComponentsInChildren<Renderer>(false);
        for (int i = 0; i < childRenderers.Length; i++)
        {
            TryAddRenderer(childRenderers[i]);
        }

        CameraOcclusionTarget occlusionTarget = col.GetComponent<CameraOcclusionTarget>();

        if (occlusionTarget != null && occlusionTarget.ExtraRenderers != null)
        {
            Renderer[] extras = occlusionTarget.ExtraRenderers;
            for (int i = 0; i < extras.Length; i++)
            {
                TryAddRenderer(extras[i]);
            }
        }
    }

    private void TryAddRenderer(Renderer renderer)
    {
        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy)
        {
            return;
        }

        if (!(renderer is MeshRenderer) && !(renderer is SkinnedMeshRenderer))
        {
            return;
        }

        CameraOcclusionTarget localTarget = renderer.GetComponent<CameraOcclusionTarget>();
        if (localTarget != null && localTarget.IgnoreOcclusion)
        {
            return;
        }

        occludedRenderers.Add(renderer);
    }

    private void UpdateTrackedEntries(float deltaTime)
    {
        foreach (Renderer renderer in occludedRenderers)
        {
            if (renderer == null)
            {
                continue;
            }

            if (!tracked.TryGetValue(renderer, out FadedEntry entry))
            {
                entry = CreateFadedEntry(renderer);
                if (entry == null)
                {
                    continue;
                }

                tracked.Add(renderer, entry);
            }

            entry.OccludedThisFrame = true;
            entry.UnoccludedTimer = 0f;
        }

        cleanupBuffer.Clear();
        keysBuffer.Clear();
        foreach (Renderer renderer in tracked.Keys)
        {
            keysBuffer.Add(renderer);
        }

        for (int i = 0; i < keysBuffer.Count; i++)
        {
            Renderer renderer = keysBuffer[i];
            FadedEntry entry = tracked[renderer];
            bool occluded = entry.OccludedThisFrame;
            entry.OccludedThisFrame = false;

            if (occluded)
            {
                entry.CurrentAlpha = Mathf.MoveTowards(entry.CurrentAlpha, fadedAlpha, fadeOutSpeed * deltaTime);
                ApplyEntryAlpha(entry);
            }
            else
            {
                entry.UnoccludedTimer += deltaTime;
                if (entry.UnoccludedTimer >= restoreDelay)
                {
                    entry.CurrentAlpha = Mathf.MoveTowards(entry.CurrentAlpha, 1f, fadeInSpeed * deltaTime);
                    ApplyEntryAlpha(entry);
                }

                if (entry.CurrentAlpha >= 1f - AlphaDoneEpsilon)
                {
                    cleanupBuffer.Add(renderer);
                }
            }
        }

        for (int i = 0; i < cleanupBuffer.Count; i++)
        {
            Renderer renderer = cleanupBuffer[i];
            if (tracked.TryGetValue(renderer, out FadedEntry entry))
            {
                RestoreAndDisposeEntry(renderer, entry);
                tracked.Remove(renderer);
            }
        }
    }

    private void PruneDestroyedEntries()
    {
        cleanupBuffer.Clear();
        foreach (KeyValuePair<Renderer, FadedEntry> pair in tracked)
        {
            if (pair.Key == null)
            {
                cleanupBuffer.Add(pair.Key);
            }
        }

        for (int i = 0; i < cleanupBuffer.Count; i++)
        {
            Renderer deadKey = cleanupBuffer[i];
            if (tracked.TryGetValue(deadKey, out FadedEntry entry))
            {
                DestroyClonedMaterials(entry.FadeMaterials);
                tracked.Remove(deadKey);
            }
        }
    }

    private FadedEntry CreateFadedEntry(Renderer renderer)
    {
        Material[] originals = renderer.sharedMaterials;
        if (originals == null || originals.Length == 0)
        {
            return null;
        }

        Material[] clones = new Material[originals.Length];
        MaterialSlot[] slots = new MaterialSlot[originals.Length];
        bool hasAnyValidMaterial = false;

        for (int i = 0; i < originals.Length; i++)
        {
            Material source = originals[i];
            if (source == null)
            {
                continue;
            }

            hasAnyValidMaterial = true;
            Material clone = new Material(source)
            {
                name = source.name + " (CameraFade)",
                hideFlags = HideFlags.DontSave
            };

            int colorPropId = clone.HasProperty(BaseColorId)
                ? BaseColorId
                : (clone.HasProperty(LegacyColorId) ? LegacyColorId : 0);
            Color origColor = colorPropId != 0 ? clone.GetColor(colorPropId) : Color.white;

            bool hasAlphaClip = (clone.HasProperty(AlphaClipId) && clone.GetFloat(AlphaClipId) > 0.5f) ||
                                clone.IsKeywordEnabled("_ALPHATEST_ON");
            float origCutoff = clone.HasProperty(CutoffId) ? clone.GetFloat(CutoffId) : 0.5f;

            ConfigureTransparentMaterial(clone);

            clones[i] = clone;
            slots[i] = new MaterialSlot
            {
                ClonedMaterial = clone,
                ColorPropertyId = colorPropId,
                OriginalColor = origColor,
                HasAlphaClip = hasAlphaClip,
                OriginalCutoff = origCutoff
            };
        }

        if (!hasAnyValidMaterial)
        {
            return null;
        }

        renderer.sharedMaterials = clones;

        return new FadedEntry
        {
            OriginalMaterials = originals,
            FadeMaterials = clones,
            Slots = slots,
            CurrentAlpha = 1f,
            UnoccludedTimer = 0f,
            OccludedThisFrame = true
        };
    }

    private static void ConfigureTransparentMaterial(Material material)
    {
        if (material.HasProperty(SurfaceId))
        {
            material.SetFloat(SurfaceId, 1f);
        }

        if (material.HasProperty(BlendId))
        {
            material.SetFloat(BlendId, 0f);
        }

        if (material.HasProperty(PreserveSpecularId))
        {
            material.SetFloat(PreserveSpecularId, 0f);
        }

        if (material.HasProperty(AlphaToMaskId))
        {
            material.SetFloat(AlphaToMaskId, 0f);
        }

        if (material.HasProperty(SrcBlendId))
        {
            material.SetFloat(SrcBlendId, (float)BlendMode.SrcAlpha);
        }

        if (material.HasProperty(DstBlendId))
        {
            material.SetFloat(DstBlendId, (float)BlendMode.OneMinusSrcAlpha);
        }

        if (material.HasProperty(SrcBlendAlphaId))
        {
            material.SetFloat(SrcBlendAlphaId, (float)BlendMode.One);
        }

        if (material.HasProperty(DstBlendAlphaId))
        {
            material.SetFloat(DstBlendAlphaId, (float)BlendMode.OneMinusSrcAlpha);
        }

        if (material.HasProperty(ZWriteId))
        {
            material.SetFloat(ZWriteId, 0f);
        }

        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        material.DisableKeyword("_ALPHAMODULATE_ON");

        material.SetOverrideTag("RenderType", "Transparent");
        material.SetShaderPassEnabled("DepthOnly", false);
        material.SetShaderPassEnabled("DepthNormals", false);
        material.SetShaderPassEnabled("DepthNormalsOnly", false);
        material.renderQueue = (int)RenderQueue.Transparent;
    }

    private static void ApplyEntryAlpha(FadedEntry entry)
    {
        if (entry.Slots == null)
        {
            return;
        }

        for (int i = 0; i < entry.Slots.Length; i++)
        {
            MaterialSlot slot = entry.Slots[i];
            if (slot == null || slot.ClonedMaterial == null)
            {
                continue;
            }

            if (slot.ColorPropertyId != 0)
            {
                Color c = slot.OriginalColor;
                c.a = slot.OriginalColor.a * entry.CurrentAlpha;
                slot.ClonedMaterial.SetColor(slot.ColorPropertyId, c);
            }

            if (slot.HasAlphaClip && slot.ClonedMaterial.HasProperty(CutoffId))
            {
                slot.ClonedMaterial.SetFloat(CutoffId, Mathf.Max(0.001f, slot.OriginalCutoff * entry.CurrentAlpha));
            }
        }
    }

    private static void RestoreAndDisposeEntry(Renderer renderer, FadedEntry entry)
    {
        if (renderer != null && entry.OriginalMaterials != null)
        {
            renderer.sharedMaterials = entry.OriginalMaterials;
        }

        DestroyClonedMaterials(entry.FadeMaterials);
    }

    private static void DestroyClonedMaterials(Material[] materials)
    {
        if (materials == null)
        {
            return;
        }

        for (int i = 0; i < materials.Length; i++)
        {
            Material mat = materials[i];
            if (mat == null)
            {
                continue;
            }

            if (Application.isPlaying)
            {
                Destroy(mat);
            }
            else
            {
                DestroyImmediate(mat);
            }

            materials[i] = null;
        }
    }
}
