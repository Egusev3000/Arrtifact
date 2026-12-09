using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject), typeof(Rigidbody), typeof(CapsuleCollider))]
public class PlayerController : NetworkBehaviour
{
    [Header("Движение и прыжки")]
    [SerializeField] private float walkSpeed = 4.5f;
    [SerializeField] private float sprintSpeed = 8.0f;
    [SerializeField] private float jumpForce = 10.0f;
    [SerializeField] private float rotationSpeed = 14f;
    [SerializeField] private float bounds = 9.5f;
    [SerializeField] private float spawnRadius = 4.5f;
    [SerializeField] private float spawnY = 0.05f;

    [Header("Проверка земли")]
    [SerializeField] private LayerMask groundLayers = ~0;
    [SerializeField] private float groundCheckRadius = 0.25f;
    [SerializeField] private float groundCheckOffset = 0.05f;

    [Header("Характеристики")]
    [SerializeField] private float baseMaxStamina = 100f;
    [SerializeField] private float staminaDrainPerSec = 28f;
    [SerializeField] private float staminaRegenPerSec = 18f;
    [SerializeField] private float staminaRegenDelay = 1.0f;
    [SerializeField] private float baseMaxHealth = 100f;
    [SerializeField] private Animator animator;

    public readonly NetworkVariable<float> CurrentHealth = new(100f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<double> DeathTimestamp = new(-1.0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Rigidbody rb;
    private CapsuleCollider mainCapsule;
    private Rigidbody[] ragdollBodies;
    private Collider[] ragdollColliders;
    private PlayerInventory cachedInventory;
    private Camera cachedMainCam;
    private PlayerCamera cachedPlayerCam;

    private readonly string[] serverArtifacts = new string[2];
    private readonly Collider[] groundHits = new Collider[8];

    private float jumpCooldownTimer;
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
        mainCapsule = GetComponent<CapsuleCollider>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        PlayerRagdollBuilder.EnsureRagdoll(animator);
        ragdollBodies = GetComponentsInChildren<Rigidbody>(true);
        ragdollColliders = GetComponentsInChildren<Collider>(true);
        SetRagdollActive(false);

        if (GetComponent<PlayerHUD>() == null) gameObject.AddComponent<PlayerHUD>();
        if (GetComponent<PlayerDeathUI>() == null) gameObject.AddComponent<PlayerDeathUI>();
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
        if (IsServer)
        {
            CurrentHealth.Value = MaxHealth;
            DeathTimestamp.Value = -1.0;
        }

        CurrentHealth.OnValueChanged += OnHealthChanged;
        if (IsDead) SetDeathState(true);
    }

    public override void OnNetworkDespawn()
    {
        CurrentHealth.OnValueChanged -= OnHealthChanged;
        base.OnNetworkDespawn();
    }
    [ServerRpc]
    public void DropItemByIdServerRpc(Vector3 dropPos, string itemId, int count) => WorldItem.SpawnInWorld(dropPos, itemId, count);

    [ClientRpc]
    public void GiveItemByIdClientRpc(string itemId, int count, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        cachedInventory ??= GetComponent<PlayerInventory>();
        if (cachedInventory != null) cachedInventory.AddItem(itemId, count);
    }

    [ServerRpc]
    public void SyncArtifactsServerRpc(string art1Id, string art2Id)
    {
        serverArtifacts[0] = art1Id ?? string.Empty;
        serverArtifacts[1] = art2Id ?? string.Empty;
    }

    [ClientRpc]
    private void ConsumeArtifactSlotClientRpc(PlayerInventory.EquipSlotType slot, ClientRpcParams rpcParams = default)
    {
        if (!IsOwner) return;
        cachedInventory ??= GetComponent<PlayerInventory>();
        if (cachedInventory != null) cachedInventory.ClearEquipSlotLocal(slot);
    }

    public void TakeDamage(float amount)
    {
        if (!IsServer || amount <= 0f || IsDead) return;

        float defense = TryGetComponent(out PlayerEquipmentVisuals eq) ? eq.TotalEquippedDefense.Value : 0f;
        float blockMult = (TryGetComponent(out PlayerCombat combat) && combat.IsBlocking.Value) ? 0.35f : 1f;
        float mitigated = amount * (100f / (100f + Mathf.Max(0f, defense))) * blockMult;
        float nextHp = Mathf.Max(0f, CurrentHealth.Value - Mathf.Max(1f, mitigated));

        if (nextHp <= 0f)
        {
            if (TryConsumeArtifact(ArtifactItemData.ReviveBehavior.AutoOnDeath, out _, out float revivePct))
            {
                CurrentHealth.Value = Mathf.Max(1f, MaxHealth * revivePct);
                return;
            }
            CurrentHealth.Value = 0f;
            DeathTimestamp.Value = NetworkManager.ServerTime.Time;
        }
        else
        {
            CurrentHealth.Value = nextHp;
        }
    }

    public void Heal(float amount)
    {
        if (IsServer && amount > 0f && !IsDead)
            CurrentHealth.Value = Mathf.Min(MaxHealth, CurrentHealth.Value + amount);
    }

    [ServerRpc]
    public void RequestHealServerRpc(float amount) => Heal(amount);

    [ServerRpc]
    public void RequestManualRespawnServerRpc()
    {
        if (!IsServer || !IsDead || NetworkManager.ServerTime.Time - DeathTimestamp.Value < 9.8) return;

        DeathTimestamp.Value = -1.0;
        CurrentHealth.Value = MaxHealth;
        RespawnClientRpc();
    }

    [ServerRpc]
    public void ReviveTargetPlayerServerRpc(ulong targetNetId)
    {
        if (!IsServer || IsDead) return;
        if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(targetNetId, out NetworkObject targetObj)) return;

        PlayerController target = targetObj.GetComponent<PlayerController>();
        if (target == null || !target.IsDead) return;
        if (!TryConsumeArtifact(ArtifactItemData.ReviveBehavior.TargetOtherPlayer, out float range, out float revivePct)) return;
        if (Vector3.Distance(transform.position, target.transform.position) > range) return;

        target.DeathTimestamp.Value = -1.0;
        target.CurrentHealth.Value = Mathf.Max(1f, target.MaxHealth * revivePct);
    }

    private bool TryConsumeArtifact(ArtifactItemData.ReviveBehavior behavior, out float range, out float revivePct)
    {
        range = 4f;
        revivePct = 0.5f;
        PlayerInventory.EquipSlotType[] slots = { PlayerInventory.EquipSlotType.Artifact1, PlayerInventory.EquipSlotType.Artifact2 };

        for (int i = 0; i < 2; i++)
        {
            if (ItemDatabase.Get(serverArtifacts[i]) is ArtifactItemData art && art.reviveBehavior == behavior)
            {
                range = art.reviveRange;
                revivePct = art.reviveHealthPercent;
                serverArtifacts[i] = string.Empty;

                var rpcParams = new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } } };
                ConsumeArtifactSlotClientRpc(slots[i], rpcParams);
                return true;
            }
        }
        return false;
    }

    private void OnHealthChanged(float prev, float next)
    {
        if (next <= 0f && prev > 0f) SetDeathState(true);
        else if (next > 0f && prev <= 0f) SetDeathState(false);
    }

    private void SetDeathState(bool dead)
    {
        moveInput = Vector2.zero;
        isSprinting = false;
        jumpRequested = false;

        if (mainCapsule != null) mainCapsule.enabled = !dead;
        SetRagdollActive(dead);

        if (!dead && animator != null)
        {
            animator.Rebind();
            animator.Update(0f);
        }

        if (!IsOwner) return;

        rb.linearVelocity = Vector3.zero;
        rb.isKinematic = dead;

        if (dead)
        {
            cachedInventory ??= GetComponent<PlayerInventory>();
            if (cachedInventory != null && cachedInventory.IsOpen) cachedInventory.SetOpen(false);
            PlayerCamera.IsInventoryOpen = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    private void SetRagdollActive(bool active)
    {
        if (animator != null) animator.enabled = !active;

        foreach (Rigidbody r in ragdollBodies)
        {
            if (r == null || r == rb) continue;
            r.isKinematic = !active;
            if (active) { r.linearVelocity = Vector3.zero; r.angularVelocity = Vector3.zero; }
        }

        foreach (Collider c in ragdollColliders)
        {
            if (c != null && c != mainCapsule) c.enabled = active;
        }
    }
    [ClientRpc]
    private void RespawnClientRpc()
    {
        if (!IsOwner) return;
        currentStamina = MaxStamina;
        sprintExhausted = false;
        rb.isKinematic = false;
        rb.linearVelocity = Vector3.zero;
        TeleportToSpawnSlot();
    }

    private void TeleportToSpawnSlot()
    {
        float angle = (OwnerClientId % 8) * Mathf.PI * 2f / 8f;
        Vector3 pos = new(Mathf.Cos(angle) * spawnRadius, spawnY, Mathf.Sin(angle) * spawnRadius);
        rb.position = pos;
        transform.position = pos;
        isGrounded = true;
    }

    public void RestoreStamina(float amount)
    {
        currentStamina = Mathf.Min(MaxStamina, currentStamina + amount);
        if (currentStamina > MaxStamina * 0.25f) sprintExhausted = false;
    }

    public bool TryConsumeStamina(float amount)
    {
        if (sprintExhausted || currentStamina < amount) return false;
        currentStamina -= amount;
        lastSprintTime = Time.time;
        if (currentStamina <= 0f) { currentStamina = 0f; sprintExhausted = true; }
        return true;
    }

    private void Update()
    {
        if (!IsOwner || !IsSpawned || IsDead) return;

        Keyboard kb = Keyboard.current;
        moveInput = ReadMoveInput(kb);
        bool wantsSprint = kb != null && kb.leftShiftKey.isPressed && moveInput.sqrMagnitude > 0.0001f && !PlayerCamera.IsInventoryOpen;

        HandleStamina(wantsSprint);

        if (isGrounded && !PlayerCamera.IsInventoryOpen && kb != null && kb.spaceKey.wasPressedThisFrame)
            jumpRequested = true;

        UpdateAnimations();
    }

    private void FixedUpdate()
    {
        if (!IsOwner || !IsSpawned || IsDead) return;

        CheckGrounded();
        Move();
        Jump();
        ClampBounds();
    }

    private void CheckGrounded()
    {
        if (jumpCooldownTimer > 0f) { jumpCooldownTimer -= Time.fixedDeltaTime; isGrounded = false; return; }

        Vector3 spherePos = rb.position + Vector3.up * (groundCheckRadius - groundCheckOffset);
        int hits = Physics.OverlapSphereNonAlloc(spherePos, groundCheckRadius, groundHits, groundLayers, QueryTriggerInteraction.Ignore);

        isGrounded = false;
        for (int i = 0; i < hits; i++)
        {
            if (groundHits[i] != null && !groundHits[i].transform.IsChildOf(transform)) { isGrounded = true; break; }
        }
    }

    private void Move()
    {
        if (cachedMainCam == null && (cachedMainCam = Camera.main) != null)
            cachedPlayerCam = cachedMainCam.GetComponent<PlayerCamera>();

        Vector3 vel = rb.linearVelocity;

        if (cachedPlayerCam != null && cachedPlayerCam.IsFirstPerson)
        {
            Quaternion lookRot = Quaternion.Euler(0f, cachedMainCam.transform.eulerAngles.y, 0f);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, lookRot, 25f * Time.fixedDeltaTime));
        }

        if (moveInput.sqrMagnitude > 0.0001f)
        {
            Vector3 fwd = cachedMainCam != null ? Vector3.ProjectOnPlane(cachedMainCam.transform.forward, Vector3.up).normalized : Vector3.forward;
            Vector3 right = cachedMainCam != null ? Vector3.ProjectOnPlane(cachedMainCam.transform.right, Vector3.up).normalized : Vector3.right;
            if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;

            Vector3 dir = (fwd * moveInput.y + right * moveInput.x).normalized;
            float speed = isSprinting ? sprintSpeed : walkSpeed;
            vel.x = dir.x * speed;
            vel.z = dir.z * speed;

            if (cachedPlayerCam == null || !cachedPlayerCam.IsFirstPerson)
                rb.MoveRotation(Quaternion.Slerp(rb.rotation, Quaternion.LookRotation(dir, Vector3.up), rotationSpeed * Time.fixedDeltaTime));
        }
        else
        {
            vel.x = 0f;
            vel.z = 0f;
        }

        rb.linearVelocity = vel;
    }

    private void Jump()
    {
        if (!jumpRequested) return;
        jumpRequested = false;
        jumpCooldownTimer = 0.25f;
        isGrounded = false;
        rb.linearVelocity = new Vector3(rb.linearVelocity.x, jumpForce, rb.linearVelocity.z);
    }

    private void ClampBounds()
    {
        Vector3 p = rb.position;
        float cx = Mathf.Clamp(p.x, -bounds, bounds);
        float cz = Mathf.Clamp(p.z, -bounds, bounds);
        if (!Mathf.Approximately(p.x, cx) || !Mathf.Approximately(p.z, cz))
            rb.position = new Vector3(cx, p.y, cz);
    }

    private void HandleStamina(bool wantsSprint)
    {
        float maxStam = MaxStamina;
        if (currentStamina > maxStam) currentStamina = maxStam;

        if (wantsSprint && !sprintExhausted && currentStamina > 0f)
        {
            isSprinting = true;
            currentStamina -= staminaDrainPerSec * Time.deltaTime;
            lastSprintTime = Time.time;
            if (currentStamina <= 0f) { currentStamina = 0f; sprintExhausted = true; isSprinting = false; }
        }
        else
        {
            isSprinting = false;
            if (Time.time - lastSprintTime >= staminaRegenDelay && currentStamina < maxStam)
            {
                currentStamina = Mathf.Min(maxStam, currentStamina + staminaRegenPerSec * Time.deltaTime);
                if (sprintExhausted && currentStamina >= maxStam * 0.25f) sprintExhausted = false;
            }
        }
    }

    private void UpdateAnimations()
    {
        if (animator == null) return;

        float speed = new Vector2(rb.linearVelocity.x, rb.linearVelocity.z).magnitude;
        animator.SetFloat(SpeedHash, speed, 0.1f, Time.deltaTime);
        animator.SetFloat(MotionSpeedHash, speed > 0.1f ? 1f : 0f);
        animator.SetBool(GroundedHash, isGrounded);
        animator.SetBool(FreeFallHash, !isGrounded && rb.linearVelocity.y < -0.5f);

        if (wasGrounded && !isGrounded) { animator.ResetTrigger(JumpHash); animator.SetTrigger(JumpHash); }
        else if (!wasGrounded && isGrounded) animator.ResetTrigger(JumpHash);
        wasGrounded = isGrounded;
    }

    private static Vector2 ReadMoveInput(Keyboard kb)
    {
        if (PlayerCamera.IsInventoryOpen || kb == null) return Vector2.zero;
        float x = (kb.dKey.isPressed || kb.rightArrowKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed || kb.leftArrowKey.isPressed ? 1f : 0f);
        float y = (kb.wKey.isPressed || kb.upArrowKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed || kb.downArrowKey.isPressed ? 1f : 0f);
        return new Vector2(x, y);
    }
}
