using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class WorldItem : NetworkBehaviour
{
    public readonly NetworkVariable<FixedString64Bytes> ItemId = new NetworkVariable<FixedString64Bytes>();
    public readonly NetworkVariable<FixedString64Bytes> ItemName = new NetworkVariable<FixedString64Bytes>();
    public readonly NetworkVariable<FixedString128Bytes> ItemDescription = new NetworkVariable<FixedString128Bytes>();
    public readonly NetworkVariable<int> ItemCount = new NetworkVariable<int>(1);
    public readonly NetworkVariable<Color> ItemColor = new NetworkVariable<Color>(Color.white);

    private static WorldItem hoveredItem;
    private static GUIStyle promptStyle;

    private Renderer sphereRenderer;
    private GameObject customVisualInstance;
    private float baseY;

    private static GameObject cachedPrefab;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterPrefabOnLoad()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null)
        {
            EnsurePrefabRegistered(nm);
        }
    }

    private static GameObject EnsurePrefabRegistered(NetworkManager nm)
    {
        if (cachedPrefab == null)
        {
            cachedPrefab = Resources.Load<GameObject>("WorldItem");
        }

        if (cachedPrefab == null || nm == null || nm.NetworkConfig == null) return null;

        bool alreadyRegistered = false;
        foreach (NetworkPrefab np in nm.NetworkConfig.Prefabs.Prefabs)
        {
            if (np.Prefab == cachedPrefab)
            {
                alreadyRegistered = true;
                break;
            }
        }

        if (!alreadyRegistered)
        {
            nm.AddNetworkPrefab(cachedPrefab);
        }

        return cachedPrefab;
    }

    public static void SpawnInWorld(Vector3 position, string itemId, int count)
    {
        ItemData data = ItemDatabase.Get(itemId);
        if (data != null)
        {
            SpawnInWorld(position, itemId, data.itemName, data.description, count, data.iconColor);
        }
        else
        {
            Debug.LogWarning($"[Arrtifact] Предмет '{itemId}' не найден в ItemDatabase.");
            SpawnInWorld(position, itemId, itemId, "", count, Color.white);
        }
    }

    public static void SpawnInWorld(Vector3 position, string name, string description, int count, Color color)
    {
        SpawnInWorld(position, "", name, description, count, color);
    }

    private static void SpawnInWorld(Vector3 position, string itemId, string name, string description, int count, Color color)
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;

        GameObject prefab = EnsurePrefabRegistered(nm);
        if (prefab == null)
        {
            Debug.LogError("[Arrtifact] Не найден Assets/Resources/WorldItem.prefab.");
            return;
        }

        GameObject instance = Instantiate(prefab, position, Quaternion.identity);
        NetworkObject netObj = instance.GetComponent<NetworkObject>();
        netObj.Spawn(true);

        WorldItem worldItem = instance.GetComponent<WorldItem>();
        worldItem.ItemId.Value = itemId ?? "";
        worldItem.ItemName.Value = name ?? "";
        worldItem.ItemDescription.Value = description ?? "";
        worldItem.ItemCount.Value = count;
        worldItem.ItemColor.Value = color;
    }
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        baseY = transform.position.y;

        Transform visual = transform.Find("SphereVisual");
        if (visual != null)
        {
            sphereRenderer = visual.GetComponent<Renderer>();
        }

        ApplyColor(ItemColor.Value);
        UpdateWorldVisual(ItemId.Value.ToString());

        ItemColor.OnValueChanged += (_, newColor) => ApplyColor(newColor);
        ItemId.OnValueChanged += (_, newId) => UpdateWorldVisual(newId.ToString());
    }

    private void UpdateWorldVisual(string itemId)
    {
        if (customVisualInstance != null)
        {
            Destroy(customVisualInstance);
            customVisualInstance = null;
        }

        Transform defaultSphere = transform.Find("SphereVisual");
        ItemData data = ItemDatabase.Get(itemId);

        if (data == null || data.worldVisualPrefab == null)
        {
            if (defaultSphere != null) defaultSphere.gameObject.SetActive(true);
            return;
        }

        if (defaultSphere != null)
        {
            defaultSphere.gameObject.SetActive(false);
        }

        customVisualInstance = Instantiate(data.worldVisualPrefab, transform, false);
        customVisualInstance.transform.localPosition = Vector3.zero;
        customVisualInstance.transform.localRotation = Quaternion.identity;

        foreach (Collider col in customVisualInstance.GetComponentsInChildren<Collider>())
        {
            Destroy(col);
        }
    }

    private void ApplyColor(Color color)
    {
        if (sphereRenderer != null)
        {
            sphereRenderer.material.color = color;
        }
    }

    private void Update()
    {
        if (!IsSpawned) return;

        transform.Rotate(Vector3.up, 75f * Time.deltaTime, Space.World);
        Vector3 pos = transform.position;
        pos.y = baseY + Mathf.Sin(Time.time * 3f) * 0.08f;
        transform.position = pos;

        if (hoveredItem == this && !PlayerCamera.IsInventoryOpen && Cursor.lockState == CursorLockMode.Locked)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.fKey.wasPressedThisFrame)
            {
                TryPickupLocalPlayer();
            }
        }
    }

    private void LateUpdate()
    {
        if (!IsSpawned || PlayerCamera.IsInventoryOpen || Cursor.lockState != CursorLockMode.Locked)
        {
            if (hoveredItem == this) hoveredItem = null;
            return;
        }

        Camera cam = Camera.main;
        NetworkManager nm = NetworkManager.Singleton;
        if (cam == null || nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return;

        Transform localPlayer = nm.LocalClient.PlayerObject.transform;
        if (Vector3.Distance(localPlayer.position, transform.position) > 4.5f)
        {
            if (hoveredItem == this) hoveredItem = null;
            return;
        }

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.SphereCast(ray, 0.35f, out RaycastHit hit, 16f))
        {
            WorldItem hitItem = hit.collider.GetComponentInParent<WorldItem>();
            if (hitItem != null)
            {
                hoveredItem = hitItem;
                return;
            }
        }

        if (hoveredItem == this) hoveredItem = null;
    }

    private void TryPickupLocalPlayer()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return;

        PlayerInventory inv = nm.LocalClient.PlayerObject.GetComponent<PlayerInventory>();
        if (inv != null)
        {
            inv.RequestPickupItem(this);
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void CollectServerRpc(ulong collectorClientId)
    {
        if (!IsServer || !IsSpawned) return;

        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && nm.ConnectedClients.TryGetValue(collectorClientId, out NetworkClient client) && client.PlayerObject != null)
        {
            PlayerController player = client.PlayerObject.GetComponent<PlayerController>();
            if (player != null)
            {
                string id = ItemId.Value.ToString();
                if (!string.IsNullOrEmpty(id))
                {
                    player.GiveItemByIdClientRpc(
                        id,
                        ItemCount.Value,
                        new ClientRpcParams
                        {
                            Send = new ClientRpcSendParams { TargetClientIds = new[] { collectorClientId } }
                        });
                }
                else
                {
                    player.GiveItemClientRpc(
                        ItemName.Value.ToString(),
                        ItemDescription.Value.ToString(),
                        ItemCount.Value,
                        ItemColor.Value,
                        new ClientRpcParams
                        {
                            Send = new ClientRpcSendParams { TargetClientIds = new[] { collectorClientId } }
                        });
                }
            }
        }

        if (hoveredItem == this) hoveredItem = null;
        NetworkObject.Despawn(true);
    }

    private void OnGUI()
    {
        if (hoveredItem != this || PlayerCamera.IsInventoryOpen || Cursor.lockState != CursorLockMode.Locked) return;

        if (promptStyle == null)
        {
            promptStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
        }

        string countSuffix = ItemCount.Value > 1 ? $" (x{ItemCount.Value})" : "";
        string text = $"[F] Подобрать: {ItemName.Value}{countSuffix}";

        float width = 280f;
        float height = 32f;
        GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.5f + 28f, width, height), text, promptStyle);
    }
}
