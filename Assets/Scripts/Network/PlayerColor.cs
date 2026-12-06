using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Синхронизация цвета игрока через NetworkVariable&lt;Color&gt;.
/// Цвет назначается сервером при спавне и реплицируется всем игрокам.
/// </summary>
public class PlayerColor : NetworkBehaviour
{
    public NetworkVariable<Color> PlayerColorValue = new NetworkVariable<Color>(Color.white);

    private Renderer cachedRenderer;
    private Material cachedMaterial;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public override void OnNetworkSpawn()
    {
        PlayerColorValue.OnValueChanged += OnColorChanged;

        if (IsServer)
        {
            // Детерминированный цвет по OwnerClientId — у игроков гарантированно
            // разные цвета, в отличие от случайного Random.ColorHSV().
            float hue = Mathf.Repeat(OwnerClientId * 0.61803398875f + 0.07f, 1f);
            PlayerColorValue.Value = Color.HSVToRGB(hue, 0.62f, 0.95f);
        }

        // На клиентах начальное значение NetworkVariable приходит без вызова
        // OnValueChanged, поэтому применяем цвет принудительно.
        ApplyColor(PlayerColorValue.Value);
    }

    public override void OnNetworkDespawn()
    {
        PlayerColorValue.OnValueChanged -= OnColorChanged;

        base.OnNetworkDespawn();
    }

    private void OnColorChanged(Color previousValue, Color newValue)
    {
        ApplyColor(newValue);
    }

    private void ApplyColor(Color color)
    {
        if (cachedRenderer == null)
        {
            cachedRenderer = GetComponent<Renderer>();
            if (cachedRenderer == null)
            {
                cachedRenderer = GetComponentInChildren<Renderer>();
            }
        }

        if (cachedRenderer == null) return;

        if (cachedMaterial == null)
        {
            Material baseMaterial = Resources.Load<Material>("WorldMaterial");
            if (baseMaterial != null)
            {
                cachedMaterial = new Material(baseMaterial);
            }
            else
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                cachedMaterial = new Material(shader);
            }

            cachedRenderer.material = cachedMaterial;
        }

        if (cachedMaterial.HasProperty(BaseColorId))
        {
            cachedMaterial.SetColor(BaseColorId, color);
        }
        else
        {
            cachedMaterial.color = color;
        }
    }
}
