using System;
using UnityEngine;

public class PlayerInventory : MonoBehaviour
{
    public const int SlotCount = 16;

    public enum EquipSlotType
    {
        None = -1,
        Head = 0,
        Shoulders = 1,
        Chest = 2,
        Hands = 3,
        Waist = 4,
        Legs = 5,
        Feet = 6,
        Back = 7,
        Neck = 8,
        Ring1 = 9,
        Ring2 = 10,
        Artifact1 = 11,
        Artifact2 = 12,
        RightHand = 13,
        LeftHand = 14
    }

    [Flags]
    public enum EquipSlotMask
    {
        None = 0,
        Head = 1 << 0,
        Shoulders = 1 << 1,
        Chest = 1 << 2,
        Hands = 1 << 3,
        Waist = 1 << 4,
        Legs = 1 << 5,
        Feet = 1 << 6,
        Back = 1 << 7,
        Neck = 1 << 8,
        Ring1 = 1 << 9,
        Ring2 = 1 << 10,
        Artifact1 = 1 << 11,
        Artifact2 = 1 << 12,
        RightHand = 1 << 13,
        LeftHand = 1 << 14,

        AnyRing = Ring1 | Ring2,
        AnyArtifact = Artifact1 | Artifact2,
        AnyHand = RightHand | LeftHand
    }

    public static readonly int EquipSlotCount = Enum.GetValues(typeof(EquipSlotType)).Length - 1;

    public static EquipSlotMask SlotToMask(EquipSlotType slot) =>
        slot == EquipSlotType.None ? EquipSlotMask.None : (EquipSlotMask)(1 << (int)slot);

    [Serializable]
    public struct InventorySlot
    {
        public string ItemId;
        public int Count;

        public bool IsEmpty => string.IsNullOrEmpty(ItemId) || Count <= 0;
        public ItemData Data => IsEmpty ? null : ItemDatabase.Get(ItemId);
    }

    private readonly InventorySlot[] slots = new InventorySlot[SlotCount];
    private readonly InventorySlot[] equipped = new InventorySlot[EquipSlotCount];
    private PlayerInventoryUI ui;

    public event Action OnInventoryChanged;

    public bool IsOpen => ui != null && ui.IsOpen;
    public InventorySlot GetBagSlot(int index) => (index >= 0 && index < SlotCount) ? slots[index] : default;
    public InventorySlot GetEquipSlot(EquipSlotType slot) => slot != EquipSlotType.None ? equipped[(int)slot] : default;

    public InventorySlot RightHandItem => equipped[(int)EquipSlotType.RightHand];
    public InventorySlot LeftHandItem => equipped[(int)EquipSlotType.LeftHand];
    public bool IsTwoHandedEquipped => RightHandItem.Data is EquipmentItemData eq && eq.isTwoHanded;

    public float TotalDefense => SumEquipStat(eq => eq.defense);
    public float TotalBonusHealth => SumEquipStat(eq => eq.bonusHealth);
    public float TotalBonusStamina => SumEquipStat(eq => eq.bonusStamina);
    public float MainHandDamage => RightHandItem.Data is EquipmentItemData eq && eq.damage > 0f ? eq.damage : 8f;
    public float OffHandDamage => LeftHandItem.Data is EquipmentItemData eq && eq.damage > 0f ? eq.damage : 0f;

    private float SumEquipStat(Func<EquipmentItemData, float> selector)
    {
        float total = 0f;
        for (int i = 0; i < EquipSlotCount; i++)
        {
            if (equipped[i].Data is EquipmentItemData eq)
                total += selector(eq);
        }
        return total;
    }

    private void Awake()
    {
        ui = GetComponent<PlayerInventoryUI>() ?? gameObject.AddComponent<PlayerInventoryUI>();
        OnInventoryChanged += SyncArtifactsToServer;
    }

    private void OnDestroy()
    {
        OnInventoryChanged -= SyncArtifactsToServer;
    }

    private void SyncArtifactsToServer()
    {
        if (TryGetComponent(out PlayerController pc) && pc.IsOwner && pc.IsSpawned)
        {
            string art1 = equipped[(int)EquipSlotType.Artifact1].ItemId ?? string.Empty;
            string art2 = equipped[(int)EquipSlotType.Artifact2].ItemId ?? string.Empty;
            pc.SyncArtifactsServerRpc(art1, art2);
        }
    }


    private void Start()
    {
        ApplyStarterLoadout();
    }

    public void SetOpen(bool open)
    {
        if (open && TryGetComponent(out PlayerController pc) && pc.IsDead) return;
        if (ui != null) ui.SetOpen(open);
    }


    private void ApplyStarterLoadout()
    {
        StarterLoadoutData loadout = Resources.Load<StarterLoadoutData>("DefaultLoadout");
        if (loadout == null)
        {
            AddItem("sword_1", 1);
            AddItem("helmet_1", 1);
            return;
        }

        foreach (var entry in loadout.items)
        {
            if (string.IsNullOrWhiteSpace(entry.itemId)) continue;
            AddItem(entry.itemId, entry.count);
            if (entry.autoEquip) AutoEquipLastAdded(entry.itemId);
        }
    }

    private void AutoEquipLastAdded(string itemId)
    {
        for (int i = SlotCount - 1; i >= 0; i--)
        {
            if (slots[i].ItemId != itemId || slots[i].Data is not EquipmentItemData eq) continue;

            for (int s = 0; s < EquipSlotCount; s++)
            {
                EquipSlotType target = (EquipSlotType)s;
                if (CanEquipToSlot(eq, target) && equipped[s].IsEmpty)
                {
                    TryEquipFromBag(i, target);
                    return;
                }
            }
            return;
        }
    }

    public bool AddItem(string itemId, int count = 1)
    {
        if (count <= 0) return false;
        ItemData data = ItemDatabase.Get(itemId);
        if (data == null)
        {
            Debug.LogWarning($"[Arrtifact] Предмет '{itemId}' не найден в ItemDatabase.");
            return false;
        }

        int remaining = count;

        if (data.isStackable)
        {
            int maxStack = Mathf.Max(1, data.maxStack);
            for (int i = 0; i < SlotCount && remaining > 0; i++)
            {
                if (!slots[i].IsEmpty && slots[i].ItemId == data.itemId && slots[i].Count < maxStack)
                {
                    int toAdd = Mathf.Min(maxStack - slots[i].Count, remaining);
                    slots[i].Count += toAdd;
                    remaining -= toAdd;
                }
            }
        }

        int limit = data.isStackable ? Mathf.Max(1, data.maxStack) : 1;
        for (int i = 0; i < SlotCount && remaining > 0; i++)
        {
            if (slots[i].IsEmpty)
            {
                int toAdd = Mathf.Min(limit, remaining);
                slots[i] = new InventorySlot { ItemId = data.itemId, Count = toAdd };
                remaining -= toAdd;
            }
        }

        if (remaining < count) OnInventoryChanged?.Invoke();
        return remaining < count;
    }
    public bool CanEquipToSlot(EquipmentItemData eqData, EquipSlotType slot) =>
        eqData != null && slot != EquipSlotType.None && (eqData.allowedSlots & SlotToMask(slot)) != 0;

    public void SwapOrMergeBagSlots(int fromIndex, int toIndex)
    {
        if (fromIndex == toIndex || fromIndex < 0 || toIndex < 0 || fromIndex >= SlotCount || toIndex >= SlotCount) return;
        if (slots[fromIndex].IsEmpty) return;

        ItemData data = slots[fromIndex].Data;
        if (data != null && data.isStackable && !slots[toIndex].IsEmpty && slots[toIndex].ItemId == slots[fromIndex].ItemId)
        {
            int maxStack = Mathf.Max(1, data.maxStack);
            int space = maxStack - slots[toIndex].Count;
            if (space > 0)
            {
                int move = Mathf.Min(space, slots[fromIndex].Count);
                slots[toIndex].Count += move;
                slots[fromIndex].Count -= move;
                if (slots[fromIndex].Count <= 0) slots[fromIndex] = default;
                OnInventoryChanged?.Invoke();
                return;
            }
        }

        (slots[fromIndex], slots[toIndex]) = (slots[toIndex], slots[fromIndex]);
        OnInventoryChanged?.Invoke();
    }

    public bool TryEquipFromBag(int bagIndex, EquipSlotType targetSlot)
    {
        if (bagIndex < 0 || bagIndex >= SlotCount || targetSlot == EquipSlotType.None) return false;
        if (slots[bagIndex].Data is not EquipmentItemData eqData || !CanEquipToSlot(eqData, targetSlot)) return false;

        if (targetSlot == EquipSlotType.LeftHand && IsTwoHandedEquipped && !TryMoveEquipToFreeBagSlot(EquipSlotType.RightHand))
            return false;

        if (eqData.isTwoHanded && !equipped[(int)EquipSlotType.LeftHand].IsEmpty && !TryMoveEquipToFreeBagSlot(EquipSlotType.LeftHand))
            return false;

        int eqIdx = (int)targetSlot;
        (equipped[eqIdx], slots[bagIndex]) = (slots[bagIndex], equipped[eqIdx]);

        OnInventoryChanged?.Invoke();
        return true;
    }

    public bool TryUnequipToBag(EquipSlotType fromSlot, int targetBagIndex = -1)
    {
        if (fromSlot == EquipSlotType.None) return false;
        int eqIdx = (int)fromSlot;
        if (equipped[eqIdx].IsEmpty) return false;

        if (targetBagIndex >= 0 && targetBagIndex < SlotCount)
        {
            if (slots[targetBagIndex].IsEmpty)
            {
                slots[targetBagIndex] = equipped[eqIdx];
                equipped[eqIdx] = default;
                OnInventoryChanged?.Invoke();
                return true;
            }
            if (slots[targetBagIndex].Data is EquipmentItemData swapEq && CanEquipToSlot(swapEq, fromSlot))
            {
                return TryEquipFromBag(targetBagIndex, fromSlot);
            }
        }

        if (TryMoveEquipToFreeBagSlot(fromSlot))
        {
            OnInventoryChanged?.Invoke();
            return true;
        }
        return false;
    }

    public bool TrySwapEquipSlots(EquipSlotType fromSlot, EquipSlotType toSlot)
    {
        if (fromSlot == toSlot || fromSlot == EquipSlotType.None || toSlot == EquipSlotType.None) return false;

        InventorySlot fromItem = equipped[(int)fromSlot];
        InventorySlot toItem = equipped[(int)toSlot];

        if (fromItem.Data is not EquipmentItemData fromEq || !CanEquipToSlot(fromEq, toSlot)) return false;
        if (!toItem.IsEmpty && (toItem.Data is not EquipmentItemData toEq || !CanEquipToSlot(toEq, fromSlot))) return false;
        if (fromEq.isTwoHanded && toSlot == EquipSlotType.LeftHand) return false;

        (equipped[(int)fromSlot], equipped[(int)toSlot]) = (toItem, fromItem);
        OnInventoryChanged?.Invoke();
        return true;
    }

    public void UseBagItem(int index)
    {
        if (index < 0 || index >= SlotCount || slots[index].IsEmpty) return;
        ItemData data = slots[index].Data;
        if (data != null && data.Use(GetComponent<PlayerController>()))
        {
            slots[index].Count--;
            if (slots[index].Count <= 0) slots[index] = default;
            OnInventoryChanged?.Invoke();
        }
    }

    public void DropFromBag(int index, int amount = 1)
    {
        if (index < 0 || index >= SlotCount || slots[index].IsEmpty) return;
        ItemData data = slots[index].Data;
        if (data != null && data.Type == ItemType.Quest) return;

        int dropCount = Mathf.Min(amount, slots[index].Count);
        if (!SpawnDroppedItem(slots[index].ItemId, dropCount)) return;

        slots[index].Count -= dropCount;
        if (slots[index].Count <= 0) slots[index] = default;
        OnInventoryChanged?.Invoke();
    }

    public void DropFromEquip(EquipSlotType slotType)
    {
        if (slotType == EquipSlotType.None) return;
        int eqIdx = (int)slotType;
        if (equipped[eqIdx].IsEmpty) return;

        if (!SpawnDroppedItem(equipped[eqIdx].ItemId, 1)) return;

        equipped[eqIdx] = default;
        OnInventoryChanged?.Invoke();
    }

    public void RequestPickupItem(WorldItem item)
    {
        PlayerController player = GetComponent<PlayerController>();
        if (player == null || !player.IsOwner || item == null || !item.IsSpawned) return;
        item.CollectServerRpc(player.OwnerClientId);
    }

    private bool SpawnDroppedItem(string itemId, int count)
    {
        PlayerController player = GetComponent<PlayerController>();
        if (player == null) return false;

        Vector3 dropPos = transform.position + transform.forward * 1.5f;
        dropPos.y = 0.35f;
        player.DropItemByIdServerRpc(dropPos, itemId, count);
        return true;
    }

    private bool TryMoveEquipToFreeBagSlot(EquipSlotType slotType)
    {
        int eqIdx = (int)slotType;
        if (equipped[eqIdx].IsEmpty) return true;

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i].IsEmpty)
            {
                slots[i] = equipped[eqIdx];
                equipped[eqIdx] = default;
                return true;
            }
        }
        return false;
    }

    public static string GetSlotDisplayName(EquipSlotType slot) => slot switch
    {
        EquipSlotType.Head => "Голова",
        EquipSlotType.Shoulders => "Плечи",
        EquipSlotType.Chest => "Корпус",
        EquipSlotType.Hands => "Перчатки",
        EquipSlotType.Waist => "Пояс",
        EquipSlotType.Legs => "Ноги",
        EquipSlotType.Feet => "Ботинки",
        EquipSlotType.Back => "Плащ",
        EquipSlotType.Neck => "Амулет",
        EquipSlotType.Ring1 => "Кольцо 1",
        EquipSlotType.Ring2 => "Кольцо 2",
        EquipSlotType.Artifact1 => "Артефакт 1",
        EquipSlotType.Artifact2 => "Артефакт 2",
        EquipSlotType.RightHand => "Правая рука",
        EquipSlotType.LeftHand => "Левая рука",
        _ => "Неизвестно"
    };

    public void ClearEquipSlotLocal(EquipSlotType slot)
    {
        if (slot == EquipSlotType.None) return;
        int eqIdx = (int)slot;
        if (!equipped[eqIdx].IsEmpty)
        {
            equipped[eqIdx] = default;
            OnInventoryChanged?.Invoke();
        }
    }

}
