using UnityEngine;

[CreateAssetMenu(fileName = "NewArtifact", menuName = "Arrtifact/Items/Artifact")]
public class ArtifactItemData : EquipmentItemData
{
    public enum ReviveBehavior
    {
        None,
        AutoOnDeath,       // Срабатывает автоматически при смерти владельца
        TargetOtherPlayer  // Применяется живым игроком на тело умершего по клавише F
    }

    [Header("Механика воскрешения")]
    public ReviveBehavior reviveBehavior = ReviveBehavior.None;
    [Range(0.1f, 1f)]
    public float reviveHealthPercent = 0.5f;
    public float reviveRange = 4.0f;

    public override ItemType Type => ItemType.Equipment;

    private void OnEnable()
    {
        // По умолчанию разрешаем надевать артефакт в слоты Artifact1 и Artifact2
        if (allowedSlots == PlayerInventory.EquipSlotMask.None)
        {
            allowedSlots = PlayerInventory.EquipSlotMask.AnyArtifact;
        }
    }
}
