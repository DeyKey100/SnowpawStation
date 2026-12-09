#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class CameraOcclusionFaderTests
{
    private readonly List<Object> created = new List<Object>();
    private GameObject faderHost;
    private CameraOcclusionFader fader;
    private GameObject targetObject;
    private GameObject cameraObject;
    private Camera testCamera;
    private Shader urpLitShader;
    private Shader urpUnlitShader;

    [SetUp]
    public void SetUp()
    {
        urpLitShader = Shader.Find("Universal Render Pipeline/Lit");
        urpUnlitShader = Shader.Find("Universal Render Pipeline/Unlit");
        Assert.That(urpLitShader, Is.Not.Null, "URP Lit shader is required for tests.");

        targetObject = CreateGo("TestTarget");
        targetObject.transform.position = Vector3.zero;

        cameraObject = CreateGo("TestCamera");
        testCamera = cameraObject.AddComponent<Camera>();
        cameraObject.transform.position = new Vector3(0f, 3f, -6f);
        cameraObject.transform.LookAt(targetObject.transform.position);

        faderHost = CreateGo("TestFaderHost");
        fader = faderHost.AddComponent<CameraOcclusionFader>();
        fader.SetTargets(targetObject.transform, testCamera);
        SetField("occlusionLayers", (LayerMask)(1 << 0));
        SetField("fadedAlpha", 0.15f);
        SetField("fadeOutSpeed", 10f);
        SetField("fadeInSpeed", 6f);
        SetField("restoreDelay", 0.08f);
        SetField("targetVerticalOffset", 0f);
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

    private GameObject CreateGo(string name)
    {
        GameObject go = new GameObject(name);
        created.Add(go);
        return go;
    }

    private Material CreateMaterial(Shader shader, Color color)
    {
        Material mat = new Material(shader);
        mat.SetColor("_BaseColor", color);
        created.Add(mat);
        return mat;
    }

    private GameObject CreateBoxObstacle(string name, Vector3 position, Vector3 scale, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.position = position;
        box.transform.localScale = scale;
        box.GetComponent<MeshRenderer>().sharedMaterial = material;
        created.Add(box);
        return box;
    }

    private void SetField(string name, object value)
    {
        FieldInfo field = typeof(CameraOcclusionFader).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Missing field {name}");
        field.SetValue(fader, value);
    }

    [Test]
    public void ObstacleBetweenTargetAndCamera_FadesClonedMaterialWithoutMutatingOriginal()
    {
        Material sharedMat = CreateMaterial(urpLitShader, new Color(0.8f, 0.3f, 0.2f, 1f));
        GameObject obstacle = CreateBoxObstacle("Pillar", new Vector3(0f, 1.5f, -3f), new Vector3(1f, 3f, 1f), sharedMat);
        MeshRenderer renderer = obstacle.GetComponent<MeshRenderer>();
        Physics.SyncTransforms();

        for (int i = 0; i < 20; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(1));
        Material activeMat = renderer.sharedMaterial;
        Assert.That(activeMat, Is.Not.SameAs(sharedMat));
        Assert.That(activeMat.GetFloat("_Surface"), Is.EqualTo(1f));
        Assert.That(activeMat.GetFloat("_ZWrite"), Is.EqualTo(0f));
        Assert.That(activeMat.renderQueue, Is.EqualTo((int)RenderQueue.Transparent));
        Assert.That(activeMat.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));

        // Исходный общий материал остался полностью нетронутым.
        Assert.That(sharedMat.GetFloat("_Surface"), Is.EqualTo(0f));
        Assert.That(sharedMat.GetColor("_BaseColor").a, Is.EqualTo(1f).Within(0.001f));
    }

    [Test]
    public void ObstacleLeavesSightline_WaitsRestoreDelayThenRestoresOriginalMaterial()
    {
        Material sharedMat = CreateMaterial(urpLitShader, Color.white);
        GameObject obstacle = CreateBoxObstacle("Dispenser", new Vector3(0f, 1.5f, -3f), Vector3.one, sharedMat);
        MeshRenderer renderer = obstacle.GetComponent<MeshRenderer>();
        Material[] originalArray = renderer.sharedMaterials;
        Physics.SyncTransforms();

        for (int i = 0; i < 15; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(renderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));

        obstacle.transform.position = new Vector3(30f, 1.5f, 30f);
        Physics.SyncTransforms();

        // Пока идёт restoreDelay (0.08 c), прозрачность удерживается.
        fader.StepOcclusion(0.04f);
        Assert.That(fader.ActiveFadedCount, Is.EqualTo(1));
        Assert.That(renderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));

        for (int i = 0; i < 30; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(0));
        Assert.That(renderer.sharedMaterials, Is.EqualTo(originalArray));
        Assert.That(renderer.sharedMaterial, Is.SameAs(sharedMat));
    }

    [Test]
    public void CameraInsideParentCollider_FadesChildMeshesAndSkipsParticleRenderer()
    {
        Material bodyMat = CreateMaterial(urpLitShader, Color.blue);
        Material lightMat = CreateMaterial(urpUnlitShader != null ? urpUnlitShader : urpLitShader, Color.yellow);

        GameObject carRoot = CreateGo("VisitorCar");
        carRoot.transform.position = cameraObject.transform.position;
        BoxCollider carBox = carRoot.AddComponent<BoxCollider>();
        carBox.size = new Vector3(2.2f, 1.8f, 4.4f);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
        body.name = "Body";
        Object.DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(carRoot.transform, false);
        MeshRenderer bodyRenderer = body.GetComponent<MeshRenderer>();
        bodyRenderer.sharedMaterial = bodyMat;

        GameObject headlight = GameObject.CreatePrimitive(PrimitiveType.Cube);
        headlight.name = "Headlight";
        Object.DestroyImmediate(headlight.GetComponent<Collider>());
        headlight.transform.SetParent(carRoot.transform, false);
        MeshRenderer lightRenderer = headlight.GetComponent<MeshRenderer>();
        lightRenderer.sharedMaterial = lightMat;

        GameObject snowFx = new GameObject("WheelSnow");
        snowFx.transform.SetParent(carRoot.transform, false);
        ParticleSystem ps = snowFx.AddComponent<ParticleSystem>();
        ParticleSystemRenderer psRenderer = snowFx.GetComponent<ParticleSystemRenderer>();
        Assert.That(ps, Is.Not.Null);

        Physics.SyncTransforms();

        for (int i = 0; i < 15; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(2));
        Assert.That(bodyRenderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));
        Assert.That(lightRenderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));
        Assert.That(psRenderer.sharedMaterial, Is.Not.EqualTo(bodyRenderer.sharedMaterial));
    }

    [Test]
    public void AlphaClipMaterial_ScalesCutoffWithFadeAndRestores()
    {
        Material clipMat = CreateMaterial(urpLitShader, Color.white);
        clipMat.SetFloat("_AlphaClip", 1f);
        clipMat.SetFloat("_Cutoff", 0.35f);
        clipMat.EnableKeyword("_ALPHATEST_ON");

        GameObject fence = CreateBoxObstacle("Fence", new Vector3(0f, 1.5f, -3f), Vector3.one, clipMat);
        MeshRenderer renderer = fence.GetComponent<MeshRenderer>();
        Physics.SyncTransforms();

        for (int i = 0; i < 20; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(renderer.sharedMaterial.GetFloat("_Cutoff"), Is.EqualTo(0.35f * 0.15f).Within(0.01f));

        fader.RestoreAllImmediate();
        Assert.That(renderer.sharedMaterial, Is.SameAs(clipMat));
        Assert.That(clipMat.GetFloat("_Cutoff"), Is.EqualTo(0.35f).Within(0.001f));
    }

    [Test]
    public void OcclusionTarget_IgnoreAndExtraRenderers_Respected()
    {
        Material matA = CreateMaterial(urpLitShader, Color.white);
        Material matB = CreateMaterial(urpLitShader, Color.gray);

        GameObject ignored = CreateBoxObstacle("Ground", new Vector3(0f, 1.5f, -3f), Vector3.one, matA);
        ignored.AddComponent<CameraOcclusionTarget>().Configure(true);

        GameObject siblingLamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        siblingLamp.name = "stat_lamp";
        Object.DestroyImmediate(siblingLamp.GetComponent<Collider>());
        siblingLamp.transform.position = new Vector3(20f, 5f, 20f);
        MeshRenderer lampRenderer = siblingLamp.GetComponent<MeshRenderer>();
        lampRenderer.sharedMaterial = matB;
        created.Add(siblingLamp);

        GameObject canopy = CreateBoxObstacle("stat_building", new Vector3(0f, 1.5f, -3f), Vector3.one, matA);
        canopy.AddComponent<CameraOcclusionTarget>().Configure(false, lampRenderer);
        MeshRenderer canopyRenderer = canopy.GetComponent<MeshRenderer>();

        Physics.SyncTransforms();

        for (int i = 0; i < 20; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(ignored.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(matA));
        Assert.That(canopyRenderer.sharedMaterial, Is.Not.SameAs(matA));
        Assert.That(lampRenderer.sharedMaterial, Is.Not.SameAs(matB));
        Assert.That(lampRenderer.sharedMaterial.GetColor("_BaseColor").a, Is.EqualTo(0.15f).Within(0.01f));
    }

    [Test]
    public void TriggersPlayerAndCharacterControllers_AreIgnored()
    {
        Material mat = CreateMaterial(urpLitShader, Color.white);

        GameObject triggerObj = CreateBoxObstacle("TriggerZone", new Vector3(0f, 1.5f, -3f), Vector3.one, mat);
        triggerObj.GetComponent<Collider>().isTrigger = true;

        GameObject playerObj = CreateBoxObstacle("PlayerObj", new Vector3(0f, 1.5f, -2.5f), Vector3.one, mat);
        playerObj.tag = "Player";

        GameObject npcObj = CreateGo("NpcCharacter");
        npcObj.transform.position = new Vector3(0f, 1.5f, -2f);
        npcObj.AddComponent<CharacterController>();
        MeshFilter mf = npcObj.AddComponent<MeshFilter>();
        mf.sharedMesh = triggerObj.GetComponent<MeshFilter>().sharedMesh;
        MeshRenderer npcRenderer = npcObj.AddComponent<MeshRenderer>();
        npcRenderer.sharedMaterial = mat;

        Physics.SyncTransforms();

        for (int i = 0; i < 10; i++)
        {
            fader.StepOcclusion(0.05f);
        }

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(0));
        Assert.That(triggerObj.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(mat));
        Assert.That(playerObj.GetComponent<MeshRenderer>().sharedMaterial, Is.SameAs(mat));
        Assert.That(npcRenderer.sharedMaterial, Is.SameAs(mat));
    }

    [Test]
    public void OnDisable_RestoresOriginalMaterialsImmediately()
    {
        Material sharedMat = CreateMaterial(urpLitShader, Color.white);
        GameObject obstacle = CreateBoxObstacle("Obstacle", new Vector3(0f, 1.5f, -3f), Vector3.one, sharedMat);
        MeshRenderer renderer = obstacle.GetComponent<MeshRenderer>();
        Physics.SyncTransforms();

        fader.StepOcclusion(0.1f);
        Assert.That(fader.ActiveFadedCount, Is.EqualTo(1));
        Assert.That(renderer.sharedMaterial, Is.Not.SameAs(sharedMat));

        typeof(CameraOcclusionFader)
            .GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(fader, null);

        Assert.That(fader.ActiveFadedCount, Is.EqualTo(0));
        Assert.That(renderer.sharedMaterial, Is.SameAs(sharedMat));
    }
}
#endif
