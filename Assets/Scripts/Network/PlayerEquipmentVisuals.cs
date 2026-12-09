using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(NetworkObject))]
public class PlayerEquipmentVisuals : NetworkBehaviour
{
    public readonly NetworkVariable<FixedString64Bytes> RightHandItemId = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<FixedString64Bytes> LeftHandItemId = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<FixedString64Bytes> HeadItemId = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<FixedString64Bytes> ChestItemId = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<FixedString64Bytes> BackItemId = new(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    public readonly NetworkVariable<float> TotalEquippedDefense = new(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    private readonly Dictionary<PlayerInventory.EquipSlotType, Transform> slotBones = new();
    private readonly Dictionary<PlayerInventory.EquipSlotType, GameObject> spawnedVisuals = new();

    private PlayerInventory localInventory;
    private PlayerCombat combat;
    private Vector3 leftHandBaseLocalPos;

    private static readonly Vector3 BlockOffset = new(0.18f, 0.12f, 0.15f);

    public bool HasShieldEquipped =>
        ItemDatabase.Get(LeftHandItemId.Value.ToString()) is EquipmentItemData eq && eq.defense > 0f;

    private void Awake()
    {
        combat = GetComponent<PlayerCombat>();
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        CacheSkeletonBones();
        HideEditorPreviews();

        BindSlot(PlayerInventory.EquipSlotType.RightHand, RightHandItemId);
        BindSlot(PlayerInventory.EquipSlotType.LeftHand, LeftHandItemId);
        BindSlot(PlayerInventory.EquipSlotType.Head, HeadItemId);
        BindSlot(PlayerInventory.EquipSlotType.Chest, ChestItemId);
        BindSlot(PlayerInventory.EquipSlotType.Back, BackItemId);

        if (IsOwner)
        {
            localInventory = GetComponent<PlayerInventory>();
            if (localInventory != null)
            {
                localInventory.OnInventoryChanged += SyncAllFromInventory;
                SyncAllFromInventory();
            }
        }
    }

    public override void OnNetworkDespawn()
    {
        if (localInventory != null)
        {
            localInventory.OnInventoryChanged -= SyncAllFromInventory;
        }
        base.OnNetworkDespawn();
    }

    private void LateUpdate()
    {
        if (spawnedVisuals.TryGetValue(PlayerInventory.EquipSlotType.LeftHand, out GameObject leftObj) && leftObj != null)
        {
            bool blocking = combat != null && combat.IsBlocking.Value;
            leftObj.transform.localPosition = blocking ? leftHandBaseLocalPos + BlockOffset : leftHandBaseLocalPos;
        }
    }

    private void BindSlot(PlayerInventory.EquipSlotType slot, NetworkVariable<FixedString64Bytes> netVar)
    {
        netVar.OnValueChanged += (_, newId) => RebuildVisual(slot, newId.ToString());
        RebuildVisual(slot, netVar.Value.ToString());
    }

    private void SyncAllFromInventory()
    {
        if (!IsOwner || localInventory == null) return;

        SyncEquipmentServerRpc(
            localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.RightHand).ItemId ?? string.Empty,
            localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.LeftHand).ItemId ?? string.Empty,
            localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Head).ItemId ?? string.Empty,
            localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Chest).ItemId ?? string.Empty,
            localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Back).ItemId ?? string.Empty,
            localInventory.TotalDefense
        );
    }

    [ServerRpc]
    private void SyncEquipmentServerRpc(string rHand, string lHand, string head, string chest, string back, float defense)
    {
        RightHandItemId.Value = rHand;
        LeftHandItemId.Value = lHand;
        HeadItemId.Value = head;
        ChestItemId.Value = chest;
        BackItemId.Value = back;
        TotalEquippedDefense.Value = defense;
    }

    private void CacheSkeletonBones()
    {
        slotBones.Clear();
        Animator anim = GetComponentInChildren<Animator>();
        if (anim == null || !anim.isHuman) return;

        slotBones[PlayerInventory.EquipSlotType.RightHand] = anim.GetBoneTransform(HumanBodyBones.RightHand);
        slotBones[PlayerInventory.EquipSlotType.LeftHand] = anim.GetBoneTransform(HumanBodyBones.LeftHand);
        slotBones[PlayerInventory.EquipSlotType.Head] = anim.GetBoneTransform(HumanBodyBones.Head);

        Transform chest = anim.GetBoneTransform(HumanBodyBones.Chest) ?? anim.GetBoneTransform(HumanBodyBones.UpperChest);
        slotBones[PlayerInventory.EquipSlotType.Chest] = chest;
        slotBones[PlayerInventory.EquipSlotType.Back] = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? chest;
    }

    private void HideEditorPreviews()
    {
        if (slotBones.TryGetValue(PlayerInventory.EquipSlotType.Head, out Transform headBone) && headBone != null)
        {
            Transform previewHelmet = headBone.Find("Helmet");
            if (previewHelmet != null) previewHelmet.gameObject.SetActive(false);
        }

        if (slotBones.TryGetValue(PlayerInventory.EquipSlotType.RightHand, out Transform rHandBone) && rHandBone != null)
        {
            Transform previewWeapon = rHandBone.Find("EditorWeaponPreview");
            if (previewWeapon != null) previewWeapon.gameObject.SetActive(false);
        }
    }

    private void RebuildVisual(PlayerInventory.EquipSlotType slot, string itemId)
    {
        if (spawnedVisuals.TryGetValue(slot, out GameObject oldObj) && oldObj != null)
        {
            Destroy(oldObj);
        }
        spawnedVisuals[slot] = null;

        if (string.IsNullOrEmpty(itemId)) return;
        if (slotBones.Count == 0) CacheSkeletonBones();

        slotBones.TryGetValue(slot, out Transform parentBone);
        if (parentBone == null) parentBone = transform;

        if (ItemDatabase.Get(itemId) is EquipmentItemData eqData && eqData.equippedPrefab != null)
        {
            GameObject instance = Instantiate(eqData.equippedPrefab, parentBone, false);

            foreach (Collider col in instance.GetComponentsInChildren<Collider>(true))
            {
                Destroy(col);
            }

            if (slot == PlayerInventory.EquipSlotType.LeftHand)
            {
                leftHandBaseLocalPos = instance.transform.localPosition;
            }
            else if (slot == PlayerInventory.EquipSlotType.Head && IsOwner && Camera.main != null && Camera.main.TryGetComponent(out PlayerCamera playerCam))
            {
                playerCam.OnEquipmentUpdated();
            }

            spawnedVisuals[slot] = instance;
        }
    }
}
