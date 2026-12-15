using UnityEngine;

// Este script controla el paseo y el rescate de los animales que dejo en la escena.
// Unity añade los componentes necesarios al poner el script en el objeto.
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public class DeerBehaviour : MonoBehaviour
{
    // Uso estos estados para saber qué está haciendo el ciervo en cada momento.
    private enum Activity
    {
        Idle,
        Walk,
        Graze,
        Helped,
        Injured,
        Recovering,
        Retreat,
        Safe
    }

    // Convierto los nombres de los estados del Animator en IDs y los guardo para reutilizarlos.
    private static readonly int IdleAnimation = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkAnimation = Animator.StringToHash("Base Layer.Walk");
    private static readonly int EatAnimation = Animator.StringToHash("Base Layer.Eat");
    private static readonly int InjuredAnimation = Animator.StringToHash("Base Layer.Injured");
    private const float RecoverySeconds = 0.6f;

    // Desde el Inspector puedo asignar los objetos de la escena y ajustar el comportamiento.
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private Transform player;
    // Para cada animal herido pongo el punto de patrulla fuera de la carretera.
    [SerializeField] private Transform patrolPoint;
    [SerializeField] private bool startsInjured;
    // Si el modelo no tiene un clip de caída, asigno aquí solo el modelo que puedo tumbar.
    [SerializeField] private Transform sidewaysVisual;
    [SerializeField] private string injuredTarget = "al ciervo herido";
    [SerializeField] private string helpFeedback = "Ciervo ayudado";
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
    private ForestAnimal patrol;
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
    private float rescueReward;
    private float standingAnimationSpeed;
    private Vector3 standingColliderCenter;
    private Vector3 standingColliderSize;
    private Vector3 uprightVisualPosition;
    private Quaternion uprightVisualRotation;
    private Vector3 sidewaysOffset;
    private bool walkingOut = true;
    // Solo se puede recibir ayuda una vez por cada herida.
    private bool wasHelped;
    private int helpedFrame = -1;

    private void Awake()
    {
        // Los animales de patrulla llevan el Animator en el modelo, debajo del Rigidbody.
        patrol = GetComponent<ForestAnimal>();
        Transform model = sidewaysVisual != null ? sidewaysVisual : transform;
        animator = model.GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogError("El animal necesita un Animator para mostrar el rescate.", this);
            enabled = false;
            return;
        }
        body = GetComponent<Rigidbody>();
        bodyCollider = GetComponent<BoxCollider>();
        rescueReward = helpModifier;
        if (player != null)
            playerMovement = player.GetComponent<PlayerMovement>();
    }

    private void Start()
    {
        viewCamera = Camera.main;
        // El generador ya ha ajustado la altura y la ruta de cada animal salvaje.
        if (patrol != null)
            return;

        // Uso la distancia entre el Rigidbody y la base del collider para ajustar la altura al suelo.
        feetOffset = body.position.y - bodyCollider.bounds.min.y;
        homePosition = body.position;
        if (TryGround(homePosition, out Vector3 grounded))
        {
            homePosition = grounded;
            body.position = grounded;
        }

        // El animal herido espera tumbado. Los demás empiezan con el paseo normal.
        if (startsInjured)
            WaitForHelp();
        else
            SetActivity(Activity.Idle, IdleAnimation, idleSeconds);
    }

    internal void KnockDown(WorldManager manager, GameObject driver, float pointsLost)
    {
        // Si ya está tumbado, no vuelvo a girar el modelo ni a encoger su caja.
        if (!isActiveAndEnabled || activity == Activity.Injured)
            return;

        if (patrol != null)
        {
            patrol.enabled = false;
            sidewaysVisual = animator.transform;
            worldManager = manager;
            player = driver.transform;
            playerMovement = driver.GetComponent<PlayerMovement>();
            injuredTarget = "al animal herido";
            helpFeedback = "Animal ayudado";
        }

        // Si lo vuelven a atropellar mientras se levanta, parto de la postura original.
        if (activity == Activity.Recovering && sidewaysVisual != null)
            sidewaysVisual.SetLocalPositionAndRotation(uprightVisualPosition, uprightVisualRotation);

        wasHelped = false;
        feedbackUntil = 0f;
        // Cerca de cero el golpe puede restar menos de 15. Curarlo no debe dar puntos extra.
        rescueReward = Mathf.Min(helpModifier, pointsLost);
        WaitForHelp();
    }

    private void WaitForHelp()
    {
        // El ciervo tiene un clip de caída. Para los otros animales congelo el reposo y tumbo solo el modelo.
        activity = Activity.Injured;
        standingAnimationSpeed = animator.speed;
        animator.Play(sidewaysVisual == null ? InjuredAnimation : IdleAnimation, 0, sidewaysVisual == null ? 1f : 0f);
        animator.Update(0f);
        animator.speed = 0f;

        // Guardo la caja de pie para recuperarla al ayudar al animal.
        standingColliderCenter = bodyCollider.center;
        standingColliderSize = bodyCollider.size;
        if (sidewaysVisual != null)
        {
            PrepareSidewaysPose();
            return;
        }

        // Bajo la caja para que cubra al ciervo tumbado sin mover sus patas respecto al suelo.
        Vector3 loweredSize = standingColliderSize;
        loweredSize.x = Mathf.Max(loweredSize.x, standingColliderSize.y * 0.65f);
        loweredSize.y *= 0.4f;
        bodyCollider.size = loweredSize;
        bodyCollider.center = standingColliderCenter + Vector3.up * ((loweredSize.y - standingColliderSize.y) * 0.5f);
    }

    private void PrepareSidewaysPose()
    {
        uprightVisualPosition = sidewaysVisual.localPosition;
        uprightVisualRotation = sidewaysVisual.localRotation;
        Quaternion roll = Quaternion.AngleAxis(90f, Vector3.forward);
        sidewaysVisual.localRotation = roll * uprightVisualRotation;

        // Giro la caja del prefab junto con el modelo y levanto el conjunto hasta apoyar su base.
        Vector3 loweredSize = new Vector3(standingColliderSize.y, standingColliderSize.x, standingColliderSize.z);
        Vector3 pivot = uprightVisualPosition;
        Vector3 loweredCenter = pivot + roll * (standingColliderCenter - pivot);
        float floor = standingColliderCenter.y - standingColliderSize.y * 0.5f;
        sidewaysOffset = Vector3.up * (floor - loweredCenter.y + loweredSize.y * 0.5f);
        sidewaysVisual.localPosition = uprightVisualPosition + sidewaysOffset;
        bodyCollider.center = loweredCenter + sidewaysOffset;
        bodyCollider.size = loweredSize;
    }

    private void LateUpdate()
    {
        if (sidewaysVisual == null || activity != Activity.Recovering)
            return;

        // Levanto el modelo poco a poco mientras vuelve al reposo. El Rigidbody se mantiene derecho.
        float lying = Mathf.SmoothStep(0f, 1f, activityTime / RecoverySeconds);
        sidewaysVisual.localPosition = uprightVisualPosition + sidewaysOffset * lying;
        sidewaysVisual.localRotation = Quaternion.AngleAxis(90f * lying, Vector3.forward) * uprightVisualRotation;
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
            case Activity.Recovering:
                // Le doy tiempo para ponerse en pie antes de empezar a caminar.
                if (ActivityFinished())
                {
                    if (sidewaysVisual != null)
                        sidewaysVisual.SetLocalPositionAndRotation(uprightVisualPosition, uprightVisualRotation);
                    // El animal salvaje retoma su paseo y el de carretera vuelve al arcén.
                    if (patrol != null)
                    {
                        activity = Activity.Safe;
                        patrol.ResumePatrol();
                    }
                    else
                        SetActivity(Activity.Retreat, WalkAnimation);
                }
                break;
            case Activity.Retreat:
                // Cuando llega al arcén se queda allí y deja libre la carretera.
                if (patrolPoint == null || !WalkTowards(patrolPoint.position))
                    SetActivity(Activity.Safe, IdleAnimation);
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
        Vector3 target = walkingOut ? patrolPoint.position : homePosition;
        if (!WalkTowards(target))
        {
            // Al llegar o si se corta el suelo, pasta y deja preparada la vuelta.
            walkingOut = !walkingOut;
            SetActivity(Activity.Graze, EatAnimation, grazeSeconds);
        }
    }

    private bool WalkTowards(Vector3 target)
    {
        Vector3 position = body.position;
        target.y = position.y;
        Vector3 direction = target - position;
        if (direction.sqrMagnitude < 0.01f)
            return false;

        // Primero lo giro hacia el destino. Cuando ya mira casi en esa dirección, doy el siguiente paso.
        if (!TurnTowards(direction))
            return true;

        Vector3 step = Vector3.MoveTowards(position, target, walkSpeed * Time.fixedDeltaTime);
        if (!TryGround(step, out Vector3 grounded))
            return false;

        body.MovePosition(grounded);
        return true;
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

    internal static bool HasInteractionPriority(Transform candidate)
    {
        // Si el jugador está entre el coche y el ciervo, esa E es para ayudar al ciervo.
        foreach (DeerBehaviour deer in FindObjectsByType<DeerBehaviour>(FindObjectsSortMode.None))
        {
            if (deer.isActiveAndEnabled && (deer.CanBeHelpedBy(candidate) ||
                (deer.player == candidate && deer.helpedFrame == Time.frameCount)))
                return true;
        }

        return false;
    }

    private void Help()
    {
        // Marco esta herida como atendida para evitar sumar dos veces con la E.
        wasHelped = true;
        helpedFrame = Time.frameCount;
        // El aviso dura 2,5 segundos. Si estaba herido, recupero la animación y la caja de pie.
        feedbackUntil = Time.time + 2.5f;
        if (activity == Activity.Injured)
        {
            animator.speed = standingAnimationSpeed;
            bodyCollider.center = standingColliderCenter;
            bodyCollider.size = standingColliderSize;
            SetActivity(Activity.Recovering, IdleAnimation, RecoverySeconds);
        }
        else
        {
            SetActivity(Activity.Helped, EatAnimation, 1.5f);
        }
        worldManager.ApplyModifier(rescueReward);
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
        float width = 240f * scale;
        float height = 32f * scale;
        float left = Mathf.Clamp(viewport.x * Screen.width - width * 0.5f, 0f, Screen.width - width);
        float top = Mathf.Clamp((1f - viewport.y) * Screen.height - height, 0f, Screen.height - height);
        if (promptStyle == null)
            promptStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        promptStyle.fontSize = Mathf.RoundToInt(17f * scale);
        string prompt = activity == Activity.Injured ? $"E · Ayudar {injuredTarget}" : "E · Ayudar al ciervo";
        GUI.Box(new Rect(left, top, width, height), showFeedback ? helpFeedback : prompt, promptStyle);
    }
}
