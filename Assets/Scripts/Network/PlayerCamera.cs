using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Орбитальная камера от третьего лица. Следует за локальным игроком и
/// вращается мышью. Esc освобождает курсор (чтобы нажать кнопки UI),
/// клик левой кнопкой мыши возвращает управление камерой.
/// </summary>
public class PlayerCamera : MonoBehaviour
{
    [Header("Орбита")]
    [SerializeField] private float distance = 10f;
    [SerializeField] private float minDistance = 4f;
    [SerializeField] private float maxDistance = 18f;
    [SerializeField] private float minPitch = 8f;
    [SerializeField] private float maxPitch = 75f;
    [SerializeField] private float defaultPitch = 32f;

    [Header("Управление")]
    [SerializeField] private float mouseSensitivity = 0.15f;
    [SerializeField] private float zoomSensitivity = 0.01f;

    [Header("Сглаживание")]
    [SerializeField] private float followSmoothness = 12f;

    private PlayerController target;
    private float yaw;
    private float pitch;
    private bool cursorLocked;

    private static readonly Vector3 OverviewPosition = new Vector3(0f, 14f, -14f);
    private static readonly Quaternion OverviewRotation = Quaternion.Euler(45f, 0f, 0f);

    private void Awake()
    {
        pitch = defaultPitch;
        yaw = 0f;
    }

    private void Start()
    {
        SetCursorLocked(false);
    }

    private void OnDisable()
    {
        SetCursorLocked(false);
    }

    private void LateUpdate()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        bool inSession = networkManager != null && networkManager.IsListening;

        if (!inSession)
        {
            target = null;
            if (cursorLocked) SetCursorLocked(false);
            ShowOverview();
            return;
        }

        if (target == null)
        {
            target = FindLocalPlayer();
            if (target != null)
            {
                // Игрок появился — забираем курсор для управления камерой.
                SetCursorLocked(true);
            }
        }

        if (target == null)
        {
            ShowOverview();
            return;
        }

        HandleCursorShortcuts();

        if (cursorLocked)
        {
            HandleLook();
        }

        FollowTarget();
    }

    private void HandleCursorShortcuts()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
        }

        Mouse mouse = Mouse.current;
        if (!cursorLocked && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            SetCursorLocked(true);
        }
    }

    private void HandleLook()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 delta = mouse.delta.ReadValue();
        yaw += delta.x * mouseSensitivity;
        pitch -= delta.y * mouseSensitivity;
        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            distance = Mathf.Clamp(distance - scroll * zoomSensitivity, minDistance, maxDistance);
        }
    }

    private void FollowTarget()
    {
        Vector3 focus = target.transform.position + Vector3.up * 1.1f;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 desiredPosition = focus - rotation * Vector3.forward * distance;

        float t = 1f - Mathf.Exp(-followSmoothness * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, desiredPosition, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, rotation, t);
    }

    private void ShowOverview()
    {
        float t = 1f - Mathf.Exp(-followSmoothness * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, OverviewPosition, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, OverviewRotation, t);
    }

    private PlayerController FindLocalPlayer()
    {
        PlayerController[] players = FindObjectsByType<PlayerController>(FindObjectsInactive.Exclude);
        foreach (PlayerController player in players)
        {
            if (player != null && player.IsSpawned && player.IsOwner)
            {
                return player;
            }
        }

        return null;
    }

    private void SetCursorLocked(bool locked)
    {
        cursorLocked = locked;
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}
