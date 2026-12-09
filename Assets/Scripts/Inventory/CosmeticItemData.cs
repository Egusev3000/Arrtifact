using UnityEngine;

[CreateAssetMenu(fileName = "NewCosmetic", menuName = "Arrtifact/Items/Cosmetic (Маунт или питомец)")]
public class CosmeticItemData : ItemData
{
    public override ItemType Type => ItemType.Cosmetic;

    public enum CosmeticKind { Mount, Pet, Title, Skin }

    [Header("Косметика")]
    public CosmeticKind kind;
    public GameObject summonPrefab;
}
