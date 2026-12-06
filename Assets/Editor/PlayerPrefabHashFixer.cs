using System.IO;
using System.Reflection;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Приводит GlobalObjectIdHash префаба игрока к значению, которое Unity/NGO
/// вычислили бы сами. Благодаря этому хеш одинаков в редакторе и в собранном
/// билде: иначе клиент не сможет заспавнить префаб, созданный сервером.
/// </summary>
[InitializeOnLoad]
internal static class PlayerPrefabHashFixer
{
    private const string PrefabPath = "Assets/Resources/PlayerCube.prefab";
    private const string MenuPath = "Tools/Arrtifact/Fix Player Prefab Hash";

    private static bool s_SubscribedToPlayMode;

    static PlayerPrefabHashFixer()
    {
        EditorApplication.delayCall += Fix;
    }

    [MenuItem(MenuPath)]
    private static void FixFromMenu()
    {
        Fix(force: true);
    }

    private static void Fix()
    {
        Fix(force: false);
    }

    private static void Fix(bool force)
    {
        // Не трогаем ассет во время Play mode: сессия уже использует текущий хеш.
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            if (!s_SubscribedToPlayMode)
            {
                s_SubscribedToPlayMode = true;
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
            }

            return;
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            if (force) Debug.LogError($"[Arrtifact] Не найден {PrefabPath}");
            return;
        }

        NetworkObject networkObject = prefab.GetComponent<NetworkObject>();
        if (networkObject == null)
        {
            Debug.LogError($"[Arrtifact] В {PrefabPath} нет компонента NetworkObject.");
            return;
        }

        SerializedObject serializedObject = new SerializedObject(networkObject);
        SerializedProperty hashProperty = serializedObject.FindProperty("GlobalObjectIdHash");
        if (hashProperty == null)
        {
            Debug.LogError("[Arrtifact] Не удалось найти сериализованное поле GlobalObjectIdHash.");
            return;
        }

        // Значение в памяти и значение в файле могут расходиться: OnValidate
        // меняет только загруженный объект и не всегда сохраняет ассет на диск.
        uint onDisk = ReadSerializedHashFromDisk();
        GlobalObjectId globalId = GlobalObjectId.GetGlobalObjectIdSlow(networkObject);

        // NetworkObject.OnValidate — это официальный путь, которым Unity
        // пересчитывает хеш. Вызываем его, чтобы не дублировать формулу.
        MethodInfo onValidate = typeof(NetworkObject).GetMethod(
            "OnValidate", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        if (onValidate == null)
        {
            Debug.LogError("[Arrtifact] Не удалось найти NetworkObject.OnValidate.");
            return;
        }

        onValidate.Invoke(networkObject, null);

        serializedObject.Update();
        uint computed = serializedObject.FindProperty("GlobalObjectIdHash").uintValue;

        Debug.Log(
            $"[Arrtifact] PlayerCube GlobalObjectId={globalId} " +
            $"hash в файле {onDisk}, вычисленный {computed} (PrefabIdHash={networkObject.PrefabIdHash})");

        if (computed == 0 || computed == onDisk)
        {
            return;
        }

        // Записываем вычисленное значение в сам префаб. Это важно: собранный
        // клиент читает хеш из файла, и он должен совпадать с серверным.
        serializedObject.FindProperty("GlobalObjectIdHash").uintValue = computed;
        serializedObject.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(networkObject);
        PrefabUtility.SavePrefabAsset(prefab);
        AssetDatabase.SaveAssets();
        Debug.Log("[Arrtifact] PlayerCube.prefab сохранён с актуальным GlobalObjectIdHash.");
    }

    private static uint ReadSerializedHashFromDisk()
    {
        if (!File.Exists(PrefabPath)) return 0;

        const string key = "GlobalObjectIdHash:";
        foreach (string line in File.ReadAllLines(PrefabPath))
        {
            string trimmed = line.Trim();
            if (!trimmed.StartsWith(key, System.StringComparison.Ordinal)) continue;

            string value = trimmed.Substring(key.Length).Trim();
            return uint.TryParse(value, out uint hash) ? hash : 0;
        }

        return 0;
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode) return;

        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        s_SubscribedToPlayMode = false;
        EditorApplication.delayCall += Fix;
    }
}
