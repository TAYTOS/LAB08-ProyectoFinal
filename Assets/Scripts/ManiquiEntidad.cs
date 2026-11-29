using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD: Maniquí (usa modelo Goalkeeper Idle.fbx).
/// - Se genera por igual en las salas.
/// - Según la luminosidad del entorno toma característica de LUZ o de OSCURIDAD.
/// - LUZ: se acerca a zonas iluminadas y protege las fuentes de luz (CuadroDeLuz).
/// - OSCURIDAD: se aleja de zonas iluminadas y protege a las criaturas de la oscuridad (FantasmaCorrompido / FotonDeOscuridad).
/// - Dispara proyectiles que dañan a entidades objetivo; si el objetivo es el jugador, le sube ansiedad.
/// - Normalmente NO da ansiedad al jugador solo por acercarse (ni luz ni oscuridad).
/// - 100 HP. Al morir genera un MONSTRUO (Horror_Tale_3_Tom.fbx).
/// </summary>
public class ManiquiEntidad : MonoBehaviour
{
    public static readonly List<ManiquiEntidad> ActiveManiquies = new List<ManiquiEntidad>();

    public bool IsLightAlignment { get; private set; }
    public float moveSpeed = 2.8f;
    public float shootRange = 12f;
    public float shootCooldown = 2.4f;
    public float projectileSpeed = 13f;
    public float projectileDamageToEntities = 18f;
    public float projectileAnxietyToPlayer = 12f;

    private EnemyHealth health;
    private float nextShootTime;
    private float provokedUntil;
    private Vector3 patrolTarget;
    private float nextPatrolPick;
    private Vector3 surfaceNormal = Vector3.up;
    private bool spawnedMonsterOnDeath = false;

    public static ManiquiEntidad Create(Vector3 spawnPos, GameObject modelPrefab, bool isLight, Vector3 upNormal, Transform parent = null)
    {
        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, Quaternion.identity, parent);
            root.name = isLight ? "Maniqui_Luz" : "Maniqui_Oscuridad";
            // Eliminar cámaras/listeners que pudiera traer el FBX
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);

            // Normalizar tamaño a ~1.85m de alto
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) root.transform.localScale *= (1.85f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = isLight ? "Maniqui_Luz" : "Maniqui_Oscuridad";
            root.transform.SetParent(parent, false);
            root.transform.position = spawnPos;
            root.transform.localScale = new Vector3(0.75f, 0.95f, 0.75f);
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) c.isTrigger = true;
        if (root.GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            cc.height = 1.8f;
            cc.radius = 0.45f;
            cc.center = Vector3.up * 0.9f;
        }

        ManiquiEntidad m = root.AddComponent<ManiquiEntidad>();
        m.IsLightAlignment = isLight;
        m.surfaceNormal = upNormal.sqrMagnitude > 0.01f ? upNormal.normalized : Vector3.up;
        m.ApplyAlignmentVisuals();

        // Registrar como NO hostil para que acercarse al Maniquí nunca sume ansiedad automática por proximidad
        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, false);

        return m;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 100f;
        health.OnDeath += HandleDeathSpawnMonster;
        patrolTarget = transform.position;
    }

    void OnEnable()
    {
        if (!ActiveManiquies.Contains(this)) ActiveManiquies.Add(this);
    }

    void OnDisable()
    {
        ActiveManiquies.Remove(this);
    }

    void OnDestroy()
    {
        ActiveManiquies.Remove(this);
        if (health != null) health.OnDeath -= HandleDeathSpawnMonster;
    }

    public void ReceiveProjectileImpact()
    {
        // Si el jugador lo ataca, responde disparándole durante 10s
        provokedUntil = Time.time + 10f;
    }

    void ApplyAlignmentVisuals()
    {
        Color tint = IsLightAlignment
            ? new Color(0.95f, 0.94f, 0.86f, 1f)
            : new Color(0.12f, 0.10f, 0.16f, 1f);
        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null) continue;
            Material[] mats = rends[i].materials;
            for (int j = 0; j < mats.Length; j++)
            {
                if (mats[j] == null) continue;
                if (mats[j].HasProperty("_BaseColor")) mats[j].SetColor("_BaseColor", tint);
                if (mats[j].HasProperty("_Color")) mats[j].color = tint;
            }
        }
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        // 1. Elegir posición objetivo según alineación (LUZ cerca de CuadroDeLuz / OSCURIDAD lejos de luz y cerca de criaturas oscuras)
        if (Time.time >= nextPatrolPick)
        {
            nextPatrolPick = Time.time + Random.Range(3.5f, 6.5f);
            PickAlignmentDestination();
        }

        // 2. Desplazarse suavemente pegado al plano del suelo real sin atravesar muros
        Vector3 toGoal = patrolTarget - transform.position;
        Vector3 planar = Vector3.ProjectOnPlane(toGoal, surfaceNormal);
        if (planar.sqrMagnitude > 0.6f)
        {
            Vector3 dir = planar.normalized;
            if (!Physics.Raycast(transform.position + surfaceNormal * 0.8f, dir, 0.9f, 1 << 6, QueryTriggerInteraction.Ignore))
            {
                transform.position += dir * (moveSpeed * dt);
            }
            Quaternion rot = Quaternion.LookRotation(dir, surfaceNormal);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, dt * 5f);
        }

        // 3. Buscar objetivo para disparar (protegiendo luz / oscuridad, o respondiendo si fue provocado)
        if (Time.time >= nextShootTime)
        {
            if (TryFindDefenseTarget(out Vector3 targetPos, out bool isPlayerTarget))
            {
                nextShootTime = Time.time + shootCooldown;
                Vector3 origin = transform.position + surfaceNormal * 1.2f;
                Vector3 dir = (targetPos - origin).normalized;
                Color boltColor = IsLightAlignment ? new Color(1f, 0.95f, 0.65f) : new Color(0.55f, 0.15f, 0.85f);
                ManiquiProjectile.Spawn(origin, dir, projectileSpeed, projectileDamageToEntities, projectileAnxietyToPlayer, boltColor, gameObject);

                Vector3 lookPlanar = Vector3.ProjectOnPlane(dir, surfaceNormal);
                if (lookPlanar.sqrMagnitude > 0.01f)
                    transform.rotation = Quaternion.LookRotation(lookPlanar.normalized, surfaceNormal);
            }
        }
    }

    void PickAlignmentDestination()
    {
        Vector3 pos = transform.position;
        if (IsLightAlignment)
        {
            // Acercarse al CuadroDeLuz más cercano para protegerlo
            CuadroDeLuz best = null;
            float bestSq = 400f;
            for (int i = 0; i < CuadroDeLuz.ActiveCuadros.Count; i++)
            {
                CuadroDeLuz c = CuadroDeLuz.ActiveCuadros[i];
                if (c == null) continue;
                float dSq = (c.transform.position - pos).sqrMagnitude;
                if (dSq < bestSq) { bestSq = dSq; best = c; }
            }
            if (best != null)
            {
                Vector3 underLight = best.transform.position;
                Vector3 offset = Vector3.ProjectOnPlane(Random.onUnitSphere * 2.5f, surfaceNormal);
                patrolTarget = pos + Vector3.ProjectOnPlane(underLight - pos, surfaceNormal) + offset;
                return;
            }
        }
        else
        {
            // Alejarse de los Cuadros de Luz cercanos y acercarse a criaturas de la oscuridad
            Vector3 fleeLight = Vector3.zero;
            for (int i = 0; i < CuadroDeLuz.ActiveCuadros.Count; i++)
            {
                CuadroDeLuz c = CuadroDeLuz.ActiveCuadros[i];
                if (c == null || !c.IsLit) continue;
                Vector3 away = pos - c.transform.position;
                if (away.sqrMagnitude < 100f && away.sqrMagnitude > 0.01f)
                    fleeLight += away.normalized * 4f;
            }
            if (fleeLight.sqrMagnitude > 0.1f)
            {
                patrolTarget = pos + Vector3.ProjectOnPlane(fleeLight, surfaceNormal);
                return;
            }
            if (FotonDeOscuridad.ActiveFotones.Count > 0)
            {
                FotonDeOscuridad f = FotonDeOscuridad.ActiveFotones[Random.Range(0, FotonDeOscuridad.ActiveFotones.Count)];
                if (f != null && (f.transform.position - pos).sqrMagnitude < 400f)
                {
                    patrolTarget = pos + Vector3.ProjectOnPlane(f.transform.position - pos, surfaceNormal);
                    return;
                }
            }
        }

        patrolTarget = pos + Vector3.ProjectOnPlane(Random.onUnitSphere * 4.5f, surfaceNormal);
    }

    bool TryFindDefenseTarget(out Vector3 targetPos, out bool isPlayerTarget)
    {
        targetPos = Vector3.zero;
        isPlayerTarget = false;
        Vector3 pos = transform.position;
        float rangeSq = shootRange * shootRange;

        // A) Defenderse de un Monstruo cercano
        for (int i = 0; i < MonstruoEntidad.ActiveMonstruos.Count; i++)
        {
            MonstruoEntidad mon = MonstruoEntidad.ActiveMonstruos[i];
            if (mon == null) continue;
            if ((mon.transform.position - pos).sqrMagnitude <= rangeSq)
            {
                targetPos = mon.transform.position + Vector3.up * 0.9f;
                return true;
            }
        }

        // B) Si es de LUZ: disparar a Ciempiés que amenacen Cuadros de Luz cercanos
        if (IsLightAlignment)
        {
            for (int i = 0; i < CienpiesEnjambre.ActiveCienpies.Count; i++)
            {
                CienpiesEnjambre c = CienpiesEnjambre.ActiveCienpies[i];
                if (c == null) continue;
                if ((c.transform.position - pos).sqrMagnitude <= rangeSq)
                {
                    targetPos = c.transform.position;
                    return true;
                }
            }
        }

        // C) Si fue provocado por el jugador (o si es de OSCURIDAD y el jugador alumbra con linterna cerca de criaturas oscuras)
        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc != null)
        {
            float pDistSq = (spc.transform.position - pos).sqrMagnitude;
            bool playerThreatensProtected = !IsLightAlignment && spc.IsFlashlightOn && pDistSq <= 81f;
            if ((Time.time < provokedUntil || playerThreatensProtected) && pDistSq <= rangeSq)
            {
                targetPos = spc.transform.position + spc.CurrentUpDirection * 0.8f;
                isPlayerTarget = true;
                return true;
            }
        }

        return false;
    }

    void HandleDeathSpawnMonster()
    {
        if (spawnedMonsterOnDeath) return;
        spawnedMonsterOnDeath = true;

        GameObject monsterPrefab = ProceduralLevelGenerator.Instance != null
            ? ProceduralLevelGenerator.Instance.ResolveMonstruoPrefab()
            : null;
        MonstruoEntidad.Create(transform.position, monsterPrefab, surfaceNormal, null);
    }
}

public class ManiquiProjectile : MonoBehaviour
{
    private Vector3 direction;
    private float speed;
    private float entityDamage;
    private float playerAnxiety;
    private GameObject owner;
    private float destroyAt;
    private Material mat;

    public static void Spawn(Vector3 origin, Vector3 dir, float speed, float entityDmg, float playerAnx, Color color, GameObject owner)
    {
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "ManiquiProjectile";
        Destroy(orb.GetComponent<Collider>());
        orb.transform.position = origin;
        orb.transform.localScale = Vector3.one * 0.28f;

        ManiquiProjectile p = orb.AddComponent<ManiquiProjectile>();
        p.direction = dir.normalized;
        p.speed = speed;
        p.entityDamage = entityDmg;
        p.playerAnxiety = playerAnx;
        p.owner = owner;
        p.destroyAt = Time.time + 2.8f;

        Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        p.mat = new Material(s);
        if (p.mat.HasProperty("_BaseColor")) p.mat.SetColor("_BaseColor", color);
        if (p.mat.HasProperty("_Color")) p.mat.color = color;
        orb.GetComponent<Renderer>().sharedMaterial = p.mat;
    }

    void OnDestroy()
    {
        if (mat != null) Destroy(mat);
    }

    void Update()
    {
        if (Time.time >= destroyAt) { Destroy(gameObject); return; }
        float step = speed * Time.deltaTime;

        if (Physics.SphereCast(transform.position, 0.25f, direction, out RaycastHit hit, step + 0.1f, ~0, QueryTriggerInteraction.Collide))
        {
            if (owner != null && (hit.transform.gameObject == owner || hit.transform.IsChildOf(owner.transform)))
            {
                transform.position += direction * step;
                return;
            }

            if (hit.transform.CompareTag("Player"))
            {
                if (AnxietyManager.Instance != null)
                    AnxietyManager.Instance.AddAnxiety(playerAnxiety);
                if (SimplePlayerController.Instance != null)
                    SimplePlayerController.Instance.AddCameraShake(0.18f, 0.22f);
                Destroy(gameObject);
                return;
            }

            EnemyHealth eh = hit.collider.GetComponentInParent<EnemyHealth>();
            if (eh != null && eh.GetComponent<ManiquiEntidad>() == null)
            {
                eh.TakeDamage(entityDamage, hit.point);
                Destroy(gameObject);
                return;
            }

            if (hit.collider.gameObject.layer == 6 && !hit.collider.isTrigger)
            {
                Destroy(gameObject);
                return;
            }
        }

        transform.position += direction * step;
    }
}
