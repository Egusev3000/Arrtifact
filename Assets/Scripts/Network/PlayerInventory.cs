using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInventory : MonoBehaviour
{
    public const int SlotCount = 12;
    private const int Columns = 4;

    public enum ItemCategory
    {
        Consumable,
        WeaponOneHanded,
        OffhandShield,
        Helmet,
        Chestplate,
        Legs,
        Misc
    }

    public enum EquipSlotType
    {
        None = -1,
        Head = 0,
        Chest = 1,
        Legs = 2,
        RightHand = 3,
        LeftHand = 4
    }

    [System.Serializable]
    public struct InventoryItem
    {
        public string ItemId;
        public string Name;
        public string Description;
        public int Count;
        public Color IconColor;
        public ItemCategory Category;
        public float Damage;
        public float Defense;

        public bool IsEmpty => string.IsNullOrEmpty(Name) || Count <= 0;
        public bool IsEquippable => Category != ItemCategory.Consumable && Category != ItemCategory.Misc;
    }


    private readonly InventoryItem[] slots = new InventoryItem[SlotCount];
    private readonly InventoryItem[] equipped = new InventoryItem[5];

    private int selectedSlot = -1;
    private EquipSlotType selectedEquipSlot = EquipSlotType.None;
    private bool isOpen;

    private GUIStyle windowStyle, titleStyle, sectionStyle, slotStyle, selectedSlotStyle, equipSlotStyle, countStyle, descStyle, btnStyle;
    private Texture2D bgTex, slotTex, slotSelectedTex, equipTex, btnTex;

    public bool IsOpen => isOpen;
    public InventoryItem RightHandItem => equipped[(int)EquipSlotType.RightHand];
    public InventoryItem LeftHandItem => equipped[(int)EquipSlotType.LeftHand];

    public float TotalDefense =>
        equipped[(int)EquipSlotType.Head].Defense +
        equipped[(int)EquipSlotType.Chest].Defense +
        equipped[(int)EquipSlotType.Legs].Defense +
        equipped[(int)EquipSlotType.LeftHand].Defense;

    public float MainHandDamage =>
        equipped[(int)EquipSlotType.RightHand].IsEmpty ? 8f : equipped[(int)EquipSlotType.RightHand].Damage;

    private void Start()
    {
        AddItem("pure_sword_2", 1);
        AddItem("Деревянный щит", "Снаряжается в левую руку. Блок на ПКМ. Броня: +6.", 1, new Color(0.62f, 0.42f, 0.24f));
        AddItem("Кожаный нагрудник", "Лёгкая броня корпуса. Защита: +12.", 1, new Color(0.55f, 0.35f, 0.2f));
        AddItem("Стальной шлем", "Защита головы. Защита: +7.", 1, new Color(0.65f, 0.7f, 0.78f));
        AddItem("Аптечка", "Восстанавливает 35 HP при использовании.", 2, new Color(0.25f, 0.8f, 0.4f));
        AddItem("Энергетик", "Мгновенно восстанавливает 50 стамины.", 3, new Color(0.25f, 0.65f, 0.95f));
    }

    private void OnDisable()
    {
        if (isOpen) SetOpen(false);
    }

    private void OnDestroy()
    {
        if (bgTex != null) Destroy(bgTex);
        if (slotTex != null) Destroy(slotTex);
        if (slotSelectedTex != null) Destroy(slotSelectedTex);
        if (equipTex != null) Destroy(equipTex);
        if (btnTex != null) Destroy(btnTex);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
        {
            if (isOpen || Cursor.lockState == CursorLockMode.Locked)
            {
                SetOpen(!isOpen);
            }
        }

        if (isOpen && !PlayerCamera.IsInventoryOpen)
        {
            isOpen = false;
            ClearSelection();
        }
    }

    public void SetOpen(bool open)
    {
        isOpen = open;
        PlayerCamera.IsInventoryOpen = open;

        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            ClearSelection();
            PlayerCamera cam = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            if (cam != null) cam.OnInventoryClosed();
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void ClearSelection()
    {
        selectedSlot = -1;
        selectedEquipSlot = EquipSlotType.None;
    }
    public bool AddItem(string itemId, int count)
    {
        ItemData data = ItemDatabase.Get(itemId);
        if (data == null)
        {
            Debug.LogWarning($"[Arrtifact] Предмет '{itemId}' не найден в ItemDatabase.");
            return false;
        }

        if (data.isStackable)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (!slots[i].IsEmpty && slots[i].ItemId == itemId)
                {
                    slots[i].Count += count;
                    return true;
                }
            }
        }

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i].IsEmpty)
            {
                slots[i] = new InventoryItem
                {
                    ItemId = data.itemId,
                    Name = data.itemName,
                    Description = data.description,
                    Count = count,
                    IconColor = data.iconColor,
                    Category = data.category,
                    Damage = data.damage,
                    Defense = data.defense
                };
                return true;
            }
        }

        return false;
    }

    public bool AddItem(string itemName, string description, int count, Color color)
    {
        ResolveItemStats(itemName, out ItemCategory category, out float damage, out float defense);

        if (category == ItemCategory.Consumable || category == ItemCategory.Misc)
        {
            for (int i = 0; i < SlotCount; i++)
            {
                if (!slots[i].IsEmpty && slots[i].Name == itemName)
                {
                    slots[i].Count += count;
                    return true;
                }
            }
        }

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i].IsEmpty)
            {
                slots[i] = new InventoryItem
                {
                    Name = itemName,
                    Description = description,
                    Count = count,
                    IconColor = color,
                    Category = category,
                    Damage = damage,
                    Defense = defense
                };
                return true;
            }
        }

        return false;
    }

    private static void ResolveItemStats(string name, out ItemCategory category, out float damage, out float defense)
    {
        string lower = name.ToLowerInvariant();
        damage = 0f;
        defense = 0f;

        if (lower.Contains("меч") || lower.Contains("клинок") || lower.Contains("топор") || lower.Contains("булава"))
        {
            category = ItemCategory.WeaponOneHanded;
            damage = 22f;
        }
        else if (lower.Contains("щит"))
        {
            category = ItemCategory.OffhandShield;
            defense = 6f;
        }
        else if (lower.Contains("шлем") || lower.Contains("каска"))
        {
            category = ItemCategory.Helmet;
            defense = 7f;
        }
        else if (lower.Contains("нагрудник") || lower.Contains("броня") || lower.Contains("кираса"))
        {
            category = ItemCategory.Chestplate;
            defense = 12f;
        }
        else if (lower.Contains("поножи") || lower.Contains("ботинки") || lower.Contains("штаны"))
        {
            category = ItemCategory.Legs;
            defense = 6f;
        }
        else if (lower.Contains("аптечка") || lower.Contains("энергетик"))
        {
            category = ItemCategory.Consumable;
        }
        else
        {
            category = ItemCategory.Misc;
        }
    }

    public void RequestPickupItem(WorldItem item)
    {
        PlayerController player = GetComponent<PlayerController>();
        if (player == null || !player.IsOwner || item == null || !item.IsSpawned) return;
        item.CollectServerRpc(player.OwnerClientId);
    }

    private void EquipFromBackpack(int bagIndex, EquipSlotType targetSlot)
    {
        InventoryItem item = slots[bagIndex];
        if (item.IsEmpty || targetSlot == EquipSlotType.None) return;

        int eqIdx = (int)targetSlot;
        InventoryItem previous = equipped[eqIdx];

        equipped[eqIdx] = item;
        slots[bagIndex] = previous;
        ClearSelection();
        NotifyCombatEquipmentChanged();
    }

    private void UnequipToBackpack(EquipSlotType slotType)
    {
        int eqIdx = (int)slotType;
        if (slotType == EquipSlotType.None || equipped[eqIdx].IsEmpty) return;

        for (int i = 0; i < SlotCount; i++)
        {
            if (slots[i].IsEmpty)
            {
                slots[i] = equipped[eqIdx];
                equipped[eqIdx] = default;
                ClearSelection();
                NotifyCombatEquipmentChanged();
                return;
            }
        }
    }

    private void NotifyCombatEquipmentChanged()
    {
        if (TryGetComponent(out PlayerCombat combat))
        {
            combat.SyncEquipmentFromInventory(this);
        }
    }

    private void UseItem(int index)
    {
        InventoryItem item = slots[index];
        if (item.IsEmpty) return;

        PlayerController player = GetComponent<PlayerController>();
        if (player == null) return;

        if (item.Name == "Аптечка")
        {
            player.RequestHealServerRpc(35f);
            ConsumeOne(index);
        }
        else if (item.Name == "Энергетик")
        {
            player.RestoreStamina(50f);
            ConsumeOne(index);
        }
    }

    private void DropOne(int index)
    {
        InventoryItem item = slots[index];
        if (item.IsEmpty) return;

        PlayerController player = GetComponent<PlayerController>();
        if (player != null)
        {
            Vector3 dropPos = transform.position + transform.forward * 1.5f;
            dropPos.y = 0.35f;

            if (!string.IsNullOrEmpty(item.ItemId))
                player.DropItemByIdServerRpc(dropPos, item.ItemId, 1);
            else
                player.DropItemServerRpc(dropPos, item.Name, item.Description, 1, item.IconColor);

            ConsumeOne(index);
        }
    }


    private void ConsumeOne(int index)
    {
        slots[index].Count--;
        if (slots[index].Count <= 0)
        {
            slots[index] = default;
            ClearSelection();
        }
    }
    private void OnGUI()
    {
        if (!isOpen) return;
        EnsureStyles();

        GUILayout.BeginArea(new Rect(0f, 0f, Screen.width, Screen.height));
        GUILayout.FlexibleSpace();
        GUILayout.BeginHorizontal();
        GUILayout.FlexibleSpace();

        GUILayout.BeginVertical(windowStyle, GUILayout.Width(640f));
        GUILayout.Label("ЭКИПИРОВКА И ИНВЕНТАРЬ  [E]", titleStyle);
        GUILayout.Space(10f);

        GUILayout.BeginHorizontal();

        GUILayout.BeginVertical(GUILayout.Width(250f));
        GUILayout.Label("СНАРЯЖЕНИЕ", sectionStyle);
        GUILayout.Space(4f);
        DrawEquipButton(EquipSlotType.Head, "Голова");
        GUILayout.Space(4f);
        DrawEquipButton(EquipSlotType.Chest, "Корпус");
        GUILayout.Space(4f);
        DrawEquipButton(EquipSlotType.Legs, "Ноги");
        GUILayout.Space(8f);
        GUILayout.Label("ОРУЖИЕ (РУКИ)", sectionStyle);
        GUILayout.Space(4f);
        DrawEquipButton(EquipSlotType.RightHand, "Правая рука");
        GUILayout.Space(4f);
        DrawEquipButton(EquipSlotType.LeftHand, "Левая рука");
        GUILayout.Space(8f);
        GUILayout.Label($"Защита: {TotalDefense:0}  |  Урон: {MainHandDamage:0}", countStyle);
        GUILayout.EndVertical();

        GUILayout.Space(14f);

        GUILayout.BeginVertical(GUILayout.Width(350f));
        GUILayout.Label("РЮКЗАК", sectionStyle);
        GUILayout.Space(4f);
        int rows = Mathf.CeilToInt((float)SlotCount / Columns);
        for (int r = 0; r < rows; r++)
        {
            GUILayout.BeginHorizontal();
            for (int c = 0; c < Columns; c++)
            {
                DrawBackpackSlot(r * Columns + c);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }
        GUILayout.EndVertical();

        GUILayout.EndHorizontal();

        GUILayout.Space(10f);
        DrawSelectedItemPanel();

        GUILayout.EndVertical();

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    private void DrawEquipButton(EquipSlotType slotType, string slotTitle)
    {
        int idx = (int)slotType;
        InventoryItem item = equipped[idx];
        bool isSelected = selectedEquipSlot == slotType;
        GUIStyle style = isSelected ? selectedSlotStyle : equipSlotStyle;

        string text = item.IsEmpty ? $"{slotTitle}: [Пусто]" : $"{slotTitle}: {item.Name}";
        if (GUILayout.Button(text, style, GUILayout.Height(34f)))
        {
            selectedSlot = -1;
            selectedEquipSlot = isSelected ? EquipSlotType.None : slotType;
        }
    }

    private void DrawBackpackSlot(int index)
    {
        InventoryItem item = slots[index];
        bool isSelected = selectedSlot == index;
        GUIStyle style = isSelected ? selectedSlotStyle : slotStyle;

        string label = item.IsEmpty ? "" : (item.Count > 1 ? $"{item.Name}\nx{item.Count}" : item.Name);
        if (GUILayout.Button(label, style, GUILayout.Width(80f), GUILayout.Height(62f)))
        {
            selectedEquipSlot = EquipSlotType.None;
            selectedSlot = isSelected ? -1 : index;
        }

        if (!item.IsEmpty && Event.current.type == EventType.Repaint)
        {
            Rect r = GUILayoutUtility.GetLastRect();
            Color prev = GUI.color;
            GUI.color = item.IconColor;
            GUI.DrawTexture(new Rect(r.x + 6f, r.y + 6f, 10f, 10f), Texture2D.whiteTexture);
            GUI.color = prev;
        }
    }

    private void DrawSelectedItemPanel()
    {
        if (selectedEquipSlot != EquipSlotType.None)
        {
            InventoryItem eq = equipped[(int)selectedEquipSlot];
            if (eq.IsEmpty)
            {
                GUILayout.Label("Слот пуст. Выберите предмет в рюкзаке, чтобы экипировать.", descStyle);
                return;
            }

            GUILayout.Label($"[Надето] {eq.Name}", countStyle);
            GUILayout.Label(eq.Description, descStyle);
            GUILayout.Space(6f);
            if (GUILayout.Button("Снять в рюкзак", btnStyle, GUILayout.Width(160f), GUILayout.Height(28f)))
            {
                UnequipToBackpack(selectedEquipSlot);
            }
            return;
        }

        if (selectedSlot < 0 || selectedSlot >= SlotCount || slots[selectedSlot].IsEmpty)
        {
            GUILayout.Label("Выберите слот в рюкзаке или экипировке.", descStyle);
            return;
        }

        InventoryItem item = slots[selectedSlot];
        GUILayout.Label(item.Count > 1 ? $"{item.Name} (x{item.Count})" : item.Name, countStyle);
        GUILayout.Label(item.Description, descStyle);
        GUILayout.Space(6f);

        GUILayout.BeginHorizontal();
        if (item.Category == ItemCategory.WeaponOneHanded)
        {
            if (GUILayout.Button("В правую руку", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.RightHand);
            if (GUILayout.Button("В левую руку", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.LeftHand);
        }
        else if (item.Category == ItemCategory.OffhandShield)
        {
            if (GUILayout.Button("В левую руку", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.LeftHand);
        }
        else if (item.Category == ItemCategory.Helmet)
        {
            if (GUILayout.Button("Надеть (Голова)", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.Head);
        }
        else if (item.Category == ItemCategory.Chestplate)
        {
            if (GUILayout.Button("Надеть (Корпус)", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.Chest);
        }
        else if (item.Category == ItemCategory.Legs)
        {
            if (GUILayout.Button("Надеть (Ноги)", btnStyle, GUILayout.Height(28f))) EquipFromBackpack(selectedSlot, EquipSlotType.Legs);
        }
        else if (item.Category == ItemCategory.Consumable)
        {
            if (GUILayout.Button("Использовать", btnStyle, GUILayout.Height(28f))) UseItem(selectedSlot);
        }

        if (GUILayout.Button("Выбросить 1", btnStyle, GUILayout.Height(28f))) DropOne(selectedSlot);
        GUILayout.EndHorizontal();
    }

    private void EnsureStyles()
    {
        if (windowStyle != null) return;

        bgTex = MakeTex(new Color(0.09f, 0.1f, 0.13f, 0.96f));
        slotTex = MakeTex(new Color(0.16f, 0.18f, 0.22f, 1f));
        slotSelectedTex = MakeTex(new Color(0.28f, 0.36f, 0.48f, 1f));
        equipTex = MakeTex(new Color(0.14f, 0.17f, 0.21f, 1f));
        btnTex = MakeTex(new Color(0.22f, 0.25f, 0.31f, 1f));

        windowStyle = new GUIStyle(GUI.skin.box) { normal = { background = bgTex }, padding = new RectOffset(16, 16, 14, 16) };
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        sectionStyle = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = new Color(0.75f, 0.82f, 0.92f) } };
        slotStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { background = slotTex, textColor = Color.white }, hover = { background = slotSelectedTex, textColor = Color.white } };
        selectedSlotStyle = new GUIStyle(slotStyle) { normal = { background = slotSelectedTex, textColor = Color.white } };
        equipSlotStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(10, 8, 4, 4), normal = { background = equipTex, textColor = Color.white }, hover = { background = slotSelectedTex, textColor = Color.white } };
        countStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        descStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = new Color(0.75f, 0.78f, 0.84f) } };
        btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { background = btnTex, textColor = Color.white } };
    }

    private static Texture2D MakeTex(Color c)
    {
        Texture2D t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
