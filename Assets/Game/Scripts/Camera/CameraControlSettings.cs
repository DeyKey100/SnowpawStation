using UnityEngine;

/// <summary>
/// Пользовательские настройки камеры (меню паузы → «Настройки»), хранятся в PlayerPrefs.
/// Базовые скорости живут в [SerializeField] на ThirdPersonCameraInput; здесь — только множитель игрока.
/// </summary>
public static class CameraControlSettings
{
    public const float MinMouseSensitivity = 0.2f;
    public const float MaxMouseSensitivity = 3f;

    private const string MouseSensitivityKey = "Settings.Camera.MouseSensitivity";
    private const string InvertYKey = "Settings.Camera.InvertY";

    private static bool loaded;
    private static float mouseSensitivity = 1f;
    private static bool invertY;

    public static float MouseSensitivity
    {
        get { EnsureLoaded(); return mouseSensitivity; }
        set
        {
            EnsureLoaded();
            mouseSensitivity = Mathf.Clamp(value, MinMouseSensitivity, MaxMouseSensitivity);
            PlayerPrefs.SetFloat(MouseSensitivityKey, mouseSensitivity);
        }
    }

    public static bool InvertY
    {
        get { EnsureLoaded(); return invertY; }
        set
        {
            EnsureLoaded();
            invertY = value;
            PlayerPrefs.SetInt(InvertYKey, value ? 1 : 0);
        }
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }

    private static void EnsureLoaded()
    {
        if (loaded)
        {
            return;
        }

        loaded = true;
        mouseSensitivity = Mathf.Clamp(
            PlayerPrefs.GetFloat(MouseSensitivityKey, 1f), MinMouseSensitivity, MaxMouseSensitivity);
        invertY = PlayerPrefs.GetInt(InvertYKey, 0) != 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        loaded = false;
    }
}
