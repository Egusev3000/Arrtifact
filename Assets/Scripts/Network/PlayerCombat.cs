using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(NetworkObject))]
public class PlayerCombat : NetworkBehaviour
{
    [Header("Параметры ближнего боя")]
    [SerializeField] private float attackRange = 2.2f;
    [SerializeField] private float attackRadius = 0.65f;
    [SerializeField] private float lightAttackCooldown = 0.42f;
    [SerializeField] private float heavyAttackCooldown = 0.85f;
    [SerializeField] private float lightStaminaCost = 12f;
    [SerializeField] private float heavyStaminaCost = 24f;

    [Header("Управление")]
    [SerializeField] private Key blockKey = Key.Q;

    public readonly NetworkVariable<bool> IsBlocking = new(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Animator cachedAnimator;
    private NetworkAnimator cachedNetworkAnimator;
    private PlayerEquipmentVisuals equipmentVisuals;

    private static readonly int Attack1Hash = Animator.StringToHash("Attack1");
    private static readonly int Attack2Hash = Animator.StringToHash("Attack2");
    private static readonly int HeavyAttackHash = Animator.StringToHash("HeavyAttack");
    private static readonly int IsBlockingHash = Animator.StringToHash("IsBlocking");

    private float nextAttackTime;
    private int comboStep;
    private float lastAttackTimestamp;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        cachedAnimator = GetComponentInChildren<Animator>();
        cachedNetworkAnimator = GetComponent<NetworkAnimator>();
        equipmentVisuals = GetComponent<PlayerEquipmentVisuals>();
    }

    [ServerRpc]
    private void SetBlockingServerRpc(bool blocking)
    {
        bool canBlock = equipmentVisuals != null && equipmentVisuals.HasShieldEquipped;
        IsBlocking.Value = blocking && canBlock;
    }

    private void Update()
    {
        if (IsOwner && IsSpawned)
        {
            HandleCombatInput();
        }
    }

    private void LateUpdate()
    {
        if (cachedAnimator != null)
        {
            cachedAnimator.SetBool(IsBlockingHash, IsBlocking.Value);
        }
    }

    private void HandleCombatInput()
    {
        if (PlayerCamera.IsInventoryOpen || Cursor.lockState != CursorLockMode.Locked)
        {
            if (IsBlocking.Value) SetBlockingServerRpc(false);
            return;
        }

        PlayerController player = GetComponent<PlayerController>();
        if (player == null || player.IsDead)
        {
            if (IsBlocking.Value) SetBlockingServerRpc(false);
            return;
        }

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;

        bool canBlock = equipmentVisuals != null && equipmentVisuals.HasShieldEquipped;
        bool wantsBlock = keyboard != null && keyboard[blockKey].isPressed && canBlock;
        if (wantsBlock != IsBlocking.Value)
        {
            SetBlockingServerRpc(wantsBlock);
        }

        if (wantsBlock || IsBlocking.Value || mouse == null) return;

        if (mouse.rightButton.wasPressedThisFrame && Time.time >= nextAttackTime)
        {
            if (player.TryConsumeStamina(heavyStaminaCost))
            {
                PerformAttack(isHeavy: true);
            }
            return;
        }

        if (mouse.leftButton.wasPressedThisFrame && Time.time >= nextAttackTime)
        {
            if (player.TryConsumeStamina(lightStaminaCost))
            {
                PerformAttack(isHeavy: false);
            }
        }
    }

    private void PerformAttack(bool isHeavy)
    {
        if (Time.time - lastAttackTimestamp > 1.2f)
        {
            comboStep = 0;
        }

        comboStep = (comboStep % 2) + 1;
        lastAttackTimestamp = Time.time;
        nextAttackTime = Time.time + (isHeavy ? heavyAttackCooldown : lightAttackCooldown);

        PlayerInventory inv = GetComponent<PlayerInventory>();
        float baseDamage = inv != null ? inv.MainHandDamage : 8f;
        float finalDamage = isHeavy ? baseDamage * 1.5f : baseDamage;

        TriggerAttackAnimation(isHeavy, comboStep);
        PerformMeleeHitServerRpc(finalDamage);
    }

    private void TriggerAttackAnimation(bool isHeavy, int step)
    {
        int triggerHash = isHeavy ? HeavyAttackHash : (step == 2 ? Attack2Hash : Attack1Hash);

        if (cachedNetworkAnimator != null)
            cachedNetworkAnimator.SetTrigger(triggerHash);
        else if (cachedAnimator != null)
            cachedAnimator.SetTrigger(triggerHash);
    }

    [ServerRpc]
    private void PerformMeleeHitServerRpc(float damage)
    {
        Vector3 origin = transform.position + Vector3.up * 1.2f;
        Vector3 direction = transform.forward;

        RaycastHit[] hits = Physics.SphereCastAll(origin, attackRadius, direction, attackRange, ~0, QueryTriggerInteraction.Ignore);
        foreach (RaycastHit hit in hits)
        {
            PlayerController targetPlayer = hit.collider.GetComponentInParent<PlayerController>();
            if (targetPlayer != null && targetPlayer.OwnerClientId != OwnerClientId)
            {
                targetPlayer.TakeDamage(damage);
                break;
            }
        }
    }
}
