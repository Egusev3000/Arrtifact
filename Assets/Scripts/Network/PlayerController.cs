using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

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

    [Header("Проверка земли")]
    [SerializeField] private LayerMask groundLayers = ~0;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundCheckOffset = 0.05f;

    [Header("Выносливость и здоровье")]
    [SerializeField] private float baseMaxStamina = 100f;
    [SerializeField] private float staminaDrainPerSec = 28f;
    [SerializeField] private float staminaRegenPerSec = 18f;
    [SerializeField] private float staminaRegenDelay = 1.0f;
    [SerializeField] private float baseMaxHealth = 100f;

    [Header("Анимации")]
    [SerializeField] private Animator animator;

    public readonly NetworkVariable<float> CurrentHealth = new(
        100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Rigidbody rb;
    private PlayerInventory cachedInventory;
    private Camera cachedMainCam;
    private PlayerCamera cachedPlayerCam;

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

    public float MaxHealth => baseMaxHealth + (cachedInventory != null ? cachedInventory.TotalBonusHealth : 0f);
    public float MaxStamina => baseMaxStamina + (cachedInventory != null ? cachedInventory.TotalBonusStamina : 0f);
    public float CurrentStamina => currentStamina;
    public bool IsSprintExhausted => sprintExhausted;
    public bool IsDead => CurrentHealth.Value <= 0f;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        // Автоматически вешаем HUD, если его ещё нет на префабе
        if (GetComponent<PlayerHUD>() == null) gameObject.AddComponent<PlayerHUD>();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsOwner)
        {
            rb.isKinematic = false;
            rb.useGravity = true;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            TeleportToSpawnSlot();
            cachedInventory = GetComponent<PlayerInventory>() ?? gameObject.AddComponent<PlayerInventory>();
        }
        else
        {
            rb.isKinematic = true;
        }

        currentStamina = MaxStamina;
        if (IsServer) CurrentHealth.Value = MaxHealth;

        CurrentHealth.OnValueChanged += OnHealthChanged;
    }

    public override void OnNetworkDespawn()
    {
        CurrentHealth.OnValueChanged -= OnHealthChanged;
        base.OnNetworkDespawn();
    }

    [ServerRpc]
    public void DropItemByIdServerRpc(Vector3 dropPos, string itemId, int count)
    {
        WorldItem.SpawnInWorld(dropPos, itemId, count);
    }

    [ClientRpc]
    public void GiveItemByIdClientRpc(string itemId, int count, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        if (cachedInventory == null) cachedInventory = GetComponent<PlayerInventory>();
        if (cachedInventory != null) cachedInventory.AddItem(itemId, count);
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

        float defense = TryGetComponent(out PlayerEquipmentVisuals eq) ? eq.TotalEquippedDefense.Value : 0f;
        float blockMultiplier = (TryGetComponent(out PlayerCombat combat) && combat.IsBlocking.Value) ? 0.35f : 1f;

        float mitigated = amount * (100f / (100f + Mathf.Max(0f, defense))) * blockMultiplier;
        CurrentHealth.Value = Mathf.Max(0f, CurrentHealth.Value - Mathf.Max(1f, mitigated));
    }

    public void Heal(float amount)
    {
        if (!IsServer || amount <= 0f || IsDead) return;
        CurrentHealth.Value = Mathf.Min(MaxHealth, CurrentHealth.Value + amount);
    }

    public void RestoreStamina(float amount)
    {
        float maxStam = MaxStamina;
        currentStamina = Mathf.Min(maxStam, currentStamina + amount);
        if (currentStamina > maxStam * 0.25f) sprintExhausted = false;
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

    private void ServerRespawn()
    {
        if (!IsServer) return;
        CurrentHealth.Value = MaxHealth;
        RespawnClientRpc();
    }

    [ClientRpc]
    private void RespawnClientRpc()
    {
        if (!IsOwner) return;
        currentStamina = MaxStamina;
        sprintExhausted = false;
        rb.linearVelocity = Vector3.zero;
        TeleportToSpawnSlot();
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

        if (IsDead)
        {
            moveInput = Vector2.zero;
            isSprinting = false;
            UpdateAnimations();
            return;
        }

        Keyboard keyboard = Keyboard.current;
        moveInput = ReadMoveInput(keyboard);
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
        if (cachedMainCam == null)
        {
            cachedMainCam = Camera.main;
            if (cachedMainCam != null) cachedPlayerCam = cachedMainCam.GetComponent<PlayerCamera>();
        }

        Vector3 velocity = rb.linearVelocity;

        if (cachedPlayerCam != null && cachedPlayerCam.IsFirstPerson)
        {
            Quaternion lookRotation = Quaternion.Euler(0f, cachedMainCam.transform.eulerAngles.y, 0f);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, lookRotation, 25f * Time.fixedDeltaTime));
        }

        if (moveInput.sqrMagnitude > 0.0001f)
        {
            Vector3 forward = cachedMainCam != null ? Vector3.ProjectOnPlane(cachedMainCam.transform.forward, Vector3.up) : Vector3.forward;
            Vector3 right = cachedMainCam != null ? Vector3.ProjectOnPlane(cachedMainCam.transform.right, Vector3.up) : Vector3.right;
            forward = forward.sqrMagnitude < 0.0001f ? Vector3.forward : forward.normalized;
            right = right.sqrMagnitude < 0.0001f ? Vector3.right : right.normalized;

            Vector3 direction = (forward * moveInput.y + right * moveInput.x).normalized;
            float speed = isSprinting ? sprintSpeed : walkSpeed;

            velocity.x = direction.x * speed;
            velocity.z = direction.z * speed;

            if (cachedPlayerCam == null || !cachedPlayerCam.IsFirstPerson)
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

        jumpCooldownTimer = 0.25f;
        isGrounded = false;

        Vector3 velocity = rb.linearVelocity;
        velocity.y = jumpForce;
        rb.linearVelocity = velocity;
    }

    private void ClampArenaBounds()
    {
        Vector3 pos = rb.position;
        float clampedX = Mathf.Clamp(pos.x, -bounds, bounds);
        float clampedZ = Mathf.Clamp(pos.z, -bounds, bounds);

        if (!Mathf.Approximately(pos.x, clampedX) || !Mathf.Approximately(pos.z, clampedZ))
        {
            rb.position = new Vector3(clampedX, pos.y, clampedZ);
        }
    }

    private void HandleStaminaAndSprint(bool wantsSprint, out bool sprintActive)
    {
        float maxStam = MaxStamina;
        if (currentStamina > maxStam) currentStamina = maxStam;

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
            if (Time.time - lastSprintTime >= staminaRegenDelay && currentStamina < maxStam)
            {
                currentStamina = Mathf.Min(maxStam, currentStamina + staminaRegenPerSec * Time.deltaTime);
                if (sprintExhausted && currentStamina >= maxStam * 0.25f)
                {
                    sprintExhausted = false;
                }
            }
        }
    }

    private void UpdateAnimations()
    {
        if (animator == null) return;

        float currentSpeed = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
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
            animator.ResetTrigger(JumpHash);
        }

        wasGrounded = isGrounded;
    }

    private static Vector2 ReadMoveInput(Keyboard keyboard)
    {
        if (PlayerCamera.IsInventoryOpen || keyboard == null) return Vector2.zero;

        float x = 0f, y = 0f;
        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) x -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) x += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) y -= 1f;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) y += 1f;
        return new Vector2(x, y);
    }
}
