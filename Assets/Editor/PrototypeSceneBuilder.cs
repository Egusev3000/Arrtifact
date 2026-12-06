#if UNITY_EDITOR
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-инструмент для сборки мультиплеерной сцены.
/// Пункт верхнего меню: Tools -> Build Multiplayer Prototype
/// Арена и камера создаются автоматически в Play Mode, но инструмент
/// дополнительно расставляет NetworkManager и префаб игрока в сцене.
/// </summary>
public static class PrototypeSceneBuilder
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PrefabPath = "Assets/Resources/PlayerCube.prefab";
    private const string MaterialPath = "Assets/Resources/WorldMaterial.mat";

    [MenuItem("Tools/Build Multiplayer Prototype")]
    public static void BuildMultiplayerPrototype()
    {
        // 1. Открываем целевую сцену
        Scene scene = EditorSceneManager.OpenScene(ScenePath);

        // 2. Очищаем сцену, оставляя камеру, свет и глобальный volume
        ClearSceneExceptEnvironment(scene);

        // 3. Гарантируем наличие камеры с контроллером от третьего лица
        PrototypeBootstrap.EnsureCamera();

        // 4. Префаб игрока (если его нет — создаём программно)
        GameObject playerPrefab = EnsurePlayerPrefab();

        // 5. NetworkManager + UnityTransport + UI
        GameObject networkManagerObject = new GameObject("NetworkManager");
        UnityTransport transport = networkManagerObject.AddComponent<UnityTransport>();
        NetworkManager networkManager = networkManagerObject.AddComponent<NetworkManager>();

        if (networkManager.NetworkConfig == null)
        {
            networkManager.NetworkConfig = new NetworkConfig();
        }

        networkManager.NetworkConfig.NetworkTransport = transport;
        networkManager.NetworkConfig.PlayerPrefab = playerPrefab;

        if (playerPrefab != null)
        {
            networkManager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = playerPrefab });
        }

        if (networkManagerObject.GetComponent<NetworkUI>() == null)
        {
            networkManagerObject.AddComponent<NetworkUI>();
        }

        // 6. Сохраняем сцену и все ассеты
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Selection.activeGameObject = networkManagerObject;
        Debug.Log("Прототип успешно собран! Нажмите Play, затем Host или Client.");
    }

    private static GameObject EnsurePlayerPrefab()
    {
        GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (existingPrefab != null)
        {
            return existingPrefab;
        }

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        GameObject playerInstance = GameObject.CreatePrimitive(PrimitiveType.Cube);
        playerInstance.name = "PlayerCube";
        playerInstance.transform.position = new Vector3(0f, 0.5f, 0f);

        Renderer renderer = playerInstance.GetComponent<Renderer>();
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (renderer != null && material != null)
        {
            renderer.sharedMaterial = material;
        }

        NetworkObject networkObject = playerInstance.AddComponent<NetworkObject>();
        networkObject.AutoObjectParentSync = true;

        NetworkTransform networkTransform = playerInstance.AddComponent<NetworkTransform>();
        networkTransform.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        networkTransform.SyncPositionX = true;
        networkTransform.SyncPositionY = true;
        networkTransform.SyncPositionZ = true;
        networkTransform.SyncRotAngleX = false;
        networkTransform.SyncRotAngleY = true;
        networkTransform.SyncRotAngleZ = false;
        networkTransform.SyncScaleX = false;
        networkTransform.SyncScaleY = false;
        networkTransform.SyncScaleZ = false;

        playerInstance.AddComponent<PlayerController>();
        playerInstance.AddComponent<PlayerColor>();

        GameObject prefabAsset = PrefabUtility.SaveAsPrefabAsset(playerInstance, PrefabPath);
        Object.DestroyImmediate(playerInstance);

        return prefabAsset;
    }

    private static void ClearSceneExceptEnvironment(Scene scene)
    {
        GameObject[] roots = scene.GetRootGameObjects();
        for (int i = roots.Length - 1; i >= 0; i--)
        {
            GameObject root = roots[i];
            if (root == null) continue;

            string rootName = root.name;
            if (rootName == "Main Camera" || rootName == "Directional Light" || rootName == "Global Volume")
            {
                continue;
            }

            Object.DestroyImmediate(root);
        }
    }
}
#endif
