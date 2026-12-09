using UnityEngine;

[CreateAssetMenu(fileName = "NewModifier", menuName = "Arrtifact/Items/Modifier (Камень или заточка)")]
public class ModifierItemData : ItemData
{
    public override ItemType Type => ItemType.Modifier;

    public enum ModifierKind { SharpeningStone, SocketGem, EnchantScroll }

    [Header("Параметры модификации")]
    public ModifierKind kind;
    public float bonusDamage;
    public float bonusDefense;
    [Range(0f, 1f)] public float successChance = 1f;
}
