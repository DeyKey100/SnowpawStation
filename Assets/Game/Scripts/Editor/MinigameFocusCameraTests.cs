#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using Unity.Cinemachine;
using UnityEngine;

public sealed class MinigameFocusCameraTests
{
    [Test]
    public void ResolveTargetBounds_UsesFocusAnchorFirst()
    {
        GameObject root = new GameObject("TargetRoot");
        GameObject anchor = new GameObject("FocusAnchor");
        anchor.transform.position = new Vector3(12f, 3f, -4f);

        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.transform.SetParent(root.transform, false);
        Renderer renderer = cube.GetComponent<Renderer>();

        try
        {
            Bounds bounds = MinigameFocusCameraRig.ResolveTargetBounds(root.transform, renderer, anchor.transform);
            Assert.That(bounds.center, Is.EqualTo(new Vector3(12f, 3f, -4f)));
            Assert.That(bounds.size, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            Object.DestroyImmediate(cube);
            Object.DestroyImmediate(anchor);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ResolveTargetBounds_EncapsulatesChildRenderers_WhenNoPrimaryRenderer()
    {
        GameObject root = new GameObject("WoodPileRoot");
        root.transform.position = Vector3.zero;

        GameObject childA = GameObject.CreatePrimitive(PrimitiveType.Cube);
        childA.transform.SetParent(root.transform, false);
        childA.transform.position = new Vector3(2f, 0.5f, 0f);

        GameObject childB = GameObject.CreatePrimitive(PrimitiveType.Cube);
        childB.transform.SetParent(root.transform, false);
        childB.transform.position = new Vector3(4f, 0.5f, 0f);

        try
        {
            Bounds bounds = MinigameFocusCameraRig.ResolveTargetBounds(root.transform);
            Assert.That(bounds.center.x, Is.EqualTo(3f).Within(0.01f));
            Assert.That(bounds.size.x, Is.EqualTo(3f).Within(0.01f));
        }
        finally
        {
            Object.DestroyImmediate(childB);
            Object.DestroyImmediate(childA);
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void ResolveTargetBounds_FallsBackToColliderAndRootPosition()
    {
        GameObject root = new GameObject("EmptyTarget");
        root.transform.position = new Vector3(-5f, 1f, 8f);

        try
        {
            Bounds positionFallback = MinigameFocusCameraRig.ResolveTargetBounds(root.transform);
            Assert.That(positionFallback.center, Is.EqualTo(new Vector3(-5f, 1f, 8f)));

            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(1f, 0f, 0f);
            box.size = new Vector3(2f, 2f, 2f);

            Bounds colliderBounds = MinigameFocusCameraRig.ResolveTargetBounds(root.transform);
            Assert.That(colliderBounds.center, Is.EqualTo(new Vector3(-4f, 1f, 8f)));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    [Test]
    public void BeginAndEndFocus_UpdatesVirtualCameraPriority()
    {
        MinigameFocusCameraRig rig = new MinigameFocusCameraRig("TestFocusCamera");
        GameObject target = new GameObject("FocusTarget");
        target.transform.position = new Vector3(0f, 1f, 4f);

        try
        {
            var settings = new MinigameFocusCameraSettings
            {
                priority = 35,
                fieldOfView = 42f
            };

            rig.BeginFocus(new Bounds(target.transform.position, Vector3.one), target.transform, settings);

            GameObject camObj = GameObject.Find("TestFocusCamera");
            Assert.That(camObj, Is.Not.Null);
            CinemachineCamera vcam = camObj.GetComponent<CinemachineCamera>();
            Assert.That(vcam.Priority.Value, Is.EqualTo(35));
            Assert.That(vcam.Lens.FieldOfView, Is.EqualTo(42f).Within(0.01f));

            rig.EndFocus();
            Assert.That(vcam.Priority.Value, Is.EqualTo(-10));
        }
        finally
        {
            rig.Dispose();
            GameObject leftover = GameObject.Find("TestFocusCamera");
            if (leftover != null)
            {
                Object.DestroyImmediate(leftover);
            }
            Object.DestroyImmediate(target);
        }
    }
}
#endif
