using UnityEngine;

[CreateAssetMenu(fileName = "NewConsumable", menuName = "Arrtifact/Items/Consumable (Используемое)")]
public class ConsumableItemData : ItemData
{
    public override ItemType Type => ItemType.Consumable;

    public enum EffectType { Heal, RestoreStamina, Buff }

    [Header("Эффект")]
    public EffectType effect;
    public float amount;
    public float cooldown = 1f;

    public override bool Use(PlayerController player)
    {
        if (player == null) return false;

        switch (effect)
        {
            case EffectType.Heal:
                player.RequestHealServerRpc(amount);
                return true;
            case EffectType.RestoreStamina:
                player.RestoreStamina(amount);
                return true;
        }
        return false;
    }
}
