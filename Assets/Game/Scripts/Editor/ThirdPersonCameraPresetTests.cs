#if UNITY_INCLUDE_TESTS
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ThirdPersonCameraPresetTests
{
    private GameObject host;
    private CinemachineOrbitalFollow orbit;
    private ThirdPersonCameraInput cameraInput;
    private CameraZonePreset defaultPreset;
    private CameraZonePreset backyardPreset;

    [SetUp]
    public void SetUp()
    {
        defaultPreset = ScriptableObject.CreateInstance<CameraZonePreset>();
        defaultPreset.name = "DefaultStationCameraPreset";
        defaultPreset.SetValues(45f, 34f, 5.6f);

        backyardPreset = ScriptableObject.CreateInstance<CameraZonePreset>();
        backyardPreset.name = "BackyardCameraPreset";
        backyardPreset.SetValues(-135f, 38f, 4.5f);

        host = new GameObject("ThirdPersonCamera_Test");
        host.AddComponent<CinemachineCamera>();
        orbit = host.AddComponent<CinemachineOrbitalFollow>();
        orbit.Radius = 5.6f;
        orbit.HorizontalAxis = new InputAxis { Value = 45f, Center = 45f, Range = new Vector2(22.5f, 67.5f) };
        orbit.VerticalAxis = new InputAxis { Value = 34f, Center = 34f, Range = new Vector2(29f, 39f) };

        cameraInput = host.AddComponent<ThirdPersonCameraInput>();
        SetField("horizontalYawLimit", 10f);
        SetField("verticalPitchLimit", 5f);
        SetField("defaultPreset", defaultPreset);
        InvokeMethod("Awake");
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(host);
        Object.DestroyImmediate(defaultPreset);
        Object.DestroyImmediate(backyardPreset);
    }

    private void InvokeMethod(string method) => typeof(ThirdPersonCameraInput)
        .GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cameraInput, null);

    private void SetField(string name, object value) => typeof(ThirdPersonCameraInput)
        .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(cameraInput, value);

    [Test]
    public void Awake_WithoutDefaultPreset_LogsErrorAndDisables()
    {
        GameObject unconfigured = new GameObject("ThirdPersonCamera_MissingPreset");
        try
        {
            unconfigured.AddComponent<CinemachineCamera>();
            unconfigured.AddComponent<CinemachineOrbitalFollow>();
            ThirdPersonCameraInput unconfiguredInput = unconfigured.AddComponent<ThirdPersonCameraInput>();

            LogAssert.Expect(LogType.Error, new Regex("defaultPreset"));
            typeof(ThirdPersonCameraInput)
                .GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(unconfiguredInput, null);

            Assert.That(unconfiguredInput.enabled, Is.False);
        }
        finally
        {
            Object.DestroyImmediate(unconfigured);
        }
    }

    [Test]
    public void ApplyPreset_UpdatesYawPitchAndZoomWithCameraLimits()
    {
        cameraInput.ApplyPreset(backyardPreset, true);

        Assert.That(cameraInput.Yaw, Is.EqualTo(-135f).Within(0.01f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(38f).Within(0.01f));
        Assert.That(cameraInput.OrbitRadius, Is.EqualTo(4.5f).Within(0.01f));
        Assert.That(orbit.HorizontalAxis.Range, Is.EqualTo(new Vector2(-145f, -125f)));
        Assert.That(orbit.VerticalAxis.Range, Is.EqualTo(new Vector2(33f, 43f)));

        cameraInput.SetView(-200f, 100f, false);
        Assert.That(cameraInput.Yaw, Is.EqualTo(-145f).Within(0.01f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(43f).Within(0.01f));
    }

    [Test]
    public void ResetToDefault_RestoresDefaultPreset()
    {
        cameraInput.ApplyPreset(backyardPreset, true);
        cameraInput.ResetToDefault(true);

        Assert.That(cameraInput.Yaw, Is.EqualTo(45f).Within(0.01f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(34f).Within(0.01f));
        Assert.That(cameraInput.OrbitRadius, Is.EqualTo(5.6f).Within(0.01f));
        Assert.That(orbit.HorizontalAxis.Range, Is.EqualTo(new Vector2(35f, 55f)));
        Assert.That(orbit.VerticalAxis.Range, Is.EqualTo(new Vector2(29f, 39f)));
    }

    [Test]
    public void ApplyPreset_Null_ResetsToDefaultPreset()
    {
        cameraInput.ApplyPreset(backyardPreset, true);
        cameraInput.ApplyPreset(null, true);

        Assert.That(cameraInput.ActivePreset, Is.SameAs(defaultPreset));
        Assert.That(cameraInput.Yaw, Is.EqualTo(45f).Within(0.01f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(34f).Within(0.01f));
        Assert.That(cameraInput.OrbitRadius, Is.EqualTo(5.6f).Within(0.01f));
    }

    [Test]
    public void SetView_Near180Degrees_UnwrapsIntoCorridor()
    {
        backyardPreset.SetValues(180f, 38f, 4.5f);
        cameraInput.ApplyPreset(backyardPreset, true);

        cameraInput.SetView(-175f, 38f, false);

        Assert.That(cameraInput.Yaw, Is.EqualTo(185f).Within(0.01f));
    }

    [Test]
    public void ResetToCorridor_AfterScriptedView_ReturnsToActivePreset()
    {
        cameraInput.ApplyPreset(backyardPreset, true);
        cameraInput.SetScriptedView(15f, 20f, false);
        cameraInput.ResetToCorridor(true);

        Assert.That(cameraInput.Yaw, Is.EqualTo(-135f).Within(0.01f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(38f).Within(0.01f));
    }

    [Test]
    public void CameraZonePreset_ClampsInvalidValues()
    {
        backyardPreset.SetValues(90f, 120f, 0.1f);

        Assert.That(backyardPreset.Pitch, Is.EqualTo(85f));
        Assert.That(backyardPreset.OrbitRadius, Is.EqualTo(0.5f));
    }

    [Test]
    public void ApplyLookInput_WithSmoothing_InterpolatesGraduallyAndClampsToCorridor()
    {
        SetField("smoothing", 12f);

        cameraInput.ApplyLookInput(new Vector2(20f, 10f));
        Assert.That(cameraInput.HasPendingLook, Is.True);

        cameraInput.StepLookSmoothing(0.016f);
        Assert.That(cameraInput.Yaw, Is.GreaterThan(45f).And.LessThan(55f));
        Assert.That(cameraInput.Pitch, Is.GreaterThan(34f).And.LessThan(39f));
        Assert.That(cameraInput.HasPendingLook, Is.True);

        for (int i = 0; i < 60; i++)
        {
            cameraInput.StepLookSmoothing(0.05f);
        }

        Assert.That(cameraInput.Yaw, Is.EqualTo(55f).Within(0.001f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(39f).Within(0.001f));
        Assert.That(cameraInput.HasPendingLook, Is.False);
    }

    [Test]
    public void StepLookSmoothing_IsFrameRateIndependent()
    {
        SetField("smoothing", 12f);

        cameraInput.ApplyLookInput(new Vector2(8f, -4f));
        cameraInput.StepLookSmoothing(0.08f);
        float yawSingleStep = cameraInput.Yaw;
        float pitchSingleStep = cameraInput.Pitch;

        cameraInput.ResetToDefault(true);
        cameraInput.ApplyLookInput(new Vector2(8f, -4f));
        cameraInput.StepLookSmoothing(0.04f);
        cameraInput.StepLookSmoothing(0.04f);

        Assert.That(cameraInput.Yaw, Is.EqualTo(yawSingleStep).Within(0.0001f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(pitchSingleStep).Within(0.0001f));
    }

    [Test]
    public void ApplyLookInput_WithZeroSmoothing_SnapsImmediately()
    {
        SetField("smoothing", 0f);

        cameraInput.ApplyLookInput(new Vector2(6f, -3f));
        cameraInput.StepLookSmoothing(0.016f);

        Assert.That(cameraInput.Yaw, Is.EqualTo(51f).Within(0.001f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(31f).Within(0.001f));
        Assert.That(cameraInput.HasPendingLook, Is.False);
    }

    [Test]
    public void SetView_CancelsPendingLookSmoothing()
    {
        SetField("smoothing", 12f);

        cameraInput.ApplyLookInput(new Vector2(10f, 5f));
        Assert.That(cameraInput.HasPendingLook, Is.True);

        cameraInput.SetView(40f, 32f, false);
        Assert.That(cameraInput.HasPendingLook, Is.False);

        cameraInput.StepLookSmoothing(0.1f);
        Assert.That(cameraInput.Yaw, Is.EqualTo(40f).Within(0.001f));
        Assert.That(cameraInput.Pitch, Is.EqualTo(32f).Within(0.001f));
    }
}
#endif
