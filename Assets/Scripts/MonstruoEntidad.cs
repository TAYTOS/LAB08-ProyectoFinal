using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD: Monstruo (usa modelo scary-monster / Horror_Tale_3_Tom.fbx).
/// - Aparece en zonas oscuras y gigantescas solo por Rugido/Infestación, o al morir un Maniquí.
/// - Drena la sanidad mental (sube ansiedad) del jugador al acercarse.
/// - Prefiere atacar a los Maniquíes cercanos (tanto de LUZ como de OSCURIDAD).
/// - Si el jugador lo provoca, lo ataca y lo empuja.
/// - 200 HP.
/// </summary>
public class MonstruoEntidad : MonoBehaviour
{
    public static readonly List<MonstruoEntidad> ActiveMonstruos = new List<MonstruoEntidad>();

    [Header("Comportamiento y Combate")]
    public float moveSpeed = 3.8f;
    public float chaseSpeed = 5.4f;
    public float sanityDrainRadius = 7.0f;
    public float maxSanityDrainPerSecond = 24f;
    public float attackRange = 2.2f;
    public float attackCooldown = 1.3f;
    public float damageToManiqui = 28f;
    public float playerPushForce = 28f;
    public float playerHitAnxiety = 16f;

    private EnemyHealth health;
    private Vector3 surfaceNormal = Vector3.up;
    private float provokedUntil = 0f;
    private float nextAttackTime = 0f;
    private float nextWanderTime = 0f;
    private Vector3 wanderDir = Vector3.forward;

    public static MonstruoEntidad Create(Vector3 spawnPos, GameObject modelPrefab, Vector3 upNormal, Transform parent = null)
    {
        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, Quaternion.identity, parent);
            root.name = "Monstruo_Scary";
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);

            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) root.transform.localScale *= (2.4f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "Monstruo_Scary";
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
            cc.height = 2.3f;
            cc.radius = 0.65f;
            cc.center = Vector3.up * 1.15f;
        }

        MonstruoEntidad mon = root.AddComponent<MonstruoEntidad>();
        mon.surfaceNormal = upNormal.sqrMagnitude > 0.01f ? upNormal.normalized : Vector3.up;

        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, true);

        return mon;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 200f;
    }

    void OnEnable()
    {
        if (!ActiveMonstruos.Contains(this)) ActiveMonstruos.Add(this);
    }

    void OnDisable()
    {
        ActiveMonstruos.Remove(this);
    }

    void OnDestroy()
    {
        ActiveMonstruos.Remove(this);
    }

    public void ReceiveProjectileImpact()
    {
        // El jugador lo provocó -> perseguirlo y empujarlo durante 15s
        provokedUntil = Time.time + 15f;
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 pos = transform.position;
        SimplePlayerController spc = SimplePlayerController.Instance;

        // 1. Drenar sanidad mental (subir ansiedad) del jugador al acercarse
        if (spc != null && AnxietyManager.Instance != null)
        {
            float pDist = Vector3.Distance(pos, spc.transform.position);
            if (pDist <= sanityDrainRadius)
            {
                float factor = Mathf.Clamp01(1f - pDist / sanityDrainRadius);
                AnxietyManager.Instance.AddAnxiety(Mathf.Lerp(6f, maxSanityDrainPerSecond, factor) * dt, AnxietySource.Entity);
            }
        }

        // 2. Priorizar atacar Maniquíes cercanos (luz y oscuridad), salvo que el jugador lo haya provocado
        ManiquiEntidad nearestManiqui = FindNearestManiqui(24f);
        Vector3 moveTarget = Vector3.zero;
        bool hasTarget = false;
        float currentSpeed = moveSpeed;

        if (Time.time < provokedUntil && spc != null)
        {
            // Provocado por el jugador: perseguir, atacar y empujar
            moveTarget = spc.transform.position;
            hasTarget = true;
            currentSpeed = chaseSpeed;

            if (Vector3.Distance(pos, spc.transform.position) <= attackRange && Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                Vector3 pushDir = (spc.transform.position - pos);
                pushDir = (pushDir.sqrMagnitude > 0.01f ? pushDir.normalized : transform.forward) + spc.CurrentUpDirection * 0.35f;
                spc.ApplyExternalPush(pushDir.normalized * playerPushForce);
                spc.AddCameraShake(0.32f, 0.35f);
                if (AnxietyManager.Instance != null) AnxietyManager.Instance.AddAnxiety(playerHitAnxiety, AnxietySource.Entity);
            }
        }
        else if (nearestManiqui != null)
        {
            // Prioridad: atacar Maniquíes (luz u oscuridad)
            moveTarget = nearestManiqui.transform.position;
            hasTarget = true;
            currentSpeed = chaseSpeed * 0.9f;

            if (Vector3.Distance(pos, nearestManiqui.transform.position) <= attackRange && Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                EnemyHealth mHp = nearestManiqui.GetComponent<EnemyHealth>();
                if (mHp != null) mHp.TakeDamage(damageToManiqui, nearestManiqui.transform.position);
            }
        }

        // 3. Movimiento suave sin atravesar paredes
        Vector3 dir;
        if (hasTarget)
        {
            Vector3 toTarget = moveTarget - pos;
            Vector3 planar = Vector3.ProjectOnPlane(toTarget, surfaceNormal);
            dir = planar.sqrMagnitude > 0.04f ? planar.normalized : toTarget.normalized;
        }
        else
        {
            if (Time.time >= nextWanderTime)
            {
                nextWanderTime = Time.time + Random.Range(2.5f, 5f);
                wanderDir = Vector3.ProjectOnPlane(Random.onUnitSphere, surfaceNormal).normalized;
            }
            dir = wanderDir;
        }

        if (dir.sqrMagnitude > 0.01f)
        {
            Vector3 nextPos = pos + dir * (currentSpeed * dt);
            bool wallAhead = Physics.Raycast(pos + surfaceNormal * 0.9f, dir, 1.0f, 1 << 6, QueryTriggerInteraction.Ignore);
            bool floorAhead = Physics.Raycast(nextPos + surfaceNormal * 1.0f, -surfaceNormal, out RaycastHit floorHit, 10f, 1 << 6, QueryTriggerInteraction.Ignore);
            if (!wallAhead && floorAhead)
            {
                transform.position = Vector3.MoveTowards(nextPos, floorHit.point + surfaceNormal * 0.05f, 16f * dt);
            }
            else
            {
                wanderDir = Quaternion.AngleAxis(110f, surfaceNormal) * dir;
            }
            Quaternion rot = Quaternion.LookRotation(dir, surfaceNormal);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, dt * 5f);
        }
        else if (Physics.Raycast(pos + surfaceNormal * 1.1f, -surfaceNormal, out RaycastHit idleFloorHit, 12f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            transform.position = Vector3.MoveTowards(pos, idleFloorHit.point + surfaceNormal * 0.05f, 14f * dt);
        }
    }

    ManiquiEntidad FindNearestManiqui(float maxRadius)
    {
        ManiquiEntidad best = null;
        float bestSq = maxRadius * maxRadius;
        Vector3 pos = transform.position;
        for (int i = ManiquiEntidad.ActiveManiquies.Count - 1; i >= 0; i--)
        {
            ManiquiEntidad m = ManiquiEntidad.ActiveManiquies[i];
            if (m == null) { ManiquiEntidad.ActiveManiquies.RemoveAt(i); continue; }
            float dSq = (m.transform.position - pos).sqrMagnitude;
            if (dSq < bestSq) { bestSq = dSq; best = m; }
        }
        return best;
    }
}
