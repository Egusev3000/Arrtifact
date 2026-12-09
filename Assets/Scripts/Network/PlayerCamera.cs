using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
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

    [Header("Режим от первого лица (Привязка к кости головы)")]
    [SerializeField] private Vector3 headEyeOffset = new Vector3(0f, 0.10f, 0.16f);
    [Range(0f, 1f)]
    [SerializeField] private float headRotationInfluence = 0.35f;
    [SerializeField] private float fpMinPitch = -85f;
    [SerializeField] private float fpMaxPitch = 85f;

    [Header("Управление")]
    [SerializeField] private float zoomSensitivity = 0.01f;

    [Header("Сглаживание и коллизии")]
    [SerializeField] private float followSmoothness = 12f;
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float cameraRadius = 0.25f;

    private PlayerController target;
    private Renderer[] targetRenderers;
    private Transform targetHeadBone;
    private float yaw;
    private float pitch;
    private bool cursorLocked;
    private bool isFirstPerson = true;

    private static readonly Vector3 OverviewPosition = new Vector3(0f, 14f, -14f);
    private static readonly Quaternion OverviewRotation = Quaternion.Euler(25f, 0f, 0f);

    public bool IsFirstPerson => isFirstPerson;
    public static bool IsPointerOverIMGUI { get; set; }
    public static bool IsInventoryOpen { get; set; }

    private void Awake()
    {
        pitch = isFirstPerson ? 0f : defaultPitch;
        yaw = 0f;

        Camera cam = GetComponent<Camera>();
        if (cam != null)
        {
            cam.nearClipPlane = 0.02f;
        }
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
                targetHeadBone = null;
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
                targetHeadBone = FindHeadBone(target.transform);
                SetTargetVisualsVisible(!isFirstPerson);
                SetCursorLocked(true);
            }
        }

        if (target == null)
        {
            ShowOverview();
            return;
        }

        if (targetHeadBone == null)
        {
            targetHeadBone = FindHeadBone(target.transform);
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
            if (targetHeadBone != null)
            {
                transform.position = targetHeadBone.TransformPoint(headEyeOffset);

                Quaternion headDeltaFromBody = Quaternion.Inverse(target.transform.rotation) * targetHeadBone.rotation;
                Quaternion dampedHeadTilt = Quaternion.Slerp(Quaternion.identity, headDeltaFromBody, headRotationInfluence);

                transform.rotation = dampedHeadTilt * rotation;
            }
            else
            {
                transform.position = target.transform.position + Vector3.up * 1.56f;
                transform.rotation = rotation;
            }
            return;
        }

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
        if (targetHeadBone != null)
        {
            targetHeadBone.localScale = Vector3.one;
        }

        if (targetRenderers == null) return;
        foreach (Renderer r in targetRenderers)
        {
            if (r != null) r.enabled = true;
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

    private static Transform FindHeadBone(Transform root)
    {
        Animator anim = root.GetComponentInChildren<Animator>();
        if (anim != null && anim.isHuman)
        {
            Transform head = anim.GetBoneTransform(HumanBodyBones.Head);
            if (head != null) return head;
        }

        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.ToLowerInvariant().Contains("head"))
            {
                return child;
            }
        }
        return null;
    }
}
