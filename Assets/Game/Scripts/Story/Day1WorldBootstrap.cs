using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Рантайм-объекты дня 1: записка под кружкой (интерьер) и дровник (двор StationMain).
/// Сцены не правятся: объекты создаются при загрузке сцены и живут в ней.
/// </summary>
[DisallowMultipleComponent]
public sealed class Day1WorldBootstrap : MonoBehaviour
{
    private GameObject note;
    private GameObject shed;
    private DayLoopManager dayManager;

    private void Start()
    {
        // Координатор сохраняется вместе с bootstrap, сами сугробы живут в StationMain.
        if (!TryGetComponent<SnowPileSpawner>(out _))
        {
            gameObject.AddComponent<SnowPileSpawner>();
        }
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (dayManager != null)
        {
            dayManager.DayStarted -= OnDayStarted;
        }
    }

    private void BindDayManager()
    {
        DayLoopManager current = DayLoopManager.Instance;
        if (dayManager == current)
        {
            return;
        }
        if (dayManager != null)
        {
            dayManager.DayStarted -= OnDayStarted;
        }
        dayManager = current;
        if (dayManager != null)
        {
            dayManager.DayStarted += OnDayStarted;
        }
    }

    private void OnDayStarted(int day)
    {
        if (day < 3)
        {
            if (shed != null)
            {
                Destroy(shed);
                shed = null;
            }

            Scene current = SceneManager.GetActiveScene();
            if (day == 1 && current.name == "GasStationInterior")
            {
                SpawnNote(current);
            }
            return;
        }
        // Дровник нужен и при переходе Д2 -> Д3 во дворе без перезагрузки сцены.
        Scene station = SceneManager.GetSceneByName("StationMain");
        if (station.IsValid() && station.isLoaded)
        {
            SpawnShed(station);
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!scene.IsValid() || !scene.isLoaded)
        {
            return;
        }

        BindDayManager();
        string name = scene.name.ToLowerInvariant();
        bool interior = name.Contains("interior");

        // Записка лежит только в доме: на улице её нет, пока игрок не зайдёт внутрь.
        if (interior)
        {
            SpawnNote(scene);
        }

        if (scene.name == "StationMain" && dayManager != null && dayManager.CurrentDay >= 3)
        {
            SpawnShed(scene);
        }
    }

    private void SpawnNote(Scene scene)
    {
        // Записку читают один раз за прохождение: после перезагрузки сцены (магазин → улица)
        // она не должна появляться снова.
        if (GameState.IsDayEventDone(KeeperNoteInteractable.ReadEventId))
        {
            return;
        }

        Transform existingNote = FindInScene(scene, "keepernote");
        if (existingNote != null && existingNote.gameObject.activeInHierarchy)
        {
            return;
        }

        // Записка лежит на прилавке с кассой внутри дома: на улице её нет,
        // пока игрок не зайдёт внутрь. Стойка тоже интерактивна, поэтому записке выдан
        // приоритет: иначе подсказку кассы получал бы тот, кто ближе к стойке, а не к записке.
        // Точку берём у самой модели магазина: у неё прилавок стоит не там, где стоял
        // куб старого интерьера, и жёсткая координата оставляла записку в воздухе.
        const float noteLift = 0.03f / 2f;
        if (!InteriorShopAnchors.TryGetCashDeskSurface(noteLift, out Vector3 pos))
        {
            Debug.LogWarning("[Snowpaw Station] Прилавок магазина не найден — записка не создана.");
            return;
        }

        note = GameObject.CreatePrimitive(PrimitiveType.Cube);
        note.name = "KeeperNote";
        note.transform.position = pos;
        note.transform.localScale = new Vector3(0.34f, 0.03f, 0.46f);
        note.transform.rotation = Quaternion.Euler(0f, 0f, 0f);
        ApplyInteractableLayer(note);

        // Записка лежит на прилавке — чтобы не провалиться сквозь него, убираем у куба
        // столкновения: маркеру хватает габаритов рендерера, а игроку мешать нечему.
        Collider noteCollider = note.GetComponent<Collider>();
        if (noteCollider != null)
        {
            Destroy(noteCollider);
        }

        Renderer renderer = note.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.color = new Color(0.95f, 0.9f, 0.72f);
            renderer.sharedMaterial = mat;
        }

        note.AddComponent<KeeperNoteInteractable>();
        // Приоритет 4 = «важнее всего на столе»: записка выигрывает у стойки и полки.
        ProximityInteractable.EnsureOn(note, 2.2f, 4);
        Debug.Log($"[Snowpaw Station] Записка смотрителя: {pos}.");
    }

    private void SpawnShed(Scene scene)
    {
        if (shed != null || FindInScene(scene, "woodshed") != null)
        {
            return;
        }

        Transform woodPile = FindInScene(scene, "wood");
        shed = GameObject.CreatePrimitive(PrimitiveType.Cube);
        SceneManager.MoveGameObjectToScene(shed, scene);
        shed.name = "WoodShed";
        Vector3 pos = woodPile != null
            ? woodPile.position + woodPile.right * 2.5f
            : new Vector3(8f, 0.6f, 3f);
        shed.transform.position = new Vector3(pos.x, 0.6f, pos.z);
        shed.transform.localScale = new Vector3(1.4f, 1.2f, 0.8f);
        ApplyInteractableLayer(shed);

        Renderer renderer = shed.GetComponent<Renderer>();
        if (renderer != null)
        {
            Material mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            mat.color = new Color(0.28f, 0.19f, 0.13f);
            renderer.sharedMaterial = mat;
        }

        shed.AddComponent<WoodShedInteractable>();
        ProximityInteractable.EnsureOn(shed, 2.4f);
        Debug.Log("[Snowpaw Station] Дровник создан у колоды (дровник до 6 поленьев).");
    }

    private static Transform FindInScene(Scene scene, string namePart)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform found = FindRecursive(roots[i].transform, namePart);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static Transform FindRecursive(Transform t, string namePart)
    {
        if (t.name.ToLowerInvariant().Contains(namePart))
        {
            return t;
        }

        for (int i = 0; i < t.childCount; i++)
        {
            Transform found = FindRecursive(t.GetChild(i), namePart);
            if (found != null)
            {
                return found;
            }
        }

        return null;
    }

    private static void ApplyInteractableLayer(GameObject go)
    {
        int layer = LayerMask.NameToLayer("Interactable");
        if (layer >= 0)
        {
            go.layer = layer;
        }
    }
}
