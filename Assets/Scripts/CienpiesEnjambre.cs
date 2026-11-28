using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD: Ciempiés de Enjambre.
/// - Se genera en habitaciones estrechas o bastante grandes.
/// - Se arrastra por suelo, paredes y techo (100% agnóstico a la gravedad).
/// - No hace ningún tipo de daño al jugador, pero siempre busca juntarse con sus colegas.
/// - Solo genera ansiedad al jugador cuando hay más de 10 (> 10) en un radio de 5 metros.
/// - Tiene 1 de HP.
/// - Se aleja de las Hadas Madrinas y de los Fotones de Oscuridad.
/// - Los Cuadros de Luz los cazan; si hay más de 10 (> 10) en la misma habitación, se invierten los roles y cazan al Cuadro de Luz.
/// </summary>
public class CienpiesEnjambre : MonoBehaviour
{
    public static readonly List<CienpiesEnjambre> ActiveCienpies = new List<CienpiesEnjambre>();

    [Header("Movimiento 6D (Agnóstico a Gravedad)")]
    public float moveSpeed = 3.4f;
    public float huntSpeed = 4.6f;
    public float fleeSpeed = 4.8f;
    public float surfaceOffset = 0.14f;
    public int segmentCount = 5;
    public float segmentSpacing = 0.22f;

    [Header("Enjambre y Evasión")]
    public float colleagueCohesionRadius = 18f;
    public float colleagueSeparationRadius = 0.55f;
    public float hadaAvoidRadius = 8f;
    public float fotonAvoidRadius = 9f;
    public float cuadroDetectRadius = 11f;
    public float cuadroAttackRange = 1.8f;
    public float cuadroAttackDps = 6f;

    [Header("Reproducción, Crecimiento y Migración")]
    public bool isJuvenile = false;
    public float growthProgress = 1f;
    public float growthDuration = 20f;
    public float breedCooldown = 22f;
    public const int MaxActiveCienpies = 64;

    // Estado global del enjambre alrededor del jugador (> 10 en 5m => ansiedad)
    public static int PlayerNearbySwarmCount { get; private set; }
    private static int lastGlobalEvalFrame = -1;

    private Vector3 surfaceNormal = Vector3.up;
    private Vector3 moveDir = Vector3.forward;
    private float wanderPhase;
    private float nextSenseTime;
    private float nextBreedTime;
    private bool hasMigrationTarget;
    private Vector3 migrationTarget;
    private Vector3 cachedSteering = Vector3.zero;
    private bool isHuntingCuadro = false;
    private CuadroDeLuz huntedCuadro = null;

    private readonly List<Transform> bodySegments = new List<Transform>();
    private readonly List<Vector3> positionHistory = new List<Vector3>();
    private Material bodyMat;

    private const int RoomLayerMask = 1 << 6;

    public static CienpiesEnjambre Create(Vector3 spawnPos, Vector3 initialSurfaceNormal, Transform parent = null, bool startAsJuvenile = false)
    {
        GameObject root = new GameObject(startAsJuvenile ? "Cienpies_Pequeno" : "Cienpies_Enjambre");
        root.layer = 8;
        root.transform.SetParent(parent, false);
        root.transform.position = spawnPos;
        root.transform.localScale = startAsJuvenile ? Vector3.one * 0.45f : Vector3.one;

        SphereCollider sc = root.AddComponent<SphereCollider>();
        sc.isTrigger = true;
        sc.radius = 0.42f;

        EnemyHealth eh = root.AddComponent<EnemyHealth>();
        eh.maxHealth = 1f;
        eh.alturaBarra = 0.45f;

        CienpiesEnjambre c = root.AddComponent<CienpiesEnjambre>();
        c.surfaceNormal = initialSurfaceNormal.sqrMagnitude > 0.01f ? initialSurfaceNormal.normalized : Vector3.up;
        c.isJuvenile = startAsJuvenile;
        c.growthProgress = startAsJuvenile ? 0.45f : 1f;
        c.nextBreedTime = Time.time + Random.Range(12f, 24f);
        c.InitializeBody();
        if (startAsJuvenile) c.PickMigrationTarget();
        return c;
    }

    public static void SpawnColonyInRoom(
        Vector3 roomCenter, Bounds roomBounds, Transform parent, int minCount = 7, int maxCount = 14)
    {
        int count = Random.Range(minCount, maxCount + 1);
        Vector3[] candidateNormals = { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };

        for (int i = 0; i < count; i++)
        {
            Vector3 chosenNormal = candidateNormals[Random.Range(0, candidateNormals.Length)];
            Vector3 probeOrigin = new Vector3(
                Random.Range(roomBounds.min.x + 0.8f, Mathf.Max(roomBounds.min.x + 0.8f, roomBounds.max.x - 0.8f)),
                Random.Range(roomBounds.min.y + 0.6f, Mathf.Max(roomBounds.min.y + 0.6f, roomBounds.max.y - 0.6f)),
                Random.Range(roomBounds.min.z + 0.8f, Mathf.Max(roomBounds.min.z + 0.8f, roomBounds.max.z - 0.8f)));

            Vector3 spawnPos = roomCenter;
            Vector3 surfNorm = Vector3.up;
            if (Physics.Raycast(probeOrigin, -chosenNormal, out RaycastHit hit, 12f, RoomLayerMask, QueryTriggerInteraction.Ignore))
            {
                surfNorm = hit.normal;
                spawnPos = hit.point + surfNorm * 0.14f;
            }
            else if (Physics.Raycast(roomCenter, Vector3.down, out RaycastHit floorHit, 10f, RoomLayerMask, QueryTriggerInteraction.Ignore))
            {
                surfNorm = floorHit.normal;
                spawnPos = floorHit.point + surfNorm * 0.14f;
            }

            Create(spawnPos, surfNorm, parent);
        }
    }

    public static int CountInBounds(Bounds bounds)
    {
        int count = 0;
        for (int i = ActiveCienpies.Count - 1; i >= 0; i--)
        {
            CienpiesEnjambre c = ActiveCienpies[i];
            if (c == null) { ActiveCienpies.RemoveAt(i); continue; }
            if (bounds.Contains(c.transform.position)) count++;
        }
        return count;
    }

    public static void UpdateGlobalSwarmAnxiety()
    {
        if (Time.frameCount == lastGlobalEvalFrame) return;
        lastGlobalEvalFrame = Time.frameCount;

        PlayerNearbySwarmCount = 0;
        if (SimplePlayerController.Instance == null || ActiveCienpies.Count == 0) return;

        Vector3 pPos = SimplePlayerController.Instance.transform.position;
        const float radiusSq = 25f; // 5m * 5m
        for (int i = ActiveCienpies.Count - 1; i >= 0; i--)
        {
            CienpiesEnjambre c = ActiveCienpies[i];
            if (c == null) { ActiveCienpies.RemoveAt(i); continue; }
            if ((c.transform.position - pPos).sqrMagnitude <= radiusSq)
            {
                PlayerNearbySwarmCount++;
            }
        }

        // Solo genera ansiedad cuando hay MÁS DE 10 (> 10) en un radio de 5 metros
        if (PlayerNearbySwarmCount > 10 && AnxietyManager.Instance != null)
        {
            float anxietyPerSec = 9f + (PlayerNearbySwarmCount - 10) * 1.15f;
            AnxietyManager.Instance.AddAnxiety(anxietyPerSec * Time.deltaTime);
        }
    }

    void InitializeBody()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        bodyMat = new Material(shader);
        Color chitin = new Color(0.16f, 0.08f, 0.07f, 1f);
        if (bodyMat.HasProperty("_BaseColor")) bodyMat.SetColor("_BaseColor", chitin);
        if (bodyMat.HasProperty("_Color")) bodyMat.color = chitin;
        bodyMat.SetFloat("_Smoothness", 0.35f);

        // Cabeza
        GameObject head = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        head.name = "Head";
        Destroy(head.GetComponent<Collider>());
        head.transform.SetParent(transform, false);
        head.transform.localScale = new Vector3(0.22f, 0.14f, 0.28f);
        head.GetComponent<Renderer>().sharedMaterial = bodyMat;

        // Segmentos del cuerpo (hijos de root para destruirse limpiamente con él)
        for (int i = 0; i < segmentCount; i++)
        {
            GameObject seg = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            seg.name = $"Seg_{i}";
            Destroy(seg.GetComponent<Collider>());
            seg.transform.SetParent(transform, false);
            float taper = Mathf.Lerp(0.20f, 0.10f, (float)i / Mathf.Max(1, segmentCount - 1));
            seg.transform.localScale = new Vector3(taper, taper * 0.65f, taper * 1.25f);
            seg.transform.localPosition = Vector3.back * ((i + 1) * segmentSpacing);
            seg.GetComponent<Renderer>().sharedMaterial = bodyMat;
            bodySegments.Add(seg.transform);
        }

        // Dirección tangente inicial aleatoria sobre la superficie
        Vector3 rand = Random.onUnitSphere;
        moveDir = Vector3.ProjectOnPlane(rand, surfaceNormal);
        if (moveDir.sqrMagnitude < 0.01f)
            moveDir = Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right);
        moveDir.Normalize();
        wanderPhase = Random.Range(0f, 100f);

        positionHistory.Clear();
        for (int i = 0; i < (segmentCount + 2) * 3; i++)
            positionHistory.Add(transform.position - moveDir * (i * 0.08f));
    }

    void OnEnable()
    {
        if (!ActiveCienpies.Contains(this)) ActiveCienpies.Add(this);
    }

    void OnDisable()
    {
        ActiveCienpies.Remove(this);
    }

    void OnDestroy()
    {
        ActiveCienpies.Remove(this);
        if (bodyMat != null) Destroy(bodyMat);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        UpdateGlobalSwarmAnxiety();

        float dt = Mathf.Min(Time.deltaTime, 0.05f);

        // Crecimiento gradual de crías de ciempiés
        if (isJuvenile)
        {
            growthProgress = Mathf.Min(1f, growthProgress + (0.55f / Mathf.Max(5f, growthDuration)) * dt);
            transform.localScale = Vector3.one * growthProgress;
            if (growthProgress >= 1f)
            {
                isJuvenile = false;
                gameObject.name = "Cienpies_Enjambre";
            }
        }

        if (Time.time >= nextSenseTime)
        {
            nextSenseTime = Time.time + 0.2f;
            EvaluateSteering();
            TryBreedWithColleagues();
        }

        // Si estamos cazando un Cuadro de Luz (roles invertidos: > 10 ciempiés en la sala) y estamos en rango, dañarlo
        if (isHuntingCuadro && huntedCuadro != null)
        {
            float distSq = (huntedCuadro.transform.position - transform.position).sqrMagnitude;
            if (distSq <= cuadroAttackRange * cuadroAttackRange)
            {
                EnemyHealth cuadroHp = huntedCuadro.GetComponent<EnemyHealth>();
                if (cuadroHp != null)
                {
                    cuadroHp.TakeDamage(cuadroAttackDps * dt);
                }
            }
        }

        // Combinar steering con ondulación orgánica
        Vector3 tangentSteer = Vector3.ProjectOnPlane(cachedSteering, surfaceNormal);
        if (tangentSteer.sqrMagnitude > 0.01f)
        {
            moveDir = Vector3.Slerp(moveDir, tangentSteer.normalized, dt * 4.5f);
        }
        else
        {
            // Deambular suavemente sobre la superficie
            float turn = Mathf.Sin(Time.time * 1.9f + wanderPhase) * 1.4f * dt;
            moveDir = (Quaternion.AngleAxis(turn * Mathf.Rad2Deg, surfaceNormal) * moveDir).normalized;
        }
        moveDir = Vector3.ProjectOnPlane(moveDir, surfaceNormal);
        if (moveDir.sqrMagnitude < 0.001f)
            moveDir = Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        else
            moveDir.Normalize();

        float speed = isHuntingCuadro ? huntSpeed : (cachedSteering.sqrMagnitude > 4f ? fleeSpeed : moveSpeed);
        CrawlOnSurface(speed * dt);
        UpdateSegmentsVisual();
    }

    void EvaluateSteering()
    {
        Vector3 pos = transform.position;
        Vector3 steer = Vector3.zero;
        isHuntingCuadro = false;
        huntedCuadro = null;

        // 1. Siempre buscar juntarse con sus colegas (cohesión + ligera separación)
        Vector3 cohesionSum = Vector3.zero;
        int cohesionCount = 0;
        float cohSq = colleagueCohesionRadius * colleagueCohesionRadius;
        float sepSq = colleagueSeparationRadius * colleagueSeparationRadius;

        for (int i = 0; i < ActiveCienpies.Count; i++)
        {
            CienpiesEnjambre other = ActiveCienpies[i];
            if (other == null || other == this) continue;
            Vector3 diff = other.transform.position - pos;
            float dSq = diff.sqrMagnitude;
            if (dSq > cohSq || dSq < 0.0001f) continue;

            if (dSq < sepSq)
            {
                steer -= diff.normalized * (2.2f / Mathf.Max(0.2f, Mathf.Sqrt(dSq)));
            }
            else
            {
                cohesionSum += other.transform.position;
                cohesionCount++;
            }
        }
        if (cohesionCount > 0)
        {
            Vector3 toCenter = (cohesionSum / cohesionCount) - pos;
            if (toCenter.sqrMagnitude > 0.25f)
                steer += toCenter.normalized * 1.85f;
        }

        // 2. Alejarse de las Hadas Madrinas
        float hadaSq = hadaAvoidRadius * hadaAvoidRadius;
        for (int i = 0; i < HadaMadrina.ActiveHadas.Count; i++)
        {
            HadaMadrina h = HadaMadrina.ActiveHadas[i];
            if (h == null) continue;
            Vector3 away = pos - h.transform.position;
            float dSq = away.sqrMagnitude;
            if (dSq < hadaSq && dSq > 0.001f)
            {
                steer += away.normalized * 4.2f;
            }
        }

        // 3. Alejarse de los Fotones de Oscuridad
        float fotonSq = fotonAvoidRadius * fotonAvoidRadius;
        for (int i = 0; i < FotonDeOscuridad.ActiveFotones.Count; i++)
        {
            FotonDeOscuridad f = FotonDeOscuridad.ActiveFotones[i];
            if (f == null) continue;
            Vector3 away = pos - f.transform.position;
            float dSq = away.sqrMagnitude;
            if (dSq < fotonSq && dSq > 0.001f)
            {
                steer += away.normalized * 4.5f;
            }
        }

        // 4. Relación con Cuadros de Luz:
        //    - Normal (<= 10 ciempiés en la sala del cuadro): huir del Cuadro de Luz.
        //    - Roles invertidos (> 10 ciempiés en la sala del cuadro): CAZAR al Cuadro de Luz.
        float cuadroSq = cuadroDetectRadius * cuadroDetectRadius;
        float bestHuntDist = float.MaxValue;
        for (int i = 0; i < CuadroDeLuz.ActiveCuadros.Count; i++)
        {
            CuadroDeLuz cuadro = CuadroDeLuz.ActiveCuadros[i];
            if (cuadro == null) continue;
            Vector3 toCuadro = cuadro.transform.position - pos;
            float dSq = toCuadro.sqrMagnitude;
            if (dSq > cuadroSq || dSq < 0.001f) continue;

            if (cuadro.IsBeingHuntedByCienpies)
            {
                if (dSq < bestHuntDist)
                {
                    bestHuntDist = dSq;
                    huntedCuadro = cuadro;
                    isHuntingCuadro = true;
                }
            }
            else if (cuadro.IsLit)
            {
                // Huir del Cuadro de Luz cazador
                steer -= toCuadro.normalized * 3.8f;
            }
        }

        if (isHuntingCuadro && huntedCuadro != null)
        {
            Vector3 toPrey = huntedCuadro.transform.position - pos;
            if (toPrey.sqrMagnitude > 0.01f)
                steer += toPrey.normalized * 4.8f;
        }
        else if (hasMigrationTarget)
        {
            Vector3 toMig = migrationTarget - pos;
            if (toMig.sqrMagnitude <= 6.25f)
            {
                hasMigrationTarget = false;
            }
            else
            {
                steer += toMig.normalized * 3.1f;
            }
        }

        cachedSteering = steer;
    }

    void TryBreedWithColleagues()
    {
        if (isJuvenile || Time.time < nextBreedTime || ActiveCienpies.Count >= MaxActiveCienpies) return;

        int veryClose = 0;
        Vector3 pos = transform.position;
        for (int i = 0; i < ActiveCienpies.Count; i++)
        {
            CienpiesEnjambre other = ActiveCienpies[i];
            if (other == null || other == this || other.isJuvenile) continue;
            if ((other.transform.position - pos).sqrMagnitude <= 4.8f) // <= ~2.2m
                veryClose++;
        }

        if (veryClose >= 3)
        {
            nextBreedTime = Time.time + breedCooldown;
            Create(pos + surfaceNormal * 0.05f, surfaceNormal, transform.parent, true);
        }
    }

    void PickMigrationTarget()
    {
        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        if (rooms == null || rooms.Length == 0) return;

        RoomData chosen = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            float d = Vector3.Distance(transform.position, r.MovementBounds.center);
            if (d < 8f || d > 36f) continue;
            if (d < bestDist && Random.value < 0.65f)
            {
                bestDist = d;
                chosen = r;
            }
        }
        if (chosen != null)
        {
            migrationTarget = chosen.MovementBounds.center;
            hasMigrationTarget = true;
        }
    }

    void CrawlOnSurface(float stepDist)
    {
        Vector3 pos = transform.position;

        // A) Si hay una pared o techo justo adelante -> trepar a esa nueva superficie (agnóstico a gravedad)
        if (Physics.Raycast(pos, moveDir, out RaycastHit frontHit, stepDist + 0.35f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = frontHit.normal;
            transform.position = frontHit.point + surfaceNormal * surfaceOffset;
            moveDir = Vector3.ProjectOnPlane(moveDir, surfaceNormal);
            if (moveDir.sqrMagnitude < 0.01f)
                moveDir = Vector3.Cross(surfaceNormal, Vector3.up);
            moveDir.Normalize();
            return;
        }

        Vector3 nextPos = pos + moveDir * stepDist;

        // B) Comprobar que seguimos pegados a la superficie debajo de nextPos
        if (Physics.Raycast(nextPos + surfaceNormal * 0.25f, -surfaceNormal, out RaycastHit downHit, 0.75f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = Vector3.Slerp(surfaceNormal, downHit.normal, 0.45f).normalized;
            transform.position = downHit.point + surfaceNormal * surfaceOffset;
            return;
        }

        // C) Borde exterior (doblar esquina hacia otra cara)
        Vector3 wrapOrigin = nextPos - surfaceNormal * 0.32f;
        if (Physics.Raycast(wrapOrigin, -moveDir, out RaycastHit edgeHit, 0.75f, RoomLayerMask, QueryTriggerInteraction.Ignore))
        {
            surfaceNormal = edgeHit.normal;
            transform.position = edgeHit.point + surfaceNormal * surfaceOffset;
            moveDir = Vector3.ProjectOnPlane(-surfaceNormal, edgeHit.normal);
            if (moveDir.sqrMagnitude < 0.01f)
                moveDir = Vector3.Cross(surfaceNormal, Random.onUnitSphere).normalized;
            else
                moveDir.Normalize();
            return;
        }

        // D) Si llegó a un vacío (puerta/abertura sin superficie), girar 120° para permanecer en la superficie
        moveDir = (Quaternion.AngleAxis(120f, surfaceNormal) * moveDir).normalized;
    }

    void UpdateSegmentsVisual()
    {
        if (moveDir.sqrMagnitude > 0.001f)
        {
            transform.rotation = Quaternion.LookRotation(moveDir, surfaceNormal);
        }

        Vector3 headPos = transform.position;
        if (positionHistory.Count == 0 || (positionHistory[0] - headPos).sqrMagnitude > 0.003f)
        {
            positionHistory.Insert(0, headPos);
            int maxHistory = (segmentCount + 2) * 4;
            if (positionHistory.Count > maxHistory)
                positionHistory.RemoveAt(positionHistory.Count - 1);
        }

        for (int i = 0; i < bodySegments.Count; i++)
        {
            int histIdx = Mathf.Min((i + 1) * 3, positionHistory.Count - 1);
            Vector3 segWorld = positionHistory[histIdx];
            // Ondulación lateral sutil respecto a la normal de superficie
            float wave = Mathf.Sin(Time.time * 11f - i * 0.9f + wanderPhase) * 0.04f;
            Vector3 side = Vector3.Cross(surfaceNormal, moveDir).normalized;
            bodySegments[i].position = segWorld + side * wave;
        }
    }
}
