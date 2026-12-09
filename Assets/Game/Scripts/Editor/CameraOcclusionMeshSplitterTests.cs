#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class CameraOcclusionMeshSplitterTests
{
    private readonly List<Object> created = new List<Object>();
    private Shader urpLitShader;
    private GameObject faderHost;
    private CameraOcclusionFader fader;
    private GameObject targetObject;
    private GameObject cameraObject;
    private Camera testCamera;

    [SetUp]
    public void SetUp()
    {
        urpLitShader = Shader.Find("Universal Render Pipeline/Lit");
        Assert.That(urpLitShader, Is.Not.Null, "URP Lit shader is required for tests.");

        targetObject = new GameObject("SplitTestTarget");
        targetObject.transform.position = Vector3.zero;
        created.Add(targetObject);

        cameraObject = new GameObject("SplitTestCamera");
        testCamera = cameraObject.AddComponent<Camera>();
        cameraObject.transform.position = new Vector3(0f, 2f, -6f);
        cameraObject.transform.LookAt(targetObject.transform.position);
        created.Add(cameraObject);

        faderHost = new GameObject("SplitTestFader");
        fader = faderHost.AddComponent<CameraOcclusionFader>();
        fader.SetTargets(targetObject.transform, testCamera);
        SetFaderField("occlusionLayers", (LayerMask)(1 << 0));
        SetFaderField("fadedAlpha", 0.15f);
        SetFaderField("fadeOutSpeed", 10f);
        SetFaderField("targetVerticalOffset", 0f);
        created.Add(faderHost);
    }

    [TearDown]
    public void TearDown()
    {
        if (fader != null)
        {
            fader.RestoreAllImmediate();
        }

        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null)
            {
                Object.DestroyImmediate(created[i]);
            }
        }

        created.Clear();
    }

    private void SetFaderField(string name, object value)
    {
        FieldInfo field = typeof(CameraOcclusionFader).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null);
        field.SetValue(fader, value);
    }

    private Material CreateMaterial(Color color)
    {
        Material mat = new Material(urpLitShader);
        mat.SetColor("_BaseColor", color);
        created.Add(mat);
        return mat;
    }

    private static Mesh BuildCombinedBoxesMesh(params (Vector3 center, Vector3 size)[] boxes)
    {
        List<Vector3> verts = new List<Vector3>();
        List<Vector3> norms = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        GameObject tempCube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh cubeMesh = tempCube.GetComponent<MeshFilter>().sharedMesh;
        Vector3[] cubeVerts = cubeMesh.vertices;
        Vector3[] cubeNorms = cubeMesh.normals;
        Vector2[] cubeUvs = cubeMesh.uv;
        int[] cubeTris = cubeMesh.triangles;
        Object.DestroyImmediate(tempCube);

        for (int b = 0; b < boxes.Length; b++)
        {
            int baseVert = verts.Count;
            Vector3 center = boxes[b].center;
            Vector3 size = boxes[b].size;

            for (int v = 0; v < cubeVerts.Length; v++)
            {
                verts.Add(center + Vector3.Scale(cubeVerts[v], size));
                norms.Add(cubeNorms[v]);
                uvs.Add(cubeUvs[v]);
            }

            for (int t = 0; t < cubeTris.Length; t++)
            {
                tris.Add(baseVert + cubeTris[t]);
            }
        }

        Mesh combined = new Mesh { name = "CombinedTestMesh" };
        combined.SetVertices(verts);
        combined.SetNormals(norms);
        combined.SetUVs(0, uvs);
        combined.SetTriangles(tris, 0);
        combined.RecalculateBounds();
        return combined;
    }

    [Test]
    public void SplitCombinedBoxes_OnlyOccludedPartFades_OtherPartStaysOpaque()
    {
        Material sharedMat = CreateMaterial(Color.white);
        Mesh combinedMesh = BuildCombinedBoxesMesh(
            (new Vector3(0f, 1f, -3f), new Vector3(1f, 3f, 1f)),
            (new Vector3(8f, 1f, -3f), new Vector3(1f, 3f, 1f)));
        created.Add(combinedMesh);

        GameObject host = new GameObject("CombinedPumps");
        created.Add(host);
        host.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
        MeshRenderer parentRenderer = host.AddComponent<MeshRenderer>();
        parentRenderer.sharedMaterial = sharedMat;
        MeshCollider parentCollider = host.AddComponent<MeshCollider>();
        parentCollider.sharedMesh = combinedMesh;

        CameraOcclusionMeshSplitter splitter = host.AddComponent<CameraOcclusionMeshSplitter>();
        splitter.Configure(0f, 0f);
        Assert.That(splitter.SplitNow(), Is.True);
        Assert.That(splitter.PartCount, Is.EqualTo(2));
        Assert.That(parentRenderer.enabled, Is.False);
        Assert.That(parentCollider.enabled, Is.False);

        Physics.SyncTransforms();

        for (int i = 0; i < 20; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(1));

        MeshRenderer part0Renderer = splitter.GeneratedParts[0].GetComponent<MeshRenderer>();
        MeshRenderer part1Renderer = splitter.GeneratedParts[1].GetComponent<MeshRenderer>();

        Assert.That(part0Renderer.sharedMaterial, Is.Not.SameAs(sharedMat));
        Assert.That(part0Renderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));
        Assert.That(part1Renderer.sharedMaterial, Is.SameAs(sharedMat));
        Assert.That(part1Renderer.sharedMaterial.renderQueue, Is.EqualTo((int)RenderQueue.Geometry));
    }

    [Test]
    public void Scaled100xParent_MergeGapUsesWorldSpace_GroupsNearbySubIslands()
    {
        Material sharedMat = CreateMaterial(Color.white);
        // При масштабе 100 локальные 0.01 = 1 м в мире: две части в 0.05 м (maxZ=0.50 и minZ=0.55) и одна в 5 м.
        Mesh combinedMesh = BuildCombinedBoxesMesh(
            (new Vector3(0f, 0.01f, 0f), new Vector3(0.01f, 0.02f, 0.01f)),
            (new Vector3(0.0005f, 0.01f, 0.006f), new Vector3(0.002f, 0.005f, 0.001f)),
            (new Vector3(0.06f, 0.01f, 0f), new Vector3(0.01f, 0.02f, 0.01f)));
        created.Add(combinedMesh);

        GameObject host = new GameObject("ScaledDispensers");
        created.Add(host);
        host.transform.localScale = Vector3.one * 100f;
        host.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
        host.AddComponent<MeshRenderer>().sharedMaterial = sharedMat;
        host.AddComponent<MeshCollider>().sharedMesh = combinedMesh;

        CameraOcclusionMeshSplitter splitter = host.AddComponent<CameraOcclusionMeshSplitter>();
        splitter.Configure(0.25f, 0f);
        Assert.That(splitter.SplitNow(), Is.True);
        Assert.That(splitter.PartCount, Is.EqualTo(2));
    }

    [Test]
    public void LinkedRoofRenderers_AttachOnlyToElevatedRoof_NotToPillars()
    {
        Material sharedMat = CreateMaterial(Color.white);
        Material lampMat = CreateMaterial(Color.yellow);

        GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lamp.name = "stat_lamp";
        Object.DestroyImmediate(lamp.GetComponent<Collider>());
        lamp.transform.position = new Vector3(20f, 4.5f, 20f);
        MeshRenderer lampRenderer = lamp.GetComponent<MeshRenderer>();
        lampRenderer.sharedMaterial = lampMat;
        created.Add(lamp);

        // [0] Столб на пути взгляда: центр (0, 2, -3), высота 4
        // [1] Крыша сверху (вне луча камеры): центр (0, 5, 10), размер 12x0.6x8
        Mesh combinedMesh = BuildCombinedBoxesMesh(
            (new Vector3(0f, 2f, -3f), new Vector3(0.5f, 4f, 0.5f)),
            (new Vector3(0f, 5f, 10f), new Vector3(12f, 0.6f, 8f)));
        created.Add(combinedMesh);

        GameObject host = new GameObject("stat_building");
        created.Add(host);
        host.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
        host.AddComponent<MeshRenderer>().sharedMaterial = sharedMat;
        host.AddComponent<MeshCollider>().sharedMesh = combinedMesh;

        CameraOcclusionMeshSplitter splitter = host.AddComponent<CameraOcclusionMeshSplitter>();
        splitter.Configure(0f, 0.15f, lampRenderer);
        Assert.That(splitter.SplitNow(), Is.True);
        Assert.That(splitter.PartCount, Is.EqualTo(2));

        GameObject pillarPart = splitter.GeneratedParts[0];
        GameObject roofPart = splitter.GeneratedParts[1];
        Assert.That(pillarPart.GetComponent<CameraOcclusionTarget>(), Is.Null);
        Assert.That(roofPart.GetComponent<CameraOcclusionTarget>(), Is.Not.Null);
        Assert.That(roofPart.GetComponent<CameraOcclusionTarget>().ExtraRenderers, Is.EqualTo(new[] { lampRenderer }));

        Physics.SyncTransforms();

        for (int i = 0; i < 20; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        // Столб стал прозрачным, а светильник крыши остался непрозрачным.
        Assert.That(pillarPart.GetComponent<MeshRenderer>().sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));
        Assert.That(lampRenderer.sharedMaterial, Is.SameAs(lampMat));
    }

    [Test]
    public void FlatGroundCurbPart_GetsIgnoreOcclusionTarget_AndDoesNotFade()
    {
        Material sharedMat = CreateMaterial(Color.white);
        // [0] Плоский бордюр у земли на пути луча: высота 0.03, верх 0.53
        // [1] Столб в стороне
        Mesh combinedMesh = BuildCombinedBoxesMesh(
            (new Vector3(0f, 0.515f, -3f), new Vector3(1f, 0.03f, 4f)),
            (new Vector3(10f, 2f, 10f), new Vector3(0.5f, 4f, 0.5f)));
        created.Add(combinedMesh);

        targetObject.transform.position = new Vector3(0f, 0.4f, 0f);
        cameraObject.transform.position = new Vector3(0f, 0.6f, -6f);

        GameObject host = new GameObject("StationWithCurb");
        created.Add(host);
        host.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
        host.AddComponent<MeshRenderer>().sharedMaterial = sharedMat;
        host.AddComponent<MeshCollider>().sharedMesh = combinedMesh;

        CameraOcclusionMeshSplitter splitter = host.AddComponent<CameraOcclusionMeshSplitter>();
        splitter.Configure(0f, 0.15f);
        Assert.That(splitter.SplitNow(), Is.True);

        CameraOcclusionTarget curbTarget = splitter.GeneratedParts[0].GetComponent<CameraOcclusionTarget>();
        Assert.That(curbTarget, Is.Not.Null);
        Assert.That(curbTarget.IgnoreOcclusion, Is.True);

        Physics.SyncTransforms();
        for (int i = 0; i < 15; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(0));
        Assert.That(splitter.GeneratedParts[0].GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(sharedMat));
    }

    [Test]
    public void OnDestroy_DestroysGeneratedRuntimeMeshes()
    {
        Material sharedMat = CreateMaterial(Color.white);
        Mesh combinedMesh = BuildCombinedBoxesMesh(
            (new Vector3(0f, 1f, 0f), Vector3.one),
            (new Vector3(5f, 1f, 0f), Vector3.one));
        created.Add(combinedMesh);

        GameObject host = new GameObject("DestroyCleanupHost");
        created.Add(host);
        host.AddComponent<MeshFilter>().sharedMesh = combinedMesh;
        host.AddComponent<MeshRenderer>().sharedMaterial = sharedMat;
        host.AddComponent<MeshCollider>().sharedMesh = combinedMesh;

        CameraOcclusionMeshSplitter splitter = host.AddComponent<CameraOcclusionMeshSplitter>();
        Assert.That(splitter.SplitNow(), Is.True);

        Mesh part0Mesh = splitter.GeneratedParts[0].GetComponent<MeshFilter>().sharedMesh;
        Mesh part1Mesh = splitter.GeneratedParts[1].GetComponent<MeshFilter>().sharedMesh;
        Assert.That(part0Mesh != null, Is.True);
        Assert.That(part1Mesh != null, Is.True);

        typeof(CameraOcclusionMeshSplitter)
            .GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(splitter, null);
        Object.DestroyImmediate(host);

        Assert.That(part0Mesh == null, Is.True);
        Assert.That(part1Mesh == null, Is.True);
    }
}
#endif
