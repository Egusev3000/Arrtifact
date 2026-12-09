using UnityEngine;

public enum ItemType
{
    Equipment,   // Надеваемые
    Consumable,  // Используемые (зелья, еда, свитки)
    Quest,       // Квестовые
    Material,    // Ресурсы / материалы
    Modifier,    // Модификаторы (камни, заточки, руны)
    Recipe,      // Рецепты / чертежи
    Container,   // Контейнеры (сундуки, мешочки с лутом)
    Currency,    // Валюта / токены
    Cosmetic,    // Косметика (маунты, питомцы, трансмог)
    Junk         // Хлам (на продажу NPC)
}

public abstract class ItemData : ScriptableObject
{
    [Header("Основное")]
    public string itemId;
    public string itemName;
    [TextArea] public string description;
    public Color iconColor = Color.white;
    public Sprite icon;

    [Header("Стек и экономика")]
    public bool isStackable = true;
    public int maxStack = 99;
    public int sellPrice = 1;

    [Header("Мировая модель")]
    [Tooltip("Модель при выбросе на землю")]
    public GameObject worldVisualPrefab;

    // Тип определяется автоматически классом-наследником — никаких ручных ошибок в инспекторе
    public abstract ItemType Type { get; }

    // Виртуальный метод действия при нажатии "Использовать" в инвентаре
    public virtual bool Use(PlayerController player) => false;
}

[CreateAssetMenu(fileName = "NewQuestItem", menuName = "Arrtifact/Items/Quest (Квестовый)")]
public class QuestItemData : ItemData
{
    public override ItemType Type => ItemType.Quest;
    public string questId;
}

[CreateAssetMenu(fileName = "NewMaterial", menuName = "Arrtifact/Items/Material (Ресурс)")]
public class MaterialItemData : ItemData
{
    public override ItemType Type => ItemType.Material;
    public int tier = 1;
}

[CreateAssetMenu(fileName = "NewCurrency", menuName = "Arrtifact/Items/Currency (Валюта)")]
public class CurrencyItemData : ItemData
{
    public override ItemType Type => ItemType.Currency;
    public string currencyCode; // "gold", "honor_token"
}

[CreateAssetMenu(fileName = "NewJunk", menuName = "Arrtifact/Items/Junk (Хлам)")]
public class JunkItemData : ItemData
{
    public override ItemType Type => ItemType.Junk;
}
