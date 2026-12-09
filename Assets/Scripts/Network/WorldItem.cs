using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject), typeof(Rigidbody))]
public class WorldItem : NetworkBehaviour
{
    public readonly NetworkVariable<FixedString64Bytes> ItemId = new NetworkVariable<FixedString64Bytes>();
    public readonly NetworkVariable<int> ItemCount = new NetworkVariable<int>(1);

    private static WorldItem hoveredItem;
    private static GUIStyle promptStyle;
    private static Material sharedOutlineMaterial;

    private Rigidbody rb;
    private Renderer sphereRenderer;
    private GameObject customVisualInstance;
    private readonly System.Collections.Generic.List<GameObject> outlineParts = new();

    private bool wasHighlighted;

    private static readonly int OutlineColorId = Shader.PropertyToID("_OutlineColor");
    private static GameObject cachedPrefab;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RegisterPrefabOnLoad()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null) EnsurePrefabRegistered(nm);
    }

    private static GameObject EnsurePrefabRegistered(NetworkManager nm)
    {
        if (cachedPrefab == null) cachedPrefab = Resources.Load<GameObject>("WorldItem");
        if (cachedPrefab == null || nm == null || nm.NetworkConfig == null) return null;

        foreach (NetworkPrefab np in nm.NetworkConfig.Prefabs.Prefabs)
        {
            if (np.Prefab == cachedPrefab) return cachedPrefab;
        }

        nm.AddNetworkPrefab(cachedPrefab);
        return cachedPrefab;
    }

    public static void SpawnInWorld(Vector3 position, string itemId, int count)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return;

        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer) return;

        GameObject prefab = EnsurePrefabRegistered(nm);
        if (prefab == null)
        {
            Debug.LogError("[Arrtifact] Не найден Assets/Resources/WorldItem.prefab.");
            return;
        }

        Quaternion spawnRot = Quaternion.Euler(Random.Range(-25f, 25f), Random.Range(0f, 360f), Random.Range(-25f, 25f));
        GameObject instance = Instantiate(prefab, position, spawnRot);

        NetworkObject netObj = instance.GetComponent<NetworkObject>();
        netObj.Spawn(true);

        WorldItem worldItem = instance.GetComponent<WorldItem>();
        worldItem.ItemId.Value = itemId.Trim();
        worldItem.ItemCount.Value = Mathf.Max(1, count);

        if (instance.TryGetComponent(out Rigidbody itemRb))
        {
            Vector3 tossDir = (Vector3.up * 1.3f + new Vector3(Random.Range(-0.6f, 0.6f), 0f, Random.Range(-0.6f, 0.6f))).normalized;
            itemRb.AddForce(tossDir * 3.2f, ForceMode.Impulse);
            itemRb.AddTorque(Random.insideUnitSphere * 1.5f, ForceMode.Impulse);
        }
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (rb != null)
        {
            rb.isKinematic = !IsServer;
            rb.useGravity = IsServer;
        }

        Transform visual = transform.Find("SphereVisual");
        if (visual != null) sphereRenderer = visual.GetComponent<Renderer>();

        UpdateWorldVisual(ItemId.Value.ToString());
        ItemId.OnValueChanged += (_, newId) => UpdateWorldVisual(newId.ToString());
    }

    private void UpdateWorldVisual(string itemId)
    {
        wasHighlighted = false;

        foreach (GameObject part in outlineParts)
        {
            if (part != null) Destroy(part);
        }
        outlineParts.Clear();

        if (customVisualInstance != null)
        {
            Destroy(customVisualInstance);
            customVisualInstance = null;
        }

        Transform defaultSphere = transform.Find("SphereVisual");
        Collider sphereCollider = defaultSphere != null ? defaultSphere.GetComponent<Collider>() : null;

        ItemData data = ItemDatabase.Get(itemId);
        bool hasCustomPrefab = data != null && data.worldVisualPrefab != null;

        if (defaultSphere != null)
        {
            defaultSphere.gameObject.SetActive(!hasCustomPrefab);
            if (sphereCollider != null) sphereCollider.enabled = !hasCustomPrefab;

            if (!hasCustomPrefab && data != null && sphereRenderer != null)
            {
                sphereRenderer.material.color = data.iconColor;
            }
        }

        GameObject visualRoot;
        if (!hasCustomPrefab)
        {
            visualRoot = defaultSphere != null ? defaultSphere.gameObject : gameObject;
        }
        else
        {
            customVisualInstance = Instantiate(data.worldVisualPrefab, transform, false);
            customVisualInstance.transform.localPosition = Vector3.zero;
            customVisualInstance.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            Collider[] existingColliders = customVisualInstance.GetComponentsInChildren<Collider>(true);
            if (existingColliders.Length == 0)
            {
                AddAutoCollider(customVisualInstance);
            }
            else
            {
                foreach (Collider col in existingColliders)
                {
                    col.enabled = true;
                    col.isTrigger = false;
                    if (col is MeshCollider meshCol) meshCol.convex = true;
                }
            }

            visualRoot = customVisualInstance;
        }

        if (rb != null && IsServer)
        {
            Physics.SyncTransforms();
            rb.ResetCenterOfMass();
            rb.ResetInertiaTensor();
            rb.WakeUp();
        }

        Color outlineColor = data != null ? data.iconColor : new Color(1f, 0.85f, 0.35f);
        BuildOutlineShell(visualRoot, outlineColor);
    }


    private static void AddAutoCollider(GameObject target)
    {
        MeshFilter[] meshFilters = target.GetComponentsInChildren<MeshFilter>(true);
        if (meshFilters.Length == 0)
        {
            target.AddComponent<SphereCollider>().radius = 0.25f;
            return;
        }

        Bounds localBounds = new Bounds();
        bool hasBounds = false;

        foreach (MeshFilter mf in meshFilters)
        {
            if (mf.sharedMesh == null) continue;

            Bounds meshBounds = mf.sharedMesh.bounds;
            // Переводим вершины локального AABB меша в пространство target
            Vector3 min = meshBounds.min;
            Vector3 max = meshBounds.max;

            Vector3[] corners = new Vector3[8]
            {
            new(min.x, min.y, min.z), new(max.x, min.y, min.z),
            new(min.x, max.y, min.z), new(max.x, max.y, min.z),
            new(min.x, min.y, max.z), new(max.x, min.y, max.z),
            new(min.x, max.y, max.z), new(max.x, max.y, max.z)
            };

            foreach (Vector3 c in corners)
            {
                Vector3 worldPoint = mf.transform.TransformPoint(c);
                Vector3 localPoint = target.transform.InverseTransformPoint(worldPoint);

                if (!hasBounds)
                {
                    localBounds = new Bounds(localPoint, Vector3.zero);
                    hasBounds = true;
                }
                else
                {
                    localBounds.Encapsulate(localPoint);
                }
            }
        }

        if (!hasBounds)
        {
            target.AddComponent<SphereCollider>().radius = 0.25f;
            return;
        }

        BoxCollider box = target.AddComponent<BoxCollider>();
        box.center = localBounds.center;
        box.size = Vector3.Max(localBounds.size, Vector3.one * 0.02f);
    }

    private void BuildOutlineShell(GameObject sourceRoot, Color outlineColor)
    {
        if (sourceRoot == null) return;

        if (sharedOutlineMaterial == null)
        {
            Shader outlineShader = Shader.Find("Arrtifact/ItemOutline");
            if (outlineShader != null)
            {
                sharedOutlineMaterial = new Material(outlineShader);
            }
        }

        if (sharedOutlineMaterial == null) return;

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        block.SetColor(OutlineColorId, outlineColor);

        foreach (MeshFilter mf in sourceRoot.GetComponentsInChildren<MeshFilter>(false))
        {
            if (mf.sharedMesh == null) continue;

            GameObject part = new GameObject(mf.name + "_Outline");
            part.transform.SetParent(mf.transform, false);
            part.transform.localPosition = Vector3.zero;
            part.transform.localRotation = Quaternion.identity;
            part.transform.localScale = Vector3.one;

            MeshFilter outMf = part.AddComponent<MeshFilter>();
            outMf.sharedMesh = mf.sharedMesh;

            MeshRenderer outMr = part.AddComponent<MeshRenderer>();
            outMr.sharedMaterial = sharedOutlineMaterial;
            outMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            outMr.receiveShadows = false;
            outMr.SetPropertyBlock(block);

            part.SetActive(false);
            outlineParts.Add(part);
        }
    }

    private void Update()
    {
        if (!IsSpawned) return;

        bool isHovered = hoveredItem == this && !PlayerCamera.IsInventoryOpen && Cursor.lockState == CursorLockMode.Locked;
        if (isHovered != wasHighlighted)
        {
            foreach (GameObject part in outlineParts)
            {
                if (part != null) part.SetActive(isHovered);
            }
            wasHighlighted = isHovered;
        }

        if (isHovered)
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
        if (inv != null) inv.RequestPickupItem(this);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void CollectServerRpc(ulong collectorClientId)
    {
        if (!IsServer || !IsSpawned) return;

        string id = ItemId.Value.ToString();
        if (!string.IsNullOrEmpty(id))
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm != null && nm.ConnectedClients.TryGetValue(collectorClientId, out NetworkClient client) && client.PlayerObject != null)
            {
                PlayerController player = client.PlayerObject.GetComponent<PlayerController>();
                if (player != null)
                {
                    player.GiveItemByIdClientRpc(
                        id,
                        ItemCount.Value,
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

        string id = ItemId.Value.ToString();
        ItemData data = ItemDatabase.Get(id);
        string displayName = data != null ? data.itemName : id;

        string countSuffix = ItemCount.Value > 1 ? $" (x{ItemCount.Value})" : "";
        string text = $"[F] Подобрать: {displayName}{countSuffix}";

        float width = 280f;
        float height = 32f;
        GUI.Box(new Rect((Screen.width - width) * 0.5f, Screen.height * 0.5f + 28f, width, height), text, promptStyle);
    }
}
