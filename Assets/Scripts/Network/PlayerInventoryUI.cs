using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInventory))]
public class PlayerInventoryUI : MonoBehaviour
{
    private const int BagColumns = 4;
    private const float CellSize = 58f;
    private const float CellGap = 6f;

    [Header("Кастомизация (опционально)")]
    [SerializeField] private Font customFont;
    [SerializeField] private Color accentColor = new Color(0.95f, 0.62f, 0.14f, 1f);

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

    private GUIStyle panelStyle, cardStyle, titleStyle, subtitleStyle, subHeaderStyle, cellStyle, cellEmptyStyle, cellHoverStyle, cellValidStyle, cellBlockedStyle, badgeStyle, tooltipStyle, statLabelStyle, statValueStyle, hintStyle;
    private Texture2D panelTex, cardTex, cellTex, cellEmptyTex, cellHoverTex, cellValidTex, cellBlockedTex, tooltipTex, accentBarTex, dividerTex;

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
        if (cardTex != null) Destroy(cardTex);
        if (cellTex != null) Destroy(cellTex);
        if (cellEmptyTex != null) Destroy(cellEmptyTex);
        if (cellHoverTex != null) Destroy(cellHoverTex);
        if (cellValidTex != null) Destroy(cellValidTex);
        if (cellBlockedTex != null) Destroy(cellBlockedTex);
        if (tooltipTex != null) Destroy(tooltipTex);
        if (accentBarTex != null) Destroy(accentBarTex);
        if (dividerTex != null) Destroy(dividerTex);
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
        if (open && TryGetComponent(out PlayerController pc) && pc.IsDead)
            return;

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

        float eqW = 376f;
        float eqH = 532f;
        float bagW = 294f;
        float bagH = 398f;
        float gapBetweenWindows = 14f;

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

    private void DrawPanelHeader(Rect win, string title, string subtitle)
    {
        GUI.DrawTexture(new Rect(win.x + 18f, win.y + 16f, 4f, 30f), accentBarTex);
        GUI.Label(new Rect(win.x + 30f, win.y + 13f, win.width - 48f, 20f), title, titleStyle);
        GUI.Label(new Rect(win.x + 30f, win.y + 32f, win.width - 48f, 16f), subtitle, subtitleStyle);
        GUI.DrawTexture(new Rect(win.x + 18f, win.y + 54f, win.width - 36f, 1f), dividerTex);
    }
    private void DrawEquipmentPanel(Rect win, Event e, Vector2 mousePos)
    {
        GUI.Box(win, GUIContent.none, panelStyle);
        DrawPanelHeader(win, "ЭКИПИРОВКА", "CHARACTER LOADOUT");

        float leftColX = win.x + 18f;
        float rightColX = win.x + win.width - 18f - CellSize;
        float centerX = win.x + (win.width - (CellSize * 2f + 12f)) * 0.5f;
        float topY = win.y + 66f;
        float stepY = CellSize + CellGap;

        DrawEquipCell(PlayerInventory.EquipSlotType.Head, new Rect(leftColX, topY + stepY * 0, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Shoulders, new Rect(leftColX, topY + stepY * 1, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Chest, new Rect(leftColX, topY + stepY * 2, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Hands, new Rect(leftColX, topY + stepY * 3, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Legs, new Rect(leftColX, topY + stepY * 4, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Feet, new Rect(leftColX, topY + stepY * 5, CellSize, CellSize), e, mousePos);

        float rightStepY = CellSize + 4f;
        DrawEquipCell(PlayerInventory.EquipSlotType.Back, new Rect(rightColX, topY + rightStepY * 0, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Neck, new Rect(rightColX, topY + rightStepY * 1, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Waist, new Rect(rightColX, topY + rightStepY * 2, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Ring1, new Rect(rightColX, topY + rightStepY * 3, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Ring2, new Rect(rightColX, topY + rightStepY * 4, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Artifact1, new Rect(rightColX, topY + rightStepY * 5, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.Artifact2, new Rect(rightColX, topY + rightStepY * 6, CellSize, CellSize), e, mousePos);

        float cardX = win.x + 88f;
        float cardW = win.width - 176f;
        Rect statsCard = new Rect(cardX, topY, cardW, 174f);
        GUI.Box(statsCard, GUIContent.none, cardStyle);

        GUI.Label(new Rect(cardX + 10f, topY + 8f, cardW - 20f, 18f), "ХАРАКТЕРИСТИКИ", subHeaderStyle);
        float rowY = topY + 32f;
        DrawStatRow(cardX, cardW, ref rowY, "Урон (осн.)", $"{inv.MainHandDamage:0}");
        if (inv.OffHandDamage > 0f)
            DrawStatRow(cardX, cardW, ref rowY, "Урон (лев.)", $"{inv.OffHandDamage:0}");
        DrawStatRow(cardX, cardW, ref rowY, "Защита", $"{inv.TotalDefense:0}");
        if (inv.TotalBonusHealth > 0f)
            DrawStatRow(cardX, cardW, ref rowY, "Бонус HP", $"+{inv.TotalBonusHealth:0}");
        if (inv.TotalBonusStamina > 0f)
            DrawStatRow(cardX, cardW, ref rowY, "Стамина", $"+{inv.TotalBonusStamina:0}");

        float weaponsY = topY + stepY * 4.35f;
        GUI.Label(new Rect(cardX, weaponsY - 22f, cardW, 18f), "ОРУЖИЕ В РУКАХ", subHeaderStyle);
        DrawEquipCell(PlayerInventory.EquipSlotType.RightHand, new Rect(centerX, weaponsY, CellSize, CellSize), e, mousePos);
        DrawEquipCell(PlayerInventory.EquipSlotType.LeftHand, new Rect(centerX + CellSize + 12f, weaponsY, CellSize, CellSize), e, mousePos);
    }

    private void DrawStatRow(float cardX, float cardW, ref float y, string label, string value)
    {
        GUI.Label(new Rect(cardX + 12f, y, cardW - 24f, 18f), label, statLabelStyle);
        GUI.Label(new Rect(cardX + 12f, y, cardW - 24f, 18f), value, statValueStyle);
        y += 22f;
    }

    private void DrawBagPanel(Rect win, Event e, Vector2 mousePos)
    {
        GUI.Box(win, GUIContent.none, panelStyle);
        DrawPanelHeader(win, "РЮКЗАК  [E]", "STORAGE // 16 SLOTS");

        float gridW = BagColumns * CellSize + (BagColumns - 1) * CellGap;
        float startX = win.x + (win.width - gridW) * 0.5f;
        float startY = win.y + 66f;

        for (int i = 0; i < PlayerInventory.SlotCount; i++)
        {
            int r = i / BagColumns;
            int c = i % BagColumns;
            Rect cellRect = new Rect(startX + c * (CellSize + CellGap), startY + r * (CellSize + CellGap), CellSize, CellSize);
            DrawBagCell(i, cellRect, e, mousePos);
        }

        float footerY = win.y + win.height - 52f;
        GUI.DrawTexture(new Rect(win.x + 18f, footerY - 6f, win.width - 36f, 1f), dividerTex);
        GUI.Label(new Rect(win.x + 18f, footerY, win.width - 36f, 40f),
            "ЛКМ — перетянуть  •  ПКМ — надеть/исп.\nПеретащить за окно — выбросить", hintStyle);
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
        bool hasItem = data != null && !isBeingDragged;

        GUIStyle style = blocked2H
            ? cellBlockedStyle
            : (highlightValid ? cellValidStyle : (isHovered ? cellHoverStyle : (hasItem ? cellStyle : cellEmptyStyle)));

        string contentText = blocked2H
            ? "2Р"
            : (!hasItem ? GetShortSlotTag(slotType) : data.itemName);

        GUI.Box(rect, contentText, style);

        if (hasItem && e.type == EventType.Repaint)
        {
            DrawItemColorAccent(rect, data.iconColor);
        }

        if (isHovered)
        {
            if (hasItem && !isDragging) hoveredData = data;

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
        bool hasItem = data != null && !isBeingDragged;

        GUIStyle style = isHovered ? cellHoverStyle : (hasItem ? cellStyle : cellEmptyStyle);
        string label = hasItem ? data.itemName : "";
        GUI.Box(rect, label, style);

        if (hasItem && e.type == EventType.Repaint)
        {
            DrawItemColorAccent(rect, data.iconColor);
            if (slot.Count > 1)
            {
                GUI.Label(new Rect(rect.x, rect.y + rect.height - 18f, rect.width - 6f, 16f), $"x{slot.Count}", badgeStyle);
            }
        }

        if (isHovered)
        {
            if (hasItem && !isDragging) hoveredData = data;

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
        GUI.DrawTexture(new Rect(cellRect.x + 6f, cellRect.y + 4f, cellRect.width - 12f, 2.5f), Texture2D.whiteTexture);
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

        string accentHex = ColorUtility.ToHtmlStringRGB(accentColor);
        string stats = "";
        if (hoveredData is EquipmentItemData eq)
        {
            if (eq.damage > 0f) stats += $"\n<color=#{accentHex}>• Урон: +{eq.damage:0}</color>";
            if (eq.defense > 0f) stats += $"\n<color=#7CC4FA>• Защита: +{eq.defense:0}</color>";
            if (eq.bonusHealth > 0f) stats += $"\n<color=#5CE092>• Здоровье: +{eq.bonusHealth:0}</color>";
            if (eq.bonusStamina > 0f) stats += $"\n<color=#F2D16B>• Выносливость: +{eq.bonusStamina:0}</color>";
            if (eq.isTwoHanded) stats += "\n<color=#A0AAB8>[Двуручное оружие]</color>";
        }

        string text = $"<b>{hoveredData.itemName}</b>{stats}\n<color=#9AA4B4>{hoveredData.description}</color>";
        GUIContent content = new GUIContent(text);
        Vector2 size = tooltipStyle.CalcSize(content);
        float w = Mathf.Min(270f, Mathf.Max(170f, size.x + 20f));
        float h = tooltipStyle.CalcHeight(content, w) + 16f;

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

        Color accentDark = Color.Lerp(accentColor, Color.black, 0.28f);

        panelTex = ArrtifactUITheme.MakeGradientRoundedTex(64, 64, 12, ArrtifactUITheme.BgTop, ArrtifactUITheme.BgBottom, ArrtifactUITheme.PanelBorder, 1.5f);
        cardTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, new Color(0.13f, 0.16f, 0.21f, 0.85f), new Color(0.09f, 0.11f, 0.15f, 0.90f), new Color(0.22f, 0.26f, 0.34f, 0.70f), 1.0f);

        cellEmptyTex = ArrtifactUITheme.MakeGradientRoundedTex(58, 58, 8, new Color(0.11f, 0.13f, 0.17f, 0.90f), new Color(0.08f, 0.10f, 0.13f, 0.92f), new Color(0.20f, 0.24f, 0.31f, 0.75f), 1.1f);
        cellTex = ArrtifactUITheme.MakeGradientRoundedTex(58, 58, 8, ArrtifactUITheme.SurfaceTop, ArrtifactUITheme.SurfaceBottom, ArrtifactUITheme.SurfaceBorder, 1.25f);
        cellHoverTex = ArrtifactUITheme.MakeGradientRoundedTex(58, 58, 8, ArrtifactUITheme.HoverTop, ArrtifactUITheme.HoverBottom, accentColor, 1.5f);
        cellValidTex = ArrtifactUITheme.MakeGradientRoundedTex(58, 58, 8, new Color(0.14f, 0.30f, 0.22f, 0.98f), new Color(0.09f, 0.20f, 0.15f, 0.98f), new Color(0.32f, 0.84f, 0.54f, 1f), 1.5f);
        cellBlockedTex = ArrtifactUITheme.MakeGradientRoundedTex(58, 58, 8, new Color(0.22f, 0.12f, 0.14f, 0.85f), new Color(0.14f, 0.08f, 0.09f, 0.85f), new Color(0.50f, 0.22f, 0.25f, 0.85f), 1.1f);
        tooltipTex = ArrtifactUITheme.MakeGradientRoundedTex(48, 48, 8, new Color(0.08f, 0.10f, 0.13f, 0.98f), new Color(0.04f, 0.05f, 0.07f, 0.99f), accentColor, 1.2f);

        accentBarTex = ArrtifactUITheme.MakeGradientRoundedTex(8, 32, 2, accentColor, accentDark, accentColor, 0f);
        dividerTex = ArrtifactUITheme.MakeSolidTex(new Color(0.26f, 0.30f, 0.38f, 0.55f));

        RectOffset slice12 = new(12, 12, 12, 12);
        RectOffset slice8 = new(8, 8, 8, 8);

        panelStyle = new GUIStyle(GUI.skin.box) { font = customFont, normal = { background = panelTex }, border = slice12 };
        cardStyle = new GUIStyle(GUI.skin.box) { font = customFont, normal = { background = cardTex }, border = slice8 };

        titleStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = ArrtifactUITheme.TextPrimary } };
        subtitleStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 9, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, normal = { textColor = accentColor } };
        subHeaderStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = ArrtifactUITheme.TextSecondary } };

        cellEmptyStyle = new GUIStyle(GUI.skin.box) { font = customFont, fontSize = 10, alignment = TextAnchor.MiddleCenter, wordWrap = true, padding = new RectOffset(4, 4, 4, 4), border = slice8, normal = { background = cellEmptyTex, textColor = ArrtifactUITheme.TextMuted } };
        cellStyle = new GUIStyle(cellEmptyStyle) { fontStyle = FontStyle.Bold, normal = { background = cellTex, textColor = ArrtifactUITheme.TextPrimary } };
        cellHoverStyle = new GUIStyle(cellStyle) { normal = { background = cellHoverTex, textColor = Color.white } };
        cellValidStyle = new GUIStyle(cellStyle) { normal = { background = cellValidTex, textColor = Color.white } };
        cellBlockedStyle = new GUIStyle(cellEmptyStyle) { normal = { background = cellBlockedTex, textColor = ArrtifactUITheme.TextDanger } };

        badgeStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 10, fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight, normal = { textColor = accentColor } };
        tooltipStyle = new GUIStyle(GUI.skin.box) { font = customFont, fontSize = 11, richText = true, wordWrap = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(10, 10, 8, 8), border = slice8, normal = { background = tooltipTex, textColor = ArrtifactUITheme.TextPrimary } };

        statLabelStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 11, alignment = TextAnchor.MiddleLeft, normal = { textColor = ArrtifactUITheme.TextSecondary } };
        statValueStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight, normal = { textColor = ArrtifactUITheme.TextPrimary } };
        hintStyle = new GUIStyle(GUI.skin.label) { font = customFont, fontSize = 10, alignment = TextAnchor.MiddleCenter, normal = { textColor = ArrtifactUITheme.TextMuted } };
    }
}
