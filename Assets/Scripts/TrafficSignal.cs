using UnityEngine;

[DisallowMultipleComponent]
public class TrafficSignal : MonoBehaviour
{
    [Header("Referencias")]
    [SerializeField] private WorldManager worldManager;
    [SerializeField] private CarInteraction driver;
    [SerializeField] private Transform stopLine;
    [SerializeField] private Renderer lampHead;
    [SerializeField] private Renderer oppositeLampHead;

    [Header("Semáforo")]
    [SerializeField, Min(0.1f)] private float redSeconds = 8f;
    [SerializeField, Min(0.1f)] private float greenSeconds = 7f;
    [SerializeField, Range(0f, 100f)] private float penaltyPoints = 15f;

    [Header("Tamaño del cruce")]
    [SerializeField, Min(0.1f)] private float halfWidth = 6f;
    [SerializeField, Min(0.1f)] private float halfHeight = 4f;

    // Dejo un margen a ambos lados para que una vibración sobre la línea no cuente como cruce.
    private const float LineMargin = 0.15f;
    private const int RedLens = 1;
    private const int AmberLens = 2;
    private const int GreenLens = 3;
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly Color RedColor = new Color(1f, 0.02f, 0.01f);
    private static readonly Color GreenColor = new Color(0.03f, 1f, 0.05f);
    private static readonly Color UnlitLens = new Color(0.025f, 0.025f, 0.025f);
    private MaterialPropertyBlock lensProperties;
    private Rigidbody vehicle;
    private Vector3 previousPosition;
    private bool tracking;
    private int crossingDirection;
    private bool approaching;
    private bool pendingPenalty;
    private float nextPhaseTime;
    private float feedbackUntil;
    private string feedback;
    private GUIStyle feedbackStyle;

    public bool IsRed { get; private set; }

    private void Awake()
    {
        lensProperties = new MaterialPropertyBlock();
        if (driver != null)
            vehicle = driver.GetComponent<Rigidbody>();
    }

    private void OnEnable()
    {
        ResetCrossing();
        feedbackUntil = 0f;
        SetRed(true);
    }

    private void FixedUpdate()
    {
        if (Time.time >= nextPhaseTime)
            SetRed(!IsRed);

        if (vehicle == null || stopLine == null || driver == null || driver.carController == null ||
            !driver.carController.isActiveAndEnabled || driver.playerObject == null ||
            driver.playerObject.activeInHierarchy)
        {
            ResetCrossing();
            return;
        }

        // Con dos caras, el morro del coche indica qué semáforo está siguiendo. Dar marcha atrás no cambia de cara.
        float alignment = Vector3.Dot(vehicle.transform.forward, stopLine.forward);
        if (oppositeLampHead != null && Mathf.Abs(alignment) < 0.35f)
        {
            ResetCrossing();
            return;
        }

        int direction = oppositeLampHead != null && alignment < 0f ? -1 : 1;
        if (crossingDirection != direction)
        {
            ResetCrossing();
            crossingDirection = direction;
        }

        // El pivote del modelo queda lejos del coche. Uso su centro de masa y mido respecto a la línea.
        Vector3 position = Quaternion.Inverse(stopLine.rotation) * (vehicle.worldCenterOfMass - stopLine.position);
        position.z *= crossingDirection;
        if (position.z < -LineMargin)
            approaching = true;

        if (position.z <= 0f)
            pendingPenalty = false;
        else if (tracking && approaching && previousPosition.z <= 0f)
        {
            // Calculo dónde cruzó el coche entre los dos pasos de física y miro el color de ese momento.
            float fraction = -previousPosition.z / (position.z - previousPosition.z);
            Vector3 crossing = Vector3.Lerp(previousPosition, position, fraction);
            pendingPenalty = IsRed && Mathf.Abs(crossing.x) <= halfWidth && Mathf.Abs(crossing.y) <= halfHeight;
        }

        if (position.z >= LineMargin)
        {
            if (pendingPenalty)
                PenalizeCrossing();

            approaching = false;
            pendingPenalty = false;
        }

        previousPosition = position;
        tracking = true;
    }

    private void ResetCrossing()
    {
        tracking = false;
        approaching = false;
        pendingPenalty = false;
        crossingDirection = 0;
    }

    private void SetRed(bool red)
    {
        // Enciendo solo la luz de la fase actual y anoto cuándo cambia.
        IsRed = red;
        nextPhaseTime = Time.time + (red ? redSeconds : greenSeconds);
        // Las dos caras usan el mismo reloj y la misma línea de detención.
        PaintLenses(lampHead, red);
        PaintLenses(oppositeLampHead, red);
    }

    private void PaintLenses(Renderer head, bool red)
    {
        if (head == null || head.sharedMaterials.Length <= GreenLens)
            return;

        SetLens(head, RedLens, red ? RedColor : UnlitLens);
        SetLens(head, AmberLens, UnlitLens);
        SetLens(head, GreenLens, red ? UnlitLens : GreenColor);
    }

    private void SetLens(Renderer head, int slot, Color color)
    {
        // Cada lente tiene su propio material. Cambio su color en esta luz sin tocar la carcasa ni el FBX.
        head.GetPropertyBlock(lensProperties, slot);
        lensProperties.SetColor(BaseColor, color);
        head.SetPropertyBlock(lensProperties, slot);
    }

    private void PenalizeCrossing()
    {
        if (worldManager == null)
            return;

        // Muestro solo los puntos que se han restado después de que WorldManager aplique sus límites.
        float scoreBefore = worldManager.CurrentScore;
        worldManager.ApplyModifier(-penaltyPoints);
        float pointsLost = scoreBefore - worldManager.CurrentScore;
        feedback = $"Semáforo en rojo · −{pointsLost:0.##} puntos";
        feedbackUntil = Time.time + 3f;
    }

    private void OnGUI()
    {
        if (Event.current.type != EventType.Repaint || Time.time >= feedbackUntil)
            return;

        float scale = Mathf.Clamp(Screen.width / 1280f, 0.75f, 2f);
        float width = 310f * scale;
        feedbackStyle ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter };
        feedbackStyle.fontSize = Mathf.RoundToInt(17f * scale);
        GUI.Box(new Rect((Screen.width - width) / 2f, WorldScoreHud.NotificationOffset + 24f * scale, width, 34f * scale), feedback, feedbackStyle);
    }

    private void OnDrawGizmosSelected()
    {
        if (stopLine == null)
            return;

        // Puedo ver la zona y el sentido del cruce al seleccionar el semáforo en la escena.
        Color previousColor = Gizmos.color;
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Gizmos.color = Color.yellow;
        Gizmos.matrix = Matrix4x4.TRS(stopLine.position, stopLine.rotation, Vector3.one);
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(halfWidth * 2f, halfHeight * 2f, 0.03f));
        Gizmos.DrawLine(Vector3.zero, Vector3.forward * 3f);
        if (oppositeLampHead != null)
            Gizmos.DrawLine(Vector3.zero, Vector3.back * 3f);
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
}
