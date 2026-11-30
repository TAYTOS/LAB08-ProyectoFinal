using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD: Gatito Tétrico (usa Assets/Prefabs/Gato tetrico/Zombie Walk.prefab).
/// - Camina por suelos, paredes y techo (movimiento 6D agnóstico a la gravedad).
/// - Hace wandering, de vez en cuando busca a sus semejantes y otras veces se aleja de ellos.
/// - El jugador puede hacerle PET (tecla E), lo cual aumenta su favoritismo hacia el jugador;
///   dependiendo del favoritismo puede decidir seguirlo o no.
/// - Cuando el jugador está bajo los efectos de cualquier pastilla, el gatito adopta actitud hostil,
///   crece de tamaño e intenta atacar al jugador o a las Hadas Madrinas.
/// - Su velocidad hostil es solo un poco acelerada y disminuye conforme aumenta su tamaño.
/// </summary>
public class GatitoTetrico : MonoBehaviour
{
    public const string TipoEntidad = "NEUTRAL";
    public static readonly List<GatitoTetrico> ActiveGatitos = new List<GatitoTetrico>();

    private enum CatMood
    {
        Wandering,
        SeekPeers,
        AvoidPeers,
        FollowPlayer
    }

    [Header("Movimiento 6D (Suelo, Paredes y Techo)")]
    public float baseMoveSpeed = 2.4f;
    public float hostileSpeedBoost = 1.28f;
    public float surfaceOffset = 0.04f;
    public float peerDetectRadius = 22f;

    [Header("Interacción PET y Favoritismo")]
    [Range(0f, 100f)] public float playerFavoritism = 0f;
    public float petCooldown = 1.2f;

    [Header("Modo Hostil (Jugador bajo efectos de Pastillas)")]
    public float maxHostileScale = 2.4f;
    public float growSpeed = 0.45f;
    public float shrinkSpeed = 0.65f;
    public float attackRange = 2.1f;
    public float attackCooldown = 1.5f;
    public float playerAttackAnxiety = 20f;
    public float fairyAttackAnxiety = 48f;

    public bool IsHostile { get; private set; }
    public bool IsFollowingPlayer => currentMood == CatMood.FollowPlayer && !IsHostile;
    public float CurrentScaleMultiplier => currentScaleMultiplier;

    private EnemyHealth health;
    private Vector3 surfaceNormal = Vector3.up;
    private Vector3 moveDir = Vector3.forward;
    private Vector3 baseLocalScale = Vector3.one;
    private float baseFootOffset = 0.02f;
    private float currentScaleMultiplier = 1f;
    private float wanderPhase;
    private float moodTimer;
    private float followDecisionTimer;
    private float nextPetTime;
    private float nextAttackTime;
    private float nextSurfaceChangeTime;
    private CatMood currentMood = CatMood.Wandering;
    private bool wasHostileVisual;

    private readonly List<Renderer> catRenderers = new List<Renderer>();
    private readonly List<Color> originalColors = new List<Color>();

    private const int RoomLayerMask = 1 << 6;

    public static GatitoTetrico Create(Vector3 spawnPos, GameObject modelPrefab, Vector3 initialUpNormal, Transform parent = null)
    {
        Vector3 normal = initialUpNormal.sqrMagnitude > 0.01f ? initialUpNormal.normalized : Vector3.up;
        Quaternion initRot = Quaternion.FromToRotation(Vector3.up, normal);

        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, initRot, parent);
            root.name = "GatitoTetrico";
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);
            foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (UnityEngine.AI.NavMeshAgent nav in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true))
                if (nav != null) nav.enabled = false;
            foreach (CharacterController cc in root.GetComponentsInChildren<CharacterController>(true)) Destroy(cc);
            foreach (Animator anim in root.GetComponentsInChildren<Animator>(true)) anim.applyRootMotion = false;

            // Normalizar tamaño a un gatito (~0.80m)
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) root.transform.localScale *= (0.80f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "GatitoTetrico";
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(spawnPos, initRot);
            root.transform.localScale = new Vector3(0.45f, 0.38f, 0.65f);
        }

        // Calcular desplazamiento exacto desde el pivote hasta las patas según surfaceNormal
        float computedFootOffset = 0.02f;
        Renderer[] finalRends = root.GetComponentsInChildren<Renderer>(true);
        if (finalRends != null && finalRends.Length > 0)
        {
            Bounds fb = finalRends[0].bounds;
            for (int i = 1; i < finalRends.Length; i++) fb.Encapsulate(finalRends[i].bounds);
            float minProj = float.MaxValue;
            Vector3 c = fb.center;
            Vector3 e = fb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 corner = c + new Vector3(sx * e.x, sy * e.y, sz * e.z);
                        float proj = Vector3.Dot(corner - root.transform.position, normal);
                        if (proj < minProj) minProj = proj;
                    }
            if (minProj < float.MaxValue * 0.5f)
            {
                computedFootOffset = Mathf.Clamp(-minProj + 0.02f, 0.02f, 0.85f);
                root.transform.position = spawnPos + normal * computedFootOffset;
            }
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) c.isTrigger = true;
        if (root.GetComponentInChildren<Collider>() == null)
        {
            SphereCollider sc = root.AddComponent<SphereCollider>();
            sc.isTrigger = true;
            sc.radius = 0.55f;
            sc.center = Vector3.up * 0.45f;
        }

        GatitoTetrico cat = root.AddComponent<GatitoTetrico>();
        cat.surfaceNormal = normal;
        cat.baseLocalScale = root.transform.localScale;
        cat.baseFootOffset = computedFootOffset;
        // Crecimiento hostil exacto hasta el tamaño del jugador (~1.85m - 2.0m sobre base 0.80m)
        float playerHeight = 1.9f;
        if (SimplePlayerController.Instance != null)
        {
            CharacterController pcc = SimplePlayerController.Instance.GetComponent<CharacterController>();
            if (pcc != null && pcc.height > 0.5f)
                playerHeight = pcc.height * Mathf.Abs(SimplePlayerController.Instance.transform.localScale.y);
        }
        cat.maxHostileScale = Mathf.Clamp(playerHeight / 0.80f, 1.8f, 2.6f);
        cat.CacheRendererColors();

        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, false);

        return cat;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 60f;
        wanderPhase = Random.Range(0f, 100f);
        moodTimer = Random.Range(4f, 9f);
        followDecisionTimer = Random.Range(6f, 12f);
        moveDir = Vector3.ProjectOnPlane(Random.onUnitSphere, surfaceNormal);
        if (moveDir.sqrMagnitude < 0.01f) moveDir = Vector3.forward;
        moveDir.Normalize();
    }

    void OnEnable()
    {
        if (!ActiveGatitos.Contains(this)) ActiveGatitos.Add(this);
    }

    void OnDisable()
    {
        ActiveGatitos.Remove(this);
    }

    void OnDestroy()
    {
        ActiveGatitos.Remove(this);
    }

    void CacheRendererColors()
    {
        catRenderers.Clear();
        originalColors.Clear();
        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            if (rends[i] == null || rends[i].material == null) continue;
            catRenderers.Add(rends[i]);
            Material m = rends[i].material;
            if (m.HasProperty("_BaseColor")) originalColors.Add(m.GetColor("_BaseColor"));
            else if (m.HasProperty("_Color")) originalColors.Add(m.color);
            else originalColors.Add(Color.white);
        }
    }

    void ApplyHostileVisual(bool hostile)
    {
        if (hostile == wasHostileVisual) return;
        wasHostileVisual = hostile;
        Color hostileTint = new Color(0.55f, 0.08f, 0.12f, 1f);
        for (int i = 0; i < catRenderers.Count; i++)
        {
            if (catRenderers[i] == null || catRenderers[i].material == null) continue;
            Material m = catRenderers[i].material;
            Color targetColor = hostile ? Color.Lerp(originalColors[i], hostileTint, 0.65f) : originalColors[i];
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", targetColor);
            if (m.HasProperty("_Color")) m.color = targetColor;
        }
    }

    /// <summary>
    /// Permite al jugador acariciar (PET) al gatito para subir su favoritismo.
    /// </summary>
    public bool TryPet(Transform player)
    {
        if (IsHostile)
        {
            if (AnxietyUI.Instance != null)
                AnxietyUI.Instance.MostrarNotificacionTrauma("El Gatito Tétrico está agresivo por las pastillas... ¡no te deja acariciarlo!", new Color(1f, 0.35f, 0.35f));
            return false;
        }
        if (Time.time < nextPetTime) return false;

        nextPetTime = Time.time + petCooldown;
        playerFavoritism = Mathf.Clamp(playerFavoritism + Random.Range(22f, 32f), 0f, 100f);

        // Acariciar calma ligeramente al jugador
        if (AnxietyManager.Instance != null)
            AnxietyManager.Instance.Calm(4f);

        // Decidir si empieza a seguir al jugador según su favoritismo
        bool decidedFollow = EvaluateFollowDecision();

        if (AnxietyUI.Instance != null)
        {
            string msg = decidedFollow
                ? $"Acariciaste al Gatito Tétrico (Favoritismo: {playerFavoritism:0}%) · ¡Decidió seguirte!"
                : $"Acariciaste al Gatito Tétrico (Favoritismo: {playerFavoritism:0}%)";
            AnxietyUI.Instance.MostrarNotificacionTrauma(msg, new Color(0.82f, 0.72f, 1f));
        }

        // Voltear brevemente a mirar al jugador
        if (player != null)
        {
            Vector3 look = Vector3.ProjectOnPlane(player.position - transform.position, surfaceNormal);
            if (look.sqrMagnitude > 0.01f) moveDir = look.normalized;
        }

        return true;
    }

    bool EvaluateFollowDecision()
    {
        if (playerFavoritism < 35f) return false;
        float chance = Mathf.Clamp01((playerFavoritism - 20f) / 75f);
        if (Random.value <= chance)
        {
            currentMood = CatMood.FollowPlayer;
            moodTimer = Random.Range(14f, 26f);
            return true;
        }
        return false;
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        // 1. Evaluar si el jugador está bajo efectos de pastillas -> actitud hostil y crecimiento
        bool playerOnPills = PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsAnyPillActive;
        IsHostile = playerOnPills;
        ApplyHostileVisual(IsHostile);

        float targetScale = IsHostile ? maxHostileScale : 1f;
        float scaleRate = IsHostile ? growSpeed : shrinkSpeed;
        currentScaleMultiplier = Mathf.MoveTowards(currentScaleMultiplier, targetScale, scaleRate * dt);
        transform.localScale = baseLocalScale * currentScaleMultiplier;

        // 2. Calcular dirección deseada y velocidad según estado
        Vector3 desiredDir = moveDir;
        float speed;

        if (IsHostile && SafeRoomProtection.TryGetRetreatTarget(transform.position, out Vector3 retreat))
        {
            desiredDir = retreat - transform.position;
            speed = baseMoveSpeed;
        }
        else if (IsHostile)
        {
            // Movimiento solo un poco acelerado, y DISMINUYE conforme crece de tamaño
            float sizeProgress = Mathf.InverseLerp(1f, Mathf.Max(1.05f, maxHostileScale), currentScaleMultiplier);
            float sizeSlowdown = Mathf.Lerp(1.0f, 0.62f, sizeProgress);
            speed = baseMoveSpeed * hostileSpeedBoost * sizeSlowdown;

            if (TryGetHostileTarget(out Vector3 targetPos, out HadaMadrina targetFairy, out bool isPlayerTarget))
            {
                Vector3 toTarget = targetPos - transform.position;
                float dist = toTarget.magnitude;
                Vector3 planar = Vector3.ProjectOnPlane(toTarget, surfaceNormal);
                if (planar.sqrMagnitude > 0.01f) desiredDir = planar.normalized;

                // Ataque al jugador o a las hadas
                float reach = attackRange * Mathf.Lerp(1f, 1.35f, sizeProgress);
                if (dist <= reach && Time.time >= nextAttackTime)
                {
                    nextAttackTime = Time.time + attackCooldown;
                    if (isPlayerTarget && !SafeRoomProtection.ProtectsPlayer)
                    {
                        // Los ataques del Gatito Tétrico ignoran efectos, buffs y debuffs
                        if (AnxietyManager.Instance != null)
                            AnxietyManager.Instance.AddAnxiety(playerAttackAnxiety, AnxietySource.Entity, true);
                        if (SimplePlayerController.Instance != null)
                        {
                            Vector3 pushDir = (targetPos - transform.position).normalized + SimplePlayerController.Instance.CurrentUpDirection * 0.25f;
                            SimplePlayerController.Instance.ApplyExternalPush(pushDir.normalized * 12.5f);
                            SimplePlayerController.Instance.AddCameraShake(0.28f, 0.28f);
                        }
                    }
                    else if (targetFairy != null)
                    {
                        targetFairy.fairyAnxiety = Mathf.Min(targetFairy.maxFairyAnxiety, targetFairy.fairyAnxiety + fairyAttackAnxiety);
                    }
                }
            }
            else
            {
                desiredDir = ComputeWanderingDirection(dt);
            }
        }
        else
        {
            speed = baseMoveSpeed;
            UpdateFelineMood(dt);
            desiredDir = ComputeNeutralDirection(dt);
        }

        // 3. Desplazamiento 6D pegado a suelos, paredes y techos
        StepSurfaceCrawl6D(desiredDir, speed, dt);
    }

    void UpdateFelineMood(float dt)
    {
        moodTimer -= dt;
        followDecisionTimer -= dt;

        if (followDecisionTimer <= 0f)
        {
            followDecisionTimer = Random.Range(8f, 16f);
            if (currentMood != CatMood.FollowPlayer && playerFavoritism >= 35f)
            {
                if (EvaluateFollowDecision()) return;
            }
        }

        if (moodTimer <= 0f)
        {
            // Alternar entre wandering, buscar semejantes, alejarse de semejantes o seguir al jugador
            if (currentMood == CatMood.FollowPlayer && Random.value < 0.45f)
            {
                // Como buen gato, a veces deja de seguir un rato para explorar solo
                currentMood = CatMood.Wandering;
                moodTimer = Random.Range(6f, 12f);
                return;
            }

            float roll = Random.value;
            if (playerFavoritism >= 50f && roll < 0.35f)
            {
                currentMood = CatMood.FollowPlayer;
                moodTimer = Random.Range(12f, 22f);
            }
            else if (roll < 0.62f)
            {
                currentMood = CatMood.Wandering;
                moodTimer = Random.Range(6f, 12f);
            }
            else if (roll < 0.82f)
            {
                currentMood = CatMood.SeekPeers;
                moodTimer = Random.Range(5f, 10f);
            }
            else
            {
                currentMood = CatMood.AvoidPeers;
                moodTimer = Random.Range(4f, 9f);
            }
        }
    }

    Vector3 ComputeWanderingDirection(float dt)
    {
        wanderPhase += dt * 0.8f;
        float turn = (Mathf.PerlinNoise(wanderPhase, GetInstanceID() * 0.13f) - 0.5f) * 2.2f;
        return Quaternion.AngleAxis(turn * 75f * dt, surfaceNormal) * moveDir;
    }

    Vector3 ComputeNeutralDirection(float dt)
    {
        Vector3 pos = transform.position;

        if (currentMood == CatMood.FollowPlayer && SimplePlayerController.Instance != null)
        {
            Vector3 toPlayer = SimplePlayerController.Instance.transform.position - pos;
            float distSq = toPlayer.sqrMagnitude;
            if (distSq > 6.25f) // > 2.5m: acercarse
            {
                Vector3 planar = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
                if (planar.sqrMagnitude > 0.01f) return planar.normalized;
            }
            else
            {
                // Cerca del jugador: rondar suavemente a su alrededor
                return ComputeWanderingDirection(dt);
            }
        }

        if (currentMood == CatMood.SeekPeers || currentMood == CatMood.AvoidPeers)
        {
            GatitoTetrico nearestPeer = null;
            float bestSq = peerDetectRadius * peerDetectRadius;
            for (int i = 0; i < ActiveGatitos.Count; i++)
            {
                GatitoTetrico other = ActiveGatitos[i];
                if (other == null || other == this) continue;
                float dSq = (other.transform.position - pos).sqrMagnitude;
                if (dSq < bestSq) { bestSq = dSq; nearestPeer = other; }
            }

            if (nearestPeer != null)
            {
                Vector3 diff = nearestPeer.transform.position - pos;
                if (currentMood == CatMood.SeekPeers && bestSq > 3.2f)
                {
                    Vector3 planar = Vector3.ProjectOnPlane(diff, surfaceNormal);
                    if (planar.sqrMagnitude > 0.01f) return planar.normalized;
                }
                else if (currentMood == CatMood.AvoidPeers && bestSq < 144f)
                {
                    Vector3 planar = Vector3.ProjectOnPlane(-diff, surfaceNormal);
                    if (planar.sqrMagnitude > 0.01f) return planar.normalized;
                }
            }
        }

        return ComputeWanderingDirection(dt);
    }

    bool TryGetHostileTarget(out Vector3 targetPos, out HadaMadrina targetFairy, out bool isPlayerTarget)
    {
        targetPos = Vector3.zero;
        targetFairy = null;
        isPlayerTarget = false;

        Vector3 pos = transform.position;
        float bestSq = 26f * 26f;

        if (SimplePlayerController.Instance != null)
        {
            Vector3 pPos = SimplePlayerController.Instance.transform.position;
            float dSq = (pPos - pos).sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                targetPos = pPos;
                isPlayerTarget = true;
            }
        }

        for (int i = 0; i < HadaMadrina.ActiveHadas.Count; i++)
        {
            HadaMadrina h = HadaMadrina.ActiveHadas[i];
            if (h == null) continue;
            float dSq = (h.transform.position - pos).sqrMagnitude;
            if (dSq < bestSq)
            {
                bestSq = dSq;
                targetPos = h.transform.position;
                targetFairy = h;
                isPlayerTarget = false;
            }
        }

        return isPlayerTarget || targetFairy != null;
    }

    void StepSurfaceCrawl6D(Vector3 desiredDir, float speed, float dt)
    {
        Vector3 proj = Vector3.ProjectOnPlane(desiredDir, surfaceNormal);
        if (proj.sqrMagnitude > 0.001f)
            moveDir = Vector3.Slerp(moveDir, proj.normalized, dt * 5f).normalized;
        else
            moveDir = Vector3.ProjectOnPlane(moveDir, surfaceNormal).normalized;

        if (moveDir.sqrMagnitude < 0.001f)
        {
            moveDir = Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        }

        float step = speed * dt;
        float scaledFoot = baseFootOffset * currentScaleMultiplier;
        float probeDist = 0.55f * currentScaleMultiplier + step;
        Vector3 bodyOrigin = transform.position + surfaceNormal * (0.38f * currentScaleMultiplier);

        // 1. Pared delante -> escalar suavemente a la nueva superficie (con cooldown para evitar rebote en esquinas)
        if (Time.time >= nextSurfaceChangeTime
            && Physics.Raycast(bodyOrigin, moveDir, out RaycastHit wallHit, probeDist, RoomLayerMask, QueryTriggerInteraction.Ignore)
            && Vector3.Dot(wallHit.normal, surfaceNormal) < 0.75f)
        {
            Vector3 prevNormal = surfaceNormal;
            surfaceNormal = wallHit.normal.normalized;
            Vector3 climbDir = Vector3.ProjectOnPlane(prevNormal, surfaceNormal);
            moveDir = climbDir.sqrMagnitude > 0.01f
                ? climbDir.normalized
                : Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            transform.position = wallHit.point + surfaceNormal * scaledFoot;
            nextSurfaceChangeTime = Time.time + 0.28f;
        }
        else
        {
            Vector3 nextPos = transform.position + moveDir * step;
            // 2. Mantenerse pegado a la superficie actual
            if (Physics.Raycast(nextPos + surfaceNormal * (0.75f * currentScaleMultiplier), -surfaceNormal, out RaycastHit floorHit, 1.9f * currentScaleMultiplier, RoomLayerMask, QueryTriggerInteraction.Ignore))
            {
                surfaceNormal = Vector3.Slerp(surfaceNormal, floorHit.normal, dt * 10f).normalized;
                Vector3 snapped = floorHit.point + surfaceNormal * scaledFoot;
                transform.position = Vector3.MoveTowards(transform.position, snapped, Mathf.Max(speed * 2.5f, 8f) * dt);
            }
            else if (Time.time >= nextSurfaceChangeTime)
            {
                // 3. Borde/esquina -> doblar alrededor del borde hacia la cara adyacente (usando prevNormal antes de sobrescribir)
                Vector3 wrapOrigin = nextPos - surfaceNormal * (0.35f * currentScaleMultiplier);
                if (Physics.Raycast(wrapOrigin, -moveDir, out RaycastHit wrapHit, 1.5f * currentScaleMultiplier, RoomLayerMask, QueryTriggerInteraction.Ignore)
                    && Vector3.Dot(wrapHit.normal, surfaceNormal) < 0.75f)
                {
                    Vector3 prevNormal = surfaceNormal;
                    surfaceNormal = wrapHit.normal.normalized;
                    Vector3 downDir = Vector3.ProjectOnPlane(-prevNormal, surfaceNormal);
                    moveDir = downDir.sqrMagnitude > 0.01f
                        ? downDir.normalized
                        : Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                    transform.position = wrapHit.point + surfaceNormal * scaledFoot;
                    nextSurfaceChangeTime = Time.time + 0.28f;
                }
                else
                {
                    // Sin superficie contigua (puerta/hueco): buscar piso relativo debajo para nunca flotar y girar
                    if (Physics.Raycast(transform.position + surfaceNormal * 0.8f, -surfaceNormal, out RaycastHit rescueHit, 10f, RoomLayerMask, QueryTriggerInteraction.Ignore))
                    {
                        surfaceNormal = rescueHit.normal.normalized;
                        transform.position = Vector3.MoveTowards(transform.position, rescueHit.point + surfaceNormal * scaledFoot, 12f * dt);
                    }
                    moveDir = Quaternion.AngleAxis(115f, surfaceNormal) * moveDir;
                }
            }
            else
            {
                moveDir = Quaternion.AngleAxis(90f, surfaceNormal) * moveDir;
            }
        }

        Vector3 forwardOnPlane = Vector3.ProjectOnPlane(moveDir, surfaceNormal);
        if (forwardOnPlane.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(forwardOnPlane.normalized, surfaceNormal);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 7f);
        }
    }
}
