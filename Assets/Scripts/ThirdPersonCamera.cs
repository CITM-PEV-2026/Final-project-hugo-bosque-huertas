
using UnityEngine;
using UnityEngine.InputSystem;

public class ThirdPersonCamera : MonoBehaviour
{
    public Transform target;
    public InputActionReference look;

    public float distance = 6f;
    public float sensitivity = 0.1f;

    public float minY = -30f;
    public float maxY = 70f;

    private float rotationX = 0f;
    private float rotationY = 15f;

    private void OnEnable()
    {
        look.action.Enable();
    }

    private void OnDisable()
    {
        look.action.Disable();
    }

    private void Start()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void LateUpdate()
    {
        if (PortadaInicial.BlocksGameplay)
            return;

        if (target == null || look == null)
            return;

        Vector2 mouse = look.action.ReadValue<Vector2>();

        rotationX += mouse.x * sensitivity;
        rotationY -= mouse.y * sensitivity;

        rotationY = Mathf.Clamp(rotationY, minY, maxY);

        Quaternion rotation = Quaternion.Euler(
            rotationY,
            rotationX,
            0f
        );

        Vector3 position = target.position -
            (rotation * Vector3.forward * distance);

        transform.position = position;
        transform.rotation = rotation;
    }
}
