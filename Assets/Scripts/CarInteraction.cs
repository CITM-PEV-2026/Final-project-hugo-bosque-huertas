using UnityEngine;
using UnityEngine.InputSystem;

public class CarInteraction : MonoBehaviour
{
    [Header("Referències")]
    public GameObject playerObject; //player a fer desapareixer
    public MonoBehaviour carController;
    public ThirdPersonCamera thirdPersonCam;
    public Transform playerCameraTarget;
    public Transform carCameraTarget;
    public Transform exitPoint; //empty de sortida del cotxe

    [Header("Configuració Càmera")]
    public float playerCamDistance = 2.5f;
    public float carCamDistance = 6f;

    [Header("UI Prompt")]
    public Vector3 promptOffset = new Vector3(0, 2, 0);
    public InputActionReference interactAction; //referència a l'acció d'interacció

    private bool playerInRange = false;
    private bool isDriving = false;
    private GUIStyle promptStyle;

    private Player inputActions;

    private void Awake()
    {
        inputActions = new Player();
    }

    private void Start()
    {
        if (carController != null)
        {
            carController.enabled = false; //desactiva el controlador del cotxe al començar
        }
    }

    private void OnEnable()
    {
        inputActions.Movement.Enable();
        inputActions.Movement.Interact.performed += OnInteract;
        inputActions.Driving.ExitCar.performed += OnInteract;
    }

    private void Disable()
    {
        inputActions.Movement.Interact.performed -= OnInteract;
        inputActions.Driving.ExitCar.performed -= OnInteract;
        inputActions.Movement.Disable();
        inputActions.Driving.Disable();
    }

    private void OnInteract(InputAction.CallbackContext context)
    { 
        if (!isDriving && playerInRange)
        {
            EnterCar();
        }
        else if (isDriving)
        {
            ExitCar();
        }
    }

    private void EnterCar()
    {
        isDriving = true;
        playerInRange = false;  

        if (playerObject != null)
        {
            playerObject.SetActive(false); //desactiva el jugador
        }

        if (carController != null)
        {
            carController.enabled = true; //activa el controlador del cotxe
        }

        if (thirdPersonCam !=null && carCameraTarget != null)
        {
            thirdPersonCam.target = carCameraTarget;
            thirdPersonCam.distance = carCamDistance;
        }
    }

    private void ExitCar()
    {
        isDriving = false;
        if (playerObject != null)
        {
            if (exitPoint != null)
            {
                playerObject.transform.position = exitPoint.position; //col·loca el jugador a l'empty de sortida
                playerObject.transform.rotation = Quaternion.Euler(0, transform.eulerAngles.y, 0); //manté la rotació del cotxe
            }
            playerObject.SetActive(true);
        }
        if (carController != null)
        {
            carController.enabled = false; //desactiva el controlador del cotxe
        }
        if (thirdPersonCam != null && playerCameraTarget != null)
        {
            thirdPersonCam.target = playerCameraTarget;
            thirdPersonCam.distance = playerCamDistance;
        }
    }

    private void OnTriggerEnter(Collider other) //detecta si el jugador entra a l'àrea d'interacció
    {
        if (!isDriving && other.gameObject == playerObject)
        {
            playerInRange = true;
        }
    }

    private void OnTriggerExit(Collider other) //detecta si el jugador surt de l'àrea d'interacció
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
