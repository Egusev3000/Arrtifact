using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "DefaultLoadout", menuName = "Arrtifact/Starter Loadout")]
public class StarterLoadoutData : ScriptableObject
{
    [Serializable]
    public struct StartingEntry
    {
        public string itemId;
        [Min(1)] public int count;
        [Tooltip("Если true — предмет сразу наденется в подходящий слот при старте")]
        public bool autoEquip;
    }

    public List<StartingEntry> items = new()
    {
        new StartingEntry { itemId = "sword_1", count = 1, autoEquip = false },
        new StartingEntry { itemId = "helmet_1", count = 1, autoEquip = false }
    };
}
