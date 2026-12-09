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

        RightHandItemId.OnValueChanged += (_, v) => RebuildVisual(PlayerInventory.EquipSlotType.RightHand, v.ToString());
        LeftHandItemId.OnValueChanged += (_, v) => RebuildVisual(PlayerInventory.EquipSlotType.LeftHand, v.ToString());
        HeadItemId.OnValueChanged += (_, v) => RebuildVisual(PlayerInventory.EquipSlotType.Head, v.ToString());
        ChestItemId.OnValueChanged += (_, v) => RebuildVisual(PlayerInventory.EquipSlotType.Chest, v.ToString());
        BackItemId.OnValueChanged += (_, v) => RebuildVisual(PlayerInventory.EquipSlotType.Back, v.ToString());

        RebuildVisual(PlayerInventory.EquipSlotType.RightHand, RightHandItemId.Value.ToString());
        RebuildVisual(PlayerInventory.EquipSlotType.LeftHand, LeftHandItemId.Value.ToString());
        RebuildVisual(PlayerInventory.EquipSlotType.Head, HeadItemId.Value.ToString());
        RebuildVisual(PlayerInventory.EquipSlotType.Chest, ChestItemId.Value.ToString());
        RebuildVisual(PlayerInventory.EquipSlotType.Back, BackItemId.Value.ToString());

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
        // Визуальный сдвиг левой руки (щита) при активном блоке
        if (spawnedVisuals.TryGetValue(PlayerInventory.EquipSlotType.LeftHand, out GameObject leftObj) && leftObj != null)
        {
            bool blocking = combat != null && combat.IsBlocking.Value;
            leftObj.transform.localPosition = blocking ? new Vector3(0.18f, 0.12f, 0.15f) : Vector3.zero;
        }
    }

    private void SyncAllFromInventory()
    {
        if (!IsOwner || localInventory == null) return;

        string rHand = localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.RightHand).ItemId ?? string.Empty;
        string lHand = localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.LeftHand).ItemId ?? string.Empty;
        string head = localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Head).ItemId ?? string.Empty;
        string chest = localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Chest).ItemId ?? string.Empty;
        string back = localInventory.GetEquipSlot(PlayerInventory.EquipSlotType.Back).ItemId ?? string.Empty;

        SyncEquipmentServerRpc(rHand, lHand, head, chest, back, localInventory.TotalDefense);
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

        Transform chest = anim.GetBoneTransform(HumanBodyBones.UpperChest) ?? anim.GetBoneTransform(HumanBodyBones.Chest);
        slotBones[PlayerInventory.EquipSlotType.Chest] = chest;
        slotBones[PlayerInventory.EquipSlotType.Back] = chest;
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

        ItemData data = ItemDatabase.Get(itemId);
        if (data is EquipmentItemData eqData && eqData.equippedPrefab != null)
        {
            GameObject instance = Instantiate(eqData.equippedPrefab, parentBone, false);
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            foreach (Collider col in instance.GetComponentsInChildren<Collider>())
            {
                Destroy(col);
            }

            spawnedVisuals[slot] = instance;
        }
    }
}
