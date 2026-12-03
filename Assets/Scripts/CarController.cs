using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    [Header("Ajustes de conducción")]
    public float velocidad = 10f;
    public float velocidadGiro = 70f;

    [Header("Centro de giro")]
    public Vector3 centroVisualLocal = new Vector3(12.9f, 0f, 0f);

    [Header("Detección del suelo")]
    public float distanciaSuelo = 0.6f;
    public float alturaRaycast = 0.15f;

    private Rigidbody rb;
    private BoxCollider colliderFisico;
    private Player inputActions;

    private Vector2 driveInput;
    private bool estaEnSuelo;
    private RaycastHit hitSuelo;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        inputActions = new Player();

        // Buscar el Box Collider que NO es trigger
        BoxCollider[] colliders = GetComponents<BoxCollider>();

        foreach (BoxCollider col in colliders)
        {
            if (!col.isTrigger)
            {
                colliderFisico = col;
                break;
            }
        }

        // Configuración del Rigidbody
        rb.useGravity = true;
        rb.isKinematic = false;

        rb.constraints =
            RigidbodyConstraints.FreezeRotationX |
            RigidbodyConstraints.FreezeRotationZ;

        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode =
            CollisionDetectionMode.ContinuousDynamic;
    }

    void OnEnable()
    {
        inputActions.Driving.Enable();

        inputActions.Driving.Drive.performed += OnDrive;
        inputActions.Driving.Drive.canceled += OnDrive;
    }

    void OnDisable()
    {
        inputActions.Driving.Drive.performed -= OnDrive;
        inputActions.Driving.Drive.canceled -= OnDrive;

        inputActions.Driving.Disable();

        driveInput = Vector2.zero;
    }

    void OnDestroy()
    {
        inputActions.Dispose();
    }

    void OnDrive(InputAction.CallbackContext context)
    {
        driveInput = context.ReadValue<Vector2>();
    }

    void FixedUpdate()
    {
        if (colliderFisico == null)
            return;

        ComprobarSuelo();
        MoverCoche();
        GirarCoche();
    }

    void ComprobarSuelo()
    {
        Bounds bounds = colliderFisico.bounds;

        // Lanzamos el raycast desde la parte inferior
        // del collider físico del coche.
        Vector3 origen = new Vector3(
            bounds.center.x,
            bounds.min.y + alturaRaycast,
            bounds.center.z
        );

        estaEnSuelo = Physics.Raycast(
            origen,
            Vector3.down,
            out hitSuelo,
            distanciaSuelo,
            Physics.AllLayers,
            QueryTriggerInteraction.Ignore
        );
    }

    void MoverCoche()
    {
        float avance = 0f;

        if (driveInput.y > 0.05f)
            avance = 1f;
        else if (driveInput.y < -0.05f)
            avance = -1f;

        Vector3 adelante;

        if (estaEnSuelo)
        {
            // Adaptamos el movimiento a la inclinación del terreno
            adelante = Vector3.ProjectOnPlane(
                transform.forward,
                hitSuelo.normal
            ).normalized;
        }
        else
        {
            // En el aire mantenemos el movimiento horizontal
            adelante = Vector3.ProjectOnPlane(
                transform.forward,
                Vector3.up
            ).normalized;
        }

        Vector3 velocidadDeseada = adelante * (avance * velocidad);

        if (estaEnSuelo)
        {
            // Sobre el suelo seguimos su superficie
            rb.linearVelocity = velocidadDeseada;
        }
        else
        {
            // En el aire conservamos la gravedad
            rb.linearVelocity = new Vector3(
                velocidadDeseada.x,
                rb.linearVelocity.y,
                velocidadDeseada.z
            );
        }
    }

    void GirarCoche()
    {
        float avance = 0f;
        float giro = 0f;

        if (driveInput.y > 0.05f)
            avance = 1f;
        else if (driveInput.y < -0.05f)
            avance = -1f;

        if (driveInput.x > 0.05f)
            giro = 1f;
        else if (driveInput.x < -0.05f)
            giro = -1f;

        // Solo giramos cuando el coche avanza o retrocede
        if (avance == 0f || giro == 0f)
            return;

        float sentidoGiro = avance < 0f ? -1f : 1f;

        float angulo = giro *
                       velocidadGiro *
                       sentidoGiro *
                       Time.fixedDeltaTime;

        // Centro visual real del coche
        Vector3 pivote = transform.TransformPoint(
            centroVisualLocal
        );

        Quaternion rotacion = Quaternion.AngleAxis(
            angulo,
            Vector3.up
        );

        // Calculamos la posición para conservar el pivote
        Vector3 nuevaPosicion = pivote +
            rotacion * (rb.position - pivote);

        rb.MovePosition(nuevaPosicion);
        rb.MoveRotation(rotacion * rb.rotation);
    }

    void OnDrawGizmosSelected()
    {
        if (colliderFisico == null)
            return;

        Bounds bounds = colliderFisico.bounds;

        Vector3 origen = new Vector3(
            bounds.center.x,
            bounds.min.y + alturaRaycast,
            bounds.center.z
        );

        Gizmos.color = estaEnSuelo ? Color.green : Color.red;

        Gizmos.DrawLine(
            origen,
            origen + Vector3.down * distanciaSuelo
        );
    }
}
