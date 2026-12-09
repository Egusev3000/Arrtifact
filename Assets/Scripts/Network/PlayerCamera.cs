using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public class PlayerCamera : MonoBehaviour
{
    [Header("Третье лицо (Орбита)")]
    [SerializeField] private float distance = 4.5f;
    [SerializeField] private float minDistance = 1.8f;
    [SerializeField] private float maxDistance = 10f;
    [SerializeField] private float zoomStep = 0.6f;
    [SerializeField] private float zoomSmoothness = 14f;
    [SerializeField] private float minPitch = -15f;
    [SerializeField] private float maxPitch = 75f;
    [SerializeField] private float defaultPitch = 20f;
    [SerializeField] private Vector3 thirdPersonOffset = new Vector3(0f, 1.35f, 0f);

    [Header("Первое лицо (Голова)")]
    [SerializeField] private Vector3 headEyeOffset = new Vector3(0f, 0.12f, 0.22f);
    [Range(0f, 0.25f)]
    [SerializeField] private float headRotationInfluence = 0.06f;
    [SerializeField] private float fpNearClip = 0.18f;
    [SerializeField] private float tpNearClip = 0.05f;
    [SerializeField] private float fpMinPitch = -85f;
    [SerializeField] private float fpMaxPitch = 85f;

    [Header("Общие настройки")]
    [SerializeField] private float followSmoothness = 15f;
    [SerializeField] private LayerMask collisionMask = ~0;
    [SerializeField] private float cameraRadius = 0.25f;

    private Camera cachedCam;
    private PlayerController target;
    private PlayerInventory targetInventory;
    private Transform targetHeadBone;

    private float targetDistance;
    private float currentDistance;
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
        cachedCam = GetComponent<Camera>();
        pitch = isFirstPerson ? 0f : defaultPitch;
        targetDistance = currentDistance = Mathf.Clamp(distance, minDistance, maxDistance);
    }

    private void Start()
    {
        SetCursorLocked(false);
        GameSettings.ApplyCameraSettings();
    }

    private void OnDisable()
    {
        SetCursorLocked(false);
        ClearTarget();
    }

    public void OnInventoryClosed()
    {
        IsInventoryOpen = false;
        SetCursorLocked(true);
    }

    private bool wasTargetDead;

    private void LateUpdate()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsListening)
        {
            if (target != null) ClearTarget();
            if (cursorLocked) SetCursorLocked(false);
            wasTargetDead = false;
            ShowOverview();
            return;
        }

        if (target == null)
        {
            AcquireLocalPlayer();
            if (target == null)
            {
                ShowOverview();
                return;
            }
        }

        if (target.IsDead)
        {
            wasTargetDead = true;
            if (cursorLocked || Cursor.lockState != CursorLockMode.None || !Cursor.visible)
                SetCursorLocked(false);

            FollowTarget();
            return;
        }

        if (wasTargetDead)
        {
            wasTargetDead = false;
            if (!IsInventoryOpen) SetCursorLocked(true);
        }

        HandleShortcuts();

        if (cursorLocked && !IsInventoryOpen)
        {
            if (Application.isFocused && Cursor.lockState != CursorLockMode.Locked)
                Cursor.lockState = CursorLockMode.Locked;
            if (Cursor.visible)
                Cursor.visible = false;

            HandleLook();
        }

        FollowTarget();
    }


    private void AcquireLocalPlayer()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || nm.LocalClient == null || nm.LocalClient.PlayerObject == null) return;

        target = nm.LocalClient.PlayerObject.GetComponent<PlayerController>();
        if (target == null) return;

        targetHeadBone = FindHeadBone(target.transform);
        targetInventory = target.GetComponent<PlayerInventory>();
        if (targetInventory != null)
        {
            targetInventory.OnInventoryChanged += OnEquipmentUpdated;
        }

        ApplyViewModeState();
        SetCursorLocked(true);
    }

    private void ClearTarget()
    {
        if (targetInventory != null)
        {
            targetInventory.OnInventoryChanged -= OnEquipmentUpdated;
            targetInventory = null;
        }

        SetHeadVisualsVisible(true);
        target = null;
        targetHeadBone = null;
    }

    public void OnEquipmentUpdated()
    {
        if (isFirstPerson) SetHeadVisualsVisible(false);
    }
    private void HandleShortcuts()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (IsInventoryOpen)
                {
                    if (targetInventory != null) targetInventory.SetOpen(false);
                    else OnInventoryClosed();
                    return;
                }
                SetCursorLocked(!cursorLocked);
            }

            if (kb.f5Key.wasPressedThisFrame && !IsInventoryOpen)
            {
                isFirstPerson = !isFirstPerson;
                ApplyViewModeState();
            }
        }

        Mouse mouse = Mouse.current;
        bool isPlayerDead = target != null && target.IsDead;
        if (!cursorLocked && !IsInventoryOpen && !isPlayerDead && mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            if ((EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) || IsPointerOverIMGUI)
                return;

            SetCursorLocked(true);
        }
    }

    private void ApplyViewModeState()
    {
        pitch = isFirstPerson
            ? Mathf.Clamp(pitch, fpMinPitch, fpMaxPitch)
            : Mathf.Clamp(pitch, minPitch, maxPitch);

        SetHeadVisualsVisible(!isFirstPerson);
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
            return;
        }

        pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
        float scroll = mouse.scroll.ReadValue().y;
        if (Mathf.Abs(scroll) > 0.01f)
        {
            targetDistance = Mathf.Clamp(targetDistance - Mathf.Sign(scroll) * zoomStep, minDistance, maxDistance);
        }
    }

    private void FollowTarget()
    {
        Quaternion lookRotation = Quaternion.Euler(pitch, yaw, 0f);

        if (isFirstPerson)
        {
            if (targetHeadBone != null)
            {
                Quaternion flatYaw = Quaternion.Euler(0f, yaw, 0f);
                transform.position = targetHeadBone.position
                    + Vector3.up * headEyeOffset.y
                    + (flatYaw * Vector3.forward) * headEyeOffset.z
                    + (flatYaw * Vector3.right) * headEyeOffset.x;

                Quaternion headDelta = Quaternion.Inverse(target.transform.rotation) * targetHeadBone.rotation;
                float headPitchDelta = Mathf.DeltaAngle(0f, headDelta.eulerAngles.x) * headRotationInfluence;
                transform.rotation = Quaternion.Euler(pitch + headPitchDelta, yaw, 0f);
            }
            else
            {
                transform.position = target.transform.position + Vector3.up * 1.56f;
                transform.rotation = lookRotation;
            }
            return;
        }

        currentDistance = Mathf.Lerp(currentDistance, targetDistance, 1f - Mathf.Exp(-zoomSmoothness * Time.deltaTime));
        Vector3 focus = target.transform.position + thirdPersonOffset;
        Vector3 direction = -(lookRotation * Vector3.forward);

        float actualDistance = currentDistance;
        if (Physics.SphereCast(focus, cameraRadius, direction, out RaycastHit hit, currentDistance, collisionMask, QueryTriggerInteraction.Ignore))
        {
            actualDistance = Mathf.Max(hit.distance - 0.1f, 0.4f);
        }

        float t = 1f - Mathf.Exp(-followSmoothness * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, focus + direction * actualDistance, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, lookRotation, t);
    }

    private void ShowOverview()
    {
        float t = 1f - Mathf.Exp(-followSmoothness * Time.deltaTime);
        transform.position = Vector3.Lerp(transform.position, OverviewPosition, t);
        transform.rotation = Quaternion.Slerp(transform.rotation, OverviewRotation, t);
    }

    private void SetHeadVisualsVisible(bool visible)
    {
        if (cachedCam != null)
        {
            cachedCam.nearClipPlane = visible ? tpNearClip : fpNearClip;
        }

        if (targetHeadBone == null) return;

        targetHeadBone.localScale = Vector3.one;
        foreach (Renderer r in targetHeadBone.GetComponentsInChildren<Renderer>(true))
        {
            if (r == null) continue;
            r.enabled = true;
            r.shadowCastingMode = visible
                ? UnityEngine.Rendering.ShadowCastingMode.On
                : UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        }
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
            if (child.name.ToLowerInvariant().Contains("head")) return child;
        }
        return null;
    }
}
