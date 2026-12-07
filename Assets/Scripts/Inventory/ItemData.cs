using UnityEngine;

[CreateAssetMenu(fileName = "NewItem", menuName = "Arrtifact/Item Data")]
public class ItemData : ScriptableObject
{
    [Header("Основное")]
    public string itemId;          // Уникальный ключ, например: "iron_sword", "wood_shield"
    public string itemName;        // Отображаемое имя: "Железный меч"
    [TextArea] public string description;
    public Color iconColor = Color.white;
    public Sprite icon;            // На будущее для UI Toolkit / Canvas

    [Header("Характеристики")]
    public PlayerInventory.ItemCategory category;
    public float damage;
    public float defense;
    public bool isStackable;

    [Header("3D Модели (Префабы)")]
    [Tooltip("Модель для спавна в руке игрока (настройте локальную позицию/поворот внутри префаба)")]
    public GameObject equippedPrefab;

    [Tooltip("Модель для отображения в мире при выбросе (если пусто — используется стандартный шарик)")]
    public GameObject worldVisualPrefab;
}
