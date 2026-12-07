using Unity.Collections;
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

    public readonly NetworkVariable<FixedString64Bytes> RightHandVisualName = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public readonly NetworkVariable<FixedString64Bytes> LeftHandVisualName = new NetworkVariable<FixedString64Bytes>(
        default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public readonly NetworkVariable<float> EquippedDefense = new NetworkVariable<float>(
        0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    public readonly NetworkVariable<bool> IsBlocking = new NetworkVariable<bool>(
        false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private Transform rightHandBone;
    private Transform leftHandBone;
    private GameObject rightVisualObj;
    private GameObject leftVisualObj;

    private Animator cachedAnimator;
    private NetworkAnimator cachedNetworkAnimator;

    private static readonly int Attack1Hash = Animator.StringToHash("Attack1");
    private static readonly int Attack2Hash = Animator.StringToHash("Attack2");
    private static readonly int HeavyAttackHash = Animator.StringToHash("HeavyAttack");
    private static readonly int IsBlockingHash = Animator.StringToHash("IsBlocking");


    private float nextAttackTime;
    private int comboStep;
    private float lastAttackTimestamp;
    private float swingTimer;
    private float swingDuration;
    private bool isHeavySwing;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        FindHandBones();
        cachedAnimator = GetComponentInChildren<Animator>();
        cachedNetworkAnimator = GetComponent<NetworkAnimator>();


        RightHandVisualName.OnValueChanged += (_, newName) => RebuildHandVisual(true, newName.ToString());
        LeftHandVisualName.OnValueChanged += (_, newName) => RebuildHandVisual(false, newName.ToString());

        RebuildHandVisual(true, RightHandVisualName.Value.ToString());
        RebuildHandVisual(false, LeftHandVisualName.Value.ToString());
    }

    public void SyncEquipmentFromInventory(PlayerInventory inv)
    {
        if (!IsOwner || inv == null) return;

        string rightKey = inv.RightHandItem.IsEmpty ? "" :
            (!string.IsNullOrEmpty(inv.RightHandItem.ItemId) ? inv.RightHandItem.ItemId : inv.RightHandItem.Name);

        string leftKey = inv.LeftHandItem.IsEmpty ? "" :
            (!string.IsNullOrEmpty(inv.LeftHandItem.ItemId) ? inv.LeftHandItem.ItemId : inv.LeftHandItem.Name);

        UpdateEquipmentServerRpc(rightKey, leftKey, inv.TotalDefense);
    }


    [ServerRpc]
    private void UpdateEquipmentServerRpc(string rightName, string leftName, float defense)
    {
        RightHandVisualName.Value = rightName;
        LeftHandVisualName.Value = leftName;
        EquippedDefense.Value = defense;
    }

    [ServerRpc]
    private void SetBlockingServerRpc(bool blocking)
    {
        IsBlocking.Value = blocking;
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

        // Оставляем только лёгкий сдвиг щита в блок, чтобы не мешать вашей анимации правой руки
        if (leftVisualObj != null)
        {
            leftVisualObj.transform.localPosition = IsBlocking.Value ? new Vector3(0.18f, 0.12f, 0.15f) : Vector3.zero;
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
        if (player == null || player.IsDead) return;

        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        bool hasShield = LeftHandVisualName.Value.ToString().ToLowerInvariant().Contains("щит");

        if (hasShield)
        {
            bool wantsBlock = mouse.rightButton.isPressed;
            if (wantsBlock != IsBlocking.Value)
            {
                SetBlockingServerRpc(wantsBlock);
            }
        }
        else if (mouse.rightButton.wasPressedThisFrame && Time.time >= nextAttackTime)
        {
            if (player.TryConsumeStamina(heavyStaminaCost))
            {
                PerformAttack(isHeavy: true);
            }
        }

        if (!IsBlocking.Value && mouse.leftButton.wasPressedThisFrame && Time.time >= nextAttackTime)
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

        TriggerSwingClientVisual(isHeavy, comboStep);
        PlaySwingClientRpc(isHeavy, comboStep);
        PerformMeleeHitServerRpc(finalDamage);
    }

    [ClientRpc]
    private void PlaySwingClientRpc(bool isHeavy, int step)
    {
        // NetworkAnimator сам синхронизирует триггер на других клиентов, поэтому здесь ничего дублировать не нужно
    }

    private void TriggerSwingClientVisual(bool isHeavy, int step)
    {
        int triggerHash = isHeavy ? HeavyAttackHash : (step == 2 ? Attack2Hash : Attack1Hash);

        // Запускаем триггер через NetworkAnimator (если он есть), чтобы другие игроки тоже увидели удар
        if (cachedNetworkAnimator != null)
        {
            cachedNetworkAnimator.SetTrigger(triggerHash);
        }
        else if (cachedAnimator != null)
        {
            cachedAnimator.SetTrigger(triggerHash);
        }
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

    private void AnimateWeaponSwing()
    {
        if (rightVisualObj == null) return;

        if (swingTimer > 0f)
        {
            swingTimer -= Time.deltaTime;
            float t = 1f - Mathf.Clamp01(swingTimer / swingDuration);
            float swingAngle = Mathf.Sin(t * Mathf.PI);

            if (isHeavySwing)
            {
                rightVisualObj.transform.localPosition = new Vector3(0f, 0.05f, -0.35f * swingAngle);
                rightVisualObj.transform.localRotation = Quaternion.Euler(-85f * swingAngle, 0f, 0f);
            }
            else
            {
                float dir = (comboStep == 1) ? 1f : -1f;
                rightVisualObj.transform.localPosition = Vector3.zero;
                rightVisualObj.transform.localRotation = Quaternion.Euler(-65f * swingAngle, 45f * dir * swingAngle, 0f);
            }

        }
        else
        {
            rightVisualObj.transform.localPosition = Vector3.zero;
            rightVisualObj.transform.localRotation = Quaternion.identity;
        }

        if (leftVisualObj != null)
        {
            leftVisualObj.transform.localPosition = IsBlocking.Value ? new Vector3(0.18f, 0.12f, 0.15f) : Vector3.zero;
        }
    }

    private void FindHandBones()
    {
        Animator anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            rightHandBone = anim.GetBoneTransform(HumanBodyBones.RightHand);
            leftHandBone = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        }

        // Резервный поиск по имени, если аватар не гуманоидный
        if (rightHandBone == null || leftHandBone == null)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLowerInvariant();
                if (rightHandBone == null && n.Contains("hand") && (n.Contains("right") || n.EndsWith("_r") || n.EndsWith(".r")))
                    rightHandBone = t;
                else if (leftHandBone == null && n.Contains("hand") && (n.Contains("left") || n.EndsWith("_l") || n.EndsWith(".l")))
                    leftHandBone = t;
            }
        }
    }

    private void RebuildHandVisual(bool isRightHand, string itemKey)
    {
        if (isRightHand && rightVisualObj != null) Destroy(rightVisualObj);
        if (!isRightHand && leftVisualObj != null) Destroy(leftVisualObj);

        if (string.IsNullOrEmpty(itemKey)) return;

        if (rightHandBone == null || leftHandBone == null)
        {
            FindHandBones();
        }

        Transform parentBone = isRightHand ? rightHandBone : leftHandBone;
        if (parentBone == null) parentBone = transform;

        ItemData data = ItemDatabase.Get(itemKey);
        if (data != null && data.equippedPrefab != null)
        {
            GameObject model = Instantiate(data.equippedPrefab, parentBone, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (Collider col in model.GetComponentsInChildren<Collider>())
            {
                Destroy(col);
            }

            if (isRightHand) rightVisualObj = model;
            else leftVisualObj = model;
            return;
        }

        GameObject instance = Instantiate(data.equippedPrefab, parentBone, false);
        instance.transform.localPosition = Vector3.zero;
        instance.transform.localRotation = Quaternion.identity;

        // Отключаем любые коллайдеры на визуальной модели оружия
        foreach (Collider col in instance.GetComponentsInChildren<Collider>())
        {
            Destroy(col);
        }

        if (isRightHand) rightVisualObj = instance;
        else leftVisualObj = instance;
    }
                                        

    private static void SetColor(GameObject obj, Color color)
    {
        Renderer r = obj.GetComponent<Renderer>();
        if (r == null) return;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(sh);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        mat.color = color;
        r.material = mat;
    }
}
