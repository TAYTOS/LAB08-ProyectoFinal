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

    private Light fixtureLight;
    private Renderer panelRenderer;
    private Material panelMaterial;
    private Bounds ceilingBounds;
    private bool hasBounds;

    private float stateTimer;
    private float nextDangerCheck;
    private Vector3 stealthTarget;

    public static CuadroDeLuz Create(
        Vector3 ceilingPos, Vector3 panelScale, Bounds roomCeilingBounds, Transform parent,
        float intensity = 6.5f, float range = 14f, bool permanentStatic = false, Color? customColor = null)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = permanentStatic ? "CuadroDeLuz_Estatico" : "CuadroDeLuz_Esencial";
        go.layer = 8;
        go.transform.SetParent(parent, false);
        go.transform.position = ceilingPos;
        go.transform.localScale = panelScale;

        EnemyHealth eh = go.AddComponent<EnemyHealth>();
        eh.maxHealth = 50f;
        eh.alturaBarra = -0.45f;

        CuadroDeLuz cuadro = go.AddComponent<CuadroDeLuz>();
        cuadro.normalIntensity = intensity;
        cuadro.normalRange = range;
        cuadro.isPermanentStatic = permanentStatic;
        if (customColor.HasValue) cuadro.normalLightColor = customColor.Value;
        cuadro.ceilingBounds = roomCeilingBounds;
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
        lightObj.transform.localPosition = Vector3.down * 1.5f;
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

    void OnDestroy()
    {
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

        // 3. Si está apagado y no en peligro, se mueve despacio por el techo para pasar desapercibido
        if (!IsLit)
        {
            Vector3 cur = transform.position;
            Vector3 next = Vector3.MoveTowards(cur, stealthTarget, stealthMoveSpeed * Time.deltaTime);
            next.y = cur.y;
            transform.position = next;
            if ((stealthTarget - next).sqrMagnitude < 0.04f)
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

        if (dangerNow != IsInDanger)
        {
            IsInDanger = dangerNow;
            if (IsInDanger) IsLit = true; // En peligro enciende luz roja de advertencia
            ApplyVisualState();
        }
    }

    void PickNewStealthTarget()
    {
        if (!hasBounds)
        {
            stealthTarget = transform.position + new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            return;
        }
        float margin = 0.8f;
        float tx = Random.Range(ceilingBounds.min.x + margin, Mathf.Max(ceilingBounds.min.x + margin, ceilingBounds.max.x - margin));
        float tz = Random.Range(ceilingBounds.min.z + margin, Mathf.Max(ceilingBounds.min.z + margin, ceilingBounds.max.z - margin));
        stealthTarget = new Vector3(tx, transform.position.y, tz);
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
