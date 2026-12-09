using Unity.Netcode;
using UnityEngine;

[RequireComponent(typeof(PlayerController))]
public class PlayerHUD : NetworkBehaviour
{
    [SerializeField] private float worldBarHeightOffset = 2.05f;

    private PlayerController player;
    private Camera cachedMainCam;

    private static Texture2D barBgTex, hpHighTex, hpLowTex, staminaTex, staminaExhaustedTex;
    private static GUIStyle barTextStyle;

    private void Awake()
    {
        player = GetComponent<PlayerController>();
    }

    private void OnGUI()
    {
        if (!IsSpawned || player == null) return;
        EnsureBarStyles();

        float maxHp = player.MaxHealth;
        float hpRatio = maxHp > 0f ? Mathf.Clamp01(player.CurrentHealth.Value / maxHp) : 0f;

        if (IsOwner)
        {
            float width = 260f;
            float hpHeight = 22f;
            float stHeight = 14f;
            float x = (Screen.width - width) * 0.5f;
            float hpY = Screen.height - 62f;
            float stY = hpY + hpHeight + 4f;

            DrawBar(new Rect(x, hpY, width, hpHeight), hpRatio, hpRatio > 0.3f ? hpHighTex : hpLowTex);
            GUI.Label(new Rect(x, hpY, width, hpHeight), $"{Mathf.CeilToInt(player.CurrentHealth.Value)} / {Mathf.CeilToInt(maxHp)} HP", barTextStyle);

            float maxStam = player.MaxStamina;
            float stRatio = maxStam > 0f ? Mathf.Clamp01(player.CurrentStamina / maxStam) : 0f;
            DrawBar(new Rect(x, stY, width, stHeight), stRatio, player.IsSprintExhausted ? staminaExhaustedTex : staminaTex);
        }
        else
        {
            if (cachedMainCam == null) cachedMainCam = Camera.main;
            if (cachedMainCam == null) return;

            Vector3 screenPos = cachedMainCam.WorldToScreenPoint(transform.position + Vector3.up * worldBarHeightOffset);
            if (screenPos.z <= 0f) return;

            float width = 76f, height = 9f;
            DrawBar(new Rect(screenPos.x - width * 0.5f, (Screen.height - screenPos.y) - height * 0.5f, width, height), hpRatio, hpRatio > 0.3f ? hpHighTex : hpLowTex);
        }
    }

    private static void DrawBar(Rect rect, float ratio, Texture2D fillTex)
    {
        GUI.DrawTexture(rect, barBgTex);
        if (ratio > 0f)
        {
            GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 2f, (rect.width - 4f) * ratio, rect.height - 4f), fillTex);
        }
    }

    private static void EnsureBarStyles()
    {
        if (barBgTex != null) return;
        barBgTex = MakeTex(new Color(0.08f, 0.09f, 0.11f, 0.85f));
        hpHighTex = MakeTex(new Color(0.22f, 0.78f, 0.38f, 1f));
        hpLowTex = MakeTex(new Color(0.9f, 0.25f, 0.25f, 1f));
        staminaTex = MakeTex(new Color(0.22f, 0.65f, 0.95f, 1f));
        staminaExhaustedTex = MakeTex(new Color(0.85f, 0.55f, 0.15f, 1f));
        barTextStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
    }

    private static Texture2D MakeTex(Color c)
    {
        Texture2D t = new Texture2D(1, 1);
        t.SetPixel(0, 0, c);
        t.Apply();
        return t;
    }
}
