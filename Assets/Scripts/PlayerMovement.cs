
using UnityEngine;
using UnityEngine.InputSystem;

public class PlayerMovement : MonoBehaviour
{
    private CharacterController controller;
    private Vector2 movimiento;

    public float velocidad = 5f;
    public float gravedad = -9.81f;
    public Transform camara;

    private float velocidadVertical;
    private Player inputActions;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        inputActions = new Player();
    }

    void OnEnable()
    {
        inputActions.Movement.Enable();

        inputActions.Movement.Move.performed += OnMove;
        inputActions.Movement.Move.canceled += OnMove;
    }

    void OnDisable()
    {
        inputActions.Movement.Move.performed -= OnMove;
        inputActions.Movement.Move.canceled -= OnMove;

        inputActions.Movement.Disable();
    }

    void OnMove(InputAction.CallbackContext context)
    {
        movimiento = context.ReadValue<Vector2>();
    }

    void Update()
    {
        Vector3 adelante = camara.forward;
        Vector3 derecha = camara.right;

        adelante.y = 0f;
        derecha.y = 0f;

        adelante.Normalize();
        derecha.Normalize();

        Vector3 direccion = adelante * movimiento.y + derecha * movimiento.x;

        controller.Move(direccion.normalized * velocidad * Time.deltaTime);


        if (controller.isGrounded && velocidadVertical < 0)
        {
            velocidadVertical = -2f;
        }

        velocidadVertical += gravedad * Time.deltaTime;

        controller.Move(Vector3.up * velocidadVertical * Time.deltaTime);
    }
}
