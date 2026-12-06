using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Поднимает всё необходимое для игры прямо во время выполнения:
/// NetworkManager с UnityTransport, арену, UI и камеру от третьего лица.
/// Благодаря этому проект работает сразу после нажатия Play даже в пустой сцене,
/// и продолжает работать в собранном билде (метод вызывается и в плеере).
/// </summary>
public static class PrototypeBootstrap
{
    private const string PlayerPrefabResource = "PlayerCube";
    private const string MaterialResource = "WorldMaterial";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Initialize()
    {
        // Если сцена будет перезагружена (например, при синхронизации клиента),
        // арена и камера должны появиться снова.
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        EnsureArena();
        EnsureCamera();

        NetworkManager networkManager = NetworkManager.Singleton;
        bool createdManager = false;
        if (networkManager == null)
        {
            networkManager = CreateNetworkManager();
            createdManager = true;
        }

        if (networkManager != null)
        {
            // Конфигурируем и только что созданный менеджер, и тот, что мог
            // уже лежать в сцене. Иначе у сценового NetworkManager остаётся
            // пустой NetworkTransport, и StartHost падает с
            // "No transport has been selected!".
            ConfigureNetworkManager(networkManager);

            GameObject playerPrefab = networkManager.NetworkConfig.PlayerPrefab;
            NetworkObject playerNetworkObject =
                playerPrefab != null ? playerPrefab.GetComponent<NetworkObject>() : null;
            string transportName = networkManager.NetworkConfig.NetworkTransport != null
                ? networkManager.NetworkConfig.NetworkTransport.GetType().Name
                : "НЕТ";

            Debug.Log(
                $"[Arrtifact] NetworkManager {(createdManager ? "создан" : "найден в сцене")}, " +
                $"транспорт: {transportName}, " +
                $"префаб игрока: {(playerPrefab != null ? playerPrefab.name : "нет")}, " +
                $"hash={(playerNetworkObject != null ? playerNetworkObject.PrefabIdHash : 0)}, " +
                $"зарегистрировано префабов: {networkManager.NetworkConfig.Prefabs.Prefabs.Count}");
        }

        EnsureNetworkUI(networkManager);
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureArena();
        EnsureCamera();
    }

    private static NetworkManager CreateNetworkManager()
    {
        GameObject managerObject = new GameObject("NetworkManager");

        // Транспорт добавляется до NetworkManager, как в стандартной сцене NGO.
        managerObject.AddComponent<UnityTransport>();
        NetworkManager networkManager = managerObject.AddComponent<NetworkManager>();

        Object.DontDestroyOnLoad(managerObject);
        return networkManager;
    }

    private static void ConfigureNetworkManager(NetworkManager networkManager)
    {
        if (networkManager.NetworkConfig == null)
        {
            networkManager.NetworkConfig = new NetworkConfig();
        }

        NetworkConfig config = networkManager.NetworkConfig;

        // Сценовый NetworkManager мог быть добавлен вручную без транспорта.
        // В таком случае подключаем UnityTransport автоматически.
        if (config.NetworkTransport == null)
        {
            UnityTransport transport = networkManager.GetComponent<UnityTransport>();
            if (transport == null)
            {
                transport = networkManager.gameObject.AddComponent<UnityTransport>();
            }

            config.NetworkTransport = transport;
        }

        config.NetworkTopology = NetworkTopologyTypes.ClientServer;
        networkManager.RunInBackground = true;

        if (config.TickRate <= 0)
        {
            config.TickRate = 30;
        }

        EnsurePlayerPrefab(networkManager);
    }

    private static void EnsurePlayerPrefab(NetworkManager networkManager)
    {
        if (networkManager.NetworkConfig == null)
        {
            networkManager.NetworkConfig = new NetworkConfig();
        }

        GameObject playerPrefab = networkManager.NetworkConfig.PlayerPrefab;
        if (playerPrefab == null)
        {
            playerPrefab = Resources.Load<GameObject>(PlayerPrefabResource);
            if (playerPrefab == null)
            {
                Debug.LogError(
                    $"Не найден префаб игрока Resources/{PlayerPrefabResource}. " +
                    "Пересоздайте его через меню Tools -> Build Multiplayer Prototype.");
                return;
            }

            networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
        }

        if (playerPrefab.GetComponent<NetworkObject>() == null)
        {
            Debug.LogError($"Префаб {playerPrefab.name} не содержит NetworkObject.");
            return;
        }

        bool alreadyRegistered = false;
        foreach (NetworkPrefab registeredPrefab in networkManager.NetworkConfig.Prefabs.Prefabs)
        {
            if (registeredPrefab != null && registeredPrefab.Prefab == playerPrefab)
            {
                alreadyRegistered = true;
                break;
            }
        }

        if (!alreadyRegistered)
        {
            networkManager.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = playerPrefab });
        }
    }

    private static void EnsureNetworkUI(NetworkManager networkManager)
    {
        if (networkManager == null) return;

        NetworkUI networkUI = networkManager.GetComponent<NetworkUI>();
        if (networkUI == null)
        {
            networkUI = networkManager.gameObject.AddComponent<NetworkUI>();
        }

        // Поддерживаем автозапуск: Arrtifact.exe -host | -server | -client -ip ... -port ...
        networkUI.ApplyCommandLine();
    }

    public static void EnsureCamera()
    {
        Camera mainCamera = Camera.main;
        if (mainCamera == null)
        {
            GameObject cameraObject = new GameObject("Main Camera");
            cameraObject.tag = "MainCamera";
            mainCamera = cameraObject.AddComponent<Camera>();
            cameraObject.AddComponent<AudioListener>();
        }

        if (mainCamera.GetComponent<PlayerCamera>() == null)
        {
            mainCamera.gameObject.AddComponent<PlayerCamera>();
        }
    }

    private static void EnsureArena()
    {
        // Арена могла быть создана редакторским инструментом — не дублируем.
        if (GameObject.Find("ArenaFloor") != null) return;

        GameObject arenaRoot = new GameObject("Arena");

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "ArenaFloor";
        floor.transform.SetParent(arenaRoot.transform);
        floor.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        floor.transform.localScale = new Vector3(2f, 1f, 2f); // 20 x 20
        SetMaterial(floor, new Color(0.17f, 0.19f, 0.23f));

        CreateBorder(arenaRoot.transform, new Vector3(0f, 0.2f, 10.25f), new Vector3(20.5f, 0.4f, 0.5f));
        CreateBorder(arenaRoot.transform, new Vector3(0f, 0.2f, -10.25f), new Vector3(20.5f, 0.4f, 0.5f));
        CreateBorder(arenaRoot.transform, new Vector3(10.25f, 0.2f, 0f), new Vector3(0.5f, 0.4f, 20.5f));
        CreateBorder(arenaRoot.transform, new Vector3(-10.25f, 0.2f, 0f), new Vector3(0.5f, 0.4f, 20.5f));

        // Ориентиры, чтобы движение и поворот камеры читались визуально.
        CreateMarker(arenaRoot.transform, new Vector3(0f, 0.03f, 0f), new Vector3(3f, 0.06f, 0.2f), new Color(0.35f, 0.55f, 0.9f));
        CreateMarker(arenaRoot.transform, new Vector3(0f, 0.03f, 0f), new Vector3(0.2f, 0.06f, 3f), new Color(0.35f, 0.55f, 0.9f));

        CreateMarker(arenaRoot.transform, new Vector3(4.5f, 0.03f, 0f), new Vector3(1f, 0.06f, 1f), new Color(0.9f, 0.7f, 0.3f));
    }

    private static void CreateBorder(Transform parent, Vector3 position, Vector3 scale)
    {
        GameObject border = GameObject.CreatePrimitive(PrimitiveType.Cube);
        border.name = "ArenaBorder";
        border.transform.SetParent(parent);
        border.transform.SetPositionAndRotation(position, Quaternion.identity);
        border.transform.localScale = scale;
        SetMaterial(border, new Color(0.1f, 0.12f, 0.16f));
    }

    private static void CreateMarker(Transform parent, Vector3 position, Vector3 scale, Color color)
    {
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.name = "ArenaMarker";
        marker.transform.SetParent(parent);
        marker.transform.SetPositionAndRotation(position, Quaternion.identity);
        marker.transform.localScale = scale;

        Collider collider = marker.GetComponent<Collider>();
        if (collider != null)
        {
            Object.Destroy(collider);
        }

        SetMaterial(marker, color);
    }

    private static void SetMaterial(GameObject target, Color color)
    {
        Renderer renderer = target.GetComponent<Renderer>();
        if (renderer == null) return;

        Material baseMaterial = Resources.Load<Material>(MaterialResource);
        Material material;

        if (baseMaterial != null)
        {
            material = new Material(baseMaterial);
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            material = new Material(shader);
        }

        int baseColorId = Shader.PropertyToID("_BaseColor");
        if (material.HasProperty(baseColorId))
        {
            material.SetColor(baseColorId, color);
        }

        material.color = color;
        renderer.material = material;
    }
}
