
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;

public class PlayerMovement : MonoBehaviour
{
    private CharacterController controller;
    private Vector2 movimiento;

    [Header("Movimiento")]
    public float velocidad = 5f;
    public float velocidadCorrer = 9f;
    public float gravedad = -9.81f;
    public float fuerzaSalto = 2f;

    public Transform camara;

    [Header("Coche")]
    public Transform asientoCoche;

    private float velocidadVertical;
    private Player inputActions;
    private Animator animator;

    private bool pulsaCorrer = false;
    private bool cercaDelCoche = false;
    private bool enElCoche = false;

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        animator = GetComponent<Animator>();
        inputActions = new Player();
    }

    void OnEnable()
    {
        inputActions.Movement.Enable();

        inputActions.Movement.Move.performed += OnMove;
        inputActions.Movement.Move.canceled += OnMove;

        inputActions.Movement.Jump.performed += OnJump;

        inputActions.Movement.Sprint.performed += OnSprint;
        inputActions.Movement.Sprint.canceled += OnSprint;

        inputActions.Movement.Interact.performed += OnInteract;

        inputActions.Driving.ExitCar.performed += OnInteract;
    }

    void OnDisable()
    {
        inputActions.Movement.Move.performed -= OnMove;
        inputActions.Movement.Move.canceled -= OnMove;

        inputActions.Movement.Jump.performed -= OnJump;

        inputActions.Movement.Sprint.performed -= OnSprint;
        inputActions.Movement.Sprint.canceled -= OnSprint;

        inputActions.Movement.Interact.performed -= OnInteract;

        inputActions.Driving.ExitCar.performed -= OnInteract;

        inputActions.Movement.Disable();
        inputActions.Driving.Disable();
    }

    void OnMove(InputAction.CallbackContext context)
    {
        movimiento = context.ReadValue<Vector2>();
    }

    void OnJump(InputAction.CallbackContext context)
    {
        if (controller.isGrounded && !enElCoche)
        {
            velocidadVertical = Mathf.Sqrt(fuerzaSalto * -2f * gravedad);
            animator.SetTrigger("jump");
        }
    }

    void OnSprint(InputAction.CallbackContext context)
    {
        pulsaCorrer = context.ReadValueAsButton();
    }

    internal bool CanHelpDeer => !enElCoche && !cercaDelCoche;

    void OnInteract(InputAction.CallbackContext context)
    {
        if (enElCoche)
            SalirDelCoche();
        else if (cercaDelCoche)
            EntrarAlCoche();
        else
            DeerBehaviour.TryHelpClosest(transform);
    }

    void Update()
    {
        if (enElCoche) return;

        // El personaje mira exactamente hacia donde apunta la cámara (siempre de espaldas)
        if (camara != null)
        {
            transform.rotation = Quaternion.Euler(0f, camara.eulerAngles.y, 0f);
        }

        // Dirección de movimiento según la cámara
        Vector3 adelante = camara.forward;
        Vector3 derecha = camara.right;

        adelante.y = 0f;
        derecha.y = 0f;

        adelante.Normalize();
        derecha.Normalize();

        Vector3 direccion = adelante * movimiento.y + derecha * movimiento.x;

        bool estaCorriendo = movimiento.y > 0.1f && pulsaCorrer;
        float velocidadActual = estaCorriendo ? velocidadCorrer : velocidad;

        if (direccion.magnitude > 0.1f)
        {
            controller.Move(direccion.normalized * velocidadActual * Time.deltaTime);
            animator.SetFloat("Speed", velocidadActual);
        }
        else
        {
            animator.SetFloat("Speed", 0f);
        }

        // Gravedad y salto
        if (controller.isGrounded && velocidadVertical < 0)
        {
            velocidadVertical = -2f;
        }

        velocidadVertical += gravedad * Time.deltaTime;
        controller.Move(Vector3.up * velocidadVertical * Time.deltaTime);
    }

    void EntrarAlCoche()
    {
        enElCoche = true;
        controller.enabled = false;
        animator.SetFloat("Speed", 0f);
        animator.SetBool("isDriving", true);
        animator.SetTrigger("enterCar");

        inputActions.Movement.Disable();
        inputActions.Driving.Enable();

        if (asientoCoche != null)
        {
            transform.position = asientoCoche.position;
            transform.rotation = asientoCoche.rotation;
            transform.SetParent(asientoCoche);
        }
    }

    void SalirDelCoche()
    {
        enElCoche = false;
        transform.SetParent(null);
        animator.SetBool("isDriving", false);
        animator.SetTrigger("exitCar");

        inputActions.Driving.Disable();
        inputActions.Movement.Enable();

        controller.enabled = true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Car")) cercaDelCoche = true;
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Car")) cercaDelCoche = false;
    }
}
