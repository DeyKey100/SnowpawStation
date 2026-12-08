using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>Pairs of cat paw marks spaced by distance on StationMain snow.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(CharacterController))]
public sealed class PlayerSnowFootprints : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float stepDistance = 0.48f;
    [SerializeField, Min(0.1f)] private float lifetime = 3f;
    [SerializeField, Min(0f)] private float footOffset = 0.145f;
    [SerializeField] private Color tint = new Color(0.32f, 0.40f, 0.48f, 0.6f);
    private const int PairCapacity = 32;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private readonly RaycastHit[] hits = new RaycastHit[32];
    private readonly MeshRenderer[] marks = new MeshRenderer[PairCapacity * 2];
    private readonly float[] born = new float[PairCapacity];
    private CharacterController controller;
    private Material material;
    private Mesh mesh;
    private Vector3[] markVertices;
    private GameObject root;
    private MaterialPropertyBlock properties;
    private Vector3 previousPosition;
    private float distance;
    private int nextPair;

    private void Start()
    {
        controller = GetComponent<CharacterController>();
        Shader shader = Resources.Load<Shader>("SnowFootprint");
        if (shader == null)
        {
            Debug.LogError("[Snowpaw] SnowFootprint shader is missing.", this);
            enabled = false;
            return;
        }
        material = new Material(shader) { name = "Snow Cat Paw Marks" };
        material.SetColor(ColorId, tint);
        mesh = SnowFootprintMesh.Create();
        markVertices = SnowFootprintMesh.CreateBoundaryPoints();
        properties = new MaterialPropertyBlock();
        root = new GameObject("Player Snow Footprints");
        SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        // Fixed pool: no Instantiate/Destroy or new materials on each step.
        for (int i = 0; i < marks.Length; i++)
        {
            var mark = new GameObject("Cat Paw Mark");
            mark.transform.SetParent(root.transform, false);
            mark.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = mark.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.enabled = false;
            marks[i] = renderer;
        }
    }

    private void OnEnable()
    {
        previousPosition = transform.position;
        distance = 0f;
    }

    private void LateUpdate()
    {
        if (root == null) return;
        UpdateMarks();
        Vector3 position = transform.position;
        Vector3 delta = position - previousPosition;
        previousPosition = position;
        Vector3 horizontal = Vector3.ProjectOnPlane(delta, Vector3.up);
        float travelled = horizontal.magnitude;
        if (!controller.enabled || !controller.isGrounded ||
            PlayerControlLock.IsMoveLocked || Time.deltaTime <= 0f || delta.sqrMagnitude > 4f)
        {
            distance = 0f; // Teleports and disabled controls must not draw a trail.
            return;
        }
        if (travelled <= 0f) return;
        Vector3 direction = horizontal / travelled;
        float spacing = Mathf.Max(0.1f, stepDistance);
        float nextStep = spacing - distance;
        // Interpolate step positions, keeping spacing stable at different frame rates.
        while (nextStep <= travelled)
        {
            Vector3 center = position - delta * (1f - nextStep / travelled);
            PlacePair(center, direction);
            nextStep += spacing;
        }
        distance = travelled + spacing - nextStep;
    }

    private bool GroundAt(Vector3 point, out RaycastHit hit)
    {
        Vector3 origin = new Vector3(point.x, point.y + 0.35f, point.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        hit = default;
        float closest = float.PositiveInfinity;
        // Saturation is ambiguous; skip rather than potentially mark a surface below a floor.
        if (count == hits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider.transform.IsChildOf(transform) || hits[i].distance >= closest) continue;
            hit = hits[i];
            closest = hit.distance;
        }
        return closest < float.PositiveInfinity && hit.normal.y >= 0.65f && FootprintSnowSurface.ContainsSnow(hit);
    }

    private void PlacePair(Vector3 center, Vector3 direction)
    {
        center.y += controller.bounds.min.y - transform.position.y;
        Vector3 offset = Vector3.Cross(Vector3.up, direction) * footOffset;
        if (!TryGetMarkPose(center - offset, direction, -6f, out Pose leftPose) ||
            !TryGetMarkPose(center + offset, direction, 6f, out Pose rightPose)) return;

        // Both feet share a slot so they appear and expire together.
        for (int i = 0; i < PairCapacity; i++)
        {
            int slot = (nextPair + i) % PairCapacity;
            int leftIndex = slot * 2;
            if (marks[leftIndex].enabled) continue;

            properties.SetColor(ColorId, tint);
            ShowMark(marks[leftIndex], leftPose);
            ShowMark(marks[leftIndex + 1], rightPose);
            born[slot] = Time.time;
            nextPair = (slot + 1) % PairCapacity;
            break;
        }
    }

    private bool TryGetMarkPose(Vector3 point, Vector3 direction, float yaw, out Pose pose)
    {
        pose = default;
        if (!GroundAt(point, out RaycastHit hit)) return false;
        int centerSubmesh = FootprintSnowSurface.GetSubmeshForCollider(hit);
        Vector3 forward = Vector3.ProjectOnPlane(direction, hit.normal).normalized;
        Quaternion rotation = Quaternion.LookRotation(forward, hit.normal) * Quaternion.Euler(0f, yaw, 0f);
        // Reject edges, holes and transitions instead of leaving half a mark floating.
        foreach (Vector3 vertex in markVertices)
        {
            Vector3 p = hit.point + rotation * vertex;
            if (!RaycastGround(p, out RaycastHit edge) ||
                edge.collider != hit.collider ||
                FootprintSnowSurface.GetSubmeshForCollider(edge) != centerSubmesh ||
                Mathf.Abs(Vector3.Dot(edge.point - p, hit.normal)) > 0.035f) return false;
        }
        pose = new Pose(hit.point + hit.normal * 0.012f, rotation);
        return true;
    }

    private bool RaycastGround(Vector3 point, out RaycastHit hit)
    {
        Vector3 origin = new Vector3(point.x, point.y + 0.35f, point.z);
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, 0.7f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        hit = default;
        float closest = float.PositiveInfinity;
        if (count == hits.Length) return false;
        for (int i = 0; i < count; i++)
        {
            if (hits[i].collider.transform.IsChildOf(transform) || hits[i].distance >= closest) continue;
            hit = hits[i];
            closest = hit.distance;
        }
        return closest < float.PositiveInfinity && hit.normal.y >= 0.65f;
    }

    private void ShowMark(MeshRenderer renderer, Pose pose)
    {
        renderer.transform.SetPositionAndRotation(pose.position, pose.rotation);
        renderer.SetPropertyBlock(properties);
        renderer.enabled = true;
    }

    private void UpdateMarks()
    {
        for (int i = 0; i < PairCapacity; i++)
        {
            MeshRenderer leftMark = marks[i * 2];
            MeshRenderer rightMark = marks[i * 2 + 1];
            if (!leftMark.enabled) continue;
            float age = Time.time - born[i];
            if (age >= lifetime)
            {
                leftMark.enabled = false;
                rightMark.enabled = false;
                continue;
            }
            Color color = tint;
            // Four discrete fade levels preserve the low-fi look during the final 0.75 s.
            float fade = Mathf.Clamp01((lifetime - age) / Mathf.Min(0.75f, lifetime));
            if (fade >= 1f) continue;
            color.a *= Mathf.Ceil(fade * 4f) / 4f;
            properties.SetColor(ColorId, color);
            leftMark.SetPropertyBlock(properties);
            rightMark.SetPropertyBlock(properties);
        }
    }

    private void OnDisable()
    {
        foreach (MeshRenderer mark in marks) if (mark != null) mark.enabled = false;
        distance = 0f;
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root);
        if (mesh != null) Destroy(mesh);
        if (material != null) Destroy(material);
    }
}