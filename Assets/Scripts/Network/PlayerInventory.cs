using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerInventory : MonoBehaviour
{
    public const int SlotCount = 12;
    private const int Columns = 4;

    [System.Serializable]
    public struct InventoryItem
    {
        public string Name;
        public string Description;
        public int Count;
        public Color IconColor;

        public bool IsEmpty => string.IsNullOrEmpty(Name) || Count <= 0;
    }

    private readonly InventoryItem[] slots = new InventoryItem[SlotCount];
    private int selectedSlot = -1;
    private bool isOpen;

    private GUIStyle windowStyle, titleStyle, slotStyle, selectedSlotStyle, countStyle, descStyle, btnStyle;
    private Texture2D bgTex, slotTex, slotSelectedTex, btnTex;

    public bool IsOpen => isOpen;

    private void Start()
    {
        AddItem("Аптечка", "Восстанавливает 35 HP при использовании.", 2, new Color(0.25f, 0.8f, 0.4f));
        AddItem("Энергетик", "Мгновенно восстанавливает 50 стамины.", 3, new Color(0.25f, 0.65f, 0.95f));
        AddItem("Артефакт #1", "Неизвестный фрагмент древнего механизма.", 1, new Color(0.95f, 0.75f, 0.2f));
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
            selectedSlot = -1;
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
            selectedSlot = -1;
            PlayerCamera cam = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            if (cam != null)
            {
                cam.OnInventoryClosed();
            }
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }
    public bool AddItem(string itemName, string description, int count, Color color)
    {
        for (int i = 0; i < SlotCount; i++)
        {
            if (!slots[i].IsEmpty && slots[i].Name == itemName)
            {
                slots[i].Count += count;
                return true;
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
                    IconColor = color
                };
                return true;
            }
        }

        return false;
    }

    public void RequestPickupItem(WorldItem item)
    {
        PlayerController player = GetComponent<PlayerController>();
        if (player == null || !player.IsOwner || item == null || !item.IsSpawned) return;
        item.CollectServerRpc(player.OwnerClientId);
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
            selectedSlot = -1;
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

        GUILayout.BeginVertical(windowStyle, GUILayout.Width(370f));
        GUILayout.Label("ИНВЕНТАРЬ  [E]", titleStyle);
        GUILayout.Space(10f);

        int rows = Mathf.CeilToInt((float)SlotCount / Columns);
        for (int r = 0; r < rows; r++)
        {
            GUILayout.BeginHorizontal();
            for (int c = 0; c < Columns; c++)
            {
                DrawSlot(r * Columns + c);
            }
            GUILayout.EndHorizontal();
            GUILayout.Space(4f);
        }

        GUILayout.Space(8f);
        DrawSelectedItemPanel();

        GUILayout.EndVertical();

        GUILayout.FlexibleSpace();
        GUILayout.EndHorizontal();
        GUILayout.FlexibleSpace();
        GUILayout.EndArea();
    }

    private void DrawSlot(int index)
    {
        InventoryItem item = slots[index];
        GUIStyle style = (index == selectedSlot) ? selectedSlotStyle : slotStyle;

        string label = item.IsEmpty ? "" : $"{item.Name}\nx{item.Count}";
        if (GUILayout.Button(label, style, GUILayout.Width(80f), GUILayout.Height(64f)))
        {
            selectedSlot = (selectedSlot == index) ? -1 : index;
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
        if (selectedSlot < 0 || selectedSlot >= SlotCount || slots[selectedSlot].IsEmpty)
        {
            GUILayout.Label("Выберите слот для просмотра или использования предмета.", descStyle);
            return;
        }

        InventoryItem item = slots[selectedSlot];
        GUILayout.Label($"{item.Name} (x{item.Count})", countStyle);
        GUILayout.Label(item.Description, descStyle);
        GUILayout.Space(6f);

        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Использовать", btnStyle, GUILayout.Height(28f))) UseItem(selectedSlot);
        if (GUILayout.Button("Выбросить 1", btnStyle, GUILayout.Height(28f))) DropOne(selectedSlot);
        GUILayout.EndHorizontal();
    }

    private void EnsureStyles()
    {
        if (windowStyle != null) return;

        bgTex = MakeTex(new Color(0.09f, 0.1f, 0.13f, 0.96f));
        slotTex = MakeTex(new Color(0.16f, 0.18f, 0.22f, 1f));
        slotSelectedTex = MakeTex(new Color(0.28f, 0.36f, 0.48f, 1f));
        btnTex = MakeTex(new Color(0.22f, 0.25f, 0.31f, 1f));

        windowStyle = new GUIStyle(GUI.skin.box) { normal = { background = bgTex }, padding = new RectOffset(14, 14, 12, 14) };
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        slotStyle = new GUIStyle(GUI.skin.button) { fontSize = 11, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { background = slotTex, textColor = Color.white }, hover = { background = slotSelectedTex, textColor = Color.white } };
        selectedSlotStyle = new GUIStyle(slotStyle) { normal = { background = slotSelectedTex, textColor = Color.white } };
        countStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
        descStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = new Color(0.75f, 0.78f, 0.84f) } };
        btnStyle = new GUIStyle(GUI.skin.button) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { background = btnNormalOrHover(), textColor = Color.white } };
    }

    private Texture2D btnNormalOrHover() => btnTex;

    private static Texture2D MakeTex(Color c)
    {
        Texture2D t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
