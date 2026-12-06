using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Камера игрока с переключением между третьим и первым лицом по клавише F5.
/// </summary>
public class PlayerCamera : MonoBehaviour
{
    [Header("Режим от третьего лица (Орбита)")]
    [SerializeField] private float distance = 10f;
    [SerializeField] private float minDistance = 4f;
    [SerializeField] private float maxDistance = 18f;
    [SerializeField] private float minPitch = 8f;
    [SerializeField] private float maxPitch = 75f;
    [SerializeField] private float defaultPitch = 32f;
    [SerializeField] private Vector3 thirdPersonOffset = new Vector3(0f, 1.1f, 0f);

    [Header("Режим от первого лица")]
    [SerializeField] private Vector3 firstPersonEyeOffset = new Vector3(0f, 1.65f, 0.1f);
    [SerializeField] private float fpMinPitch = -85f;
    [SerializeField] private float fpMaxPitch = 85f;

    [Header("Управление")]
    [SerializeField] private float mouseSensitivity = 0.15f;
    [SerializeField] private float zoomSensitivity = 0.01f;

    [Header("Сглаживание и коллизии")]
    [SerializeField] private float followSmoothness = 12f;
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float cameraRadius = 0.25f;

    private PlayerController target;
    private Renderer[] targetRenderers;
    private float yaw;
    private float pitch;
    private bool cursorLocked;
    private bool isFirstPerson = true;

    private static readonly Vector3 OverviewPosition = new Vector3(0f, 14f, -14f);
    private static readonly Quaternion OverviewRotation = Quaternion.Euler(45f, 0f, 0f);

    public bool IsFirstPerson => isFirstPerson;
    public static bool IsPointerOverIMGUI { get; set; }

    public static bool IsInventoryOpen { get; set; }



    private void Awake()
    {
        pitch = isFirstPerson ? 0f : defaultPitch;
        yaw = 0f;
    }


    private void Start()
    {
        SetCursorLocked(false);
        GameSettings.ApplyCameraSettings();
    }


    private void OnDisable()
    {
        SetCursorLocked(false);
        SetTargetVisualsVisible(true);
    }

    public void OnInventoryClosed()
    {
        IsInventoryOpen = false;
        SetCursorLocked(true);
    }


    private void LateUpdate()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        bool inSession = networkManager != null && networkManager.IsListening;

        if (!inSession)
        {
            if (target != null)
            {
                SetTargetVisualsVisible(true);
                target = null;
                targetRenderers = null;
            }
            if (cursorLocked) SetCursorLocked(false);
            ShowOverview();
            return;
        }

        if (target == null)
        {
            target = FindLocalPlayer();
            if (target != null)
            {
                targetRenderers = target.GetComponentsInChildren<Renderer>(true);
                SetTargetVisualsVisible(!isFirstPerson);
                SetCursorLocked(true);
            }
        }

        if (target == null)
        {
            ShowOverview();
            return;
        }

        HandleShortcuts();

        if (cursorLocked && !IsInventoryOpen)
        {
            if (Application.isFocused && Cursor.lockState != CursorLockMode.Locked)
            {
                Cursor.lockState = CursorLockMode.Locked;
            }
            if (Cursor.visible)
            {
                Cursor.visible = false;
            }

            HandleLook();
        }


        if (cursorLocked && !IsInventoryOpen)
        {
            HandleLook();
        }


        FollowTarget();
    }

    private void HandleShortcuts()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                if (IsInventoryOpen)
                {
                    if (target != null && target.TryGetComponent(out PlayerInventory inv))
                    {
                        inv.SetOpen(false);
                    }
                    else
                    {
                        OnInventoryClosed();
                    }
                    return;
                }

                SetCursorLocked(!cursorLocked);
            }



            if (keyboard.f5Key.wasPressedThisFrame && !IsInventoryOpen)
            {
                ToggleViewMode();
            }
        }

        Mouse mouse = Mouse.current;
        if (!cursorLocked && !IsInventoryOpen && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if ((EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) || IsPointerOverIMGUI)
            {
                return;
            }

            SetCursorLocked(true);
        }
    }



    private void ToggleViewMode()
    {
        isFirstPerson = !isFirstPerson;

        // Ограничиваем текущий угол наклона под рамки нового режима
        if (isFirstPerson)
        {
            pitch = Mathf.Clamp(pitch, fpMinPitch, fpMaxPitch);
            SetTargetVisualsVisible(false);
        }
        else
        {
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            SetTargetVisualsVisible(true);
        }
    }

    private void HandleLook()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        Vector2 delta = mouse.delta.ReadValue();
        float sens = GameSettings.MouseSensitivity;
        yaw += delta.x * sens;
        pitch -= delta.y * sens;

        if (isFirstPerson)
        {
            pitch = Mathf.Clamp(pitch, fpMinPitch, fpMaxPitch);
        }
        else
        {
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);

            float scroll = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance = Mathf.Clamp(distance - scroll * zoomSensitivity, minDistance, maxDistance);
            }
        }
    }

    private void FollowTarget()
    {
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);

        if (isFirstPerson)
        {
            // В режиме от первого лица жёстко привязываем к точке глаз без инерционного отставания
            Vector3 eyePosition = target.transform.position + target.transform.TransformDirection(firstPersonEyeOffset);
            transform.position = eyePosition;
            transform.rotation = rotation;
            return;
        }

        // Режим от третьего лица (орбита)
        Vector3 focus = target.transform.position + thirdPersonOffset;
        Vector3 direction = -(rotation * Vector3.forward);

        float actualDistance = distance;
        if (Physics.SphereCast(focus, cameraRadius, direction, out RaycastHit hit, distance, collisionMask, QueryTriggerInteraction.Ignore))
        {
            actualDistance = Mathf.Max(hit.distance - 0.1f, 0.5f);
        }

        Vector3 desiredPosition = focus + direction * actualDistance;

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

    private void SetTargetVisualsVisible(bool visible)
    {
        if (targetRenderers == null) return;

        foreach (Renderer r in targetRenderers)
        {
            if (r != null)
            {
                r.enabled = visible;
            }
        }
    }

    private PlayerController FindLocalPlayer()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != null && nm.LocalClient != null && nm.LocalClient.PlayerObject != null)
        {
            return nm.LocalClient.PlayerObject.GetComponent<PlayerController>();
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
