using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD ESENCIAL: Hada Madrina.
/// - Esfera pequeña de luz que aumenta la recuperación de ansiedad del jugador.
/// - Se genera en grupos de 5 a 8 en Habitaciones Seguras.
/// - Algoritmo de Flocking 3D: se buscan entre sí y consideran al jugador como un miembro más de la manada.
/// - Tiene su propio sistema de ansiedad (solo se activa con entidades hostiles); al llegar al punto crítico desaparece (muere).
/// - Emite más luz cuantas más hadas haya juntas.
/// - Si se juntan 25+ hadas en un radio de 5 metros alrededor del jugador, lo vuelven invulnerable a los efectos de la ansiedad mientras permanezca en ese radio.
/// </summary>
public class HadaMadrina : MonoBehaviour
{
    public const string TipoEntidad = "ESENCIAL";
    public static readonly List<HadaMadrina> ActiveHadas = new List<HadaMadrina>();

    [Header("Flocking 3D (Jugador = miembro de la manada)")]
    public float maxSpeed = 4.2f;
    public float maxSteerForce = 6.5f;
    public float neighborRadius = 7.5f;
    public float separationRadius = 1.3f;
    public float playerFlockRadius = 14f;
    public float separationWeight = 1.8f;
    public float alignmentWeight = 1.1f;
    public float cohesionWeight = 1.35f;
    public float playerCohesionWeight = 1.55f;

    [Header("Sistema Propio de Ansiedad (Solo con Hostiles + Soporte Mutuo)")]
    public float maxFairyAnxiety = 100f;
    public float fairyAnxiety = 0f;
    public float hostileDetectionRadius = 7.5f;
    public float hostileAnxietyRate = 9.5f;
    public float calmRecoveryRate = 10f;
    public float peerSupportPerFairy = 0.14f; // 14% menos ansiedad por cada hada compañera cercana (máx 85%)
    public float peerCalmBonusPerFairy = 1.8f;

    [Header("Iluminación Escalable por Conjunto")]
    public float baseLightIntensity = 1.2f;
    public float bonusIntensityPerFairy = 0.25f;
    public float maxLightIntensity = 6.5f;
    public float baseLightRange = 3.5f;

    public Vector3 Velocity { get; private set; }
    public int NearbyGroupCount { get; private set; }

    private Light fairyLight;
    private Renderer fairyRenderer;
    private Material fairyMaterial;
    private float nextAnxietyTick;
    private float visibilityTimer;
    private bool isRandomlyVisible = true;
    private float currentOpacity = 1f;
    private float targetOpacity = 1f;
    private Vector3 lastPlayerPos;
    private Vector3 estimatedPlayerVel;
    private Vector3 smoothedSteer;
    private float noiseSeedX;
    private float noiseSeedY;
    private float noiseSeedZ;
    private float cruiseSpeedFactor = 1f;
    private float orbitSense = 1f;

    // Estado global del buff de 25 hadas en un radio de 5 metros alrededor del jugador
    public static int PlayerNearbyFairyCount { get; private set; }
    public static bool IsPlayerInvulnerableToAnxiety => PlayerNearbyFairyCount >= 25;
    public static float PlayerRecoveryBonusPerSecond => Mathf.Min(18f, PlayerNearbyFairyCount * 1.4f);

    private static int lastGlobalEvalFrame = -1;

    public static void UpdateGlobalPlayerFairyBuff()
    {
        if (Time.frameCount == lastGlobalEvalFrame) return;
        lastGlobalEvalFrame = Time.frameCount;

        PlayerNearbyFairyCount = 0;
        if (SimplePlayerController.Instance == null || ActiveHadas.Count == 0) return;

        Vector3 pPos = SimplePlayerController.Instance.transform.position;
        const float radiusSq = 25f; // 5m * 5m
        for (int i = ActiveHadas.Count - 1; i >= 0; i--)
        {
            HadaMadrina h = ActiveHadas[i];
            if (h == null) { ActiveHadas.RemoveAt(i); continue; }
            if ((h.transform.position - pPos).sqrMagnitude <= radiusSq)
            {
                PlayerNearbyFairyCount++;
            }
        }
    }

    public static void SpawnGroupInRoom(Vector3 center, float floorY, float roomHeight, Transform parent, int minCount = 5, int maxCount = 8)
    {
        int count = Random.Range(minCount, maxCount + 1);
        for (int i = 0; i < count; i++)
        {
            Vector3 offset = new Vector3(
                Random.Range(-1.8f, 1.8f),
                Random.Range(1.0f, Mathf.Max(1.4f, roomHeight - 1.0f)),
                Random.Range(-1.8f, 1.8f));
            Create(new Vector3(center.x + offset.x, floorY + offset.y, center.z + offset.z), parent);
        }
    }

    public static HadaMadrina Create(Vector3 position, Transform parent = null)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "HadaMadrina_Esencial";
        sphere.layer = 8;
        SphereCollider sc = sphere.GetComponent<SphereCollider>();
        if (sc != null)
        {
            sc.isTrigger = true;
            sc.radius = 1.1f; // Facilita impactar la esfera pequeña
        }
        sphere.transform.SetParent(parent, false);
        sphere.transform.position = position;
        sphere.transform.localScale = Vector3.one * 0.24f;

        EnemyHealth eh = sphere.AddComponent<EnemyHealth>();
        eh.maxHealth = 1f;
        eh.alturaBarra = 0.6f;

        HadaMadrina hada = sphere.AddComponent<HadaMadrina>();
        hada.InitializeVisuals();
        return hada;
    }

    void InitializeVisuals()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        fairyMaterial = new Material(shader);
        FantasmitaProtector.ConfigureMaterialTransparent(fairyMaterial);
        Color glow = new Color(0.85f, 0.96f, 1f, 1f);
        if (fairyMaterial.HasProperty("_BaseColor")) fairyMaterial.SetColor("_BaseColor", glow);
        if (fairyMaterial.HasProperty("_Color")) fairyMaterial.color = glow;
        fairyRenderer = GetComponent<Renderer>();
        if (fairyRenderer != null)
        {
            fairyRenderer.sharedMaterial = fairyMaterial;
            fairyRenderer.enabled = true;
        }

        fairyLight = gameObject.AddComponent<Light>();
        fairyLight.type = LightType.Point;
        fairyLight.shadows = LightShadows.None;
        fairyLight.color = new Color(0.75f, 0.95f, 1f);
        fairyLight.intensity = baseLightIntensity;
        fairyLight.range = baseLightRange;

        Velocity = Random.onUnitSphere * (maxSpeed * 0.4f);
        noiseSeedX = Random.Range(0f, 500f);
        noiseSeedY = Random.Range(0f, 500f);
        noiseSeedZ = Random.Range(0f, 500f);
        cruiseSpeedFactor = Random.Range(0.76f, 1.14f);
        orbitSense = Random.value < 0.5f ? 1f : -1f;
        isRandomlyVisible = Random.value < 0.65f;
        targetOpacity = isRandomlyVisible ? 1f : 0.22f;
        currentOpacity = targetOpacity;
        visibilityTimer = Random.Range(2.5f, 6f);
    }

    void OnEnable()
    {
        if (!ActiveHadas.Contains(this)) ActiveHadas.Add(this);
    }

    void OnDisable()
    {
        ActiveHadas.Remove(this);
    }

    void OnDestroy()
    {
        ActiveHadas.Remove(this);
        if (fairyMaterial != null) Destroy(fairyMaterial);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        UpdateGlobalPlayerFairyBuff();

        // 1. Sistema propio de ansiedad (solo activado por entidades hostiles)
        if (Time.time >= nextAnxietyTick)
        {
            nextAnxietyTick = Time.time + 0.25f;
            UpdateFairyAnxiety(0.25f);
            if (fairyAnxiety >= maxFairyAnxiety)
            {
                // Al llegar a ansiedad crítica, el hada desaparece (muere)
                Destroy(gameObject);
                return;
            }
        }

        // 2. Algoritmo de Flocking 3D (otras hadas + jugador como uno más de la manada)
        StepFlocking(Mathf.Min(Time.deltaTime, 0.05f));

        // 3. Opacidad aleatoria entre translúcida (0.22) y brillante (1.0) — nunca completamente invisible
        visibilityTimer -= Time.deltaTime;
        if (visibilityTimer <= 0f)
        {
            isRandomlyVisible = !isRandomlyVisible;
            visibilityTimer = isRandomlyVisible ? Random.Range(3f, 6.5f) : Random.Range(2f, 4.5f);
            targetOpacity = isRandomlyVisible ? 1f : Random.Range(0.20f, 0.38f);
        }
        float desiredAlpha = PlayerNearbyFairyCount >= 25 ? 1f : targetOpacity;
        currentOpacity = Mathf.MoveTowards(currentOpacity, desiredAlpha, Time.deltaTime * 1.3f);
        if (fairyRenderer != null && !fairyRenderer.enabled)
        {
            fairyRenderer.enabled = true;
        }

        // 4. Emitir más luz dependiendo de cuántas estén en conjunto y su opacidad actual
        UpdateGroupLuminosity(currentOpacity);
    }

    void UpdateFairyAnxiety(float dt)
    {
        bool hostileNear = false;
        float rSq = hostileDetectionRadius * hostileDetectionRadius;
        if (EntityManager.Instance != null)
        {
            var entities = EntityManager.Instance.activeEntities;
            for (int i = 0; i < entities.Count; i++)
            {
                GameObject e = entities[i];
                if (e != null && e.activeInHierarchy && EntityManager.Instance.IsHostileEntity(e))
                {
                    if ((e.transform.position - transform.position).sqrMagnitude <= rSq)
                    {
                        hostileNear = true;
                        break;
                    }
                }
            }
        }
        if (!hostileNear)
        {
            for (int i = 0; i < GatitoTetrico.ActiveGatitos.Count; i++)
            {
                GatitoTetrico cat = GatitoTetrico.ActiveGatitos[i];
                if (cat != null && cat.IsHostile && (cat.transform.position - transform.position).sqrMagnitude <= rSq)
                {
                    hostileNear = true;
                    break;
                }
            }
        }

        int peers = Mathf.Max(0, NearbyGroupCount - 1);
        float supportProtection = Mathf.Min(0.85f, peers * peerSupportPerFairy);
        float peerCalm = peers * peerCalmBonusPerFairy;

        // El Fantasmita Protector cercano actúa como guardia de las hadas (reduce miedo 75% y las calma)
        bool protectorNear = false;
        for (int i = 0; i < FantasmitaProtector.ActiveProtectors.Count; i++)
        {
            FantasmitaProtector fp = FantasmitaProtector.ActiveProtectors[i];
            if (fp != null && (fp.transform.position - transform.position).sqrMagnitude <= 100f)
            {
                protectorNear = true;
                break;
            }
        }
        if (protectorNear)
        {
            supportProtection = Mathf.Max(supportProtection, 0.75f);
            peerCalm += 8f;
        }

        if (hostileNear)
        {
            // Con 12+ compañeras juntas se protegen por completo entre sí; con menos, amortiguan fuertemente el miedo
            if (peers >= 11)
            {
                fairyAnxiety = Mathf.Max(0f, fairyAnxiety - (calmRecoveryRate + peerCalm) * dt);
            }
            else
            {
                float netGain = hostileAnxietyRate * (1f - supportProtection) - peerCalm * 0.35f;
                fairyAnxiety = Mathf.Clamp(fairyAnxiety + netGain * dt, 0f, maxFairyAnxiety);
            }
        }
        else
        {
            fairyAnxiety = Mathf.Max(0f, fairyAnxiety - (calmRecoveryRate + peerCalm) * dt);
        }
    }

    void StepFlocking(float dt)
    {
        Vector3 pos = transform.position;
        Vector3 sepSum = Vector3.zero;
        Vector3 alignSum = Vector3.zero;
        Vector3 cohSum = Vector3.zero;
        int neighbors = 0;
        int groupIn5m = 1; // Incluye esta misma hada

        float neighRadSq = neighborRadius * neighborRadius;
        float sepRadSq = separationRadius * separationRadius;
        const float groupRadSq = 25f;

        for (int i = 0; i < ActiveHadas.Count; i++)
        {
            HadaMadrina other = ActiveHadas[i];
            if (other == null || other == this) continue;

            Vector3 diff = pos - other.transform.position;
            float dSq = diff.sqrMagnitude;
            if (dSq <= groupRadSq) groupIn5m++;

            if (dSq < neighRadSq && dSq > 0.0001f)
            {
                neighbors++;
                alignSum += other.Velocity;
                cohSum += other.transform.position;

                if (dSq < sepRadSq)
                {
                    float d = Mathf.Sqrt(dSq);
                    sepSum += (diff / d) * (1f - d / separationRadius);
                }
            }
        }
        NearbyGroupCount = groupIn5m;

        // Considerar al jugador como UN miembro más de la manada (solo si está dentro de neighborRadius y con línea de visión)
        if (SimplePlayerController.Instance != null)
        {
            Vector3 playerTarget = SimplePlayerController.Instance.transform.position + SimplePlayerController.Instance.CurrentUpDirection * 0.9f;
            if (dt > 0.0001f)
            {
                estimatedPlayerVel = Vector3.Lerp(estimatedPlayerVel, (playerTarget - lastPlayerPos) / dt, dt * 6f);
            }
            lastPlayerPos = playerTarget;

            Vector3 diffPlayer = pos - playerTarget;
            float pDistSq = diffPlayer.sqrMagnitude;
            if (pDistSq < neighRadSq && pDistSq > 0.01f)
            {
                // Solo incluir al jugador en la manada si no hay una pared bloqueando la vista
                bool blockedByWall = Physics.Linecast(pos, playerTarget, out RaycastHit losHit, ~0, QueryTriggerInteraction.Ignore)
                    && !losHit.transform.CompareTag("Player");
                if (!blockedByWall)
                {
                    neighbors++;
                    alignSum += estimatedPlayerVel;
                    cohSum += playerTarget;

                    float pDist = Mathf.Sqrt(pDistSq);
                    if (pDist < 2.2f)
                    {
                        sepSum += (diffPlayer / pDist) * (1f - pDist / 2.2f) * 1.4f;
                    }
                }
            }
        }

        // Considerar al Fantasmita Protector cercano como guía/guardián de las hadas
        FantasmitaProtector nearestProtector = null;
        float bestProtSq = 196f; // 14m
        for (int i = 0; i < FantasmitaProtector.ActiveProtectors.Count; i++)
        {
            FantasmitaProtector fp = FantasmitaProtector.ActiveProtectors[i];
            if (fp == null) continue;
            float dSq = (fp.transform.position - pos).sqrMagnitude;
            if (dSq < bestProtSq)
            {
                bestProtSq = dSq;
                nearestProtector = fp;
            }
        }
        if (nearestProtector != null)
        {
            Vector3 diffProt = pos - nearestProtector.transform.position;
            float pDist = Mathf.Sqrt(bestProtSq);
            neighbors++;
            alignSum += nearestProtector.CurrentVelocity;
            cohSum += nearestProtector.transform.position;
            if (pDist < 1.8f && pDist > 0.01f)
            {
                sepSum += (diffProt / pDist) * (1f - pDist / 1.8f) * 1.2f;
            }
        }

        Vector3 steer = Vector3.zero;
        Vector3 upRef = SimplePlayerController.Instance != null ? SimplePlayerController.Instance.CurrentUpDirection : Vector3.up;

        // Cadencia orgánica de impulso y planeo con Perlin Noise (evita velocidad mecánica constante)
        float t = Time.time;
        float glideWave = Mathf.PerlinNoise(noiseSeedX + t * 0.35f, noiseSeedY);
        float desiredCruise = maxSpeed * cruiseSpeedFactor * Mathf.Lerp(0.55f, 1.05f, glideWave);

        if (neighbors > 0)
        {
            // 1. Separación proporcional cuadrática (suave al borde, firme si están muy pegadas, sin vibración)
            if (sepSum.sqrMagnitude > 0.0001f)
            {
                float sepMag = Mathf.Clamp01(sepSum.magnitude);
                steer += sepSum.normalized * (maxSteerForce * 0.85f * sepMag * separationWeight);
            }

            // 2. Alineación fluida hacia la velocidad promedio de la manada
            Vector3 avgVel = alignSum / neighbors;
            if (avgVel.sqrMagnitude > 0.01f)
            {
                Vector3 desiredAlign = Vector3.ClampMagnitude(avgVel, desiredCruise);
                steer += (desiredAlign - Velocity) * (alignmentWeight * 0.85f);
            }

            // 3. Cohesión tipo "Arrive" (zona muerta suave cerca del centroide) + ligera órbita envolvente
            Vector3 center = cohSum / neighbors;
            Vector3 toCenter = center - pos;
            float distCenter = toCenter.magnitude;
            if (distCenter > 0.25f)
            {
                Vector3 dirCenter = toCenter / distCenter;
                float arriveWeight = Mathf.Clamp01((distCenter - 1.5f) / 4.2f);
                steer += (dirCenter * (desiredCruise * arriveWeight) - Velocity * 0.25f) * (cohesionWeight * 0.9f);

                // Componente tangencial/orbital sutil para describir curvas mágicas en vez de ir en línea recta y rebotar
                Vector3 tangent = Vector3.Cross(dirCenter, upRef);
                if (tangent.sqrMagnitude < 0.01f) tangent = Vector3.Cross(dirCenter, Vector3.right);
                steer += tangent.normalized * (orbitSense * 1.15f * Mathf.Clamp01(1f - distCenter / neighborRadius));
            }
        }
        else if (ActiveHadas.Count > 1)
        {
            // Si está aislada, busca suavemente al hada más cercana
            HadaMadrina closest = null;
            float best = float.MaxValue;
            for (int i = 0; i < ActiveHadas.Count; i++)
            {
                HadaMadrina other = ActiveHadas[i];
                if (other == null || other == this) continue;
                float dSq = (other.transform.position - pos).sqrMagnitude;
                if (dSq < best) { best = dSq; closest = other; }
            }
            if (closest != null)
            {
                Vector3 toClosest = closest.transform.position - pos;
                if (toClosest.sqrMagnitude > 0.01f)
                    steer += (toClosest.normalized * desiredCruise - Velocity) * 0.75f;
            }
        }

        // 4. Evasión anticipada de paredes/techos/columnas con 5 sensores en abanico 3D (desvío tangencial suave)
        if (Velocity.sqrMagnitude > 0.01f)
        {
            Vector3 fwd = Velocity.normalized;
            Vector3 side = Vector3.Cross(fwd, upRef);
            if (side.sqrMagnitude < 0.01f) side = Vector3.Cross(fwd, Vector3.right);
            side.Normalize();
            Vector3 upOrtho = Vector3.Cross(side, fwd).normalized;

            Vector3[] feelers = {
                fwd,
                (fwd + side * 0.55f).normalized,
                (fwd - side * 0.55f).normalized,
                (fwd + upOrtho * 0.55f).normalized,
                (fwd - upOrtho * 0.55f).normalized
            };

            const int roomMask = 1 << 6;
            for (int f = 0; f < feelers.Length; f++)
            {
                float probeDist = (f == 0) ? 1.65f : 1.15f;
                if (Physics.Raycast(pos, feelers[f], out RaycastHit hit, probeDist, roomMask, QueryTriggerInteraction.Ignore))
                {
                    float urgency = 1f - (hit.distance / probeDist);
                    Vector3 slide = Vector3.ProjectOnPlane(fwd, hit.normal);
                    Vector3 avoidDir = (hit.normal + slide * 0.65f).normalized;
                    steer += avoidDir * (maxSteerForce * 1.4f * urgency * (f == 0 ? 1.2f : 0.65f));
                }
            }
        }

        // 5. Turbulencia orgánica 3D con Perlin Noise (corriente de aire suave en vez de senoidales repetitivas)
        Vector3 wind = new Vector3(
            Mathf.PerlinNoise(noiseSeedX + t * 0.55f, noiseSeedY + t * 0.25f) - 0.5f,
            Mathf.PerlinNoise(noiseSeedY + t * 0.45f, noiseSeedZ + t * 0.30f) - 0.5f,
            Mathf.PerlinNoise(noiseSeedZ + t * 0.50f, noiseSeedX + t * 0.20f) - 0.5f) * 2.6f;
        steer += wind;

        // 6. Integración suavizada con inercia de giro y deslizamiento tangencial en contacto con muros
        steer = Vector3.ClampMagnitude(steer, maxSteerForce);
        smoothedSteer = Vector3.Lerp(smoothedSteer, steer, dt * 5.5f);
        Velocity += smoothedSteer * dt;

        // Mantener velocidad en un rango fluido [minCruise, desiredCruise * 1.15]
        float speed = Velocity.magnitude;
        float minCruise = desiredCruise * 0.38f;
        float maxNow = Mathf.Max(desiredCruise * 1.15f, maxSpeed);
        if (speed > maxNow)
            Velocity = Velocity * (Mathf.Lerp(speed, maxNow, dt * 4f) / speed);
        else if (speed > 0.001f && speed < minCruise)
            Velocity = Velocity * (Mathf.Lerp(speed, minCruise, dt * 3f) / speed);

        Vector3 step = Velocity * dt;
        float stepDist = step.magnitude;
        if (stepDist > 0.0001f && Physics.SphereCast(pos, 0.20f, step / stepDist, out RaycastHit wallHit, stepDist + 0.14f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            // Deslizarse suavemente a lo largo del muro en lugar de rebotar como pelota
            Vector3 slideVel = Vector3.ProjectOnPlane(Velocity, wallHit.normal);
            Velocity = slideVel * 0.85f + wallHit.normal * 0.45f;
            transform.position = pos + wallHit.normal * 0.05f + slideVel * (dt * 0.5f);
            return;
        }
        transform.position = pos + step;
    }

    void UpdateGroupLuminosity(float alpha)
    {
        if (fairyLight == null) return;

        // Optimización: encender la luz puntual solo si está cerca del jugador
        bool nearPlayer = SimplePlayerController.Instance == null
            || (SimplePlayerController.Instance.transform.position - transform.position).sqrMagnitude <= 400f;
        fairyLight.enabled = nearPlayer;

        float lumScale = Mathf.Lerp(0.32f, 1.0f, Mathf.Clamp01(alpha));
        if (nearPlayer)
        {
            float targetIntensity = Mathf.Min(maxLightIntensity, baseLightIntensity + (NearbyGroupCount - 1) * bonusIntensityPerFairy) * lumScale;
            float targetRange = baseLightRange + Mathf.Min(8f, (NearbyGroupCount - 1) * 0.35f);
            fairyLight.intensity = Mathf.Lerp(fairyLight.intensity, targetIntensity, Time.deltaTime * 5f);
            fairyLight.range = Mathf.Lerp(fairyLight.range, targetRange, Time.deltaTime * 5f);
        }

        // Si el hada está asustada por un hostil, su color se torna más tenue/violeta; si hay 25+ brilla dorado
        if (fairyMaterial != null)
        {
            Color col = PlayerNearbyFairyCount >= 25
                ? new Color(1f, 0.96f, 0.55f, alpha)
                : Color.Lerp(new Color(0.75f, 0.95f, 1f, alpha), new Color(0.65f, 0.35f, 0.95f, alpha), fairyAnxiety / maxFairyAnxiety);
            col.a = Mathf.Clamp(alpha, 0.20f, 1f);
            if (fairyMaterial.HasProperty("_BaseColor")) fairyMaterial.SetColor("_BaseColor", col);
            if (fairyMaterial.HasProperty("_Color")) fairyMaterial.color = col;
            if (nearPlayer) fairyLight.color = new Color(col.r, col.g, col.b, 1f);
        }
    }
}
