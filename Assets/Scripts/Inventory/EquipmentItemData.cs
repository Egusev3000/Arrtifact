using UnityEngine;

[CreateAssetMenu(fileName = "NewEquipment", menuName = "Arrtifact/Items/Equipment (Надеваемое)")]
public class EquipmentItemData : ItemData
{
    public override ItemType Type => ItemType.Equipment;

    [Header("Слоты экипировки")]
    [Tooltip("В какие слоты можно надеть предмет (можно выбрать несколько)")]
    public PlayerInventory.EquipSlotMask allowedSlots = PlayerInventory.EquipSlotMask.RightHand;

    [Tooltip("Двуручное оружие: надевается в правую руку и блокирует левую")]
    public bool isTwoHanded;

    [Header("Характеристики")]
    public float damage;
    public float defense;
    public float bonusHealth;
    public float bonusStamina;

    [Header("3D Модель на персонаже")]
    public GameObject equippedPrefab;

    private void OnValidate()
    {
        isStackable = false;
        maxStack = 1;

        if (isTwoHanded)
        {
            allowedSlots = PlayerInventory.EquipSlotMask.RightHand;
        }
    }
}
