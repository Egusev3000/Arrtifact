using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Управление кубом игрока: WASD (относительно камеры), ограничение координат арены.
/// Движение выполняет только владелец NetworkObject (IsOwner), а NetworkTransform
/// с AuthorityMode = Owner реплицирует позицию и поворот всем остальным.
/// </summary>
[RequireComponent(typeof(NetworkObject))]
public class PlayerController : NetworkBehaviour
{
    [SerializeField] private float moveSpeed = 6f;
    [SerializeField] private float rotationSpeed = 14f;
    [SerializeField] private float bounds = 9.5f; // половина размера арены (20x20 при scale = 2)
    [SerializeField] private float spawnRadius = 4.5f;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsOwner)
        {
            // NetworkTransform имеет Owner-авторитет, поэтому стартовую позицию
            // задаёт сам владелец — так игроки не спавнятся в одной точке.
            int slot = (int)(OwnerClientId % 8);
            float angle = slot * Mathf.PI * 2f / 8f;
            transform.position = new Vector3(
                Mathf.Cos(angle) * spawnRadius,
                0.5f,
                Mathf.Sin(angle) * spawnRadius);
        }

        Debug.Log(
            $"[Arrtifact] Игрок создан: clientId={OwnerClientId}, IsOwner={IsOwner}, " +
            $"позиция={transform.position}");
    }

    private void Update()
    {
        // Управляем только локальным игроком-владельцем
        if (!IsOwner || !IsSpawned) return;

        Vector2 input = ReadMoveInput();
        if (input.sqrMagnitude < 0.0001f) return;

        // Движение относительно направления камеры: W всегда "от камеры".
        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;

        Camera mainCamera = Camera.main;
        if (mainCamera != null)
        {
            forward = Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up);
            right = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up);

            if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;
            if (right.sqrMagnitude < 0.0001f) right = Vector3.right;

            forward.Normalize();
            right.Normalize();
        }

        Vector3 direction = (forward * input.y + right * input.x).normalized;

        Vector3 newPosition = transform.position + direction * (moveSpeed * Time.deltaTime);
        newPosition.y = transform.position.y;
        newPosition.x = Mathf.Clamp(newPosition.x, -bounds, bounds);
        newPosition.z = Mathf.Clamp(newPosition.z, -bounds, bounds);
        transform.position = newPosition;

        // Плавно поворачиваем куб по направлению движения.
        Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, rotationSpeed * Time.deltaTime);
    }

    private static Vector2 ReadMoveInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return Vector2.zero;

        float x = 0f;
        float y = 0f;

        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) x -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) x += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) y -= 1f;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) y += 1f;

        return new Vector2(x, y);
    }
}
