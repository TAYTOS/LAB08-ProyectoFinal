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

    private float stateTimer;
    private float nextDangerCheck;
    private float nextHuntZapTime;
    private Vector3 stealthTarget;
    private CienpiesEnjambre currentPrey;
    private Vector3 cienpiesThreatCenter;

    public static CuadroDeLuz Create(
        Vector3 ceilingPos, Vector3 panelScale, Bounds roomCeilingBounds, Transform parent,
        float intensity = 6.5f, float range = 14f, bool permanentStatic = false, Color? customColor = null,
        Vector3? ceilingInwardNormal = null, Bounds? roomVolumeBounds = null)
    {
        Vector3 normal = ceilingInwardNormal.HasValue && ceilingInwardNormal.Value.sqrMagnitude > 0.01f
            ? ceilingInwardNormal.Value.normalized
            : Vector3.down;

        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = permanentStatic ? "CuadroDeLuz_Estatico" : "CuadroDeLuz_Esencial";
        go.layer = 8;
        go.transform.SetParent(parent, false);
        go.transform.position = ceilingPos;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.down, normal);
        go.transform.localScale = panelScale;

        EnemyHealth eh = go.AddComponent<EnemyHealth>();
        eh.maxHealth = 50f;
        eh.alturaBarra = -0.45f;

        CuadroDeLuz cuadro = go.AddComponent<CuadroDeLuz>();
        cuadro.normalIntensity = intensity;
        cuadro.normalRange = range;
        cuadro.isPermanentStatic = permanentStatic;
        cuadro.inwardNormal = normal;
        if (customColor.HasValue) cuadro.normalLightColor = customColor.Value;
        cuadro.ceilingBounds = roomCeilingBounds;
        cuadro.roomBounds = roomVolumeBounds.HasValue
            ? roomVolumeBounds.Value
            : new Bounds(ceilingPos + normal * 3f, new Vector3(14f, 10f, 14f));
        cuadro.hasBounds = true;
        cuadro.InitializeVisuals();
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
        lightObj.transform.position = transform.position + inwardNormal * 0.42f;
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

        // 1. Evaluar sensación de peligro y sombras dinámicas por cercanía (evita que la luz traspase muros a salas oscuras)
        if (Time.time >= nextDangerCheck)
        {
            nextDangerCheck = Time.time + dangerCheckInterval;
            EvaluateDanger();
            if (fixtureLight != null && SimplePlayerController.Instance != null)
            {
                bool close = (SimplePlayerController.Instance.transform.position - transform.position).sqrMagnitude <= 256f; // 16m
                fixtureLight.shadows = close ? LightShadows.Hard : LightShadows.None;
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

            if (toPrey.sqrMagnitude <= 25f && Time.time >= nextHuntZapTime) // <= 5m: pulso de luz letal
            {
                nextHuntZapTime = Time.time + 0.9f;
                EnemyHealth preyHp = currentPrey.GetComponent<EnemyHealth>();
                if (preyHp != null) preyHp.TakeDamage(10f);
                currentPrey = null;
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
            fixtureLight.enabled = IsLit;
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
