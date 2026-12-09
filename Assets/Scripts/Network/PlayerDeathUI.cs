using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerDeathUI : NetworkBehaviour
{
    private const float RespawnDelay = 10f;

    private PlayerController controller;
    private PlayerInventory inventory;
    private PlayerController hoveredDeadPlayer;

    private GUIStyle titleStyle;
    private GUIStyle timerStyle;
    private GUIStyle promptStyle;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
        inventory = GetComponent<PlayerInventory>();
    }

    private void Update()
    {
        if (!IsOwner || !IsSpawned || controller == null) return;

        // Если мы живы — ищем умершего игрока в прицеле для воскрешения артефактом
        if (!controller.IsDead)
        {
            ScanForDeadAlly();
            if (hoveredDeadPlayer != null && Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
            {
                controller.ReviveTargetPlayerServerRpc(hoveredDeadPlayer.NetworkObjectId);
            }
        }
    }

    private void ScanForDeadAlly()
    {
        hoveredDeadPlayer = null;
        if (!HasTargetReviveArtifact(out float range)) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (Physics.SphereCast(ray, 0.45f, out RaycastHit hit, range))
        {
            PlayerController candidate = hit.collider.GetComponentInParent<PlayerController>();
            if (candidate != null && candidate != controller && candidate.IsDead)
            {
                hoveredDeadPlayer = candidate;
            }
        }
    }

    private bool HasTargetReviveArtifact(out float range)
    {
        range = 4f;
        if (inventory == null) return false;

        PlayerInventory.EquipSlotType[] slots = { PlayerInventory.EquipSlotType.Artifact1, PlayerInventory.EquipSlotType.Artifact2 };
        foreach (var slot in slots)
        {
            string id = inventory.GetEquipSlot(slot).ItemId;
            if (ItemDatabase.Get(id) is ArtifactItemData art && art.reviveBehavior == ArtifactItemData.ReviveBehavior.TargetOtherPlayer)
            {
                range = art.reviveRange;
                return true;
            }
        }
        return false;
    }

    private void OnGUI()
    {
        GUI.depth = 5; // Экран смерти рисуется под меню паузы
        if (!IsOwner || !IsSpawned || controller == null) return;

        InitStyles();

        // Подсказка живого игрока при наведении на труп союзника
        if (!controller.IsDead && hoveredDeadPlayer != null)
        {
            Rect hintRect = new((Screen.width - 320f) * 0.5f, Screen.height * 0.5f + 40f, 320f, 34f);
            GUI.Box(hintRect, "[F] Воскресить союзника (Артефакт)", promptStyle);
            return;
        }

        if (!controller.IsDead) return;

        // Затемнение экрана смерти
        GUI.color = new Color(0.08f, 0.01f, 0.01f, 0.72f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = Color.white;

        float centerX = Screen.width * 0.5f;
        float centerY = Screen.height * 0.5f;

        GUI.Label(new Rect(centerX - 250f, centerY - 110f, 500f, 50f), "ВЫ ПОГИБЛИ", titleStyle);

        double elapsed = NetworkManager.Singleton != null
            ? NetworkManager.Singleton.ServerTime.Time - controller.DeathTimestamp.Value
            : 0.0;
        float remaining = Mathf.Max(0f, RespawnDelay - (float)elapsed);

        string subText = remaining > 0f
            ? $"Возрождение доступно через: {remaining:0.0} сек.\n(Союзник может воскресить вас артефактом)"
            : "Вы можете вернуться в бой";

        GUI.Label(new Rect(centerX - 260f, centerY - 50f, 520f, 55f), subText, timerStyle);

        GUI.enabled = remaining <= 0f;
        if (GUI.Button(new Rect(centerX - 110f, centerY + 25f, 220f, 44f), "Возродиться"))
        {
            controller.RequestManualRespawnServerRpc();
        }
        GUI.enabled = true;
    }

    private void InitStyles()
    {
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 36,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.95f, 0.25f, 0.25f) }
            };
        }

        if (timerStyle == null)
        {
            timerStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = Color.white }
            };
        }

        if (promptStyle == null)
        {
            promptStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.4f, 1f, 0.65f) }
            };
        }
    }
}
