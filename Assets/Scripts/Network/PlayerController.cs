using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Управление игроком на базе физики Rigidbody и общей гравитации движка:
/// WASD, прыжки (Space), ускорение со стаминой (Shift), сетевое здоровье, инвентарь (E) и анимации гуманоида.
/// </summary>
[RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerController : NetworkBehaviour
{
    [Header("Движение и прыжки")]
    [SerializeField] private float walkSpeed = 4.5f;
    [SerializeField] private float sprintSpeed = 8.0f;
    [SerializeField] private float jumpForce = 6.5f;
    [SerializeField] private float rotationSpeed = 14f;
    [SerializeField] private float bounds = 9.5f;
    [SerializeField] private float spawnRadius = 4.5f;
    [SerializeField] private float spawnY = 0.05f;

    [Header("Проверка земли (Ground Check)")]
    [SerializeField] private LayerMask groundLayers = ~0;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundCheckOffset = 0.05f;

    [Header("Выносливость (Стамина)")]
    [SerializeField] private float maxStamina = 100f;
    [SerializeField] private float staminaDrainPerSec = 28f;
    [SerializeField] private float staminaRegenPerSec = 18f;
    [SerializeField] private float staminaRegenDelay = 1.0f;

    [Header("Здоровье")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float worldBarHeightOffset = 2.05f;

    [Header("Анимации")]
    [SerializeField] private Animator animator;

    public readonly NetworkVariable<float> CurrentHealth = new NetworkVariable<float>(
        100f,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private Rigidbody rb;
    private float jumpCooldownTimer;
    private readonly Collider[] groundHits = new Collider[8];


    private float currentStamina;
    private float lastSprintTime;
    private bool sprintExhausted;

    private Vector2 moveInput;
    private bool isSprinting;
    private bool jumpRequested;
    private bool isGrounded = true;
    private bool wasGrounded = true;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int GroundedHash = Animator.StringToHash("Grounded");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int FreeFallHash = Animator.StringToHash("FreeFall");
    private static readonly int MotionSpeedHash = Animator.StringToHash("MotionSpeed");

    public float MaxHealth => maxHealth;
    public bool IsDead => CurrentHealth.Value <= 0f;

    private static Texture2D barBgTex, hpHighTex, hpLowTex, staminaTex, staminaExhaustedTex;
    private static GUIStyle barTextStyle;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
    }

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
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            TeleportToSpawnSlot();
            if (GetComponent<PlayerInventory>() == null)
            {
                gameObject.AddComponent<PlayerInventory>();
            }
        }
        else
        {
            rb.isKinematic = true;
        }

        CurrentHealth.OnValueChanged += OnHealthChanged;
    }

    [ServerRpc]
    public void DropItemServerRpc(Vector3 dropPos, string itemName, string description, int count, Color color)
    {
        WorldItem.SpawnInWorld(dropPos, itemName, description, count, color);
    }

    [ServerRpc]
    public void DropItemByIdServerRpc(Vector3 dropPos, string itemId, int count)
    {
        WorldItem.SpawnInWorld(dropPos, itemId, count);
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

    [ClientRpc]
    public void GiveItemByIdClientRpc(string itemId, int count, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        PlayerInventory inv = GetComponent<PlayerInventory>();
        if (inv != null)
        {
            inv.AddItem(itemId, count);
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

        float defense = 0f;
        float blockMultiplier = 1f;

        if (TryGetComponent(out PlayerCombat combat))
        {
            defense = combat.EquippedDefense.Value;
            if (combat.IsBlocking.Value)
            {
                blockMultiplier = 0.35f; // Щит поглощает 65% урона
            }
        }

        float mitigated = amount * (100f / (100f + Mathf.Max(0f, defense))) * blockMultiplier;
        CurrentHealth.Value = Mathf.Max(0f, CurrentHealth.Value - Mathf.Max(1f, mitigated));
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

    public bool TryConsumeStamina(float amount)
    {
        if (sprintExhausted || currentStamina < amount) return false;

        currentStamina -= amount;
        lastSprintTime = Time.time;

        if (currentStamina <= 0f)
        {
            currentStamina = 0f;
            sprintExhausted = true;
        }

        return true;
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
            rb.linearVelocity = Vector3.zero;
            TeleportToSpawnSlot();
        }
    }

    private void TeleportToSpawnSlot()
    {
        int slot = (int)(OwnerClientId % 8);
        float angle = slot * Mathf.PI * 2f / 8f;
        Vector3 spawnPos = new Vector3(Mathf.Cos(angle) * spawnRadius, spawnY, Mathf.Sin(angle) * spawnRadius);

        rb.position = spawnPos;
        transform.position = spawnPos;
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

        if (IsDead)
        {
            moveInput = Vector2.zero;
            isSprinting = false;
            UpdateAnimations();
            return;
        }

        moveInput = ReadMoveInput();
        bool isMoving = moveInput.sqrMagnitude > 0.0001f;
        bool wantsSprint = keyboard != null && keyboard.leftShiftKey.isPressed && isMoving && !PlayerCamera.IsInventoryOpen;

        HandleStaminaAndSprint(wantsSprint, out isSprinting);

        if (isGrounded && !PlayerCamera.IsInventoryOpen && keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
        {
            jumpRequested = true;
        }

        UpdateAnimations();
    }

    private void FixedUpdate()
    {
        if (!IsOwner || !IsSpawned) return;

        if (IsDead)
        {
            rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
            return;
        }

        CheckGrounded();
        HandlePhysicsMovement();
        HandlePhysicsJump();
        ClampArenaBounds();
    }
    private void CheckGrounded()
    {
        if (jumpCooldownTimer > 0f)
        {
            jumpCooldownTimer -= Time.fixedDeltaTime;
            isGrounded = false;
            return;
        }

        Vector3 spherePos = rb.position + Vector3.up * (groundCheckRadius - groundCheckOffset);
        int hitCount = Physics.OverlapSphereNonAlloc(spherePos, groundCheckRadius, groundHits, groundLayers, QueryTriggerInteraction.Ignore);

        isGrounded = false;
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = groundHits[i];
            if (col != null && !col.transform.IsChildOf(transform))
            {
                isGrounded = true;
                break;
            }
        }
    }


    private void HandlePhysicsMovement()
    {
        Vector3 velocity = rb.linearVelocity;
        Camera mainCamera = Camera.main;
        PlayerCamera playerCam = mainCamera != null ? mainCamera.GetComponent<PlayerCamera>() : null;

        // 1. В режиме от первого лица персонаж всегда смотрит туда же, куда и камера
        if (playerCam != null && playerCam.IsFirstPerson)
        {
            Quaternion lookRotation = Quaternion.Euler(0f, mainCamera.transform.eulerAngles.y, 0f);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, lookRotation, 25f * Time.fixedDeltaTime));
        }

        // 2. Движение
        if (moveInput.sqrMagnitude > 0.0001f)
        {
            Vector3 forward = Vector3.forward;
            Vector3 right = Vector3.right;

            if (mainCamera != null)
            {
                forward = Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up);
                right = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up);
                if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
                if (right.sqrMagnitude < 0.0001f) right = Vector3.right;
                forward.Normalize();
                right.Normalize();
            }

            Vector3 direction = (forward * moveInput.y + right * moveInput.x).normalized;
            float speed = isSprinting ? sprintSpeed : walkSpeed;

            velocity.x = direction.x * speed;
            velocity.z = direction.z * speed;

            // В режиме от 3-го лица поворачиваем тело в сторону бега
            if (playerCam == null || !playerCam.IsFirstPerson)
            {
                Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRotation, rotationSpeed * Time.fixedDeltaTime));
            }
        }
        else
        {
            velocity.x = 0f;
            velocity.z = 0f;
        }

        rb.linearVelocity = velocity;
    }


    private void HandlePhysicsJump()
    {
        if (!jumpRequested) return;
        jumpRequested = false;

        // Запрещаем проверку земли на 0.25 сек, чтобы персонаж успел оторваться от пола
        jumpCooldownTimer = 0.25f;
        isGrounded = false;

        Vector3 velocity = rb.linearVelocity;
        velocity.y = jumpForce;
        rb.linearVelocity = velocity;
    }


    private void ClampArenaBounds()
    {
        Vector3 pos = rb.position;
        bool clamped = false;

        if (pos.x < -bounds || pos.x > bounds)
        {
            pos.x = Mathf.Clamp(pos.x, -bounds, bounds);
            clamped = true;
        }

        if (pos.z < -bounds || pos.z > bounds)
        {
            pos.z = Mathf.Clamp(pos.z, -bounds, bounds);
            clamped = true;
        }

        if (clamped)
        {
            rb.position = pos;
        }
    }

    private void HandleStaminaAndSprint(bool wantsSprint, out bool sprintActive)
    {
        if (wantsSprint && !sprintExhausted && currentStamina > 0f)
        {
            sprintActive = true;
            currentStamina -= staminaDrainPerSec * Time.deltaTime;
            lastSprintTime = Time.time;

            if (currentStamina <= 0f)
            {
                currentStamina = 0f;
                sprintExhausted = true;
                sprintActive = false;
            }
        }
        else
        {
            sprintActive = false;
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

    private void UpdateAnimations()
    {
        if (animator == null) return;

        Vector3 horizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        float currentSpeed = horizontalVelocity.magnitude;

        animator.SetFloat(SpeedHash, currentSpeed, 0.1f, Time.deltaTime);
        animator.SetFloat(MotionSpeedHash, currentSpeed > 0.1f ? 1f : 0f);
        animator.SetBool(GroundedHash, isGrounded);
        animator.SetBool(FreeFallHash, !isGrounded && rb.linearVelocity.y < -0.5f);

        if (wasGrounded && !isGrounded)
        {
            animator.ResetTrigger(JumpHash);
            animator.SetTrigger(JumpHash);
        }
        else if (!wasGrounded && isGrounded)
        {
            // Обязательно сбрасываем триггер при приземлении, чтобы анимация не пошла на второй круг
            animator.ResetTrigger(JumpHash);
        }

        wasGrounded = isGrounded;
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

            DrawBar(new Rect(x, hpY, width, hpHeight), hpRatio, hpRatio > 0.3f ? hpHighTex : hpLowTex);
            GUI.Label(new Rect(x, hpY, width, hpHeight), $"{Mathf.CeilToInt(CurrentHealth.Value)} / {Mathf.CeilToInt(maxHealth)} HP", barTextStyle);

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
