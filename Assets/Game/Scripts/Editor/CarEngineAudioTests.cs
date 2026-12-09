#if UNITY_INCLUDE_TESTS
using NUnit.Framework;
using Snowpaw.Service;
using UnityEngine;

public sealed class CarEngineAudioTests
{
    private const float NearDistance = 1.6f;
    private const float VerticalLimit = 3f;

    [Test]
    public void IsWithinNearDistance_BesideCarOrAtOwnPump_ReturnsTrue()
    {
        Bounds carAtPump2 = new Bounds(new Vector3(-15.29f, 1.65f, -2.60f), new Vector3(2.3f, 2.2f, 4.6f));
        Vector3 besideCar = new Vector3(-13.4f, 0.55f, -2.60f);
        Vector3 atPump2 = new Vector3(-13.26f, 0.50f, -2.97f);

        Assert.That(CarEngineAudio.IsWithinNearDistance(besideCar, carAtPump2, NearDistance, VerticalLimit), Is.True);
        Assert.That(CarEngineAudio.IsWithinNearDistance(atPump2, carAtPump2, NearDistance, VerticalLimit), Is.True);
    }

    [Test]
    public void IsWithinNearDistance_AtShopDoor_ReturnsFalse()
    {
        Bounds carAtPump2 = new Bounds(new Vector3(-15.29f, 1.65f, -2.60f), new Vector3(2.3f, 2.2f, 4.6f));
        Vector3 atShopDoor = new Vector3(-9.23f, 0.62f, -1.56f);

        Assert.That(CarEngineAudio.IsWithinNearDistance(atShopDoor, carAtPump2, NearDistance, VerticalLimit), Is.False);
    }

    [Test]
    public void IsWithinNearDistance_AtAdjacentPump_ReturnsFalse()
    {
        Bounds carAtPump2 = new Bounds(new Vector3(-15.29f, 1.65f, -2.60f), new Vector3(2.3f, 2.2f, 4.6f));
        Vector3 atPump1 = new Vector3(-13.26f, 0.50f, 2.87f);

        Assert.That(CarEngineAudio.IsWithinNearDistance(atPump1, carAtPump2, NearDistance, VerticalLimit), Is.False);
    }

    [Test]
    public void IsWithinNearDistance_ExceedsVerticalLimit_ReturnsFalse()
    {
        Bounds carAtPump2 = new Bounds(new Vector3(-15.29f, 1.65f, -2.60f), new Vector3(2.3f, 2.2f, 4.6f));
        Vector3 highAboveCar = new Vector3(-15.29f, 6.0f, -2.60f);

        Assert.That(CarEngineAudio.IsWithinNearDistance(highAboveCar, carAtPump2, NearDistance, VerticalLimit), Is.False);
    }
}
#endif
