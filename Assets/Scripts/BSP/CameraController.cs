using UnityEngine;
using CustomMath;
using UnityEngine.InputSystem;

public class BSPCameraController : MonoBehaviour
{
    [Header("Movement")]
    public InputActionReference movementActionReference;
    public float moveSpeed = 5f;

    [Header("Camera")]
    public float lookSpeed = 2f;

    private float yaw = 0f;

    void Start()
    {
        yaw = transform.eulerAngles.y;
    }

    void Update()
    {
        float moveX = movementActionReference.action.ReadValue<Vector2>().x;
        float moveZ = movementActionReference.action.ReadValue<Vector2>().y;

        Vec3 move = new Vec3(moveX, 0, moveZ) * moveSpeed * Time.deltaTime;

        transform.Translate(move, Space.Self);

        if (Mouse.current.leftButton.isPressed)
        {
            float mouseX = Mouse.current.delta.value.x;
            yaw += mouseX * lookSpeed * Time.deltaTime;

            transform.eulerAngles = new Vec3(transform.eulerAngles.x, yaw, transform.eulerAngles.z);
        }
    }
}