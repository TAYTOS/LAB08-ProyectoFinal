using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD NEUTRAL: Fantasmita Protector (usa modelo scary-halloween-ghost).
/// - No es afectado por la gravedad, atraviesa paredes y cambia su orientación a su antojo.
/// - No tiene miedo.
/// - Camina con mezcla de Wandering formando guardias en bucles desde su cuarto inicial (alta densidad de objetos)
///   hacia salas vacías, evitando zonas sin luminosidad.
/// - Al encontrarse con una entidad hermana (otro FantasmitaProtector), intercambian sus bucles.
/// - Al morir, da nacimiento a un FantasmaCorrompido en una zona oscura cercana.
/// - Aleatoriamente se muestra visible por unos cuantos segundos.
/// </summary>
public class FantasmitaProtector : MonoBehaviour
{
    public const string TipoEntidad = "NEUTRAL";
    public static readonly List<FantasmitaProtector> ActiveProtectors = new List<FantasmitaProtector>();

    [Header("Movimiento y Bucle de Guardia")]
    public float moveSpeed = 2.4f;
    public float wanderStrength = 0.9f;
    public float velocitySmoothness = 2.8f;
    public float rotationSmoothness = 4.2f;
    public float sisterSwapDistance = 3.5f;

    [Header("Orientación y Opacidad Aleatoria (0.2 - 1.0)")]
    public float orientationChangeMin = 6f;
    public float orientationChangeMax = 14f;
    public float visibleMinDuration = 3f;
    public float visibleMaxDuration = 6.5f;
    public float translucentMinDuration = 2f;
    public float translucentMaxDuration = 5f;
    [Range(0.2f, 1f)] public float minOpacity = 0.2f;
    [Range(0.2f, 1f)] public float maxOpacity = 1.0f;

    public List<Vector3> loopWaypoints = new List<Vector3>();
    public Vector3 CurrentVelocity => currentVelocity;
    public bool IsEscortingHadas { get; private set; }
    private readonly List<Vector3> safeRoomAnchors = new List<Vector3>();
    private int currentWaypointIndex = 0;
    private float swapCooldownUntil = 0f;
    private float nextOrientationChange;
    private Quaternion targetOrientationOffset = Quaternion.identity;
    private Quaternion currentOrientationOffset = Quaternion.identity;
    private bool matchingPlayerOrientation = false;

    private float visibilityTimer;
    private bool isFullyVisible = true;
    private float currentOpacity = 1f;
    private float targetOpacity = 1f;
    private Vector3 currentVelocity = Vector3.zero;
    private float noiseSeed;
    private Renderer[] renderers;
    private readonly List<Material> ghostMaterials = new List<Material>();
    private Light allyGlowLight;
    private EnemyHealth health;
    private bool spawnedCorruptedOnDeath = false;

    public static FantasmitaProtector Create(Vector3 spawnPos, GameObject modelPrefab, Transform parent)
    {
        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, Quaternion.identity, parent);
            root.name = "FantasmitaProtector_Neutral";
            // Asegurar escala manejable
            root.transform.localScale = Vector3.one * 0.85f;
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "FantasmitaProtector_Neutral";
            root.transform.SetParent(parent, false);
            root.transform.position = spawnPos;
            root.transform.localScale = new Vector3(0.75f, 0.9f, 0.75f);
        }

        // Atraviesa paredes: usar solo collider trigger en capa 8 para recibir impactos sin chocar con muros
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
        {
            col.isTrigger = true;
        }
        if (root.GetComponentInChildren<Collider>() == null)
        {
            SphereCollider sc = root.AddComponent<SphereCollider>();
            sc.radius = 0.7f;
            sc.isTrigger = true;
        }

        FantasmitaProtector ghost = root.AddComponent<FantasmitaProtector>();
        ghost.InitializeLoop(spawnPos);
        return ghost;
    }

    void Awake()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        health = GetComponent<EnemyHealth>();
        if (health == null)
        {
            health = gameObject.AddComponent<EnemyHealth>();
            health.maxHealth = 80f;
            health.alturaBarra = 1.6f;
        }
        health.OnDeath += HandleDeathSpawnCorrupted;

        isFullyVisible = true;
        noiseSeed = Random.Range(0f, 500f);
        currentOpacity = maxOpacity;
        targetOpacity = maxOpacity;
        PrepareTransparentMaterials();
        visibilityTimer = Random.Range(visibleMinDuration, visibleMaxDuration);
        nextOrientationChange = Time.time + Random.Range(orientationChangeMin, orientationChangeMax);
    }

    void OnEnable()
    {
        if (!ActiveProtectors.Contains(this)) ActiveProtectors.Add(this);
    }

    void OnDisable()
    {
        ActiveProtectors.Remove(this);
    }

    void OnDestroy()
    {
        ActiveProtectors.Remove(this);
        if (health != null) health.OnDeath -= HandleDeathSpawnCorrupted;
        foreach (Material material in ghostMaterials) Destroy(material);
    }

    public void InitializeLoop(Vector3 startPoint)
    {
        loopWaypoints.Clear();
        loopWaypoints.Add(startPoint);

        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        List<RoomData> safeRooms = new List<RoomData>();
        List<RoomData> emptyLit = new List<RoomData>();
        List<RoomData> otherLit = new List<RoomData>();
        safeRoomAnchors.Clear();

        if (rooms != null)
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                RoomData r = rooms[i];
                if (r == null) continue;
                if (r.archetype == RoomArchetype.SafeRoom)
                {
                    safeRooms.Add(r);
                    safeRoomAnchors.Add(r.FloorCenter + Vector3.up * 2.1f);
                    continue;
                }
                if (r.archetype == RoomArchetype.Dark || r.illuminationLevel <= 0.05f) continue;
                if (r.archetype == RoomArchetype.Empty) emptyLit.Add(r);
                else otherLit.Add(r);
            }
        }

        // Incluir siempre al menos una Habitación Segura como punto de guardia/guía para las hadas
        if (safeRooms.Count > 0)
        {
            RoomData guardedSafe = safeRooms[Random.Range(0, safeRooms.Count)];
            loopWaypoints.Add(guardedSafe.FloorCenter + Vector3.up * 2.1f);
        }

        // Priorizar salas vacías iluminadas para el resto del bucle de guardia
        int desiredStops = Random.Range(2, 5);
        for (int i = 0; i < desiredStops; i++)
        {
            RoomData chosen = null;
            if (emptyLit.Count > 0)
            {
                int idx = Random.Range(0, emptyLit.Count);
                chosen = emptyLit[idx];
                emptyLit.RemoveAt(idx);
            }
            else if (otherLit.Count > 0)
            {
                int idx = Random.Range(0, otherLit.Count);
                chosen = otherLit[idx];
                otherLit.RemoveAt(idx);
            }

            if (chosen != null)
            {
                Vector3 wp = chosen.FloorCenter + Vector3.up * Random.Range(1.2f, 2.8f);
                loopWaypoints.Add(wp);
            }
        }

        // Cerrar el bucle regresando a su punto de partida
        if (loopWaypoints.Count == 1)
        {
            loopWaypoints.Add(startPoint + new Vector3(Random.Range(-6f, 6f), Random.Range(0.5f, 2f), Random.Range(-6f, 6f)));
        }
        currentWaypointIndex = 1 % loopWaypoints.Count;
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        // 1. Opacidad espectral aleatoria entre 0.2 y 1.0 (nunca completamente invisible)
        visibilityTimer -= Time.deltaTime;
        if (visibilityTimer <= 0f)
        {
            isFullyVisible = !isFullyVisible;
            visibilityTimer = isFullyVisible
                ? Random.Range(visibleMinDuration, visibleMaxDuration)
                : Random.Range(translucentMinDuration, translucentMaxDuration);
            targetOpacity = isFullyVisible ? maxOpacity : Random.Range(minOpacity, 0.45f);
        }
        currentOpacity = Mathf.MoveTowards(currentOpacity, targetOpacity, Time.deltaTime * 1.1f);
        ApplyOpacity(Mathf.Clamp(currentOpacity, minOpacity, maxOpacity));

        // 2. Cambiar orientación libremente a su antojo; al acercarse a <= 10m del jugador adopta SIEMPRE su orientación
        SimplePlayerController spcOrient = SimplePlayerController.Instance;
        bool playerWithin10m = spcOrient != null && (spcOrient.transform.position - transform.position).sqrMagnitude <= 100f; // 10m

        if (playerWithin10m)
        {
            matchingPlayerOrientation = true;
            targetOrientationOffset = Quaternion.identity;
        }
        else
        {
            if (matchingPlayerOrientation)
            {
                matchingPlayerOrientation = false;
                nextOrientationChange = Time.time + 0.5f;
            }
            if (Time.time >= nextOrientationChange)
            {
                nextOrientationChange = Time.time + Random.Range(orientationChangeMin, orientationChangeMax);
                RoomGravityOrientation randOrient = (RoomGravityOrientation)Random.Range(0, 6);
                Vector3 up = -GravityEventManager.GetGravityVector(randOrient);
                targetOrientationOffset = randOrient == RoomGravityOrientation.DeCabeza
                    ? Quaternion.AngleAxis(180f, Vector3.forward)
                    : Quaternion.FromToRotation(Vector3.up, up);
            }
        }
        currentOrientationOffset = Quaternion.Slerp(currentOrientationOffset, targetOrientationOffset, Time.deltaTime * 3.5f);

        // 3. Guardia y guía de las Hadas Madrinas de los lugares seguros + patrulla en bucle suave tipo pez
        if (loopWaypoints.Count > 0)
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            Vector3 target = loopWaypoints[currentWaypointIndex];
            float speedFactor = 1f;
            IsEscortingHadas = false;

            // A) Detectar si alguna hada cercana está asustada por una amenaza y acudir a protegerla
            HadaMadrina stressedFairy = null;
            float bestFairyDistSq = 256f; // 16m
            int nearbyHadas = 0;
            for (int i = 0; i < HadaMadrina.ActiveHadas.Count; i++)
            {
                HadaMadrina h = HadaMadrina.ActiveHadas[i];
                if (h == null) continue;
                float dSq = (h.transform.position - transform.position).sqrMagnitude;
                if (dSq <= 100f) nearbyHadas++;
                if (h.fairyAnxiety > 15f && dSq < bestFairyDistSq)
                {
                    bestFairyDistSq = dSq;
                    stressedFairy = h;
                }
            }

            if (stressedFairy != null)
            {
                // Acudir junto al hada en peligro para calmarla y ahuyentar fantasmas corrompidos
                target = stressedFairy.transform.position + Vector3.up * 0.8f;
                speedFactor = 1.45f;
                IsEscortingHadas = true;
                targetOpacity = maxOpacity;
            }
            else if (nearbyHadas > 0 && safeRoomAnchors.Count > 0
                && AnxietyManager.Instance != null && AnxietyManager.Instance.currentAnxiety >= 55f
                && SimplePlayerController.Instance != null
                && (SimplePlayerController.Instance.transform.position - transform.position).sqrMagnitude <= 196f)
            {
                // Guiar al jugador y a las hadas hacia la Habitación Segura más cercana
                Vector3 nearestSafe = safeRoomAnchors[0];
                float minSafeSq = (nearestSafe - transform.position).sqrMagnitude;
                for (int s = 1; s < safeRoomAnchors.Count; s++)
                {
                    float sSq = (safeRoomAnchors[s] - transform.position).sqrMagnitude;
                    if (sSq < minSafeSq) { minSafeSq = sSq; nearestSafe = safeRoomAnchors[s]; }
                }
                target = nearestSafe;
                speedFactor = 1.2f;
                IsEscortingHadas = true;
                targetOpacity = maxOpacity;
            }
            else
            {
                if (nearbyHadas > 0) IsEscortingHadas = true;
                Vector3 toLoop = target - transform.position;
                if (toLoop.sqrMagnitude < 2.25f)
                {
                    currentWaypointIndex = (currentWaypointIndex + 1) % loopWaypoints.Count;
                    target = loopWaypoints[currentWaypointIndex];
                }
            }

            Vector3 toTarget = target - transform.position;

            float tt = Time.time * 0.35f;
            Vector3 swimDrift = new Vector3(
                Mathf.PerlinNoise(noiseSeed + tt, 1.7f) - 0.5f,
                (Mathf.PerlinNoise(noiseSeed + tt * 0.85f, 4.9f) - 0.5f) * 0.7f,
                Mathf.PerlinNoise(noiseSeed + tt, 8.3f) - 0.5f) * (wanderStrength * 1.6f);

            Vector3 desiredDir = (toTarget.sqrMagnitude > 0.04f ? (toTarget.normalized + swimDrift * 0.45f) : swimDrift).normalized;
            float glideMod = Mathf.Lerp(0.75f, 1.15f, Mathf.PerlinNoise(noiseSeed + tt * 0.7f, 12.4f));
            Vector3 targetVel = desiredDir * (moveSpeed * speedFactor * glideMod);
            currentVelocity = Vector3.Lerp(currentVelocity, targetVel, dt * velocitySmoothness);
            transform.position += currentVelocity * dt;

            if (currentVelocity.sqrMagnitude > 0.04f)
            {
                Vector3 upRef = (matchingPlayerOrientation && spcOrient != null)
                    ? spcOrient.CurrentUpDirection
                    : Vector3.up;
                Quaternion look = Quaternion.LookRotation(currentVelocity.normalized, upRef) * currentOrientationOffset;
                transform.rotation = Quaternion.Slerp(transform.rotation, look, dt * rotationSmoothness);
            }
        }

        // 4. Si se encuentra con una entidad hermana, intercambian bucles
        if (Time.time >= swapCooldownUntil)
        {
            float swapDistSq = sisterSwapDistance * sisterSwapDistance;
            for (int i = 0; i < ActiveProtectors.Count; i++)
            {
                FantasmitaProtector sister = ActiveProtectors[i];
                if (sister == null || sister == this || Time.time < sister.swapCooldownUntil) continue;
                if ((sister.transform.position - transform.position).sqrMagnitude <= swapDistSq)
                {
                    SwapLoopsWith(sister);
                    break;
                }
            }
        }
    }

    void SwapLoopsWith(FantasmitaProtector sister)
    {
        List<Vector3> temp = new List<Vector3>(loopWaypoints);
        loopWaypoints.Clear();
        loopWaypoints.AddRange(sister.loopWaypoints);
        sister.loopWaypoints.Clear();
        sister.loopWaypoints.AddRange(temp);

        currentWaypointIndex = 0;
        sister.currentWaypointIndex = 0;
        swapCooldownUntil = Time.time + 10f;
        sister.swapCooldownUntil = Time.time + 10f;
    }

    void PrepareTransparentMaterials()
    {
        ghostMaterials.Clear();
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            if (r == null || r.GetComponentInParent<Canvas>() != null) continue;
            r.enabled = true;
            ApplySpectralMaterials(r, new Color(0.58f, 0.90f, 1f), ghostMaterials);
        }

        if (allyGlowLight == null)
        {
            GameObject lObj = new GameObject("ProtectorAllyLight");
            lObj.transform.SetParent(transform, false);
            lObj.transform.localPosition = Vector3.zero;
            allyGlowLight = lObj.AddComponent<Light>();
            allyGlowLight.type = LightType.Point;
            allyGlowLight.shadows = LightShadows.None;
            allyGlowLight.color = new Color(0.58f, 0.94f, 1.0f);
            allyGlowLight.range = 7.0f;
            allyGlowLight.intensity = 1.6f;
        }
    }

    internal static Material CreateSpectralMaterial(Color tint)
    {
        // La plantilla guarda la variante transparente en el Player.
        Material material = new Material(Resources.Load<Material>("Materials/EspectralURP"));
        material.SetColor("_BaseColor", tint);
        return material;
    }

    internal static void ApplySpectralMaterials(Renderer renderer, Color tint, List<Material> ownedMaterials)
    {
        Material[] slots = renderer.sharedMaterials;
        for (int i = 0; i < slots.Length; i++)
        {
            Material source = slots[i];
            Material spectral = CreateSpectralMaterial(tint);
            if (source != null && source.mainTexture != null)
            {
                spectral.mainTexture = source.mainTexture;
                spectral.mainTextureScale = source.mainTextureScale;
                spectral.mainTextureOffset = source.mainTextureOffset;
            }

            slots[i] = spectral;
            ownedMaterials.Add(spectral);
        }

        renderer.sharedMaterials = slots;
    }

    public static void ConfigureMaterialTransparent(Material mat)
    {
        if (mat == null) return;
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetInt("_ZWrite", 0);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_ALPHABLEND_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
    }

    void ApplyOpacity(float alpha)
    {
        if (allyGlowLight != null)
            allyGlowLight.intensity = Mathf.Lerp(0.55f, 1.85f, alpha);
        for (int i = 0; i < ghostMaterials.Count; i++)
        {
            Material mat = ghostMaterials[i];
            if (mat == null) continue;
            if (mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                c.a = alpha;
                mat.SetColor("_BaseColor", c);
            }
            if (mat.HasProperty("_Color"))
            {
                Color c = mat.color;
                c.a = alpha;
                mat.color = c;
            }
        }
    }

    void HandleDeathSpawnCorrupted()
    {
        if (spawnedCorruptedOnDeath) return;
        spawnedCorruptedOnDeath = true;

        // Buscar la zona oscura más cercana para dar nacimiento a un Fantasma Corrompido
        Vector3 spawnPos = transform.position;
        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        float bestDistSq = float.MaxValue;
        if (rooms != null)
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                RoomData r = rooms[i];
                if (r == null) continue;
                if (r.archetype == RoomArchetype.Dark || r.illuminationLevel < 0.25f)
                {
                    float dSq = (r.FloorCenter - transform.position).sqrMagnitude;
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        spawnPos = r.FloorCenter + Vector3.up * 1.8f;
                    }
                }
            }
        }

        GameObject corruptedModel = ProceduralLevelGenerator.Instance != null
            ? ProceduralLevelGenerator.Instance.ResolveCorruptedGhostPrefab()
            : null;
        FantasmaCorrompido.Create(spawnPos, corruptedModel, null);
    }
}
