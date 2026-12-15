using System;
using UnityEngine;

// Uso el mismo script para los animales que recorren un tramo corto del mapa.
[RequireComponent(typeof(Rigidbody), typeof(BoxCollider))]
public class ForestAnimal : MonoBehaviour
{
    private static readonly int IdleAnimation = Animator.StringToHash("Base Layer.Idle");
    private static readonly int WalkAnimation = Animator.StringToHash("Base Layer.Walk");
    private static readonly int RestAnimation = Animator.StringToHash("Base Layer.Rest");

    // Los puntos de la ruta son desplazamientos desde donde está colocado el animal en la escena.
    [SerializeField] private Animator animator;
    [SerializeField] private Vector3[] route = Array.Empty<Vector3>();
    [SerializeField, Min(0.1f)] private float walkSpeed = 1f;
    [SerializeField, Min(0f)] private float firstPause = 1f;
    [SerializeField, Min(0.1f)] private float restSeconds = 3f;

    private Rigidbody body;
    private Vector3 startPosition;
    private int nextPoint = 1;
    private int direction = 1;
    private int currentAnimation = IdleAnimation;
    private float pauseRemaining;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
    }

    internal void SetPatrol(Vector3[] groundPoints, float delay)
    {
        // El generador me da la ruta de esta partida. Guardo los puntos respecto al lugar donde aparezco.
        route = new Vector3[groundPoints.Length];
        for (int i = 0; i < groundPoints.Length; i++)
            route[i] = groundPoints[i] - groundPoints[0];
        firstPause = delay;

        // Si queda fuera de cámara sigo su recorrido sin actualizar los huesos del modelo.
        if (animator != null)
        {
            animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            animator.keepAnimatorStateOnDisable = true;
        }
    }

    internal void ResumePatrol()
    {
        // El rescate termina en Idle. Sigo desde el mismo punto y en el mismo sentido.
        currentAnimation = IdleAnimation;
        pauseRemaining = 0.5f;
        enabled = true;
    }

    private void Start()
    {
        // El Animator empieza en Idle. Le doy a cada animal un tiempo de espera distinto.
        startPosition = transform.position;
        pauseRemaining = firstPause;
        enabled = animator != null && route.Length >= 2;
    }

    private void FixedUpdate()
    {
        // Dejo que se vea la animación de reposo antes de seguir caminando.
        if (pauseRemaining > 0f)
        {
            pauseRemaining -= Time.fixedDeltaTime;
            return;
        }

        Vector3 target = startPosition + route[nextPoint];
        Vector3 heading = target - body.position;
        if (heading.sqrMagnitude < 0.0004f)
        {
            ReachPoint(target);
            return;
        }

        // Giro en horizontal. Así el cuerpo se mantiene recto aunque el sendero suba o baje.
        heading.y = 0f;
        if (heading.sqrMagnitude > 0.0001f)
        {
            Quaternion facing = Quaternion.LookRotation(heading);
            Quaternion rotation = Quaternion.RotateTowards(body.rotation, facing, 200f * Time.fixedDeltaTime);
            body.MoveRotation(rotation);
            if (Quaternion.Angle(rotation, facing) > 30f)
            {
                if (currentAnimation == WalkAnimation)
                    PlayAnimation(IdleAnimation);
                return;
            }
        }

        // Muevo el Rigidbody por la ruta con las colisiones activas, igual que con el ciervo.
        PlayAnimation(WalkAnimation);
        body.MovePosition(Vector3.MoveTowards(body.position, target, walkSpeed * Time.fixedDeltaTime));
    }

    private void ReachPoint(Vector3 target)
    {
        body.MovePosition(target);

        // En los extremos cambio el sentido y pongo el clip de descanso de ese animal.
        if (nextPoint == 0 || nextPoint == route.Length - 1)
        {
            direction = -direction;
            pauseRemaining = restSeconds;
            PlayAnimation(RestAnimation);
        }

        nextPoint += direction;
    }

    private void PlayAnimation(int animation)
    {
        // Solo inicio la transición cuando cambia el estado, para que el clip pueda seguir su ciclo.
        if (currentAnimation == animation)
            return;

        currentAnimation = animation;
        animator.CrossFadeInFixedTime(animation, 0.15f);
    }
}
