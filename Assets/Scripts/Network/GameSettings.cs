using UnityEngine;

/// <summary>
/// Глобальные настройки игры с автосохранением в PlayerPrefs.
/// </summary>
public static class GameSettings
{
    private const string KeyFps = "Settings_TargetFps";
    private const string KeyVolume = "Settings_MasterVolume";
    private const string KeySensitivity = "Settings_MouseSensitivity";
    private const string KeyFov = "Settings_FieldOfView";
    private const string KeyFullscreen = "Settings_Fullscreen";

    // Доступные варианты FPS (-1 = без ограничений)
    public static readonly int[] FpsOptions = { 30, 60, 120, -1 };
    public static readonly string[] FpsLabels = { "30", "60", "120", "Без лимита" };

    public static int TargetFps { get; private set; } = 60;
    public static float MasterVolume { get; private set; } = 1f;
    public static float MouseSensitivity { get; private set; } = 0.15f;
    public static float FieldOfView { get; private set; } = 75f;
    public static bool Fullscreen { get; private set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void LoadAndApply()
    {
        TargetFps = PlayerPrefs.GetInt(KeyFps, 60);
        MasterVolume = PlayerPrefs.GetFloat(KeyVolume, 1f);
        MouseSensitivity = PlayerPrefs.GetFloat(KeySensitivity, 0.15f);
        FieldOfView = PlayerPrefs.GetFloat(KeyFov, 75f);
        Fullscreen = PlayerPrefs.GetInt(KeyFullscreen, Screen.fullScreen ? 1 : 0) == 1;

        ApplyAll();
    }

    public static void SetTargetFps(int fps)
    {
        TargetFps = fps;
        PlayerPrefs.SetInt(KeyFps, fps);
        ApplyFps();
    }

    public static void SetMasterVolume(float volume)
    {
        MasterVolume = Mathf.Clamp01(volume);
        PlayerPrefs.SetFloat(KeyVolume, MasterVolume);
        AudioListener.volume = MasterVolume;
    }

    public static void SetMouseSensitivity(float sensitivity)
    {
        MouseSensitivity = Mathf.Clamp(sensitivity, 0.02f, 1.0f);
        PlayerPrefs.SetFloat(KeySensitivity, MouseSensitivity);
    }

    public static void SetFieldOfView(float fov)
    {
        FieldOfView = Mathf.Clamp(fov, 55f, 115f);
        PlayerPrefs.SetFloat(KeyFov, FieldOfView);
        ApplyCameraSettings();
    }

    public static void SetFullscreen(bool fullscreen)
    {
        Fullscreen = fullscreen;
        PlayerPrefs.SetInt(KeyFullscreen, fullscreen ? 1 : 0);
        Screen.fullScreen = fullscreen;
    }

    public static void Save()
    {
        PlayerPrefs.Save();
    }

    public static void ApplyAll()
    {
        ApplyFps();
        AudioListener.volume = MasterVolume;
        Screen.fullScreen = Fullscreen;
        ApplyCameraSettings();
    }

    private static void ApplyFps()
    {
        // Отключаем VSync, иначе Unity игнорирует Application.targetFrameRate
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFps;
    }

    public static void ApplyCameraSettings()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            cam.fieldOfView = FieldOfView;
        }
    }
}
