using UnityEngine;

// Este script controla el paseo, las animaciones y la interacción del ciervo.
// Unity añade los componentes necesarios al poner el script en el objeto.
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator), typeof(Rigidbody), typeof(BoxCollider))]
public class DeerBehaviour : MonoBehaviour
{
    // Uso estos estados para saber qué está haciendo el ciervo en cada momento.
    private enum Activity
    {
        Idle,
        Walk,
        Graze,
        Helped
    }

    // Convierto los nombres de los estados del Animator en IDs y los guardo para reutilizarlos.
    private static readonly int IdleAnimation = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkAnimation = Animator.StringToHash("Base Layer.Walk");
    private static readonly int EatAnimation = Animator.StringToHash("Base Layer.Eat");

    // Desde el Inspector puedo asignar los objetos de la escena y ajustar el comportamiento.
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Transform player;
    [SerializeField] private Transform patrolPoint;
    [SerializeField, Min(0.1f)] private float walkSpeed = 1.1f;
    [SerializeField, Min(0.1f)] private float interactionDistance = 3f;
    [SerializeField, Min(0f)] private float helpModifier = 15f;
    [SerializeField, Min(0.1f)] private float idleSeconds = 2f;
    [SerializeField, Min(0.1f)] private float grazeSeconds = 4f;
    [SerializeField] private LayerMask groundLayers = ~0;

    // Reutilizo este array para guardar los impactos cada vez que busco el suelo.
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    // Guardo los componentes que voy a consultar durante el juego.
    private Animator animator;
    private Rigidbody body;
    private BoxCollider bodyCollider;
    private PlayerMovement playerMovement;
    private Camera viewCamera;
    // Aquí guardo la posición inicial, el estado del ciervo y los tiempos de cada acción.
    private Vector3 homePosition;
    private GUIStyle promptStyle;
    private Activity activity;
    private float feetOffset;
    private float activityTime;
    private float feedbackUntil;
    // walkingOut indica si toca ir al punto de patrulla. wasHelped evita repetir la ayuda.
    private bool walkingOut = true;
    private bool wasHelped;

    private void Awake()
    {
        // Busco los componentes del ciervo y, si está asignado, el script del jugador.
        animator = GetComponent<Animator>();
        body = GetComponent<Rigidbody>();
        bodyCollider = GetComponent<BoxCollider>();
        if (player != null)
            playerMovement = player.GetComponent<PlayerMovement>();
    }

    private void Start()
    {
        viewCamera = Camera.main;
        // Uso la distancia entre el Rigidbody y la base del collider para ajustar la altura al suelo.
        feetOffset = body.position.y - bodyCollider.bounds.min.y;
        homePosition = body.position;
        if (TryGround(homePosition, out Vector3 grounded))
        {
            homePosition = grounded;
            body.position = grounded;
        }

        // Empieza quieto antes de dar el primer paseo.
        SetActivity(Activity.Idle, IdleAnimation, idleSeconds);
    }

    private void FixedUpdate()
    {
        // En cada paso de física hago lo que toca según el estado actual.
        switch (activity)
        {
            case Activity.Idle:
                // Cuando termina la espera, sale a caminar o pasta en el sitio si no hay punto de patrulla.
                if (ActivityFinished())
                {
                    if (patrolPoint == null)
                        SetActivity(Activity.Graze, EatAnimation, grazeSeconds);
                    else
                        SetActivity(Activity.Walk, WalkAnimation);
                }
                break;
            case Activity.Walk:
                WalkToWaypoint();
                break;
            case Activity.Graze:
                // Cuando acaba de pastar, vuelve a esperar.
                if (ActivityFinished())
                    SetActivity(Activity.Idle, IdleAnimation, idleSeconds);
                break;
            case Activity.Helped:
                // Después de recibir ayuda, se gira hacia el jugador un momento y vuelve a pastar.
                if (player != null)
                    TurnTowards(player.position - body.position);
                if (ActivityFinished())
                    SetActivity(Activity.Graze, EatAnimation, grazeSeconds);
                break;
        }
    }

    private void WalkToWaypoint()
    {
        if (patrolPoint == null)
        {
            SetActivity(Activity.Idle, IdleAnimation, idleSeconds);
            return;
        }

        // El recorrido alterna entre el punto de patrulla y el lugar donde empezó.
        Vector3 position = body.position;
        Vector3 target = walkingOut ? patrolPoint.position : homePosition;
        target.y = position.y;
        Vector3 direction = target - position;

        if (direction.sqrMagnitude < 0.01f)
        {
            // Al llegar, pasta y deja preparada la vuelta para el siguiente paseo.
            walkingOut = !walkingOut;
            SetActivity(Activity.Graze, EatAnimation, grazeSeconds);
            return;
        }

        // Primero lo giro hacia el destino. Cuando ya mira casi en esa dirección, doy el siguiente paso.
        if (!TurnTowards(direction))
            return;

        Vector3 step = Vector3.MoveTowards(position, target, walkSpeed * Time.fixedDeltaTime);
        if (TryGround(step, out Vector3 grounded))
        {
            body.MovePosition(grounded);
        }
        else
        {
            // Si no encuentro suelo donde pisar, lo paro y cambio el sentido del próximo paseo.
            walkingOut = !walkingOut;
            SetActivity(Activity.Graze, EatAnimation, grazeSeconds);
        }
    }

    private bool TurnTowards(Vector3 direction)
    {
        // Quito la altura del giro para que el ciervo solo rote sobre el eje vertical.
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.001f)
            return true;

        // Lo giro poco a poco y aviso cuando ya está lo bastante orientado para caminar.
        Quaternion facing = Quaternion.LookRotation(direction);
        Quaternion rotation = Quaternion.RotateTowards(body.rotation, facing, 180f * Time.fixedDeltaTime);
        body.MoveRotation(rotation);
        return Quaternion.Angle(rotation, facing) <= 35f;
    }

    private bool TryGround(Vector3 position, out Vector3 grounded)
    {
        // Lanzo un rayo hacia abajo desde un poco por encima de la posición que quiero comprobar.
        grounded = position;
        Vector3 origin = position + Vector3.up * 1.2f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, groundHits, 3f, groundLayers, QueryTriggerInteraction.Ignore);
        float closest = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            // Me quedo con la superficie válida más cercana. Ignoro el ciervo, el jugador y las pendientes muy fuertes.
            RaycastHit hit = groundHits[i];
            if (hit.rigidbody == body || hit.normal.y < 0.65f || hit.distance >= closest)
                continue;
            if (player != null && hit.collider.transform.IsChildOf(player))
                continue;

            // Uso el desfase de Start para colocar la base del collider a la altura del impacto.
            closest = hit.distance;
            grounded.y = hit.point.y + feetOffset;
        }

        return closest < float.PositiveInfinity;
    }

    private void SetActivity(Activity value, int animation, float duration = 0f)
    {
        // Guardo el estado y su duración, y mezclo las animaciones para que el cambio sea suave.
        activity = value;
        activityTime = duration;
        animator.CrossFadeInFixedTime(animation, 0.18f);
    }

    private bool ActivityFinished()
    {
        // Resto el tiempo de cada paso de física para saber cuándo termina el estado.
        activityTime -= Time.fixedDeltaTime;
        return activityTime <= 0f;
    }

    private bool CanBeHelpedBy(Transform candidate)
    {
        // Compruebo que sea el jugador asignado, que esté cerca y que el ciervo todavía pueda recibir ayuda.
        return !wasHelped && worldManager != null && candidate != null && player == candidate &&
            (candidate.position - transform.position).sqrMagnitude <= interactionDistance * interactionDistance;
    }

    internal static void TryHelpClosest(Transform candidate)
    {
        // PlayerMovement llama a este método al interactuar. Entre los ciervos disponibles, elijo el más cercano.
        DeerBehaviour closest = null;
        float bestDistance = float.PositiveInfinity;

        foreach (DeerBehaviour deer in FindObjectsByType<DeerBehaviour>(FindObjectsSortMode.None))
        {
            if (!deer.isActiveAndEnabled || !deer.CanBeHelpedBy(candidate))
                continue;

            // Comparo distancias al cuadrado, que conservan el orden y evitan calcular la raíz.
            float distance = (deer.transform.position - candidate.position).sqrMagnitude;
            if (distance < bestDistance)
            {
                closest = deer;
                bestDistance = distance;
            }
        }

        if (closest != null)
            closest.Help();
    }

    private void Help()
    {
        // Marco la ayuda como hecha para que este ciervo no vuelva a dar puntos.
        wasHelped = true;
        // El aviso dura 2,5 segundos. La reacción usa Eat durante 1,5 segundos.
        feedbackUntil = Time.time + 2.5f;
        SetActivity(Activity.Helped, EatAnimation, 1.5f);
        // Envío al WorldManager el modificador que está configurado en el Inspector.
        worldManager.ApplyModifier(helpModifier);
    }

    private void OnGUI()
    {
        // Solo dibujo el mensaje durante el repintado y cuando tengo una cámara.
        if (Event.current.type != EventType.Repaint || viewCamera == null)
            return;

        // Muestro la confirmación durante unos segundos. El aviso de la tecla solo sale cuando se puede ayudar.
        bool showFeedback = wasHelped && Time.time < feedbackUntil;
        if (!showFeedback && (playerMovement == null || !playerMovement.CanHelpDeer || !CanBeHelpedBy(player)))
            return;

        // Pongo el aviso encima del ciervo y convierto esa posición a coordenadas de pantalla.
        Vector3 anchor = bodyCollider.bounds.center + Vector3.up * (bodyCollider.bounds.extents.y + 0.3f);
        Vector3 viewport = viewCamera.WorldToViewportPoint(anchor);
        if (viewport.z <= 0f || viewport.x <= 0f || viewport.x >= 1f || viewport.y <= 0f || viewport.y >= 1f)
            return;

        // Ajusto el tamaño al ancho de la pantalla y mantengo el recuadro dentro de sus bordes.
        float scale = Mathf.Clamp(Screen.width / 1280f, 1f, 2f);
        float width = 190f * scale;
        float height = 32f * scale;
        float left = Mathf.Clamp(viewport.x * Screen.width - width * 0.5f, 0f, Screen.width - width);
        float top = Mathf.Clamp((1f - viewport.y) * Screen.height - height, 0f, Screen.height - height);
        if (promptStyle == null)
            promptStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        promptStyle.fontSize = Mathf.RoundToInt(17f * scale);
        GUI.Box(new Rect(left, top, width, height), showFeedback ? "Ciervo ayudado" : "E · Ayudar al ciervo", promptStyle);
    }
}
