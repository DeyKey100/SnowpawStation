#if UNITY_INCLUDE_TESTS
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Слайдеры страницы настроек (issue #57): точки ползунков не должны
/// сбрасываться, когда их трансформы перезаписывает анимация перелистывания.
/// </summary>
public sealed class MainMenuBookSliderTests
{
    private static readonly MethodInfo LateUpdateMethod =
        typeof(MainMenuBook).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo SetVolumeMethod =
        typeof(MainMenuBook).GetMethod("SetVolume", BindingFlags.Instance | BindingFlags.NonPublic);

    private GameObject testRoot;
    private GameObject cameraObject;
    private GameObject bookObject;
    private MainMenuBook book;
    private Transform knobSound;
    private Transform knobMusic;
    private Transform trackSound;
    private Transform trackMusic;
    private float previousSfxVolume;
    private float previousMusicVolume;

    [SetUp]
    public void SetUp()
    {
        testRoot = new GameObject("MainMenuSliderTestRoot");
        if (AudioManager.Instance == null)
        {
            GameObject audioChild = new GameObject("TestAudioManager");
            audioChild.transform.SetParent(testRoot.transform, false);
            audioChild.AddComponent<AudioManager>();
        }

        previousSfxVolume = AudioManager.Instance.SfxVolume;
        previousMusicVolume = AudioManager.Instance.MusicVolume;

        cameraObject = new GameObject("TestMainCamera") { tag = "MainCamera" };
        cameraObject.AddComponent<Camera>();

        // Узлы модели создаются до MainMenuBook: он ищет их в Awake.
        bookObject = new GameObject("TestMainMenuBook");
        knobSound = CreateNode(bookObject.transform, "Точка звуки");
        knobMusic = CreateNode(bookObject.transform, "Точка музыка");
        trackSound = CreateTrack(bookObject.transform, "Шкала звуки", new Vector3(0f, 0.6f, 0f));
        trackMusic = CreateTrack(bookObject.transform, "Шкала музыка", new Vector3(0f, -0.6f, 0f));
        book = bookObject.AddComponent<MainMenuBook>();
    }

    [TearDown]
    public void TearDown()
    {
        if (book != null)
        {
            book.StopAllCoroutines();
            if (book.IsOpen)
            {
                book.Close();
            }
        }

        Object.DestroyImmediate(bookObject);
        Object.DestroyImmediate(cameraObject);
        Object.DestroyImmediate(testRoot);

        // Громкость живёт в PlayerPrefs — возвращаем значения, которые были до теста.
        AudioManager audio = AudioManager.Instance;
        if (audio != null)
        {
            audio.SetSfxVolume(previousSfxVolume);
            audio.SetMusicVolume(previousMusicVolume);
        }
    }

    [Test]
    public void SetVolume_MovesKnobAndStoresVolume()
    {
        OpenBook();

        SetVolume(0, 0.75f);
        Assert.That(AudioManager.Instance.SfxVolume, Is.EqualTo(0.75f).Within(0.001f));
        AssertKnobValue(knobSound, trackSound, 0.75f);

        SetVolume(1, 0.25f);
        Assert.That(AudioManager.Instance.MusicVolume, Is.EqualTo(0.25f).Within(0.001f));
        AssertKnobValue(knobMusic, trackMusic, 0.25f);
    }

    [Test]
    public void LateUpdate_RestoresKnobs_AfterFlipAnimationOverwritesThem()
    {
        OpenBook();
        SetVolume(0, 0.9f);
        SetVolume(1, 0.1f);

        // Клип перелистывания вписывает в точки запечённые координаты у левого края.
        StompKnobToStart(knobSound, trackSound);
        StompKnobToStart(knobMusic, trackMusic);

        LateUpdateMethod.Invoke(book, null);

        AssertKnobValue(knobSound, trackSound, 0.9f);
        AssertKnobValue(knobMusic, trackMusic, 0.1f);
    }

    [Test]
    public void LateUpdate_RestoresKnobs_FromVolumeChangedOutsideTheBook()
    {
        OpenBook();
        SetVolume(0, 0.5f);
        SetVolume(1, 0.5f);

        // Громкость могли поменять в паузе или на радио — не через книгу.
        AudioManager.Instance.SetSfxVolume(0.2f);
        AudioManager.Instance.SetMusicVolume(0.8f);

        StompKnobToStart(knobSound, trackSound);
        StompKnobToStart(knobMusic, trackMusic);

        LateUpdateMethod.Invoke(book, null);

        AssertKnobValue(knobSound, trackSound, 0.2f);
        AssertKnobValue(knobMusic, trackMusic, 0.8f);
    }

    private void OpenBook()
    {
        bool opened = book.Open(false, () => { }, () => { });
        Assert.That(opened, Is.True);
    }

    private void SetVolume(int index, float value)
    {
        SetVolumeMethod.Invoke(book, new object[] { index, value });
    }

    /// <summary>Ставит точку в начало дорожки — так клип перелистывания «сбрасывает» слайдеры.</summary>
    private static void StompKnobToStart(Transform knob, Transform track)
    {
        BoxCollider box = track.GetComponent<BoxCollider>();
        Vector3 center = track.TransformPoint(box.center);
        Vector3 axis = track.right;
        float half = Mathf.Abs(box.size.x) * 0.5f * Mathf.Abs(track.lossyScale.x);
        Vector3 offset = knob.position - center;
        Vector3 side = offset - axis * Vector3.Dot(offset, axis);
        knob.position = center + side + axis * (-half);
    }

    private static void AssertKnobValue(Transform knob, Transform track, float value)
    {
        BoxCollider box = track.GetComponent<BoxCollider>();
        Assert.That(box, Is.Not.Null);
        Vector3 center = track.TransformPoint(box.center);
        Vector3 axis = track.right;
        float half = Mathf.Abs(box.size.x) * 0.5f * Mathf.Abs(track.lossyScale.x);
        float along = Vector3.Dot(knob.position - center, axis);
        Assert.That(along, Is.EqualTo((Mathf.Clamp01(value) * 2f - 1f) * half).Within(0.001f));
    }

    private static Transform CreateNode(Transform parent, string name)
    {
        GameObject node = new GameObject(name);
        node.transform.SetParent(parent, false);
        return node.transform;
    }

    private static Transform CreateTrack(Transform parent, string name, Vector3 localPosition)
    {
        GameObject track = GameObject.CreatePrimitive(PrimitiveType.Cube);
        track.name = name;
        track.transform.SetParent(parent, false);
        track.transform.localPosition = localPosition;
        track.transform.localScale = new Vector3(2f, 0.05f, 0.05f);
        return track.transform;
    }
}
#endif
