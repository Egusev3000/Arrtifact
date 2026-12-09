using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "NewContainer", menuName = "Arrtifact/Items/Container (Сундук)")]
public class ContainerItemData : ItemData
{
    public override ItemType Type => ItemType.Container;

    [System.Serializable]
    public struct LootEntry
    {
        public ItemData item;
        public int minCount;
        public int maxCount;
        [Range(0f, 1f)] public float dropChance;
    }

    [Header("Содержимое сундука")]
    public bool requiresKey;
    public string requiredKeyItemId;
    public List<LootEntry> possibleLoot = new();

    public override bool Use(PlayerController player)
    {
        // Здесь можно дернуть выдачу случайного лута из possibleLoot в PlayerInventory
        return true;
    }
}
