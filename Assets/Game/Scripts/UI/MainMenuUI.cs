using System;

/// <summary>
/// Мост между заставкой и дневником: само меню живёт на страницах модели
/// (<see cref="MainMenuBook"/>), а этот класс лишь открывает и закрывает его.
/// </summary>
public sealed class MainMenuUI
{
    private static MainMenuUI current;

    /// <summary>Домен не перезагружается между запусками Play Mode — сбрасываем статики вручную.</summary>
    [UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        current = null;
    }

    private readonly MainMenuBook book;

    private MainMenuUI(MainMenuBook book)
    {
        this.book = book;
    }

    /// <summary>Меню сейчас открыто и ловит мышь.</summary>
    public static bool IsOpen => current != null && current.book != null && current.book.IsOpen;

    public static MainMenuUI Open(SaveData progress, Action onNewGame, Action onContinue)
    {
        CloseIfOpen();

        MainMenuBook found = UnityEngine.Object.FindFirstObjectByType<MainMenuBook>();
        if (found == null)
        {
            UnityEngine.Debug.LogWarning("[Snowpaw Station] Меню: модель дневника в сцене не найдена.");
            return null;
        }

        if (!found.Open(progress != null, onNewGame, onContinue))
        {
            return null;
        }

        current = new MainMenuUI(found);
        return current;
    }

    public static void CloseIfOpen()
    {
        if (current == null)
        {
            return;
        }

        MainMenuBook previous = current.book;
        current = null;
        if (previous != null)
        {
            previous.Close();
        }
    }

    public void Close()
    {
        CloseIfOpen();
    }
}
