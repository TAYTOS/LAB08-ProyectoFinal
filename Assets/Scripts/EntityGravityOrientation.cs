using UnityEngine;

public enum EntityGravityMode
{
    FollowPlayer,       // Sincroniza su gravedad y orientación con el jugador / GravityEventManager
    RoomOrientation,    // Adopta la orientación del cuarto donde aparece
    IndependentRandom,  // Mantiene su propia orientación gravitatoria independiente (1 de las 6)
    FixedNormal         // Siempre en orientación normal (-Y)
}

/// <summary>
/// Controla la gravedad y orientación visual individual de cada entidad según su tipo.
/// </summary>
public class EntityGravityOrientation : MonoBehaviour
{
    public EntityGravityMode gravityMode = EntityGravityMode.FollowPlayer;
    public RoomGravityOrientation currentOrientation = RoomGravityOrientation.Normal;
    public float rotationLerpSpeed = 6f;

    public Vector3 GravityDirection => GravityEventManager.GetGravityVector(currentOrientation);
    public Vector3 UpDirection => -GravityDirection;

    private Quaternion targetBasis = Quaternion.identity;
    private Quaternion currentBasis = Quaternion.identity;
    private Transform visualRoot;

    public void ConfigureForEntity(RoomData homeRoom)
    {
        if (!ProceduralLevelGenerator.IsGravityChangeEnabled)
        {
            gravityMode = EntityGravityMode.FixedNormal;
            SetOrientation(RoomGravityOrientation.Normal, true);
            return;
        }

        // Determinar modo según el tipo de entidad
        if (GetComponent<CienpiesPeludoGigante>() != null)
        {
            gravityMode = EntityGravityMode.FixedNormal;
            SetOrientation(RoomGravityOrientation.Normal, true);
        }
        else if (GetComponent<CienpiesPequeno>() != null)
        {
            gravityMode = EntityGravityMode.IndependentRandom;
            SetOrientation((RoomGravityOrientation)Random.Range(0, 6), true);
        }
        else if (GetComponent<ManiquiLuminoso>() != null)
        {
            ManiquiLuminoso m = GetComponent<ManiquiLuminoso>();
            if (m.EsBlanco)
            {
                gravityMode = EntityGravityMode.RoomOrientation;
                SetOrientation(homeRoom != null ? homeRoom.roomOrientation : RoomGravityOrientation.Normal, true);
            }
            else
            {
                gravityMode = EntityGravityMode.FollowPlayer;
                RoomGravityOrientation cur = GravityEventManager.Instance != null
                    ? GravityEventManager.Instance.CurrentOrientation
                    : RoomGravityOrientation.Normal;
                SetOrientation(cur, true);
            }
        }
        else
        {
            // Enemigos hostiles (EnemyAIController): siguen la gravedad del jugador para mantener persecución
            gravityMode = EntityGravityMode.FollowPlayer;
            RoomGravityOrientation cur = GravityEventManager.Instance != null
                ? GravityEventManager.Instance.CurrentOrientation
                : RoomGravityOrientation.Normal;
            SetOrientation(cur, true);
        }
    }

    void OnEnable()
    {
        GravityEventManager.OnGravityChanged += HandleGlobalGravityChanged;
    }

    void OnDisable()
    {
        GravityEventManager.OnGravityChanged -= HandleGlobalGravityChanged;
    }

    void HandleGlobalGravityChanged(RoomGravityOrientation newOrientation, GravityEventType eventType)
    {
        if (gravityMode == EntityGravityMode.FollowPlayer)
        {
            SetOrientation(newOrientation, false);
        }
    }

    public void SetOrientation(RoomGravityOrientation orientation, bool instant)
    {
        currentOrientation = orientation;
        Vector3 up = -GravityEventManager.GetGravityVector(orientation);
        if (orientation == RoomGravityOrientation.DeCabeza)
            targetBasis = Quaternion.AngleAxis(180f, Vector3.forward);
        else if (orientation == RoomGravityOrientation.Normal)
            targetBasis = Quaternion.identity;
        else
            targetBasis = Quaternion.FromToRotation(Vector3.up, up);

        if (instant)
        {
            currentBasis = targetBasis;
        }
    }

    void LateUpdate()
    {
        if (currentOrientation == RoomGravityOrientation.Normal && Quaternion.Angle(currentBasis, Quaternion.identity) < 0.5f)
            return;

        currentBasis = Quaternion.Slerp(currentBasis, targetBasis, Time.deltaTime * rotationLerpSpeed);

        // Si existe un hijo visual (modelo/malla), rotarlo para no pelear con NavMeshAgent en el root
        if (visualRoot == null && transform.childCount > 0)
        {
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.GetComponentInChildren<Renderer>() != null && child.GetComponent<Canvas>() == null)
                {
                    visualRoot = child;
                    break;
                }
            }
        }

        if (visualRoot != null)
        {
            visualRoot.localRotation = currentBasis;
        }
    }
}
