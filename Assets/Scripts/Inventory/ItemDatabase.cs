using System.Collections.Generic;
using UnityEngine;

public static class ItemDatabase
{
    private static Dictionary<string, ItemData> items;

    // Сбрасывает кэш при каждом нажатии Play, даже если в Unity отключен Domain Reload
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        items = null;
    }

    private static void EnsureLoaded()
    {
        if (items != null) return;

        items = new Dictionary<string, ItemData>();
        ItemData[] loaded = Resources.LoadAll<ItemData>("Items");
        foreach (ItemData item in loaded)
        {
            if (item != null && !string.IsNullOrWhiteSpace(item.itemId))
            {
                items[item.itemId.Trim()] = item;
            }
        }
    }

    public static ItemData Get(string itemId)
    {
        if (string.IsNullOrWhiteSpace(itemId)) return null;
        EnsureLoaded();
        items.TryGetValue(itemId.Trim(), out ItemData data);
        return data;
    }
}
