using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Управление игроком: WASD, прыжки (Space), ускорение со стаминой (Shift),
/// сетевое здоровье (NetworkVariable) и инвентарь (E).
/// </summary>
[RequireComponent(typeof(NetworkObject))]
public class PlayerController : NetworkBehaviour
{
    [Header("Движение и прыжки")]
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField] private float sprintMultiplier = 1.65f;
    [SerializeField] private float jumpForce = 7.5f;
    [SerializeField] private float gravity = 20f;
    [SerializeField] private float groundHeight = 0.5f;
    [SerializeField] private float rotationSpeed = 14f;
    [SerializeField] private float bounds = 9.5f;
    [SerializeField] private float spawnRadius = 4.5f;

    [Header("Выносливость (Стамина)")]
    [SerializeField] private float maxStamina = 100f;
    [SerializeField] private float staminaDrainPerSec = 28f;
    [SerializeField] private float staminaRegenPerSec = 18f;
    [SerializeField] private float staminaRegenDelay = 1.0f;

    [Header("Здоровье")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float worldBarHeightOffset = 1.4f;

    public readonly NetworkVariable<float> CurrentHealth = new NetworkVariable<float>(
        100f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private float currentStamina;
    private float lastSprintTime;
    private bool sprintExhausted;
    private float verticalVelocity;
    private bool isGrounded = true;

    public float MaxHealth => maxHealth;
    public bool IsDead => CurrentHealth.Value <= 0f;

    private static Texture2D barBgTex, hpHighTex, hpLowTex, staminaTex, staminaExhaustedTex;
    private static GUIStyle barTextStyle;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        currentStamina = maxStamina;

        if (IsServer)
        {
            CurrentHealth.Value = maxHealth;
        }

        if (IsOwner)
        {
            TeleportToSpawnSlot();
            if (GetComponent<PlayerInventory>() == null)
            {
                gameObject.AddComponent<PlayerInventory>();
            }
        }


        CurrentHealth.OnValueChanged += OnHealthChanged;
    }

    [ServerRpc]
    public void DropItemServerRpc(Vector3 dropPos, string itemName, string description, int count, Color color)
    {
        WorldItem.SpawnInWorld(dropPos, itemName, description, count, color);
    }

    [ClientRpc]
    public void GiveItemClientRpc(string itemName, string description, int count, Color color, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        PlayerInventory inv = GetComponent<PlayerInventory>();
        if (inv != null)
        {
            inv.AddItem(itemName, description, count, color);
        }
    }

    public override void OnNetworkDespawn()
    {
        CurrentHealth.OnValueChanged -= OnHealthChanged;
        base.OnNetworkDespawn();
    }

    private void OnHealthChanged(float previousValue, float newValue)
    {
        if (newValue <= 0f && previousValue > 0f && IsServer)
        {
            Invoke(nameof(ServerRespawn), 2f);
        }
    }

    public void TakeDamage(float amount)
    {
        if (!IsServer || amount <= 0f || IsDead) return;
        CurrentHealth.Value = Mathf.Max(0f, CurrentHealth.Value - amount);
    }

    public void Heal(float amount)
    {
        if (!IsServer || amount <= 0f || IsDead) return;
        CurrentHealth.Value = Mathf.Min(maxHealth, CurrentHealth.Value + amount);
    }

    public void RestoreStamina(float amount)
    {
        currentStamina = Mathf.Min(maxStamina, currentStamina + amount);
        if (currentStamina > maxStamina * 0.25f) sprintExhausted = false;
    }

    [ServerRpc]
    public void RequestHealServerRpc(float amount) => Heal(amount);

    [ServerRpc]
    public void DebugDamageServerRpc(float amount) => TakeDamage(amount);

    private void ServerRespawn()
    {
        if (!IsServer) return;
        CurrentHealth.Value = maxHealth;
        RespawnClientRpc();
    }

    [ClientRpc]
    private void RespawnClientRpc()
    {
        if (IsOwner)
        {
            currentStamina = maxStamina;
            sprintExhausted = false;
            verticalVelocity = 0f;
            TeleportToSpawnSlot();
        }
    }

    private void TeleportToSpawnSlot()
    {
        int slot = (int)(OwnerClientId % 8);
        float angle = slot * Mathf.PI * 2f / 8f;
        transform.position = new Vector3(Mathf.Cos(angle) * spawnRadius, groundHeight, Mathf.Sin(angle) * spawnRadius);
        isGrounded = true;
    }
    private void Update()
    {
        if (!IsOwner || !IsSpawned) return;

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.kKey.wasPressedThisFrame)
        {
            DebugDamageServerRpc(20f);
        }

        if (IsDead) return;

        Vector2 input = ReadMoveInput();
        bool isMoving = input.sqrMagnitude > 0.0001f;
        bool wantsSprint = keyboard != null && keyboard.leftShiftKey.isPressed && isMoving && !PlayerCamera.IsInventoryOpen;

        HandleStaminaAndSprint(wantsSprint, out bool isSprinting);
        HandleMovementAndJump(keyboard, input, isMoving, isSprinting);
    }

    private void HandleStaminaAndSprint(bool wantsSprint, out bool isSprinting)
    {
        if (wantsSprint && !sprintExhausted && currentStamina > 0f)
        {
            isSprinting = true;
            currentStamina -= staminaDrainPerSec * Time.deltaTime;
            lastSprintTime = Time.time;

            if (currentStamina <= 0f)
            {
                currentStamina = 0f;
                sprintExhausted = true;
                isSprinting = false;
            }
        }
        else
        {
            isSprinting = false;
            if (Time.time - lastSprintTime >= staminaRegenDelay && currentStamina < maxStamina)
            {
                currentStamina = Mathf.Min(maxStamina, currentStamina + staminaRegenPerSec * Time.deltaTime);
                if (sprintExhausted && currentStamina >= maxStamina * 0.25f)
                {
                    sprintExhausted = false;
                }
            }
        }
    }

    private void HandleMovementAndJump(Keyboard keyboard, Vector2 input, bool isMoving, bool isSprinting)
    {
        Vector3 pos = transform.position;

        // Прыжок на Space (когда игрок на земле и не открыт инвентарь)
        if (isGrounded && !PlayerCamera.IsInventoryOpen && keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
        {
            verticalVelocity = jumpForce;
            isGrounded = false;
        }

        if (!isGrounded)
        {
            verticalVelocity -= gravity * Time.deltaTime;
            pos.y += verticalVelocity * Time.deltaTime;

            if (pos.y <= groundHeight)
            {
                pos.y = groundHeight;
                verticalVelocity = 0f;
                isGrounded = true;
            }
        }

        if (isMoving)
        {
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                forward = Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up);
                right = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up);
                if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
                if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
                forward.Normalize();
                right.Normalize();
            }

            Vector3 direction = (forward * input.y + right * input.x).normalized;
            float speed = isSprinting ? moveSpeed * sprintMultiplier : moveSpeed;

            pos.x = Mathf.Clamp(pos.x + direction.x * speed * Time.deltaTime, -bounds, bounds);
            pos.z = Mathf.Clamp(pos.z + direction.z * speed * Time.deltaTime, -bounds, bounds);

            Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
        }

        transform.position = pos;
    }

    private static Vector2 ReadMoveInput()
    {
        if (PlayerCamera.IsInventoryOpen) return Vector2.zero;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return Vector2.zero;

        float x = 0f, y = 0f;
        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) x -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) x += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) y -= 1f;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) y += 1f;
        return new Vector2(x, y);
    }

    private void OnGUI()
    {
        if (!IsSpawned) return;
        EnsureBarStyles();

        float hpRatio = maxHealth > 0f ? Mathf.Clamp01(CurrentHealth.Value / maxHealth) : 0f;

        if (IsOwner)
        {
            float width = 260f;
            float hpHeight = 22f;
            float stHeight = 14f;
            float x = (Screen.width - width) * 0.5f;
            float hpY = Screen.height - 62f;
            float stY = hpY + hpHeight + 4f;

            // Полоска HP
            DrawBar(new Rect(x, hpY, width, hpHeight), hpRatio, hpRatio > 0.3f ? hpHighTex : hpLowTex);
            GUI.Label(new Rect(x, hpY, width, hpHeight), $"{Mathf.CeilToInt(CurrentHealth.Value)} / {Mathf.CeilToInt(maxHealth)} HP", barTextStyle);

            // Полоска Стамины
            float stRatio = maxStamina > 0f ? Mathf.Clamp01(currentStamina / maxStamina) : 0f;
            DrawBar(new Rect(x, stY, width, stHeight), stRatio, sprintExhausted ? staminaExhaustedTex : staminaTex);
        }
        else
        {
            Camera cam = Camera.main;
            if (cam == null) return;

            Vector3 screenPos = cam.WorldToScreenPoint(transform.position + Vector3.up * worldBarHeightOffset);
            if (screenPos.z <= 0f) return;

            float width = 76f, height = 9f;
            DrawBar(new Rect(screenPos.x - width * 0.5f, (Screen.height - screenPos.y) - height * 0.5f, width, height), hpRatio, hpRatio > 0.3f ? hpHighTex : hpLowTex);
        }
    }

    private static void DrawBar(Rect rect, float ratio, Texture2D fillTex)
    {
        GUI.DrawTexture(rect, barBgTex);
        if (ratio > 0f)
        {
            GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f, (rect.width - 4f) * ratio, rect.height - 4f), fillTex);
        }
    }

    private static void EnsureBarStyles()
    {
        if (barBgTex != null) return;
        barBgTex = MakeTex(new Color(0.08f, 0.09f, 0.11f, 0.85f));
        hpHighTex = MakeTex(new Color(0.22f, 0.78f, 0.38f, 1f));
        hpLowTex = MakeTex(new Color(0.9f, 0.25f, 0.25f, 1f));
        staminaTex = MakeTex(new Color(0.22f, 0.65f, 0.95f, 1f));
        staminaExhaustedTex = MakeTex(new Color(0.85f, 0.55f, 0.15f, 1f));
        barTextStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
    }

    private static Texture2D MakeTex(Color c) { Texture2D t = new Texture2D(1, 1); t.SetPixel(0, 0, c); t.Apply(); return t; }
}
