#if UNITY_INCLUDE_TESTS
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class MainMenuNewGameTests
{
    private string saveBackupPath;
    private bool hadSaveBeforeTest;

    private GameObject testRoot;
    private GameObject cameraObject;
    private GameObject bookObject;
    private MainMenuBook book;

    [SetUp]
    public void SetUp()
    {
        hadSaveBeforeTest = File.Exists(SaveStore.FilePath);
        if (hadSaveBeforeTest)
        {
            saveBackupPath = Path.Combine(Path.GetTempPath(), $"snowpaw_test_backup_{System.Guid.NewGuid():N}.json");
            File.Copy(SaveStore.FilePath, saveBackupPath, overwrite: true);
        }

        SaveStore.Delete();
        GameState.ResetRun();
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

        if (bookObject != null)
        {
            Object.DestroyImmediate(bookObject);
        }

        if (cameraObject != null)
        {
            Object.DestroyImmediate(cameraObject);
        }

        if (testRoot != null)
        {
            Object.DestroyImmediate(testRoot);
        }

        SaveRunner.Stop();
        GameState.ResetRun();
        SaveStore.Delete();

        if (hadSaveBeforeTest && !string.IsNullOrEmpty(saveBackupPath) && File.Exists(saveBackupPath))
        {
            File.Copy(saveBackupPath, SaveStore.FilePath, overwrite: true);
            File.Delete(saveBackupPath);
        }
    }

    [Test]
    public void CreateStartNewGameMesh_HasExpectedPixelDimensionsAndValidGeometry()
    {
        Mesh mesh = MainMenuTextMeshBuilder.CreateStartNewGameMesh();
        try
        {
            Assert.That(mesh, Is.Not.Null);
            Assert.That(mesh.name, Is.EqualTo(MainMenuTextMeshBuilder.StartNewGameLabel));
            Assert.That(mesh.vertexCount, Is.GreaterThan(0));
            Assert.That(mesh.triangles.Length, Is.GreaterThan(0));

            float expectedWidth = 135f * MainMenuTextMeshBuilder.PixelUnit;
            float expectedHeight = 8f * MainMenuTextMeshBuilder.PixelUnit;
            float expectedDepth = 2f * MainMenuTextMeshBuilder.HalfDepth;

            Assert.That(mesh.bounds.size.x, Is.EqualTo(expectedWidth).Within(0.0001f));
            Assert.That(mesh.bounds.size.y, Is.EqualTo(expectedHeight).Within(0.00001f));
            Assert.That(mesh.bounds.size.z, Is.EqualTo(expectedDepth).Within(0.00001f));
            Assert.That(mesh.bounds.size.x, Is.GreaterThan(0.12f));
        }
        finally
        {
            Object.DestroyImmediate(mesh);
        }
    }

    [Test]
    public void MainMenuBookPrefab_UsesStartNewGameMesh()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(MainMenuBookTextBaker.PrefabPath);
        Assert.That(prefab, Is.Not.Null);

        Transform startNode = null;
        foreach (Transform child in prefab.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == "Начать игру")
            {
                startNode = child;
                break;
            }
        }

        Assert.That(startNode, Is.Not.Null);
        MeshFilter filter = startNode.GetComponent<MeshFilter>();
        Assert.That(filter, Is.Not.Null);
        Assert.That(filter.sharedMesh, Is.Not.Null);
        Assert.That(AssetDatabase.GetAssetPath(filter.sharedMesh), Is.EqualTo(MainMenuBookTextBaker.MeshAssetPath));
        Assert.That(filter.sharedMesh.bounds.size.x, Is.GreaterThan(0.12f));
    }

    [Test]
    public void StartGame_WithoutSaves_StartsImmediatelyWithoutConfirmation()
    {
        CreateBookHarness();
        Assert.That(SaveService.HasProgress, Is.False);

        bool opened = book.Open(false, () => { }, () => { });
        Assert.That(opened, Is.True);

        book.StartGame();

        Assert.That(book.IsConfirmingNewGame, Is.False);
        Assert.That(book.IsChoosing, Is.True);
    }

    [Test]
    public void StartGame_WithExistingSave_RequestsConfirmationAndCancelPreservesSave()
    {
        CreateBookHarness();
        SaveStore.Save(new SaveData { day = 2, phase = 1 });
        Assert.That(SaveService.HasProgress, Is.True);

        bool opened = book.Open(true, () => { }, () => { });
        Assert.That(opened, Is.True);

        book.StartGame();

        Assert.That(book.IsConfirmingNewGame, Is.True);
        Assert.That(book.IsChoosing, Is.False);
        Assert.That(SaveService.HasProgress, Is.True);

        book.CancelNewGameConfirmation();

        Assert.That(book.IsConfirmingNewGame, Is.False);
        Assert.That(book.IsChoosing, Is.False);
        SaveData loaded = SaveService.Load();
        Assert.That(loaded, Is.Not.Null);
        Assert.That(loaded.day, Is.EqualTo(2));
    }

    [Test]
    public void ConfirmNewGame_WithExistingSave_DeletesAllProgressAndStartsChoice()
    {
        CreateBookHarness();
        SaveStore.Save(new SaveData { day = 3, phase = 2 });
        GameState.GiveLetter(1, true);
        GameState.AddNote("Тестовая заметка");
        Assert.That(SaveService.HasProgress, Is.True);

        bool opened = book.Open(true, () => { }, () => { });
        Assert.That(opened, Is.True);

        book.StartGame();
        Assert.That(book.IsConfirmingNewGame, Is.True);

        book.ConfirmNewGame();

        Assert.That(book.IsConfirmingNewGame, Is.False);
        Assert.That(book.IsChoosing, Is.True);
        Assert.That(SaveStore.Exists, Is.False);
        Assert.That(SaveService.HasProgress, Is.False);
        Assert.That(GameState.HasLetter(1), Is.False);
        Assert.That(GameState.GetNotes().Count, Is.EqualTo(0));
    }

    private void CreateBookHarness()
    {
        testRoot = new GameObject("MainMenuTestRoot");
        if (AudioManager.Instance == null)
        {
            GameObject audioChild = new GameObject("TestAudioManager");
            audioChild.transform.SetParent(testRoot.transform, false);
            audioChild.AddComponent<AudioManager>();
        }

        cameraObject = new GameObject("TestMainCamera") { tag = "MainCamera" };
        cameraObject.AddComponent<Camera>();

        bookObject = new GameObject("TestMainMenuBook");
        book = bookObject.AddComponent<MainMenuBook>();
    }
}
#endif
