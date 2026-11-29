using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD ESENCIAL: Cuadro de Luz.
/// - Foco cuadrado ubicado en el techo de habitaciones que permiten iluminación.
/// - Encendido: permanece inmóvil iluminando la sala.
/// - Apagado: se desplaza lentamente de forma sigilosa por el techo de su habitación.
/// - En peligro (entidad hostil cercana, jugador empoderado o disparo cercano): emite luz ROJA.
/// </summary>
public class CuadroDeLuz : MonoBehaviour
{
    public const string TipoEntidad = "ESENCIAL";
    public static readonly List<CuadroDeLuz> ActiveCuadros = new List<CuadroDeLuz>();

    [Header("Iluminación")]
    public Color normalLightColor = new Color(1f, 0.96f, 0.84f);
    public Color dangerLightColor = new Color(1f, 0.12f, 0.12f);
    public float normalIntensity = 6.5f;
    public float normalRange = 14f;

    [Header("Ciclo Encendido / Movimiento Sigiloso")]
    [Tooltip("Si es true, este Cuadro de Luz queda estático y encendido permanentemente (nunca se apaga ni se mueve).")]
    public bool isPermanentStatic = false;
    public float minOnDuration = 7f;
    public float maxOnDuration = 16f;
    public float minOffDuration = 2.5f;
    public float maxOffDuration = 5.5f;
    public float stealthMoveSpeed = 0.65f;

    [Header("Detección de Peligro")]
    public float dangerCheckInterval = 0.35f;
    public float hostileDangerRadius = 8f;

    [Header("Reproducción, Crecimiento y Migración")]
    public bool isJuvenile = false;
    public float growthProgress = 1f; // 0.35 -> 1.0 al madurar
    public float growthDuration = 26f;
    public float breedDistance = 3.0f;
    public float breedCooldown = 25f;
    public const int MaxActiveCuadros = 36;

    public bool IsLit { get; private set; } = true;
    public bool IsInDanger { get; private set; } = false;
    public bool IsBeingHuntedByCienpies { get; private set; } = false;

    private Light fixtureLight;
    private Renderer panelRenderer;
    private Material panelMaterial;
    private Bounds ceilingBounds;
    private Bounds roomBounds;
    private bool hasBounds;
    private Vector3 inwardNormal = Vector3.down;
    private Vector3 adultScale = Vector3.one;
    private float adultIntensity = 6.5f;
    private float adultRange = 14f;

    private float stateTimer;
    private float nextDangerCheck;
    private float nextHuntZapTime;
    private float nextBreedTime;
    private int ammoCharges = 3;
    private float nextAmmoRechargeTime;
    private bool hasMigrationTarget;
    private Vector3 migrationTarget;
    private Vector3 stealthTarget;
    private CienpiesEnjambre currentPrey;
    private Vector3 cienpiesThreatCenter;
    private bool isOccludedFromPlayer;

    public static CuadroDeLuz Create(
        Vector3 ceilingPos, Vector3 panelScale, Bounds roomCeilingBounds, Transform parent,
        float intensity = 6.5f, float range = 14f, bool permanentStatic = false, Color? customColor = null,
        Vector3? ceilingInwardNormal = null, Bounds? roomVolumeBounds = null, bool startAsJuvenile = false)
    {
        Vector3 normal = ceilingInwardNormal.HasValue && ceilingInwardNormal.Value.sqrMagnitude > 0.01f
            ? ceilingInwardNormal.Value.normalized
            : Vector3.down;

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = startAsJuvenile ? "CuadroDeLuz_Pequeno" : (permanentStatic ? "CuadroDeLuz_Estatico" : "CuadroDeLuz_Esencial");
        go.layer = 8;
        go.transform.SetParent(parent, false);
        go.transform.position = ceilingPos;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.down, normal);
        go.transform.localScale = startAsJuvenile ? panelScale * 0.38f : panelScale;

        EnemyHealth eh = go.AddComponent<EnemyHealth>();
        eh.maxHealth = 50f;
        eh.alturaBarra = -0.45f;

        CuadroDeLuz cuadro = go.AddComponent<CuadroDeLuz>();
        cuadro.adultScale = panelScale;
        cuadro.adultIntensity = intensity;
        cuadro.adultRange = range;
        cuadro.normalIntensity = startAsJuvenile ? intensity * 0.42f : intensity;
        cuadro.normalRange = startAsJuvenile ? range * 0.5f : range;
        cuadro.isPermanentStatic = startAsJuvenile ? false : permanentStatic;
        // Intervalo medio de descanso (encendido) y de apagado/sigilo aleatorio por cada Cuadro de Luz
        float meanRestInterval = Random.Range(4.5f, 22f);
        cuadro.minOnDuration = meanRestInterval * Random.Range(0.55f, 0.80f);
        cuadro.maxOnDuration = meanRestInterval * Random.Range(1.20f, 1.55f);
        float meanOffInterval = Random.Range(2.0f, 7.5f);
        cuadro.minOffDuration = meanOffInterval * 0.65f;
        cuadro.maxOffDuration = meanOffInterval * 1.35f;
        cuadro.isJuvenile = startAsJuvenile;
        cuadro.growthProgress = startAsJuvenile ? 0.38f : 1f;
        cuadro.inwardNormal = normal;
        cuadro.nextBreedTime = Time.time + Random.Range(14f, 28f);
        if (customColor.HasValue) cuadro.normalLightColor = customColor.Value;
        cuadro.ceilingBounds = roomCeilingBounds;
        cuadro.roomBounds = roomVolumeBounds.HasValue
            ? roomVolumeBounds.Value
            : new Bounds(ceilingPos + normal * 3f, new Vector3(14f, 10f, 14f));
        cuadro.hasBounds = true;
        cuadro.InitializeVisuals();
        if (startAsJuvenile) cuadro.PickMigrationRoomTarget();
        return cuadro;
    }

    public void ReceiveProjectileImpact()
    {
        IsInDanger = true;
        IsLit = true;
        ApplyVisualState();
    }

    void InitializeVisuals()
    {
        panelRenderer = GetComponent<Renderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        panelMaterial = new Material(shader);
        panelMaterial.EnableKeyword("_EMISSION");
        if (panelRenderer != null) panelRenderer.sharedMaterial = panelMaterial;

        GameObject lightObj = new GameObject("CuadroLight");
        lightObj.transform.SetParent(transform, false);
        lightObj.transform.position = transform.position + inwardNormal * 0.58f;
        fixtureLight = lightObj.AddComponent<Light>();
        fixtureLight.type = LightType.Point;
        fixtureLight.shadows = LightShadows.None;
        fixtureLight.range = normalRange;
        fixtureLight.intensity = normalIntensity;
        fixtureLight.color = normalLightColor;

        IsLit = true;
        stateTimer = Random.Range(minOnDuration, maxOnDuration);
        stealthTarget = transform.position;
        ApplyVisualState();
    }

    void OnEnable()
    {
        if (!ActiveCuadros.Contains(this)) ActiveCuadros.Add(this);
    }

    void OnDisable()
    {
        ActiveCuadros.Remove(this);
    }

    void OnDestroy()
    {
        ActiveCuadros.Remove(this);
        if (panelMaterial != null) Destroy(panelMaterial);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        // 0. Crecimiento gradual de pequeños Cuadros de Luz + migración hacia otras salas
        if (isJuvenile)
        {
            growthProgress = Mathf.Min(1f, growthProgress + (0.62f / Mathf.Max(5f, growthDuration)) * Time.deltaTime);
            transform.localScale = adultScale * growthProgress;
            normalIntensity = adultIntensity * Mathf.Lerp(0.42f, 1f, (growthProgress - 0.38f) / 0.62f);
            normalRange = adultRange * Mathf.Lerp(0.5f, 1f, (growthProgress - 0.38f) / 0.62f);
            if (fixtureLight != null)
            {
                fixtureLight.intensity = normalIntensity;
                fixtureLight.range = normalRange;
            }
            if (growthProgress >= 1f)
            {
                isJuvenile = false;
                gameObject.name = "CuadroDeLuz_Esencial";
            }
        }

        if (hasMigrationTarget && !isPermanentStatic && !IsBeingHuntedByCienpies)
        {
            Vector3 toDest = migrationTarget - transform.position;
            if (toDest.sqrMagnitude <= 1.2f)
            {
                hasMigrationTarget = false;
                // Establecerse en la nueva sala (re-anclarse a su techo cercano)
                if (Physics.Raycast(transform.position + inwardNormal * 0.4f, -inwardNormal, out RaycastHit snap, 3f, 1 << 6, QueryTriggerInteraction.Ignore))
                {
                    transform.position = snap.point + inwardNormal * 0.045f;
                }
                ceilingBounds = new Bounds(transform.position, new Vector3(10f, 10f, 10f));
                roomBounds = new Bounds(transform.position + inwardNormal * 2.5f, new Vector3(12f, 10f, 12f));
            }
            else
            {
                transform.position += toDest.normalized * (stealthMoveSpeed * 1.9f * Time.deltaTime);
            }
        }

        // 1. Evaluar sensación de peligro, oclusión detrás de muros y sombras dinámicas por cercanía
        if (Time.time >= nextDangerCheck)
        {
            nextDangerCheck = Time.time + dangerCheckInterval;
            EvaluateDanger();
            if (fixtureLight != null && SimplePlayerController.Instance != null)
            {
                Vector3 playerEye = SimplePlayerController.Instance.transform.position + SimplePlayerController.Instance.CurrentUpDirection * 0.65f;
                Vector3 lightPos = fixtureLight.transform.position;
                float distSq = (playerEye - lightPos).sqrMagnitude;

                bool inSameRoom = hasBounds && roomBounds.Contains(playerEye);
                bool hasDirectSight = inSameRoom
                    || !Physics.Linecast(playerEye, lightPos, 1 << 6, QueryTriggerInteraction.Ignore)
                    || (hasBounds && !Physics.Linecast(playerEye, roomBounds.center, 1 << 6, QueryTriggerInteraction.Ignore));

                // Si el foco está completamente detrás de muros (sin línea de visión ni a su sala), apagar su Light para no filtrar luz a cuartos oscuros
                isOccludedFromPlayer = !hasDirectSight;
                fixtureLight.enabled = IsLit && !isOccludedFromPlayer;
                fixtureLight.shadows = (!isOccludedFromPlayer && distSq <= 196f) ? LightShadows.Hard : LightShadows.None;
            }
        }

        // 2. Ciclo Encendido (quieto) <-> Apagado (movimiento lento sigiloso) — deshabilitado si es estático permanente
        if (!isPermanentStatic)
        {
            stateTimer -= Time.deltaTime;
            if (stateTimer <= 0f)
            {
                if (IsLit && !IsInDanger)
                {
                    IsLit = false;
                    stateTimer = Random.Range(minOffDuration, maxOffDuration);
                    PickNewStealthTarget();
                }
                else
                {
                    IsLit = true;
                    stateTimer = Random.Range(minOnDuration, maxOnDuration);
                }
                ApplyVisualState();
            }
        }

        // 3. Interacción con Ciempiés:
        //    - Si > 10 ciempiés en la sala (roles invertidos): el Cuadro de Luz huye por su techo en pánico rojo.
        //    - Si 1..10 ciempiés en la sala: el Cuadro de Luz CAZA al ciempiés más cercano y lo elimina con un pulso de luz.
        if (IsBeingHuntedByCienpies)
        {
            if (!isPermanentStatic)
            {
                Vector3 away = transform.position - cienpiesThreatCenter;
                away -= Vector3.Project(away, inwardNormal);
                if (away.sqrMagnitude > 0.01f)
                {
                    Vector3 fleeNext = transform.position + away.normalized * (stealthMoveSpeed * 2.2f * Time.deltaTime);
                    if (HasSolidCeilingSupport(fleeNext)) transform.position = fleeNext;
                }
            }
        }
        else if (currentPrey != null)
        {
            // Cazar al ciempiés: deslizarse hacia él por el techo relativo (si no es estático) y eliminarlo al acercarse
            Vector3 toPrey = currentPrey.transform.position - transform.position;
            if (!isPermanentStatic)
            {
                Vector3 planar = toPrey - Vector3.Project(toPrey, inwardNormal);
                if (planar.sqrMagnitude > 0.16f)
                {
                    Vector3 huntNext = transform.position + planar.normalized * (stealthMoveSpeed * 2.0f * Time.deltaTime);
                    if (HasSolidCeilingSupport(huntNext)) transform.position = huntNext;
                }
            }

            // Recargar munición de proyectiles lentamente (no puede lanzar demasiados)
            if (ammoCharges < 3 && Time.time >= nextAmmoRechargeTime)
            {
                ammoCharges++;
                nextAmmoRechargeTime = Time.time + 3.8f;
            }

            if (toPrey.sqrMagnitude <= 81f && Time.time >= nextHuntZapTime && ammoCharges > 0) // <= 9m: disparar proyectil luminoso limitado
            {
                nextHuntZapTime = Time.time + 1.4f;
                ammoCharges--;
                if (ammoCharges < 3 && nextAmmoRechargeTime < Time.time)
                    nextAmmoRechargeTime = Time.time + 3.8f;
                FireLightBoltAt(currentPrey.transform.position);
            }
        }
        // 4. Si está apagado y no en peligro, se mueve despacio por el plano del techo real sin cruzar puertas ni huecos
        else if (!IsLit)
        {
            Vector3 cur = transform.position;
            Vector3 next = Vector3.MoveTowards(cur, stealthTarget, stealthMoveSpeed * Time.deltaTime);
            // Mantener pegado al plano del techo (sin salirse en la dirección de inwardNormal)
            Vector3 delta = next - cur;
            delta -= Vector3.Project(delta, inwardNormal);
            next = cur + delta;

            if (HasSolidCeilingSupport(next))
            {
                transform.position = next;
                if ((stealthTarget - next).sqrMagnitude < 0.04f)
                {
                    PickNewStealthTarget();
                }
            }
            else
            {
                PickNewStealthTarget();
            }
        }
        else if (IsInDanger && fixtureLight != null)
        {
            // Pulso rojo tenso cuando está en peligro
            float pulse = 0.75f + 0.35f * Mathf.Sin(Time.time * 10f);
            fixtureLight.intensity = normalIntensity * pulse;
        }
    }

    void EvaluateDanger()
    {
        bool dangerNow = false;

        // A) Entidades hostiles cerca del foco
        if (EntityManager.Instance != null)
        {
            float rSq = hostileDangerRadius * hostileDangerRadius;
            var entities = EntityManager.Instance.activeEntities;
            for (int i = 0; i < entities.Count; i++)
            {
                GameObject e = entities[i];
                if (e != null && e.activeInHierarchy && EntityManager.Instance.IsHostileEntity(e))
                {
                    if ((e.transform.position - transform.position).sqrMagnitude <= rSq)
                    {
                        dangerNow = true;
                        break;
                    }
                }
            }
        }

        // B) Jugador en modo empoderado o proyectil activo cerca
        if (!dangerNow && PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsEmpowered)
        {
            if ((PlayerPowerState.Instance.transform.position - transform.position).sqrMagnitude <= hostileDangerRadius * hostileDangerRadius)
            {
                dangerNow = true;
            }
        }

        // C) Evaluar Ciempiés en la habitación:
        //    - > 10 ciempiés en esta sala => se invierten los roles (el Cuadro de Luz entra en peligro y huye)
        //    - 1..10 ciempiés => el Cuadro de Luz los caza
        int cienpiesInRoom = 0;
        Vector3 swarmCenterSum = Vector3.zero;
        CienpiesEnjambre nearestCienpies = null;
        float nearestDistSq = float.MaxValue;
        for (int i = CienpiesEnjambre.ActiveCienpies.Count - 1; i >= 0; i--)
        {
            CienpiesEnjambre c = CienpiesEnjambre.ActiveCienpies[i];
            if (c == null) { CienpiesEnjambre.ActiveCienpies.RemoveAt(i); continue; }
            Vector3 cPos = c.transform.position;
            if (!roomBounds.Contains(cPos)) continue;
            cienpiesInRoom++;
            swarmCenterSum += cPos;
            float dSq = (cPos - transform.position).sqrMagnitude;
            if (dSq < nearestDistSq)
            {
                nearestDistSq = dSq;
                nearestCienpies = c;
            }
        }

        if (cienpiesInRoom > 10)
        {
            IsBeingHuntedByCienpies = true;
            currentPrey = null;
            cienpiesThreatCenter = swarmCenterSum / cienpiesInRoom;
            dangerNow = true;
        }
        else
        {
            IsBeingHuntedByCienpies = false;
            currentPrey = nearestCienpies;
        }

        if (dangerNow != IsInDanger)
        {
            IsInDanger = dangerNow;
            if (IsInDanger) IsLit = true; // En peligro enciende luz roja de advertencia
            ApplyVisualState();
        }

        // D) Reproducción: si 2 Cuadros de Luz adultos se juntan en una sala con varios cuadros, nace un pequeño CuadroDeLuz que crecerá y migrará
        if (!isJuvenile && Time.time >= nextBreedTime && ActiveCuadros.Count < MaxActiveCuadros)
        {
            float breedSq = breedDistance * breedDistance;
            int cuadrosInThisRoom = 0;
            CuadroDeLuz mate = null;
            for (int i = 0; i < ActiveCuadros.Count; i++)
            {
                CuadroDeLuz other = ActiveCuadros[i];
                if (other == null || other == this) continue;
                if (roomBounds.Contains(other.transform.position)) cuadrosInThisRoom++;
                if (!other.isJuvenile && (other.transform.position - transform.position).sqrMagnitude <= breedSq)
                {
                    mate = other;
                }
            }

            if (mate != null && cuadrosInThisRoom < 6)
            {
                nextBreedTime = Time.time + breedCooldown;
                mate.nextBreedTime = Time.time + breedCooldown;
                Vector3 childPos = (transform.position + mate.transform.position) * 0.5f + inwardNormal * 0.08f;
                Create(
                    childPos,
                    adultScale,
                    ceilingBounds,
                    transform.parent,
                    adultIntensity,
                    adultRange,
                    false,
                    normalLightColor,
                    inwardNormal,
                    roomBounds,
                    true);
            }
        }
    }

    void FireLightBoltAt(Vector3 targetPos)
    {
        Vector3 origin = transform.position + inwardNormal * 0.35f;
        Vector3 dir = (targetPos - origin);
        if (dir.sqrMagnitude < 0.01f) return;
        LightBoltProjectile.Spawn(origin, dir.normalized, 14f, 10f, normalLightColor);
    }

    void PickMigrationRoomTarget()
    {
        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        if (rooms == null || rooms.Length == 0) return;

        RoomData bestRoom = null;
        float bestScore = float.MaxValue;
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            if (roomBounds.Contains(r.MovementBounds.center)) continue;
            float dist = Vector3.Distance(transform.position, r.MovementBounds.center);
            if (dist < 4f || dist > 38f) continue;
            // Priorizar salas oscuras o con menos luz cercanas
            float score = dist + r.illuminationLevel * 18f;
            if (score < bestScore)
            {
                bestScore = score;
                bestRoom = r;
            }
        }

        if (bestRoom != null)
        {
            Vector3 g = GravityEventManager.GetGravityVector(bestRoom.roomOrientation).normalized;
            inwardNormal = g;
            transform.rotation = Quaternion.FromToRotation(Vector3.down, inwardNormal);
            Bounds mb = bestRoom.MovementBounds;
            float halfSpan = Mathf.Abs(g.y) > 0.5f ? mb.extents.y : (Mathf.Abs(g.x) > 0.5f ? mb.extents.x : mb.extents.z);
            migrationTarget = mb.center - g * Mathf.Max(0.5f, halfSpan - 0.1f);
            hasMigrationTarget = true;
        }
    }

    bool HasSolidCeilingSupport(Vector3 worldPos)
    {
        int roomMask = 1 << 6;
        Vector3 rayOrigin = worldPos + inwardNormal * 0.35f;
        Vector3 rayDir = -inwardNormal;
        if (!Physics.Raycast(rayOrigin, rayDir, out RaycastHit centerHit, 0.75f, roomMask, QueryTriggerInteraction.Ignore))
            return false;

        // Verificar también las 4 esquinas del panel para no quedar colgando sobre el borde de una puerta o hueco
        float halfX = transform.localScale.x * 0.44f;
        float halfZ = transform.localScale.z * 0.44f;
        Vector3 right = transform.right * halfX;
        Vector3 fwd = transform.forward * halfZ;
        Vector3[] offsets = { right + fwd, right - fwd, -right + fwd, -right - fwd };
        for (int i = 0; i < 4; i++)
        {
            if (!Physics.Raycast(rayOrigin + offsets[i], rayDir, out RaycastHit cornerHit, 0.75f, roomMask, QueryTriggerInteraction.Ignore))
                return false;
            if (Mathf.Abs(cornerHit.distance - centerHit.distance) > 0.25f)
                return false;
        }
        return true;
    }

    void PickNewStealthTarget()
    {
        Vector3 cur = transform.position;
        if (!hasBounds)
        {
            Vector3 rand = new Vector3(Random.Range(-1.5f, 1.5f), Random.Range(-1.5f, 1.5f), Random.Range(-1.5f, 1.5f));
            rand -= Vector3.Project(rand, inwardNormal);
            stealthTarget = cur + rand;
            return;
        }

        float margin = 0.75f;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            float tx = Mathf.Abs(inwardNormal.x) > 0.5f
                ? cur.x
                : Random.Range(ceilingBounds.min.x + margin, Mathf.Max(ceilingBounds.min.x + margin, ceilingBounds.max.x - margin));
            float ty = Mathf.Abs(inwardNormal.y) > 0.5f
                ? cur.y
                : Random.Range(ceilingBounds.min.y + margin, Mathf.Max(ceilingBounds.min.y + margin, ceilingBounds.max.y - margin));
            float tz = Mathf.Abs(inwardNormal.z) > 0.5f
                ? cur.z
                : Random.Range(ceilingBounds.min.z + margin, Mathf.Max(ceilingBounds.min.z + margin, ceilingBounds.max.z - margin));
            Vector3 cand = new Vector3(tx, ty, tz);
            if (HasSolidCeilingSupport(cand))
            {
                stealthTarget = cand;
                return;
            }
        }
        stealthTarget = cur;
    }

    void ApplyVisualState()
    {
        if (fixtureLight != null)
        {
            fixtureLight.enabled = IsLit && !isOccludedFromPlayer;
            fixtureLight.color = IsInDanger ? dangerLightColor : normalLightColor;
            fixtureLight.intensity = normalIntensity;
        }

        if (panelMaterial != null)
        {
            Color baseCol = !IsLit
                ? new Color(0.18f, 0.18f, 0.18f)
                : (IsInDanger ? dangerLightColor : normalLightColor);
            Color emitCol = !IsLit
                ? Color.black
                : (IsInDanger ? dangerLightColor * 2.2f : normalLightColor * 1.4f);

            if (panelMaterial.HasProperty("_BaseColor")) panelMaterial.SetColor("_BaseColor", baseCol);
            if (panelMaterial.HasProperty("_Color")) panelMaterial.color = baseCol;
            panelMaterial.SetColor("_EmissionColor", emitCol);
        }
    }
}

/// <summary>
/// Proyectil luminoso disparado por los Cuadros de Luz para cazar Ciempiés.
/// </summary>
public class LightBoltProjectile : MonoBehaviour
{
    private Vector3 direction;
    private float speed;
    private float damage;
    private float destroyAt;
    private float areaRadius = 2.2f;
    private Color boltColor = new Color(1f, 0.96f, 0.72f);
    private Material mat;

    public static void Spawn(Vector3 origin, Vector3 dir, float speed, float damage, Color color)
    {
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "CuadroLightBolt";
        Destroy(orb.GetComponent<Collider>());
        orb.transform.position = origin;
        orb.transform.localScale = Vector3.one * 0.24f;

        LightBoltProjectile p = orb.AddComponent<LightBoltProjectile>();
        p.direction = dir.normalized;
        p.speed = speed;
        p.damage = damage;
        p.boltColor = color;
        p.destroyAt = Time.time + 2.2f;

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

        // Impacto contra Ciempiés (capa 8) o pared (capa 6) -> detonación luminosa en área (2.2m)
        if (Physics.SphereCast(transform.position, 0.22f, direction, out RaycastHit hit, step + 0.1f, (1 << 6) | (1 << 8), QueryTriggerInteraction.Collide))
        {
            CienpiesEnjambre cienpies = hit.collider.GetComponentInParent<CienpiesEnjambre>();
            if (cienpies != null)
            {
                DetonateArea(hit.point);
                Destroy(gameObject);
                return;
            }
            if (hit.collider.gameObject.layer == 6 && !hit.collider.isTrigger)
            {
                DetonateArea(hit.point);
                Destroy(gameObject);
                return;
            }
        }

        transform.position += direction * step;
    }

    void DetonateArea(Vector3 center)
    {
        float rSq = areaRadius * areaRadius;
        for (int i = CienpiesEnjambre.ActiveCienpies.Count - 1; i >= 0; i--)
        {
            CienpiesEnjambre c = CienpiesEnjambre.ActiveCienpies[i];
            if (c == null) continue;
            if ((c.transform.position - center).sqrMagnitude <= rSq)
            {
                EnemyHealth hp = c.GetComponent<EnemyHealth>();
                if (hp != null) hp.TakeDamage(damage, center);
            }
        }

        GameObject burst = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        burst.name = "CuadroLightAreaBurst";
        Destroy(burst.GetComponent<Collider>());
        burst.transform.position = center;
        burst.transform.localScale = Vector3.one * 0.4f;
        Renderer r = burst.GetComponent<Renderer>();
        if (r != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            Material m = new Material(s);
            FantasmitaProtector.ConfigureMaterialTransparent(m);
            Color c = new Color(boltColor.r, boltColor.g, boltColor.b, 0.55f);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.color = c;
            r.sharedMaterial = m;
        }
        LightBoltBurstFade fade = burst.AddComponent<LightBoltBurstFade>();
        fade.baseColor = boltColor;
        fade.maxDiameter = areaRadius * 1.45f;
    }
}

public class LightBoltBurstFade : MonoBehaviour
{
    public Color baseColor = Color.white;
    public float maxDiameter = 3.2f;
    private float age = 0f;
    private const float lifetime = 0.28f;
    private Material mat;

    void Start()
    {
        Renderer r = GetComponent<Renderer>();
        if (r != null) mat = r.sharedMaterial;
    }

    void Update()
    {
        age += Time.deltaTime;
        float t = Mathf.Clamp01(age / lifetime);
        transform.localScale = Vector3.one * Mathf.Lerp(0.35f, maxDiameter, t);
        if (mat != null)
        {
            Color c = new Color(baseColor.r, baseColor.g, baseColor.b, Mathf.Lerp(0.55f, 0f, t));
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.color = c;
        }
        if (age >= lifetime)
        {
            if (mat != null) Destroy(mat);
            Destroy(gameObject);
        }
    }
}
