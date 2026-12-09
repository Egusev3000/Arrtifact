using UnityEngine;

[CreateAssetMenu(fileName = "NewRecipe", menuName = "Arrtifact/Items/Recipe (Чертёж)")]
public class RecipeItemData : ItemData
{
    public override ItemType Type => ItemType.Recipe;

    [Header("Крафт")]
    public string recipeId;
    public ItemData resultItem;
    public int resultCount = 1;

    public override bool Use(PlayerController player)
    {
        Debug.Log($"[Arrtifact] Изучен рецепт: {itemName}");
        return true; // Предмет потратится при изучении
    }
}
