using System;
using System.IO;
using UnityEngine;

/// <summary>
/// Плоский снимок прогресса: один линейный прогон, без слотов.
/// Всё, что переживает перезапуск игры: день, фаза смены, состояние мира и
/// ключевые флаги истории. Позиция игрока хранится отдельно от логики —
/// сцена и точка возобновления восстановятся как были.
/// </summary>
[Serializable]
public sealed class SaveData
{
    public const int CurrentVersion = 1;

    public int version = CurrentVersion;
    public string savedAtUtc = "";

    /// <summary>Сцена, в которой стоял игрок.</summary>
    public string sceneName = "StationMain";

    /// <summary>Знает ли снимок точку игрока (иначе сцена сама поставит его на спавн).</summary>
    public bool hasPlayerPose;
    public float playerX;
    public float playerY;
    public float playerZ;
    public float playerYaw;
    public float playerPitch;

    // --- Машина дня ---
    public int day = 1;
    /// <summary>0 — утро, 1 — смена, 2 — вечер, 3 — ночь.</summary>
    public int phase;
    public bool sliceCompleted;
    public int carsServed;
    public bool stoveFueled;
    public float heat = 75f;

    public string[] taskIds = Array.Empty<string>();
    public int[] taskValues = Array.Empty<int>();
    public string[] guestIds = Array.Empty<string>();

    // --- Флаги истории ---
    public bool[] letterClarity = new bool[GameState.LetterCount];
    public bool[] lettersReceived = new bool[GameState.LetterCount];
    public bool[] gazeHeld = new bool[GameState.LetterCount];
    public bool noticedBarePaw;
    public bool redPickupHelped;
    public bool hasGlove;
    public bool hasShovel;

    public string[] observations = Array.Empty<string>();
    public string[] notes = Array.Empty<string>();
    public string[] shiftLog = Array.Empty<string>();
    public string[] doneDayEvents = Array.Empty<string>();
}

/// <summary>
/// Чтение и запись единственного файла прогресса в persistentDataPath.
/// Никакой сериализации сцены: только числа, строки и флаги.
/// </summary>
public static class SaveStore
{
    private const string FileName = "snowpaw-progress.json";

    public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

    public static bool Exists => File.Exists(FilePath);

    /// <summary>Последний сохранённый прогресс или null, если файла нет/он битый.</summary>
    public static SaveData Load()
    {
        if (!Exists)
        {
            return null;
        }

        try
        {
            string json = File.ReadAllText(FilePath);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            SaveData data = JsonUtility.FromJson<SaveData>(json);
            return data != null && data.version == SaveData.CurrentVersion ? data : null;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Snowpaw Station] Не удалось прочитать прогресс: {exception.Message}");
            return null;
        }
    }

    public static void Save(SaveData data)
    {
        if (data == null)
        {
            return;
        }

        data.version = SaveData.CurrentVersion;
        data.savedAtUtc = DateTime.UtcNow.ToString("o");

        try
        {
            File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Snowpaw Station] Не удалось записать прогресс: {exception.Message}");
        }
    }

    public static void Delete()
    {
        try
        {
            if (Exists)
            {
                File.Delete(FilePath);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"[Snowpaw Station] Не удалось удалить прогресс: {exception.Message}");
        }
    }
}
