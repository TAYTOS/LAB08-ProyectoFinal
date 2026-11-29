using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD: Demonio (usa modelo mounstro_caminar.fbx).
/// - Solo se genera en eventos de Rugido e Infestación.
/// - Prioriza y da caza al jugador.
/// - Alterna entre correr y caminar.
/// - 500 HP.
/// - Empuja fuertemente al jugador.
/// - Se arrastra y mueve a través de paredes, piso y techo (agnóstico a gravedad).
/// </summary>
public class DemonioEntidad : MonoBehaviour
{
    public static readonly List<DemonioEntidad> ActiveDemonios = new List<DemonioEntidad>();

    [Header("Caza 6D (Piso, Paredes y Techo)")]
    public float walkSpeed = 2.8f;
    public float runSpeed = 6.8f;
    public float minPhaseDuration = 3.2f;
    public float maxPhaseDuration = 5.8f;
    public float attackRange = 2.4f;
    public float attackCooldown = 1.4f;
    public float strongPushForce = 15.5f;
    public float attackAnxiety = 22f;
    public float surfaceOffset = 0.25f;

    private EnemyHealth health;
    private Vector3 surfaceNormal = Vector3.up;
    private Vector3 moveDir = Vector3.forward;
    private bool isRunning = true;
    private float phaseTimer;
    private float nextAttackTime;

    private const int RoomLayerMask = 1 << 6;

    public static DemonioEntidad Create(Vector3 spawnPos, GameObject modelPrefab, Vector3 initialUpNormal, Transform parent = null)
    {
        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, Quaternion.identity, parent);
            root.name = "Demonio_Cazador";
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);

            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) root.transform.localScale *= (2.2f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "Demonio_Cazador";
            root.transform.SetParent(parent, false);
            root.transform.position = spawnPos;
            root.transform.localScale = new Vector3(1.1f, 1.3f, 1.1f);
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) c.isTrigger = true;
        if (root.GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            cc.height = 2.2f;
            cc.radius = 0.65f;
            cc.center = Vector3.up * 1.1f;
        }

        DemonioEntidad d = root.AddComponent<DemonioEntidad>();
        d.surfaceNormal = initialUpNormal.sqrMagnitude > 0.01f ? initialUpNormal.normalized : Vector3.up;

        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, true);

        return d;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 500f;
        phaseTimer = Random.Range(minPhaseDuration, maxPhaseDuration);
    }

    void OnEnable()
    {
        if (!ActiveDemonios.Contains(this)) ActiveDemonios.Add(this);
    }

    void OnDisable()
    {
        ActiveDemonios.Remove(this);
    }

    void OnDestroy()
    {
        ActiveDemonios.Remove(this);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc == null) return;

        // 1. Alternar entre correr y caminar
        phaseTimer -= dt;
        if (phaseTimer <= 0f)
        {
            isRunning = !isRunning;
            phaseTimer = Random.Range(minPhaseDuration, maxPhaseDuration);
        }

        // 2. Priorizar y dar caza al jugador proyectando hacia la superficie actual (piso, pared o techo)
        Vector3 toPlayer = spc.transform.position - transform.position;
        float dist = toPlayer.magnitude;

        Vector3 tangentToPlayer = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
        if (tangentToPlayer.sqrMagnitude > 0.01f)
        {
            moveDir = Vector3.Slerp(moveDir, tangentToPlayer.normalized, dt * 4.5f).normalized;
        }
        else if (moveDir.sqrMagnitude < 0.01f)
        {
            moveDir = Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        }

        // 3. Empuje fuerte al alcanzar al jugador
        if (dist <= attackRange && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + attackCooldown;
            Vector3 pushDir = (dist > 0.01f ? toPlayer / dist : moveDir) + spc.CurrentUpDirection * 0.4f;
            spc.ApplyExternalPush(pushDir.normalized * strongPushForce);
            spc.AddCameraShake(0.45f, 0.45f);
            if (AnxietyManager.Instance != null)
                AnxietyManager.Instance.AddAnxiety(attackAnxiety);
        }

        // 4. Arrastrarse/moverse por piso, paredes y techo (agnóstico a gravedad)
        float speed = isRunning ? runSpeed : walkSpeed;
        Crawl6D(speed * dt, toPlayer);

        if (moveDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir, surfaceNormal);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 6f);
        }
    }

    void Crawl6D(float stepDist, Vector3 toPlayer)
    {
        Vector3 pos = transform.position;

        // A) Pared o techo delante -> trepar a esa nueva superficie
        if (Physics.Raycast(pos + surfaceNormal * 0.4f, moveDir, out RaycastHit frontHit, stepDist + 0.6f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = frontHit.normal;
            transform.position = frontHit.point + surfaceNormal * surfaceOffset;
            Vector3 nextDir = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
            moveDir = nextDir.sqrMagnitude > 0.01f ? nextDir.normalized : Vector3.ProjectOnPlane(moveDir, surfaceNormal).normalized;
            return;
        }

        Vector3 nextPos = pos + moveDir * stepDist;

        // B) Seguir pegado a la superficie actual
        if (Physics.Raycast(nextPos + surfaceNormal * 0.45f, -surfaceNormal, out RaycastHit downHit, 1.2f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = Vector3.Slerp(surfaceNormal, downHit.normal, 0.45f).normalized;
            transform.position = downHit.point + surfaceNormal * surfaceOffset;
            return;
        }

        // C) Doblar esquina / borde exterior hacia la siguiente cara (ej. cruzar una puerta hacia otra sala o subir al techo)
        Vector3 wrapOrigin = nextPos - surfaceNormal * 0.45f;
        if (Physics.Raycast(wrapOrigin, -moveDir, out RaycastHit edgeHit, 1.1f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = edgeHit.normal;
            transform.position = edgeHit.point + surfaceNormal * surfaceOffset;
            Vector3 nextDir = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
            moveDir = nextDir.sqrMagnitude > 0.01f ? nextDir.normalized : Vector3.Cross(surfaceNormal, Vector3.up).normalized;
            return;
        }

        // D) Si hay una abertura abierta hacia el jugador (puerta 3D), cruzar directamente hacia la siguiente superficie
        transform.position = nextPos;
    }
}
