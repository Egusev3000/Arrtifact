using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInventory))]
public class PlayerInventoryUI : MonoBehaviour
{
    private const int BagColumns = 4;
    private const float CellSize = 58f;
    private const float CellGap = 6f;

    private PlayerInventory inv;
    private bool isOpen;

    private bool isDragging;
    private bool dragFromEquip;
    private int dragBagIndex = -1;
    private PlayerInventory.EquipSlotType dragEquipSlot = PlayerInventory.EquipSlotType.None;

    private readonly Rect[] bagSlotRects = new Rect[PlayerInventory.SlotCount];
    private readonly Rect[] equipSlotRects = new Rect[PlayerInventory.EquipSlotCount];
    private Rect equipWindowRect;
    private Rect bagWindowRect;
    private ItemData hoveredData;

    private GUIStyle panelStyle, titleStyle, subHeaderStyle, cellStyle, cellHoverStyle, cellValidStyle, cellBlockedStyle, badgeStyle, tooltipStyle, statStyle;
    private Texture2D panelTex, cellTex, cellHoverTex, cellValidTex, cellBlockedTex, tooltipTex;

    public bool IsOpen => isOpen;

    private void Awake()
    {
        inv = GetComponent<PlayerInventory>();
    }

    private void OnDisable()
    {
        if (isOpen) SetOpen(false);
    }

    private void OnDestroy()
    {
        if (panelTex != null) Destroy(panelTex);
        if (cellTex != null) Destroy(cellTex);
        if (cellHoverTex != null) Destroy(cellHoverTex);
        if (cellValidTex != null) Destroy(cellValidTex);
        if (cellBlockedTex != null) Destroy(cellBlockedTex);
        if (tooltipTex != null) Destroy(tooltipTex);
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.eKey.wasPressedThisFrame)
        {
            if (isOpen || Cursor.lockState == CursorLockMode.Locked)
                SetOpen(!isOpen);
        }

        if (isOpen && !PlayerCamera.IsInventoryOpen)
        {
            isOpen = false;
            CancelDrag();
        }
    }

    public void SetOpen(bool open)
    {
        isOpen = open;
        PlayerCamera.IsInventoryOpen = open;
        CancelDrag();

        if (open)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            PlayerCamera cam = Camera.main != null ? Camera.main.GetComponent<PlayerCamera>() : null;
            if (cam != null) cam.OnInventoryClosed();
            else
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
        }
    }

    private void CancelDrag()
    {
        isDragging = false;
        dragFromEquip = false;
        dragBagIndex = -1;
        dragEquipSlot = PlayerInventory.EquipSlotType.None;
    }

    private PlayerInventory.InventorySlot GetDraggedSlot()
    {
        if (!isDragging) return default;
        return dragFromEquip ? inv.GetEquipSlot(dragEquipSlot) : inv.GetBagSlot(dragBagIndex);
    }

    private void OnGUI()
    {
        if (!isOpen || inv == null) return;
        EnsureStyles();

        Event e = Event.current;
        Vector2 mousePos = e.mousePosition;
        hoveredData = null;

        float eqW = 360f;
        float eqH = 510f;
        float bagW = 286f;
        float bagH = 380f;
        float gapBetweenWindows = 16f;

        float totalW = eqW + gapBetweenWindows + bagW;
        float startX = (Screen.width - totalW) * 0.5f;
        float startY = (Screen.height - eqH) * 0.5f;

        equipWindowRect = new Rect(startX, startY, eqW, eqH);
        bagWindowRect = new Rect(startX + eqW + gapBetweenWindows, startY, bagW, bagH);

        DrawEquipmentPanel(equipWindowRect, e, mousePos);
        DrawBagPanel(bagWindowRect, e, mousePos);

        HandleGlobalDragRelease(e, mousePos);
        DrawDraggedGhost(mousePos);
        DrawTooltip(mousePos);
    }

    private void DrawEquipmentPanel(Rect win, Event e, Vector2 mousePos)
    {
        GUI.Box(win, GUIContent.none, panelStyle);
        GUI.Label(new Rect(win.x, win.y + 10f, win.width, 24f), "ЭКИПИРОВКА ПЕРСОНАЖА", titleStyle);

        float leftColX = win.x + 22f;
        float rightColX = win.x + win.width - 22f - CellSize;
        float centerX = win.x + (win.width - (CellSize * 2f + 12f)) * 0.5f;
        float topY = win.y + 46f;
        float stepY = CellSize + CellGap;

        DrawEquipCell(PlayerInventory.EquipSlotType.Head, new Rect(leftColX, topY + stepY * 0, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Shoulders, new Rect(leftColX, topY + stepY * 1, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Chest, new Rect(leftColX, topY + stepY * 2, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Hands, new Rect(leftColX, topY + stepY * 3, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Legs, new Rect(leftColX, topY + stepY * 4, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Feet, new Rect(leftColX, topY + stepY * 5, CellSize, CellSize), e, mousePos);

        float rightStepY = CellSize + 3f;
        DrawEquipCell(PlayerInventory.EquipSlotType.Back, new Rect(rightColX, topY + rightStepY * 0, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Neck, new Rect(rightColX, topY + rightStepY * 1, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Waist, new Rect(rightColX, topY + rightStepY * 2, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Ring1, new Rect(rightColX, topY + rightStepY * 3, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Ring2, new Rect(rightColX, topY + rightStepY * 4, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Artifact1, new Rect(rightColX, topY + rightStepY * 5, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Artifact2, new Rect(rightColX, topY + rightStepY * 6, CellSize, CellSize), e, mousePos);

        float statsY = topY + 8f;
        GUI.Label(new Rect(win.x + 92f, statsY, 176f, 20f), "ХАРАКТЕРИСТИКИ", subHeaderStyle);
        GUI.Label(new Rect(win.x + 92f, statsY + 24f, 176f, 20f), $"Урон (осн.): {inv.MainHandDamage:0}", statStyle);
        if (inv.OffHandDamage > 0f)
            GUI.Label(new Rect(win.x + 92f, statsY + 44f, 176f, 20f), $"Урон (лев.): {inv.OffHandDamage:0}", statStyle);
        GUI.Label(new Rect(win.x + 92f, statsY + 64f, 176f, 20f), $"Защита: {inv.TotalDefense:0}", statStyle);
        if (inv.TotalBonusHealth > 0f)
            GUI.Label(new Rect(win.x + 92f, statsY + 84f, 176f, 20f), $"Бонус HP: +{inv.TotalBonusHealth:0}", statStyle);
        if (inv.TotalBonusStamina > 0f)
            GUI.Label(new Rect(win.x + 92f, statsY + 104f, 176f, 20f), $"Стамина: +{inv.TotalBonusStamina:0}", statStyle);

        float weaponsY = topY + stepY * 4.2f;
        GUI.Label(new Rect(win.x + 92f, weaponsY - 22f, 176f, 20f), "ОРУЖИЕ", subHeaderStyle);
        DrawEquipCell(PlayerInventory.EquipSlotType.RightHand, new Rect(centerX, weaponsY, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.LeftHand, new Rect(centerX + CellSize + 12f, weaponsY, CellSize, CellSize), e, mousePos);
    }

    private void DrawBagPanel(Rect win, Event e, Vector2 mousePos)
    {
        GUI.Box(win, GUIContent.none, panelStyle);
        GUI.Label(new Rect(win.x, win.y + 10f, win.width, 24f), "РЮКЗАК  [E]", titleStyle);

        float gridW = BagColumns * CellSize + (BagColumns - 1) * CellGap;
        float startX = win.x + (win.width - gridW) * 0.5f;
        float startY = win.y + 46f;

        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            int r = i / BagColumns;
            int c = i % BagColumns;
            Rect cellRect = new Rect(startX + c * (CellSize + CellGap), startY + r * (CellSize + CellGap), CellSize, CellSize);
            DrawBagCell(i, cellRect, e, mousePos);
        }

        GUI.Label(new Rect(win.x + 14f, win.y + win.height - 44f, win.width - 28f, 34f),
            "ЛКМ — перетянуть  |  ПКМ — надеть/исп.\nЗа окно — выбросить", statStyle);
    }
    private void DrawEquipCell(PlayerInventory.EquipSlotType slotType, Rect rect, Event e, Vector2 mousePos)
    {
        int idx = (int)slotType;
        equipSlotRects[idx] = rect;

        var slot = inv.GetEquipSlot(slotType);
        ItemData data = slot.Data;

        bool blocked2H = slotType == PlayerInventory.EquipSlotType.LeftHand && inv.IsTwoHandedEquipped;
        bool isBeingDragged = isDragging && dragFromEquip && dragEquipSlot == slotType;
        bool isHovered = rect.Contains(mousePos);
        bool highlightValid = isDragging && GetDraggedSlot().Data is EquipmentItemData dragEq && inv.CanEquipToSlot(dragEq, slotType);

        GUIStyle style = blocked2H ? cellBlockedStyle : (highlightValid ? cellValidStyle : (isHovered ? cellHoverStyle : cellStyle));

        string contentText = blocked2H
            ? "2Р"
            : (data == null || isBeingDragged ? GetShortSlotTag(slotType) : data.itemName);

        GUI.Box(rect, contentText, style);

        if (data != null && !isBeingDragged && e.type == EventType.Repaint)
        {
            DrawItemColorAccent(rect, data.iconColor);
        }

        if (isHovered)
        {
            if (data != null && !isDragging) hoveredData = data;

            if (e.type == EventType.MouseDown && data != null)
            {
                if (e.button == 0)
                {
                    isDragging = true;
                    dragFromEquip = true;
                    dragEquipSlot = slotType;
                    e.Use();
                }
                else if (e.button == 1)
                {
                    inv.TryUnequipToBag(slotType);
                    e.Use();
                }
            }
        }
    }

    private void DrawBagCell(int index, Rect rect, Event e, Vector2 mousePos)
    {
        bagSlotRects[index] = rect;

        var slot = inv.GetBagSlot(index);
        ItemData data = slot.Data;

        bool isBeingDragged = isDragging && !dragFromEquip && dragBagIndex == index;
        bool isHovered = rect.Contains(mousePos);
        GUIStyle style = isHovered ? cellHoverStyle : cellStyle;

        string label = (data == null || isBeingDragged) ? "" : data.itemName;
        GUI.Box(rect, label, style);

        if (data != null && !isBeingDragged && e.type == EventType.Repaint)
        {
            DrawItemColorAccent(rect, data.iconColor);
            if (slot.Count > 1)
            {
                GUI.Label(new Rect(rect.x, rect.y + rect.height - 18f, rect.width - 5f, 16f), $"x{slot.Count}", badgeStyle);
            }
        }

        if (isHovered)
        {
            if (data != null && !isDragging) hoveredData = data;

            if (e.type == EventType.MouseDown && data != null)
            {
                if (e.button == 0)
                {
                    isDragging = true;
                    dragFromEquip = false;
                    dragBagIndex = index;
                    e.Use();
                }
                else if (e.button == 1)
                {
                    if (data is EquipmentItemData eq)
                    {
                        for (int s = 0; s < PlayerInventory.EquipSlotCount; s++)
                        {
                            var target = (PlayerInventory.EquipSlotType)s;
                            if (inv.CanEquipToSlot(eq, target) && inv.TryEquipFromBag(index, target))
                                break;
                        }
                    }
                    else
                    {
                        inv.UseBagItem(index);
                    }
                    e.Use();
                }
            }
        }
    }

    private static void DrawItemColorAccent(Rect cellRect, Color color)
    {
        Color prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(cellRect.x + 6f, cellRect.y + 6f, 8f, 8f), Texture2D.whiteTexture);
        GUI.color = prev;
    }

    private void HandleGlobalDragRelease(Event e, Vector2 mousePos)
    {
        if (!isDragging || e.type != EventType.MouseUp || e.button != 0) return;

        for (int i = 0; i < PlayerInventory.EquipSlotCount; i++)
        {
            if (equipSlotRects[i].Contains(mousePos))
            {
                var targetSlot = (PlayerInventory.EquipSlotType)i;
                if (dragFromEquip) inv.TrySwapEquipSlots(dragEquipSlot, targetSlot);
                else inv.TryEquipFromBag(dragBagIndex, targetSlot);

                CancelDrag();
                e.Use();
                return;
            }
        }

        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            if (bagSlotRects[i].Contains(mousePos))
            {
                if (dragFromEquip) inv.TryUnequipToBag(dragEquipSlot, i);
                else inv.SwapOrMergeBagSlots(dragBagIndex, i);

                CancelDrag();
                e.Use();
                return;
            }
        }

        if (!equipWindowRect.Contains(mousePos) && !bagWindowRect.Contains(mousePos))
        {
            if (dragFromEquip) inv.DropFromEquip(dragEquipSlot);
            else inv.DropFromBag(dragBagIndex, 1);
        }

        CancelDrag();
        e.Use();
    }

    private void DrawDraggedGhost(Vector2 mousePos)
    {
        if (!isDragging) return;
        ItemData data = GetDraggedSlot().Data;
        if (data == null) return;

        Rect ghostRect = new Rect(mousePos.x - CellSize * 0.5f, mousePos.y - CellSize * 0.5f, CellSize, CellSize);
        GUI.Box(ghostRect, data.itemName, cellValidStyle);
        if (Event.current.type == EventType.Repaint)
        {
            DrawItemColorAccent(ghostRect, data.iconColor);
        }
    }
    private void DrawTooltip(Vector2 mousePos)
    {
        if (isDragging || hoveredData == null) return;

        string stats = "";
        if (hoveredData is EquipmentItemData eq)
        {
            if (eq.damage > 0f) stats += $"\nУрон: +{eq.damage:0}";
            if (eq.defense > 0f) stats += $"\nЗащита: +{eq.defense:0}";
            if (eq.bonusHealth > 0f) stats += $"\nЗдоровье: +{eq.bonusHealth:0}";
            if (eq.bonusStamina > 0f) stats += $"\nВыносливость: +{eq.bonusStamina:0}";
            if (eq.isTwoHanded) stats += "\n[Двуручное оружие]";
        }

        string text = $"<b>{hoveredData.itemName}</b>{stats}\n<color=#B8C0CC>{hoveredData.description}</color>";
        GUIContent content = new GUIContent(text);
        Vector2 size = tooltipStyle.CalcSize(content);
        float w = Mathf.Min(260f, Mathf.Max(160f, size.x + 16f));
        float h = tooltipStyle.CalcHeight(content, w) + 12f;

        Rect tipRect = new Rect(Mathf.Min(mousePos.x + 16f, Screen.width - w - 10f), Mathf.Min(mousePos.y + 16f, Screen.height - h - 10f), w, h);
        GUI.Box(tipRect, content, tooltipStyle);
    }

    private static string GetShortSlotTag(PlayerInventory.EquipSlotType slot) => slot switch
    {
        PlayerInventory.EquipSlotType.Head => "Голова",
        PlayerInventory.EquipSlotType.Shoulders => "Плечи",
        PlayerInventory.EquipSlotType.Chest => "Грудь",
        PlayerInventory.EquipSlotType.Hands => "Руки",
        PlayerInventory.EquipSlotType.Waist => "Пояс",
        PlayerInventory.EquipSlotType.Legs => "Ноги",
        PlayerInventory.EquipSlotType.Feet => "Сапоги",
        PlayerInventory.EquipSlotType.Back => "Плащ",
        PlayerInventory.EquipSlotType.Neck => "Шея",
        PlayerInventory.EquipSlotType.Ring1 => "Кольцо",
        PlayerInventory.EquipSlotType.Ring2 => "Кольцо",
        PlayerInventory.EquipSlotType.Artifact1 => "Артеф.",
        PlayerInventory.EquipSlotType.Artifact2 => "Артеф.",
        PlayerInventory.EquipSlotType.RightHand => "П.Рука",
        PlayerInventory.EquipSlotType.LeftHand => "Л.Рука",
        _ => ""
    };

    private void EnsureStyles()
    {
        if (panelStyle != null) return;

        panelTex = MakeRoundedTex(64, 64, 10, new Color(0.08f, 0.09f, 0.12f, 0.96f), new Color(0.24f, 0.28f, 0.36f, 1f));
        cellTex = MakeRoundedTex(58, 58, 9, new Color(0.14f, 0.16f, 0.20f, 1f), new Color(0.28f, 0.32f, 0.40f, 1f));
        cellHoverTex = MakeRoundedTex(58, 58, 9, new Color(0.19f, 0.23f, 0.30f, 1f), new Color(0.55f, 0.68f, 0.88f, 1f));
        cellValidTex = MakeRoundedTex(58, 58, 9, new Color(0.14f, 0.32f, 0.22f, 1f), new Color(0.35f, 0.85f, 0.55f, 1f));
        cellBlockedTex = MakeRoundedTex(58, 58, 9, new Color(0.20f, 0.12f, 0.13f, 0.85f), new Color(0.45f, 0.22f, 0.24f, 1f));
        tooltipTex = MakeRoundedTex(48, 48, 8, new Color(0.05f, 0.06f, 0.08f, 0.98f), new Color(0.35f, 0.40f, 0.50f, 1f));

        RectOffset slice = new RectOffset(12, 12, 12, 12);

        panelStyle = new GUIStyle(GUI.skin.box) { normal = { background = panelTex }, border = slice };
        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
        subHeaderStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.65f, 0.75f, 0.90f) } };

        cellStyle = new GUIStyle(GUI.skin.box) { fontSize = 10, alignment = TextAnchor.MiddleCenter, wordWrap = true, padding = new RectOffset(4, 4, 4, 4), border = slice, normal = { background = cellTex, textColor = new Color(0.82f, 0.85f, 0.90f) } };
        cellHoverStyle = new GUIStyle(cellStyle) { normal = { background = cellHoverTex, textColor = Color.white } };
        cellValidStyle = new GUIStyle(cellStyle) { fontStyle = FontStyle.Bold, normal = { background = cellValidTex, textColor = Color.white } };
        cellBlockedStyle = new GUIStyle(cellStyle) { normal = { background = cellBlockedTex, textColor = new Color(0.75f, 0.45f, 0.45f) } };

        badgeStyle = new GUIStyle(GUI.skin.label) { fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight, normal = { textColor = Color.white } };
        tooltipStyle = new GUIStyle(GUI.skin.box) { fontSize = 11, richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(8, 8, 6, 6), border = slice, normal = { background = tooltipTex, textColor = Color.white } };
        statStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.76f, 0.80f, 0.86f) } };
    }

    private static Texture2D MakeRoundedTex(int width, int height, int radius, Color fill, Color border)
    {
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;

        float borderThickness = 1.5f;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float dist = DistanceToRoundedBox(x + 0.5f, y + 0.5f, width, height, radius);
                if (dist > 0.5f)
                {
                    tex.SetPixel(x, y, Color.clear);
                }
                else if (dist > -borderThickness)
                {
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    tex.SetPixel(x, y, new Color(border.r, border.g, border.b, border.a * alpha));
                }
                else
                {
                    tex.SetPixel(x, y, fill);
                }
            }
        }
        tex.Apply();
        return tex;
    }

    private static float DistanceToRoundedBox(float px, float py, float w, float h, float r)
    {
        float cx = Mathf.Clamp(px, r, w - r);
        float cy = Mathf.Clamp(py, r, h - r);
        return Vector2.Distance(new Vector2(px, py), new Vector2(cx, cy)) - r;
    }
}
