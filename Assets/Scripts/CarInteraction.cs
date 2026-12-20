using UnityEngine;
using UnityEngine.InputSystem;

public class CarInteraction : MonoBehaviour
{
    [Header("Referències")]
    public GameObject playerObject;
    public MonoBehaviour carController;
    public ThirdPersonCamera thirdPersonCam;
    public Transform carCameraTarget;
    public Transform exitPoint;
    public Transform alternateExitPoint;

    [Header("Configuració Càmera")]
    public float carCamDistance = 6f;

    [Header("UI Prompt")]
    public Vector3 promptOffset = new Vector3(0, 2, 0);

    private bool playerInRange = false;
    private bool isDriving = false;

    // Así otros scripts pueden saber si el jugador está conduciendo de verdad.
    internal bool IsDriving => isDriving && carController != null && carController.isActiveAndEnabled;
    private GUIStyle promptStyle;

    private Player inputActions;
    private Transform previousCameraTarget;
    private float previousCameraDistance;
    private bool cameraSwitched;

    private void Awake()
    {
        inputActions = new Player();
    }

    private void Start()
    {
        if (carController != null)
            carController.enabled = false;
    }

    private void OnEnable()
    {
        // Uso la misma acción al subir y al bajar, así cada pulsación de E se procesa una vez.
        var interact = inputActions.Movement.Interact;
        interact.performed += OnInteract;
        interact.Enable();
    }

    private void OnDisable()
    {
        var interact = inputActions.Movement.Interact;
        interact.performed -= OnInteract;
        interact.Disable();
        playerInRange = false;

        if (isDriving)
            RestorePlayer();
    }

    private void OnDestroy()
    {
        inputActions?.Dispose();
    }

    private void OnInteract(InputAction.CallbackContext context)
    {
        if (PortadaInicial.BlocksGameplay)
            return;

        if (!isDriving && playerInRange)
        {
            // Si el ciervo está al alcance, dejo que el jugador use la E para ayudarlo.
            if (playerObject != null && !DeerBehaviour.HasInteractionPriority(playerObject.transform))
                EnterCar();
        }
        else if (isDriving)
        {
            ExitCar();
        }
    }

    private void EnterCar()
    {
        if (playerObject == null || carController == null)
            return;

        isDriving = true;
        playerInRange = false;

        if (thirdPersonCam != null && carCameraTarget != null)
        {
            // Guardo los valores que tenía la cámara a pie para devolverla exactamente a ese modo.
            previousCameraTarget = thirdPersonCam.target;
            previousCameraDistance = thirdPersonCam.distance;
            cameraSwitched = true;
            thirdPersonCam.target = carCameraTarget;
            thirdPersonCam.distance = carCamDistance;
        }

        playerObject.SetActive(false);
        carController.enabled = true;
    }

    private void ExitCar()
    {
        if (playerObject != null && exitPoint != null)
        {
            Transform firstExit = exitPoint;
            Transform secondExit = alternateExitPoint;
            // Pruebo primero el lado que ve la cámara. Si está ocupado, pruebo la otra puerta.
            if (secondExit != null && thirdPersonCam != null)
            {
                Vector3 cameraPosition = thirdPersonCam.transform.position;
                if ((secondExit.position - cameraPosition).sqrMagnitude <
                    (firstExit.position - cameraPosition).sqrMagnitude)
                    (firstExit, secondExit) = (secondExit, firstExit);
            }

            Quaternion facing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            if (!TryGetExitPosition(firstExit, facing, out Vector3 position) &&
                !TryGetExitPosition(secondExit, facing, out position))
                return;

            playerObject.transform.SetPositionAndRotation(position, facing);
        }

        RestorePlayer();
    }

    private bool TryGetExitPosition(Transform point, Quaternion facing, out Vector3 position)
    {
        position = default;
        if (point == null)
            return false;

        position = point.position;
        if (!playerObject.TryGetComponent(out CharacterController character))
            return true;

        // Busco suelo debajo de la puerta y calculo la posición con la cápsula real del jugador.
        Vector3 scale = playerObject.transform.lossyScale;
        Vector3 centerOffset = facing * Vector3.Scale(character.center, scale);
        float radius = character.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float halfHeight = Mathf.Max(character.height * Mathf.Abs(scale.y) * 0.5f, radius);
        Vector3 groundProbe = position + new Vector3(centerOffset.x, 2f, centerOffset.z);
        if (!Physics.Raycast(groundProbe, Vector3.down, out RaycastHit hit, 4f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            hit.transform.IsChildOf(transform) || Vector3.Angle(hit.normal, Vector3.up) > character.slopeLimit)
            return false;

        // En una pendiente, la parte redonda de la cápsula necesita un poco más de altura.
        float footClearance = radius * (1f / hit.normal.y - 1f) + 0.02f;
        position.y = hit.point.y + halfHeight - centerOffset.y + footClearance;
        Vector3 center = position + centerOffset;
        Vector3 segment = Vector3.up * (halfHeight - radius);

        // Si hay un obstáculo junto a la puerta, mantengo al jugador dentro hasta que haya espacio.
        return !Physics.CheckCapsule(center - segment, center + segment, radius,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
    }

    private void RestorePlayer()
    {
        isDriving = false;
        if (carController != null)
            carController.enabled = false;
        if (thirdPersonCam != null && cameraSwitched)
        {
            thirdPersonCam.target = previousCameraTarget;
            thirdPersonCam.distance = previousCameraDistance;
        }
        cameraSwitched = false;

        if (playerObject != null)
            playerObject.SetActive(true);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!isDriving && other.gameObject == playerObject)
        {
            playerInRange = true;
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (other.gameObject == playerObject)
        {
            playerInRange = false;
        }
    }

    private void OnGUI()
    {
        // Només mostrem el cartell si som a prop i encara no conduïm
        if (!playerInRange || isDriving || Camera.main == null)
            return;

        Vector3 worldPos = transform.position + promptOffset;
        Vector3 viewport = Camera.main.WorldToViewportPoint(worldPos);

        // Si el cotxe està darrere la càmera, no dibuixem el cartell
        if (viewport.z < 0f)
            return;

        float scale = Mathf.Clamp(Screen.width / 1280f, 1f, 2f);
        float width = 190f * scale;
        float height = 32f * scale;
        float left = Mathf.Clamp(viewport.x * Screen.width - width * 0.5f, 0f, Screen.width - width);
        float top = Mathf.Clamp((1f - viewport.y) * Screen.height - height, 0f, Screen.height - height);

        if (promptStyle == null)
            promptStyle = new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };

        promptStyle.fontSize = Mathf.RoundToInt(17f * scale);
        GUI.Box(new Rect(left, top, width, height), "E · Subirse al coche", promptStyle);
    }
}
