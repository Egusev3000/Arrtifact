#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Сборка Windows-плеера из открытого редактора.
/// Пункт меню: Tools -> Arrtifact -> Build Windows Player.
/// Готовый exe можно запустить рядом с редактором, чтобы проверить
/// подключение клиента к хосту.
/// </summary>
public static class GameBuilder
{
    private const string OutputPath = "Builds/Arrtifact.exe";

    [MenuItem("Tools/Arrtifact/Build Windows Player")]
    public static void BuildWindowsPlayer()
    {
        // Если в открытой сцене есть несохранённые изменения, сначала
        // предлагаем их сохранить, чтобы билд совпадал с редактором.
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            return;
        }

        string outputDirectory = Path.GetDirectoryName(OutputPath);
        if (!string.IsNullOrEmpty(outputDirectory))
        {
            Directory.CreateDirectory(outputDirectory);
        }

        BuildPlayerOptions options = new BuildPlayerOptions
        {
            scenes = new[] { "Assets/Scenes/SampleScene.unity" },
            locationPathName = OutputPath,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log(
                $"[Arrtifact] Сборка готова: {OutputPath} " +
                $"({summary.totalSize / (1024f * 1024f):0.0} МБ, {summary.totalTime.TotalSeconds:0} с).");
            EditorUtility.RevealInFinder(OutputPath);
        }
        else
        {
            Debug.LogError(
                $"[Arrtifact] Сборка не удалась: {summary.result}, ошибок: {summary.totalErrors}.");
        }
    }
}
#endif
