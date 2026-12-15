using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody))]
public class CarController : MonoBehaviour
{
    [Header("Ajustes de conducción")]
    [Min(0.1f)] public float velocidad = 10f;
    [Min(0.1f)] public float velocidadGiro = 90f;
    [SerializeField, Range(1f, 2f)] private float multiplicadorTurbo = 1.5f;

    private const float MargenSuelo = 0.24f;
    private const float AceleracionMaxima = 19f;
    private const float RespuestaVelocidad = 5f;
    private const float RespuestaGiro = 10f;
    private const float FuerzaEstabilizadora = 22f;
    private const float AmortiguacionInclinacion = 7f;

    private readonly RaycastHit[] impactos = new RaycastHit[16];
    private Rigidbody rb;
    private SphereCollider[] ruedas;
    private Player inputActions;
    private Vector2 driveInput;

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
        ruedas = GetComponents<SphereCollider>();
        inputActions = new Player();

        // Bajo el centro de masa hasta el eje de las ruedas para que el coche sea más estable.
        if (ruedas.Length > 0)
        {
            Vector3 centroRuedas = Vector3.zero;
            foreach (SphereCollider rueda in ruedas)
                centroRuedas += rueda.center;
            centroRuedas /= ruedas.Length;

            // Rigidbody mide este desplazamiento sin la escala que sí tiene el modelo.
            Vector3 centroMundo = transform.TransformPoint(centroRuedas);
            rb.centerOfMass = Quaternion.Inverse(rb.rotation) * (centroMundo - rb.position);
        }
    }

    private void OnEnable()
    {
        inputActions.Driving.Drive.performed += OnDrive;
        inputActions.Driving.Drive.canceled += OnDrive;
        inputActions.Driving.Enable();
    }

    private void OnDisable()
    {
        inputActions.Driving.Drive.performed -= OnDrive;
        inputActions.Driving.Drive.canceled -= OnDrive;
        inputActions.Driving.Disable();
        driveInput = Vector2.zero;

        // Al bajar corto el avance y el giro, pero el coche conserva su gravedad.
        rb.linearVelocity = Vector3.Project(rb.linearVelocity, Vector3.up);
        rb.angularVelocity = Vector3.zero;
    }

    private void OnDestroy()
    {
        inputActions.Dispose();
    }

    private void OnDrive(InputAction.CallbackContext context)
    {
        driveInput = context.ReadValue<Vector2>();
    }

    private void FixedUpdate()
    {
        if (!BuscarNormalDelSuelo(out Vector3 normal))
            return;

        float avance = Mathf.Abs(driveInput.y) > 0.05f ? Mathf.Sign(driveInput.y) : 0f;
        Vector3 adelante = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
        Vector3 velocidadEnSuelo = Vector3.ProjectOnPlane(rb.linearVelocity, normal);

        // Solo uso el turbo al avanzar con Shift. Al soltarlo vuelvo poco a poco a la velocidad normal.
        bool turbo = avance > 0f && inputActions.Driving.Boost.IsPressed();
        float factor = turbo ? multiplicadorTurbo : 1f;
        Vector3 velocidadDeseada = adelante * (avance * velocidad * factor);

        // Acelero sobre el plano de la carretera y dejo que las ruedas y la gravedad hagan el resto.
        Vector3 aceleracion = (velocidadDeseada - velocidadEnSuelo) * RespuestaVelocidad;
        rb.AddForce(Vector3.ClampMagnitude(aceleracion, AceleracionMaxima * factor), ForceMode.Acceleration);

        // Giro con el Rigidbody. También corrijo la inclinación poco a poco siguiendo la pendiente.
        float giroDeseado = avance * driveInput.x * velocidadGiro * Mathf.Deg2Rad;
        Vector3 giroActual = rb.angularVelocity;
        Vector3 inclinacion = Vector3.Cross(transform.up, normal);
        Vector3 amortiguacion = Vector3.ProjectOnPlane(giroActual, normal) * AmortiguacionInclinacion;
        Vector3 giro = normal * ((giroDeseado - Vector3.Dot(giroActual, normal)) * RespuestaGiro);
        rb.AddTorque(inclinacion * FuerzaEstabilizadora - amortiguacion + giro, ForceMode.Acceleration);
    }

    private bool BuscarNormalDelSuelo(out Vector3 normal)
    {
        // Busco suelo bajo cada rueda e ignoro los impactos contra el propio coche.
        normal = Vector3.zero;
        float escala = Mathf.Abs(transform.lossyScale.y);
        foreach (SphereCollider rueda in ruedas)
        {
            Vector3 origen = transform.TransformPoint(rueda.center);
            float distancia = rueda.radius * escala + MargenSuelo;
            int cantidad = Physics.RaycastNonAlloc(origen, Vector3.down, impactos, distancia,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);

            RaycastHit masCercano = default;
            float menorDistancia = float.PositiveInfinity;
            for (int i = 0; i < cantidad; i++)
            {
                RaycastHit impacto = impactos[i];
                if (impacto.rigidbody == rb || impacto.distance >= menorDistancia)
                    continue;

                masCercano = impacto;
                menorDistancia = impacto.distance;
            }

            if (masCercano.collider != null && masCercano.normal.y >= 0.55f)
                normal += masCercano.normal;
        }

        normal.Normalize();
        return normal != Vector3.zero;
    }
}
