using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

public enum TraumaType
{
    Presuntivo, // Highlight Amarillo, 50% de efectividad, se elimina al terminar el nivel
    Efectivo    // Highlight Rojo, 100% de efectividad, aumenta ansiedad al obtenerlo (+35), se cura al mantenerse estable bajo sus efectos
}

public enum AnxietySource
{
    Environment,
    Entity,
    ObjectEntity,
    Trauma
}

[System.Serializable]
public class ActiveTrauma
{
    public PhobiaType phobia;
    public TraumaType type;
    public float timeStableUnderEffect = 0f;
}

public class AnxietyManager : MonoBehaviour
{
    public static AnxietyManager Instance;

    [Header("Estado de Ansiedad")]
    [Range(0, 100)]
    public float currentAnxiety = 0f;
    public float maxAnxiety = 100f;
    
    [Tooltip("Tasa a la que se recupera la ansiedad (se reduce) por segundo en estado de relajación.")]
    public float baseRecoveryRate = 8f;
    
    [Header("Fobias y Traumas del Jugador")]
    [Tooltip("Lista de traumas activos del jugador (Presuntivos al 50% y Efectivos al 100%).")]
    public List<ActiveTrauma> activeTraumas = new List<ActiveTrauma>();
    [Tooltip("Añade aquí las fobias que sufre el jugador para que afecten su nivel de ansiedad (sincronizado con activeTraumas).")]
    public List<PhobiaType> activePhobias = new List<PhobiaType>();
    
    [Header("Configuración de Consecuencias")]
    [Tooltip("Umbral (0-100) en el cual el jugador sufre un evento de pánico (Alteración de entorno).")]
    public float criticalThreshold = 80f;
    [Tooltip("Umbral (0-100) en el cual se materializa una entidad física.")]
    public float entitySpawnThreshold = 95f;
    [Tooltip("Prefab de la entidad que spawnea (Ej. El Gato Tétrico)")]
    public GameObject entityPrefabToSpawn;
    
    [Header("Rendimiento y Visibilidad")]
    [Tooltip("Radio de profundidad de renderizado. 1 = Cuarto actual + Adyacentes. 2 = Adyacentes de adyacentes.")]
    [Range(1, 4)]
    public int visibilityDepth = 2;

    [Header("Muerte por Ansiedad")]
    [Tooltip("Sprite (PNG) para renderizar el jugador muerto en el piso")]
    public Sprite deadPlayerSprite;
    [Tooltip("Segundos consecutivos en 100% de ansiedad antes de morir")]
    public float timeToDie = 15f;
    private float deathTimer = 0f;
    public bool isDead = false;

    public bool IsCritical => !isDead && currentAnxiety >= criticalThreshold;
    public RoomData CurrentRoom => currentRoom;
    public int QuickExitCount { get; private set; }
    public string LastFearReason { get; private set; }
    public float quickExitSeconds = 1.2f;
    public float gazeGraceSeconds = 2f;
    private readonly Dictionary<RoomData, float> enteredRooms = new Dictionary<RoomData, float>();
    private float lastQuickExit = -10f;
    private EnemyAIController gazedEntity;
    private float gazeDuration;

    private struct AnxietyHistorySample
    {
        public float time;
        public float anxiety;
    }

    private readonly List<AnxietyHistorySample> anxietyHistory = new List<AnxietyHistorySample>();
    private float nextHistorySampleTime = 0f;
    private float lastEntityAnxietyTime = -100f;
    private float objectEntityGainWindow = 0f;
    private float highAnxietyAbove75Seconds = 0f;
    private bool reachedSprintFatigueRecently = false;
    private float lastSprintFatigueTime = -100f;
    private float darkZoneSeconds = 0f;
    private float smallRoomSeconds = 0f;
    private float largeRoomSeconds = 0f;
    private float nextEffectivePhobiaUnlockTime = 0f;

    public void AddAnxiety(float amount, AnxietySource source = AnxietySource.Environment, bool ignoreProtections = false)
    {
        if (isDead || SafeRoomProtection.ProtectsPlayer) return;
        float gain = Mathf.Max(0f, amount);
        if (!ignoreProtections)
        {
            if (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsEmpowered) return;
            HadaMadrina.UpdateGlobalPlayerFairyBuff();
            if (HadaMadrina.IsPlayerInvulnerableToAnxiety) return; // Buff de 25+ Hadas Madrinas en 5m
            if (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsMeditationProtected)
            {
                gain *= 0.05f; // Pastilla de meditación: protege la subida de ansiedad en un 95%
            }
        }
        if (gain > 0f)
        {
            if (source == AnxietySource.Entity)
                lastEntityAnxietyTime = Time.time;
            else if (source == AnxietySource.ObjectEntity)
            {
                lastEntityAnxietyTime = Time.time;
                objectEntityGainWindow = Mathf.Min(100f, objectEntityGainWindow + gain);
            }
            else if (source == AnxietySource.Trauma)
            {
                // El salto de +35 por adquirir un trauma NO debe contar como ganancia para encadenar otras fobias
                for (int i = 0; i < anxietyHistory.Count; i++)
                {
                    var s = anxietyHistory[i];
                    s.anxiety = Mathf.Min(maxAnxiety, s.anxiety + gain);
                    anxietyHistory[i] = s;
                }
            }
        }
        currentAnxiety = Mathf.Clamp(currentAnxiety + gain, 0f, maxAnxiety);
    }

    public void NotifyHeavyFallImpact(float impactSpeed)
    {
        // Ansiedad fuerte simulando daño de caída: crece de forma no lineal con la velocidad de impacto
        float fallAnxiety = Mathf.Clamp(Mathf.Pow(Mathf.Max(0f, impactSpeed - 9.5f), 1.45f) * 3.2f, 12f, 65f);
        AddAnxiety(fallAnxiety, AnxietySource.Environment);
        LastFearReason = "Impacto de caída a gran velocidad";

        // Gran daño de caída (>= 17.5 m/s) desbloquea Vértigo de forma efectiva
        if (impactSpeed >= 17.5f && (!HasTrauma(PhobiaType.Vertigo) || GetPhobiaEffectiveness(PhobiaType.Vertigo) < 1f))
        {
            InflictEffectiveTrauma(PhobiaType.Vertigo, "Gran impacto de caída desde altura");
        }
    }

    public void Calm(float amount)
    {
        currentAnxiety = Mathf.Clamp(currentAnxiety - Mathf.Max(0f, amount), 0f, maxAnxiety);
        deathTimer = 0f;
        if (currentAnxiety < criticalThreshold)
        {
            hasTriggeredConsequence = false;
            LimpiarParedesParanoia();
        }
        if (currentAnxiety < entitySpawnThreshold) hasTriggeredEntity = false;
        gazeDuration = 0f;
    }

    public void RecordRoomEntry(RoomData room)
    {
        if (room == null) return;
        if (!enteredRooms.ContainsKey(room)) enteredRooms[room] = Time.time;
        currentRoom = room;
        UpdateRoomVisibility();
    }

    public void RecordRoomExit(RoomData room)
    {
        if (room == null || !enteredRooms.TryGetValue(room, out float enteredAt)) return;
        enteredRooms.Remove(room);
        if (room.archetype != RoomArchetype.SafeRoom && Time.time - enteredAt <= quickExitSeconds
            && Time.time - lastQuickExit >= 8f)
        {
            AddAnxiety(maxAnxiety * 0.10f);
            QuickExitCount++;
            LastFearReason = "Retirada rápida de una habitación";
            lastQuickExit = Time.time;
        }
        if (currentRoom == room)
        {
            currentRoom = null;
            float best = float.MaxValue;
            foreach (RoomData candidate in enteredRooms.Keys)
            {
                if (candidate == null) continue;
                float distance = (candidate.FloorCenter - transform.position).sqrMagnitude;
                if (distance < best) { best = distance; currentRoom = candidate; }
            }
        }
    }

    public RoomData currentRoom;
    private bool hasTriggeredConsequence = false;
    private bool hasTriggeredEntity = false;
    private HashSet<RoomData> currentlyVisibleRooms = new HashSet<RoomData>();
    private RoomData[] cachedRooms = null;
    private float updateTimer = 0f;
    private float logTimer = 0f;
    private float visibilityTimer = 0f;

    // Paredes y distorsiones no procedurales generadas por la paranoia/ansiedad
    private List<GameObject> activeGlitchWalls = new List<GameObject>();
    private List<FlickeringLight> activeCorruptedLights = new List<FlickeringLight>();
    private List<RoomData> corruptedRooms = new List<RoomData>();

    // Variables para el filtro visual
    private Volume anxietyVolume;
    private ColorAdjustments colorAdjustments;
    private float smoothedAnxietyRate = 0f;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        // El jugador comienza la partida sin ningún trauma activo
        activeTraumas.Clear();
        activePhobias.Clear();
        SetupAnxietyVisuals();
    }

    public void AddTrauma(PhobiaType phobia, TraumaType type)
    {
        ActiveTrauma existing = activeTraumas.Find(t => t.phobia == phobia);
        if (existing != null)
        {
            // Si ya tiene un trauma presuntivo y sufre la versión efectiva, se eleva a Efectivo
            if (type == TraumaType.Efectivo && existing.type == TraumaType.Presuntivo)
            {
                existing.type = TraumaType.Efectivo;
                existing.timeStableUnderEffect = 0f;
                AddAnxiety(35f, AnxietySource.Trauma); // Incremento considerable inmediato de ansiedad (sin encadenar fobias)
                nextEffectivePhobiaUnlockTime = Time.time + 15f;
                if (AnxietyUI.Instance != null)
                {
                    AnxietyUI.Instance.MostrarNotificacionTrauma($"¡TRAUMA ELEVADO A EFECTIVO: {phobia} (+35 Ansiedad)!", new Color(1f, 0.2f, 0.2f));
                }
            }
            return;
        }

        ActiveTrauma nuevo = new ActiveTrauma { phobia = phobia, type = type };
        activeTraumas.Add(nuevo);
        if (!activePhobias.Contains(phobia)) activePhobias.Add(phobia);

        if (type == TraumaType.Efectivo)
        {
            AddAnxiety(35f, AnxietySource.Trauma); // Aumento considerable del nivel de ansiedad (sin encadenar fobias)
            nextEffectivePhobiaUnlockTime = Time.time + 15f;
            if (AnxietyUI.Instance != null)
            {
                AnxietyUI.Instance.MostrarNotificacionTrauma($"¡NUEVO TRAUMA EFECTIVO: {phobia} (+35 Ansiedad)!", new Color(1f, 0.2f, 0.2f));
            }
            Debug.Log($"¡Trauma Efectivo adquirido: {phobia} (+35 Ansiedad)!");
        }
        else
        {
            if (AnxietyUI.Instance != null)
            {
                AnxietyUI.Instance.MostrarNotificacionTrauma($"Nuevo Trauma Presuntivo: {phobia} (50% Efectividad)", new Color(1f, 0.9f, 0.2f));
            }
            Debug.Log($"Trauma Presuntivo adquirido: {phobia} (50% efectividad)");
        }
    }

    public void InflictEffectiveTrauma(PhobiaType phobia, string motivo = "")
    {
        AddTrauma(phobia, TraumaType.Efectivo);
        if (!string.IsNullOrEmpty(motivo)) LastFearReason = motivo;
    }

    public bool HasTrauma(PhobiaType phobia)
    {
        return activeTraumas.Exists(t => t.phobia == phobia);
    }

    public float GetPhobiaEffectiveness(PhobiaType phobia)
    {
        ActiveTrauma trauma = activeTraumas.Find(t => t.phobia == phobia);
        if (trauma == null) return 0f;
        return trauma.type == TraumaType.Presuntivo ? 0.5f : 1.0f;
    }

    /// <summary>
    /// Elimina todos los traumas presuntivos al finalizar el nivel.
    /// </summary>
    public void ClearPresumptiveTraumas()
    {
        for (int i = activeTraumas.Count - 1; i >= 0; i--)
        {
            if (activeTraumas[i].type == TraumaType.Presuntivo)
            {
                activePhobias.Remove(activeTraumas[i].phobia);
                activeTraumas.RemoveAt(i);
            }
        }
    }

    /// <summary>
    /// Los traumas efectivos solo se curan si el jugador se mantiene en un grado relativamente estable de ansiedad
    /// mientras se encuentra bajo los efectos ambientales de dicha fobia.
    /// </summary>
    void UpdateTraumaHealing()
    {
        if (isDead || activeTraumas.Count == 0) return;

        for (int i = activeTraumas.Count - 1; i >= 0; i--)
        {
            ActiveTrauma trauma = activeTraumas[i];
            if (trauma.type != TraumaType.Efectivo) continue;

            bool bajoEfecto = IsUnderPhobiaEffect(trauma.phobia);
            // Grado relativamente estable de ansiedad (ansiedad baja-moderada y sin incrementos descontrolados)
            bool estaEstable = currentAnxiety <= 45f && smoothedAnxietyRate <= 1.5f;

            if (bajoEfecto && estaEstable)
            {
                trauma.timeStableUnderEffect += Time.deltaTime;
                if (trauma.timeStableUnderEffect >= 6.0f) // 6 segundos consecutivos manteniendo la calma bajo la fobia
                {
                    Debug.Log($"¡Trauma efectivo superado y curado: {trauma.phobia}!");
                    if (AnxietyUI.Instance != null)
                    {
                        AnxietyUI.Instance.MostrarNotificacionTrauma($"¡HAS SUPERADO TU TRAUMA: {trauma.phobia}!", new Color(0.2f, 1f, 0.5f));
                    }
                    activePhobias.Remove(trauma.phobia);
                    activeTraumas.RemoveAt(i);
                }
            }
            else
            {
                trauma.timeStableUnderEffect = Mathf.Max(0f, trauma.timeStableUnderEffect - Time.deltaTime);
            }
        }
    }

    bool IsExposedToHeightDrop()
    {
        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc == null) return false;
        Vector3 grav = spc.CurrentGravityDirection.normalized;
        Vector3 fwd = Vector3.ProjectOnPlane(spc.transform.forward, -grav).normalized;
        Vector3 probeAhead = spc.transform.position + fwd * 1.6f;
        if (Physics.Raycast(probeAhead, grav, out RaycastHit hitAhead, 18f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            if (hitAhead.distance >= 4.5f) return true;
        }
        if (Physics.Raycast(spc.transform.position, grav, out RaycastHit hitBelow, 18f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            if (hitBelow.distance >= 4.5f) return true;
        }
        return false;
    }

    int CountNearbyGhosts(float radius)
    {
        int count = 0;
        float rSq = radius * radius;
        Vector3 p = transform.position;
        for (int i = 0; i < FantasmitaProtector.ActiveProtectors.Count; i++)
        {
            var g = FantasmitaProtector.ActiveProtectors[i];
            if (g != null && (g.transform.position - p).sqrMagnitude <= rSq) count++;
        }
        FantasmaCorrompido[] corrupted = Object.FindObjectsByType<FantasmaCorrompido>(FindObjectsSortMode.None);
        for (int i = 0; i < corrupted.Length; i++)
        {
            if (corrupted[i] != null && (corrupted[i].transform.position - p).sqrMagnitude <= rSq) count++;
        }
        return count;
    }

    float GetAnxietyGainOverWindow(float windowSeconds)
    {
        float cutoff = Time.time - windowSeconds;
        float minAnx = currentAnxiety;
        for (int i = 0; i < anxietyHistory.Count; i++)
        {
            if (anxietyHistory[i].time >= cutoff && anxietyHistory[i].anxiety < minAnx)
                minAnx = anxietyHistory[i].anxiety;
        }
        return Mathf.Max(0f, currentAnxiety - minAnx);
    }

    void EvaluatePhobiaUnlocks()
    {
        if (isDead || currentRoom == null || currentRoom.archetype == RoomArchetype.SafeRoom)
        {
            darkZoneSeconds = 0f;
            smallRoomSeconds = 0f;
            largeRoomSeconds = 0f;
            return;
        }
        if (Time.timeSinceLevelLoad < 5f) return; // Gracia inicial al spawnear el nivel

        float now = Time.time;
        float dt = Time.deltaTime;
        if (now >= nextHistorySampleTime)
        {
            nextHistorySampleTime = now + 0.25f;
            anxietyHistory.Add(new AnxietyHistorySample { time = now, anxiety = currentAnxiety });
            while (anxietyHistory.Count > 0 && now - anxietyHistory[0].time > 22f)
                anxietyHistory.RemoveAt(0);
        }

        // Acumuladores de permanencia en el entorno correspondiente
        bool inDarkZone = currentRoom.illuminationLevel < 0.35f && (PlayerPowerState.Instance == null || !PlayerPowerState.Instance.IsNightVisionActive);
        darkZoneSeconds = inDarkZone ? darkZoneSeconds + dt : 0f;
        smallRoomSeconds = currentRoom.sizeTier == RoomSizeTier.Pequena ? smallRoomSeconds + dt : 0f;
        largeRoomSeconds = currentRoom.sizeTier == RoomSizeTier.Grande ? largeRoomSeconds + dt : 0f;

        objectEntityGainWindow = Mathf.Max(0f, objectEntityGainWindow - 1.5f * dt);

        if (currentAnxiety >= 75f)
            highAnxietyAbove75Seconds += dt;
        else
            highAnxietyAbove75Seconds = 0f;

        if (SimplePlayerController.Instance != null && SimplePlayerController.Instance.IsSprintFatigued)
        {
            reachedSprintFatigueRecently = true;
            lastSprintFatigueTime = now;
        }
        else if (now - lastSprintFatigueTime > 20f)
        {
            reachedSprintFatigueRecently = false;
        }

        // Cooldown global entre desbloqueos efectivos para evitar cascadas de múltiples fobias seguidas
        if (now < nextEffectivePhobiaUnlockTime) return;

        float gain10s = GetAnxietyGainOverWindow(10f);
        float gain20s = GetAnxietyGainOverWindow(20f);
        bool noEntityIntervention20s = (now - lastEntityAnxietyTime) > 20f;

        // 1. NYCTOPHOBIA: +35% en 10s en zona oscura (permaneciendo al menos 3s en oscuridad)
        if (gain10s >= 35f && inDarkZone && darkZoneSeconds >= 3f && GetPhobiaEffectiveness(PhobiaType.Nyctophobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Nyctophobia, "Aumento brusco de ansiedad en la oscuridad");
            return;
        }

        // 2. CLAUSTROPHOBIA: +50% en 20s sin intervención de entidades en cuarto PEQUEÑO (>= 5s dentro)
        if (gain20s >= 50f && noEntityIntervention20s && currentRoom.sizeTier == RoomSizeTier.Pequena && smallRoomSeconds >= 5f && GetPhobiaEffectiveness(PhobiaType.Claustrophobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Claustrophobia, "Agobio en habitación pequeña");
            return;
        }

        // 3. BATOPHOBIA: +50% en 20s sin intervención de entidades en cuarto GRANDE (>= 5s dentro)
        if (gain20s >= 50f && noEntityIntervention20s && currentRoom.sizeTier == RoomSizeTier.Grande && largeRoomSeconds >= 5f && GetPhobiaEffectiveness(PhobiaType.Batophobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Batophobia, "Inmensidad abrumadora en habitación grande");
            return;
        }

        // 4. ATAXOPHOBIA: +30% por entidades tipo OBJETO y mantenerse > 75% durante 5s
        if (objectEntityGainWindow >= 30f && highAnxietyAbove75Seconds >= 5f && GetPhobiaEffectiveness(PhobiaType.Ataxophobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Ataxophobia, "Sobrecarga por entidades tipo objeto");
            return;
        }

        // 5. AGORAPHOBIA: +50% en sala VACÍA, mantenerse > 75% durante 10s y haber alcanzado fatiga corriendo
        if (gain20s >= 50f && currentRoom.archetype == RoomArchetype.Empty && highAnxietyAbove75Seconds >= 10f && reachedSprintFatigueRecently && GetPhobiaEffectiveness(PhobiaType.Agoraphobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Agoraphobia, "Pánico agorafóbico tras fatiga al correr");
            return;
        }

        // 6. PHASMOPHOBIA: +50% en 10s en presencia de 2 o más fantasmas
        if (gain10s >= 50f && CountNearbyGhosts(14f) >= 2 && GetPhobiaEffectiveness(PhobiaType.Phasmophobia) < 1f)
        {
            InflictEffectiveTrauma(PhobiaType.Phasmophobia, "Terror rodeado de entidades fantasma");
            return;
        }
    }

    public bool IsUnderPhobiaEffect(PhobiaType phobia)
    {
        if (currentRoom == null || currentRoom.archetype == RoomArchetype.SafeRoom) return false;
        switch (phobia)
        {
            case PhobiaType.Vertigo:
                return IsExposedToHeightDrop();
            case PhobiaType.Nyctophobia:
                return currentRoom.illuminationLevel < 0.35f;
            case PhobiaType.Claustrophobia:
                return currentRoom.sizeTier == RoomSizeTier.Pequena;
            case PhobiaType.Batophobia:
                return currentRoom.sizeTier == RoomSizeTier.Grande;
            case PhobiaType.Ataxophobia:
                return currentRoom.archetype == RoomArchetype.Cluttered || currentRoom.roomCategory == RoomCategory.Galeria || currentRoom.roomCategory == RoomCategory.Almacen;
            case PhobiaType.Agoraphobia:
                return currentRoom.archetype == RoomArchetype.Empty;
            case PhobiaType.Phasmophobia:
                return CountNearbyGhosts(12f) >= 1;
            default:
                return false;
        }
    }

    void SetupAnxietyVisuals()
    {
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            var cameraData = mainCam.GetComponent<UniversalAdditionalCameraData>();
            if (cameraData == null)
            {
                cameraData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
            }
            cameraData.renderPostProcessing = true;
        }

        // Crear un objeto hijo para el volumen de post-procesado
        GameObject volumeObj = new GameObject("AnxietyPostProcessing");
        volumeObj.transform.SetParent(transform);
        
        anxietyVolume = volumeObj.AddComponent<Volume>();
        anxietyVolume.isGlobal = true;
        anxietyVolume.weight = 0f;

        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        anxietyVolume.profile = profile;

        colorAdjustments = profile.Add<ColorAdjustments>(false);
        if (colorAdjustments != null)
        {
            colorAdjustments.active = true;
            colorAdjustments.saturation.overrideState = true;
            colorAdjustments.colorFilter.overrideState = true;
            colorAdjustments.postExposure.overrideState = true;
        }
    }


    void Update()
    {
        // Forzar detección inicial o actualización continua si el jugador cambió de cuarto o capa vertical
        if (currentRoom == null || !currentRoom.ContainsMovementPoint(transform.position, -0.35f))
        {
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.5f, 0.55f);
            RoomData found = null;
            float bestDistSq = float.MaxValue;
            foreach (var h in hits) {
                RoomData rd = h.GetComponent<RoomData>() ?? h.GetComponentInParent<RoomData>();
                if (rd != null && rd.ContainsMovementPoint(transform.position, -0.25f)) {
                    float d = (rd.MovementBounds.center - transform.position).sqrMagnitude;
                    if (d < bestDistSq) { bestDistSq = d; found = rd; }
                }
            }
            if (found != null && found != currentRoom)
            {
                RecordRoomEntry(found);
            }
        }

        float previousAnxiety = currentAnxiety;

        if (!isDead)
        {
            if (currentAnxiety >= maxAnxiety && !SafeRoomProtection.ProtectsPlayer)
            {
                deathTimer += Time.deltaTime;
                if (deathTimer >= timeToDie)
                {
                    StartCoroutine(DeathRoutine());
                }
            }
            else
            {
                deathTimer = 0f;
            }
        }

        // Se ejecuta cada frame, es ligero
        CalculateEnvironmentalAnxiety(Time.deltaTime);
        EvaluatePhobiaUnlocks();
        UpdateTraumaHealing();
        CheckConsequences();

        // Si la ansiedad bajó por debajo del umbral crítico, desaparecer paredes y distorsiones no procedurales
        if (currentAnxiety < criticalThreshold && activeGlitchWalls.Count > 0)
        {
            LimpiarParedesParanoia();
        }

        // Throttle para cálculos pesados de físicas (solo 5 veces por segundo en vez de 60+)
        updateTimer += Time.deltaTime;
        if (updateTimer >= 0.2f)
        {
            CalculateProximityAnxiety();
            updateTimer = 0f;
        }

        // Calcular la tasa de cambio de ansiedad y actualizar los efectos visuales
        float currentRate = 0f;
        if (Time.deltaTime > 0f)
        {
            currentRate = (currentAnxiety - previousAnxiety) / Time.deltaTime;
        }
        
        smoothedAnxietyRate = Mathf.Lerp(smoothedAnxietyRate, currentRate, Time.deltaTime * 5f);
        UpdateAnxietyVisuals(smoothedAnxietyRate);

        // Mostrar un log cada segundo para monitorear el estado
        logTimer += Time.deltaTime;
        if (logTimer >= 1f)
        {
            Debug.Log($"[Ansiedad] Nivel Actual: {currentAnxiety:F1} / 100 | Ganancia: {smoothedAnxietyRate:F1} por seg");
            logTimer = 0f;
        }

        // Actualizar el Culling de Frustum/Distancia periódicamente
        visibilityTimer += Time.deltaTime;
        if (visibilityTimer >= 0.3f)
        {
            if (currentRoom != null) UpdateRoomVisibility();
            visibilityTimer = 0f;
        }
    }

    void UpdateAnxietyVisuals(float rate)
    {
        if (colorAdjustments == null || anxietyVolume == null) return;

        float targetSaturation = 0f; 
        Color targetColor = Color.white;
        float targetExposure = 0f;
        float targetWeight = 0f;

        if (currentAnxiety >= criticalThreshold)
        {
            // En pánico, mantener una señal visual suave para conservar legible el nivel.
            targetWeight = 0.32f;
            targetSaturation = -12f;
            targetColor = new Color(1f, 0.84f, 0.84f);
            targetExposure = -0.25f;
        }
        else if (rate > 0f || currentAnxiety > 10f) // Si gana ansiedad O ya tiene algo acumulado
        {
            // Combinar la tasa de ganancia con la ansiedad acumulada para que no desaparezca de golpe
            float rateIntensity = Mathf.Clamp01(rate / 15f); 
            float accumIntensity = Mathf.Clamp01(currentAnxiety / criticalThreshold);
            
            float intensity = Mathf.Max(rateIntensity * 0.5f, accumIntensity);

            targetWeight = Mathf.Lerp(0.04f, 0.24f, intensity);
            targetSaturation = Mathf.Lerp(0f, -18f, intensity);
            targetColor = Color.Lerp(Color.white, new Color(1f, 0.86f, 0.86f), intensity);
            targetExposure = Mathf.Lerp(0f, -0.2f, intensity);
        }
        else
        {
            // Relajándose: Sin filtro
            targetWeight = 0f;
            targetExposure = 0f;
        }

        // Transición suave del post-procesado
        anxietyVolume.weight = Mathf.Lerp(anxietyVolume.weight, targetWeight, Time.deltaTime * 2f);
        colorAdjustments.saturation.value = Mathf.Lerp(colorAdjustments.saturation.value, targetSaturation, Time.deltaTime * 2f);
        colorAdjustments.colorFilter.value = Color.Lerp(colorAdjustments.colorFilter.value, targetColor, Time.deltaTime * 2f);
        colorAdjustments.postExposure.value = Mathf.Lerp(colorAdjustments.postExposure.value, targetExposure, Time.deltaTime * 2f);
    }

    // RoomEntityManager cuenta los colliders del jugador y notifica una sola entrada/salida.

    void UpdateRoomVisibility()
    {
        if (DynamicLevelRenderer.Instance != null)
        {
            if (cachedRooms == null || cachedRooms.Length == 0) cachedRooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
            if (cachedRooms != null)
            {
                for (int i = 0; i < cachedRooms.Length; i++)
                {
                    RoomData r = cachedRooms[i];
                    if (r == null) continue;
                    bool visibleNow = DynamicLevelRenderer.Instance.IsRoomVisible(r);
                    if (visibleNow)
                    {
                        if (!currentlyVisibleRooms.Contains(r))
                        {
                            currentlyVisibleRooms.Add(r);
                            if (currentAnxiety >= criticalThreshold && r.isVisited && r.illuminationLevel > 0f && Random.value < 0.15f)
                            {
                                CorruptRoom(r);
                            }
                        }
                    }
                    else
                    {
                        currentlyVisibleRooms.Remove(r);
                    }
                }
            }
            return;
        }

        if (cachedRooms == null || cachedRooms.Length == 0)
        {
            cachedRooms = FindObjectsOfType<RoomData>();
        }
        
        // 1. Determinar habitación efectiva: si el jugador está en un pasillo o rampa (currentRoom == null),
        // encontrar la habitación más cercana para mantener la visibilidad activa sin apagar el mapa.
        RoomData effectiveRoom = currentRoom;
        if (effectiveRoom == null && cachedRooms != null && cachedRooms.Length > 0)
        {
            float bestDistSq = float.MaxValue;
            Vector3 playerPos = transform.position;
            foreach (var r in cachedRooms)
            {
                if (r == null) continue;
                float d = (r.MovementBounds.center - playerPos).sqrMagnitude;
                if (d < bestDistSq)
                {
                    bestDistSq = d;
                    effectiveRoom = r;
                }
            }
        }

        // 2. Usar BFS (Búsqueda en anchura) para encontrar habitaciones conectadas navegables
        HashSet<RoomData> roomsToShow = new HashSet<RoomData>();
        
        if (effectiveRoom != null)
        {
            Queue<KeyValuePair<RoomData, int>> queue = new Queue<KeyValuePair<RoomData, int>>();
            queue.Enqueue(new KeyValuePair<RoomData, int>(effectiveRoom, 0));
            roomsToShow.Add(effectiveRoom);

            while (queue.Count > 0)
            {
                var pair = queue.Dequeue();
                RoomData node = pair.Key;
                int depth = pair.Value;

                if (depth < visibilityDepth || Vector3.Distance(transform.position, node.FloorCenter) < 80f)
                {
                    foreach (var adj in node.adjacentRooms)
                    {
                        if (adj != null && !roomsToShow.Contains(adj))
                        {
                            roomsToShow.Add(adj);
                            if (depth + 1 < visibilityDepth)
                            {
                                queue.Enqueue(new KeyValuePair<RoomData, int>(adj, depth + 1));
                            }
                        }
                    }
                }
            }
        }

        // 3. Proximidad visual directa: mantener visibles todas las habitaciones a menos de 80m y las siempre visibles (evita huecos entre capas)
        Vector3 myPos = transform.position;
        if (cachedRooms != null)
        {
            foreach (var r in cachedRooms)
            {
                if (r != null && (r.isAlwaysRendered || Vector3.Distance(myPos, r.FloorCenter) < 80f))
                {
                    roomsToShow.Add(r);
                }
            }
        }

        // 4. Actualizar visibilidad de forma estable sin parpadeos
        if (cachedRooms != null)
        {
            foreach (var r in cachedRooms)
            {
                if (r == null || r.geometryContainer == null) continue;
                bool visible = roomsToShow.Contains(r) || r.isAlwaysRendered;

                // Terror dinámico: corrupt room si aplica
                if (visible && currentAnxiety >= criticalThreshold && !currentlyVisibleRooms.Contains(r) && r.isVisited)
                {
                    if (Random.value < 0.15f && r.illuminationLevel > 0f)
                    {
                        CorruptRoom(r);
                    }
                }

                r.SetGeometryVisible(visible);
            }
        }

        currentlyVisibleRooms = roomsToShow;
    }

    void CalculateEnvironmentalAnxiety(float deltaTime)
    {
        if (SafeRoomProtection.ProtectsPlayer)
        {
            Calm(50f * deltaTime);
            return;
        }

        if (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsEmpowered)
        {
            if (activeGlitchWalls.Count > 0) LimpiarParedesParanoia();
            return;
        }

        HadaMadrina.UpdateGlobalPlayerFairyBuff();

        if (currentRoom == null)
        {
            float fairyCalm = HadaMadrina.IsPlayerInvulnerableToAnxiety ? 18f : HadaMadrina.PlayerRecoveryBonusPerSecond;
            if (fairyCalm > 0f)
                currentAnxiety = Mathf.Clamp(currentAnxiety - fairyCalm * deltaTime, 0f, maxAnxiety);
            return;
        }

        // Por defecto, si el ambiente es normal, el jugador se recupera según su tasa base
        float anxietyChange = -baseRecoveryRate; 

        // Evaluamos las 7 fobias ponderadas por su efectividad (Presuntivo = 50%, Efectivo = 100%)
        float verFactor = GetPhobiaEffectiveness(PhobiaType.Vertigo);
        if (verFactor > 0f && IsExposedToHeightDrop())
            anxietyChange += 15f * verFactor;

        bool hasNightVision = PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsNightVisionActive;
        float nycFactor = GetPhobiaEffectiveness(PhobiaType.Nyctophobia);
        if (nycFactor > 0f && !hasNightVision && currentRoom.illuminationLevel < 0.35f)
            anxietyChange += 16f * nycFactor;

        float claFactor = GetPhobiaEffectiveness(PhobiaType.Claustrophobia);
        if (claFactor > 0f && currentRoom.sizeTier == RoomSizeTier.Pequena)
            anxietyChange += 14f * claFactor;

        float batFactor = GetPhobiaEffectiveness(PhobiaType.Batophobia);
        if (batFactor > 0f && currentRoom.sizeTier == RoomSizeTier.Grande)
            anxietyChange += 14f * batFactor;

        float ataFactor = GetPhobiaEffectiveness(PhobiaType.Ataxophobia);
        if (ataFactor > 0f && (currentRoom.archetype == RoomArchetype.Cluttered || currentRoom.roomCategory == RoomCategory.Galeria || currentRoom.roomCategory == RoomCategory.Almacen))
            anxietyChange += 13f * ataFactor;

        float agoFactor = GetPhobiaEffectiveness(PhobiaType.Agoraphobia);
        if (agoFactor > 0f && currentRoom.archetype == RoomArchetype.Empty)
            anxietyChange += 14f * agoFactor;

        float phaFactor = GetPhobiaEffectiveness(PhobiaType.Phasmophobia);
        if (phaFactor > 0f && CountNearbyGhosts(12f) >= 1)
            anxietyChange += 16f * phaFactor;

        // Hadas Madrinas cercanas aumentan la recuperación de ansiedad; con 25+ en 5m el jugador es invulnerable
        HadaMadrina.UpdateGlobalPlayerFairyBuff();
        if (HadaMadrina.IsPlayerInvulnerableToAnxiety)
        {
            if (anxietyChange > 0f) anxietyChange = 0f;
            anxietyChange -= 18f;
        }
        else if (HadaMadrina.PlayerNearbyFairyCount > 0)
        {
            anxietyChange -= HadaMadrina.PlayerRecoveryBonusPerSecond;
        }

        // Si hay protección de Pastilla de Meditación, reducir en 95% cualquier subida ambiental
        if (anxietyChange > 0f && PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsMeditationProtected)
        {
            anxietyChange *= 0.05f;
        }

        // Aplicamos el cambio
        currentAnxiety = Mathf.Clamp(currentAnxiety + anxietyChange * deltaTime, 0f, maxAnxiety);
    }

    void CalculateProximityAnxiety()
    {
        // En un espacio seguro somos inmunes a la presencia de entidades
        if (currentRoom != null && currentRoom.archetype == RoomArchetype.SafeRoom) return;

        // Si el jugador está montado en un ciempiés gigante (entidad no enemiga/transporte), la montura calma la ansiedad
        CienpiesPeludoGigante montura = Object.FindAnyObjectByType<CienpiesPeludoGigante>();
        if (montura != null && montura.JugadorEstaMontado)
        {
            Calm(maxAnxiety * 0.03f * 0.2f);
            return;
        }

        Camera camera = Camera.main;
        EnemyAIController observed = null;
        if (camera != null)
        {
            RaycastHit[] visibleHits = Physics.RaycastAll(camera.transform.position, camera.transform.forward,
                18f + Vector3.Distance(camera.transform.position, transform.position), ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(visibleHits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit visibleHit in visibleHits)
            {
                if (visibleHit.transform == transform || visibleHit.transform.IsChildOf(transform)) continue;
                observed = visibleHit.collider.GetComponentInParent<EnemyAIController>();
                break;
            }
        }
        if (observed != null && observed.gameObject.activeInHierarchy)
        {
            gazeDuration = observed == gazedEntity ? gazeDuration + 0.2f : 0.2f;
            gazedEntity = observed;
            if (gazeDuration >= gazeGraceSeconds)
            {
                AddAnxiety(maxAnxiety * 0.08f * 0.2f, AnxietySource.Entity);
                LastFearReason = "Mirada prolongada a una entidad hostil";
            }
        }
        else { gazedEntity = null; gazeDuration = 0f; }
        if (EntityManager.Instance != null)
        {
            foreach (GameObject entity in EntityManager.Instance.activeEntities)
            {
                if (entity != null && entity.activeInHierarchy && Vector3.Distance(transform.position, entity.transform.position) < 3f)
                {
                    // Solo las entidades hostiles provocan ansiedad por proximidad.
                    // Los ciempiés (gigante y pequeños) son entidades neutrales/ambientales.
                    if (EntityManager.Instance.IsHostileEntity(entity))
                    {
                        AddAnxiety(maxAnxiety * 0.02f * 0.2f, AnxietySource.Entity);
                        break;
                    }
                }
            }
        }
    }

    private GameObject fearSpawnedEntity;

    void CheckConsequences()
    {
        if (SafeRoomProtection.ProtectsPlayer)
        {
            if (currentAnxiety < entitySpawnThreshold - 20f)
            {
                hasTriggeredEntity = false;
                if (fearSpawnedEntity != null)
                {
                    if (fearSpawnedEntity.GetComponent<DemonioEntidad>() != null)
                    {
                        if (EntityManager.Instance != null) EntityManager.Instance.UnregisterEntity(fearSpawnedEntity);
                        Destroy(fearSpawnedEntity);
                    }
                    else if (EntityManager.Instance != null)
                        EntityManager.Instance.DespawnEntity(fearSpawnedEntity);
                    fearSpawnedEntity = null;
                }
            }
            return;
        }

        if (currentAnxiety >= criticalThreshold && !hasTriggeredConsequence)
        {
            hasTriggeredConsequence = true;
            TriggerPanicEvent();
        }
        else if (currentAnxiety < criticalThreshold - 30f)
        {
            // Si la ansiedad baja significativamente, el jugador puede volver a sufrir otro evento más adelante
            hasTriggeredConsequence = false;
        }

        if (currentAnxiety >= entitySpawnThreshold && !hasTriggeredEntity
            && (fearSpawnedEntity == null || !fearSpawnedEntity.activeInHierarchy))
        {
            hasTriggeredEntity = true;
            SpawnChasingEntity();
        }
        else if (currentAnxiety < entitySpawnThreshold - 20f)
        {
            hasTriggeredEntity = false;
        }
    }

    void TriggerPanicEvent()
    {
        Debug.Log("¡ANSIEDAD CRÍTICA! Iniciando evento de pánico por fobias...");

        // Geometría no euclidiana / Alucinación
        // Cambiamos aleatoriamente un cuarto que el jugador ya visitó (no en el que está)
        if (cachedRooms == null || cachedRooms.Length == 0) cachedRooms = FindObjectsOfType<RoomData>();
        
        List<RoomData> visitedRooms = new List<RoomData>();
        foreach (var r in cachedRooms) {
            if (r.isVisited && r != currentRoom) visitedRooms.Add(r);
        }

        if (visitedRooms.Count > 0)
        {
            RoomData roomToCorrupt = visitedRooms[Random.Range(0, visitedRooms.Count)];
            CorruptRoom(roomToCorrupt);
        }
    }

    void SpawnChasingEntity()
    {
        if (!CampaignProgress.Includes(CampaignProgress.DemonLevel)) return;
        // En eventos de alta tensión (ansiedad extrema), invocar un Demonio si el jugador está fuera del radio seguro (30m)
        bool inSafeRadius = ProceduralLevelGenerator.Instance != null
            && ProceduralLevelGenerator.Instance.IsWithinSafeRoomRadius(transform.position, 30f);

        if (!inSafeRadius && ProceduralLevelGenerator.Instance != null && DemonioEntidad.ActiveDemonios.Count < 2)
        {
            GameObject demonioPrefab = ProceduralLevelGenerator.Instance.ResolveDemonioPrefab();
            Vector3 upRef = SimplePlayerController.Instance != null ? SimplePlayerController.Instance.CurrentUpDirection : Vector3.up;
            Vector3 probe = transform.position - transform.forward * 9f + upRef * 1.2f;
            Vector3 demonPos = probe;
            Vector3 demonNormal = upRef;
            if (Physics.Raycast(probe, -upRef, out RaycastHit hit, 12f, 1 << 6, QueryTriggerInteraction.Ignore))
            {
                demonPos = hit.point + hit.normal * 0.1f;
                demonNormal = hit.normal;
            }
            fearSpawnedEntity = DemonioEntidad.Create(demonPos, demonioPrefab, demonNormal, null).gameObject;
            if (AnxietyUI.Instance != null)
                AnxietyUI.Instance.MostrarNotificacionTrauma("¡ALTA TENSIÓN! Un Demonio ha emergido por tu terror extremo.", new Color(1f, 0.15f, 0.2f));
            Debug.Log("¡Un Demonio ha aparecido por alta tensión / ansiedad extrema!");
            return;
        }

        if (entityPrefabToSpawn != null)
        {
            // Spawnear entidad en un punto "ciego" (detrás del jugador)
            Vector3 spawnPos = transform.position - transform.forward * 8f;
            
            // Ajustamos al Y de la sala
            spawnPos.y = 0f;
            if (EntityManager.Instance != null)
                fearSpawnedEntity = EntityManager.Instance.SpawnEntity(entityPrefabToSpawn, spawnPos, Quaternion.identity, null, currentRoom, false);
            Debug.Log("¡Una entidad ha aparecido a tus espaldas debido al terror extremo!");
        }
    }

    void CorruptRoom(RoomData room)
    {
        if (room == null) return;
        Debug.Log("La paranoia altera tus recuerdos. La arquitectura de un cuarto anterior ha cambiado.");
        
        BoxCollider box = room.GetComponent<BoxCollider>();
        if (box != null)
        {
            // Alterar arquitectura: crear un muro negro gigante en medio del cuarto
            // que bloquee el paso y cambie la forma de navegarlo
            GameObject glitchWall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            glitchWall.name = "ParanoiaGlitchWall";
            glitchWall.layer = 7;
            glitchWall.transform.SetParent(room.transform);
            glitchWall.transform.position = room.transform.position; 
            
            // Lo hacemos casi tan largo como la habitación, pero delgado
            bool horizontal = Random.value > 0.5f;
            if (horizontal) {
                glitchWall.transform.localScale = new Vector3(box.size.x * 0.9f, box.size.y, 2f);
            } else {
                glitchWall.transform.localScale = new Vector3(2f, box.size.y, box.size.z * 0.9f);
            }
            
            glitchWall.GetComponent<Renderer>().material.color = new Color(0.05f, 0f, 0f); // Casi negro oscuro
            activeGlitchWalls.Add(glitchWall);
            
            // Generar algunos pilares aleatorios de distorsión
            int pillars = Random.Range(2, 6);
            for(int i = 0; i < pillars; i++)
            {
                GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                pillar.name = $"ParanoiaGlitchPillar_{i}";
                pillar.layer = 7;
                pillar.transform.SetParent(room.transform);
                Vector3 randomPos = room.transform.position + new Vector3(
                    Random.Range(-box.size.x * 0.4f, box.size.x * 0.4f),
                    0f,
                    Random.Range(-box.size.z * 0.4f, box.size.z * 0.4f)
                );
                pillar.transform.position = randomPos;
                pillar.transform.localScale = new Vector3(Random.Range(1f, 3f), box.size.y, Random.Range(1f, 3f));
                pillar.GetComponent<Renderer>().material.color = new Color(0.05f, 0f, 0f);
                activeGlitchWalls.Add(pillar);
            }
            
            // --- NUEVO: Apagón / Parpadeo Agresivo ---
            if (room.geometryContainer != null)
            {
                Light[] lights = room.geometryContainer.GetComponentsInChildren<Light>();
                foreach (Light l in lights)
                {
                    FlickeringLight fl = l.GetComponent<FlickeringLight>();
                    if (fl == null) fl = l.gameObject.AddComponent<FlickeringLight>();
                    
                    if (Random.value > 0.5f)
                    {
                        fl.isCorrupted = true;
                    }
                    else
                    {
                        fl.ForceOff();
                    }

                    if (!activeCorruptedLights.Contains(fl))
                    {
                        activeCorruptedLights.Add(fl);
                    }
                }
            }
            
            // Cambiamos el estado interno
            if (!corruptedRooms.Contains(room)) corruptedRooms.Add(room);
            room.illuminationLevel = 0f; 
            if (ProceduralLevelGenerator.Instance != null) ProceduralLevelGenerator.Instance.RequestNavigationRebuild();
        }
    }

    /// <summary>
    /// Elimina y desvanece las paredes, pilares y distorsiones no procedurales cuando la ansiedad baja.
    /// </summary>
    public void LimpiarParedesParanoia(bool inmediato = false)
    {
        if (activeGlitchWalls.Count == 0 && activeCorruptedLights.Count == 0 && corruptedRooms.Count == 0) return;

        Debug.Log("<b>[Ansiedad]</b> El nivel de ansiedad ha bajado. Las paredes y distorsiones generadas por la paranoia desaparecen.");

        for (int i = activeGlitchWalls.Count - 1; i >= 0; i--)
        {
            GameObject wall = activeGlitchWalls[i];
            if (wall != null)
            {
                if (inmediato)
                {
                    Destroy(wall);
                }
                else
                {
                    StartCoroutine(DesvanecerYDestruirPared(wall));
                }
            }
        }
        activeGlitchWalls.Clear();

        // Restaurar luces afectadas a su estado normal
        foreach (var fl in activeCorruptedLights)
        {
            if (fl != null) fl.Restore();
        }
        activeCorruptedLights.Clear();

        // Restaurar nivel de iluminación de los cuartos
        foreach (var r in corruptedRooms)
        {
            if (r != null) r.illuminationLevel = 1.0f;
        }
        corruptedRooms.Clear();

        // Reconstruir NavMesh para habilitar los caminos antes bloqueados
        if (ProceduralLevelGenerator.Instance != null)
        {
            ProceduralLevelGenerator.Instance.RequestNavigationRebuild();
        }
    }

    IEnumerator DesvanecerYDestruirPared(GameObject obj)
    {
        if (obj == null) yield break;

        // Desactivar colisiones inmediatamente para liberar el paso al jugador
        Collider col = obj.GetComponent<Collider>();
        if (col != null) col.enabled = false;

        Vector3 scaleInicial = obj.transform.localScale;
        Renderer ren = obj.GetComponent<Renderer>();
        Material mat = ren != null ? ren.material : null;
        Color colorInicial = mat != null ? mat.color : new Color(0.05f, 0f, 0f);

        float duracion = 0.8f;
        float elapsed = 0f;

        while (elapsed < duracion && obj != null)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / duracion;

            // Disolver encogiendo en escala vertical hacia el suelo
            obj.transform.localScale = Vector3.Lerp(scaleInicial, new Vector3(scaleInicial.x * 0.8f, 0.01f, scaleInicial.z * 0.8f), t);

            if (mat != null)
            {
                Color c = colorInicial;
                c.a = Mathf.Lerp(1f, 0f, t);
                mat.color = c;
            }

            yield return null;
        }

        if (obj != null) Destroy(obj);
    }

    // --- SECUENCIA DE MUERTE ---
    IEnumerator DeathRoutine()
    {
        isDead = true;

        // 1. Desactivar movimiento y vista
        SimplePlayerController playerController = GetComponent<SimplePlayerController>();
        if (playerController != null) playerController.enabled = false;

        // (Se removió la desactivación del HUD de Ansiedad para mantener la viñeta original)

        // 2. Desaparecer al jugador y generar su cadáver en el piso (usando Sprite 2D)
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        foreach (Renderer r in renderers)
        {
            r.enabled = false;
        }

        GameObject deadBody = new GameObject("Dead_player_visual");
        deadBody.transform.position = transform.position + Vector3.up * 0.05f; // Pegado al piso
        deadBody.transform.rotation = Quaternion.Euler(90, transform.eulerAngles.y, 0); // Acostado cara arriba
        // Ajustamos la escala (los sprites suelen ser más pequeños que un quad de 1x1 dependiendo del PPU)
        deadBody.transform.localScale = new Vector3(3f, 3f, 3f);
        
        if (deadPlayerSprite != null)
        {
            SpriteRenderer sr = deadBody.AddComponent<SpriteRenderer>();
            sr.sprite = deadPlayerSprite;
        }

        // Despegar la cámara del jugador para moverla a 3ra persona
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            mainCam.transform.SetParent(null);
        }

        // 3. Crear un Canvas completamente nuevo para el Fade a Negro y Texto de Muerte
        GameObject fadeCanvasObj = new GameObject("DeathCanvas");
        Canvas fadeCanvas = fadeCanvasObj.AddComponent<Canvas>();
        fadeCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        fadeCanvas.sortingOrder = 999; // Siempre por encima de la viñeta roja y HUD
        
        GameObject flashObj = new GameObject("BlackFade");
        flashObj.transform.SetParent(fadeCanvasObj.transform, false);
        Image flashImage = flashObj.AddComponent<Image>();
        flashImage.color = new Color(0f, 0f, 0f, 0f); // Empieza transparente
        RectTransform flashRT = flashImage.GetComponent<RectTransform>();
        flashRT.anchorMin = Vector2.zero;
        flashRT.anchorMax = Vector2.one;
        flashRT.offsetMin = Vector2.zero;
        flashRT.offsetMax = Vector2.zero;

        // Crear el texto de muerte dinámicamente
        GameObject textObj = new GameObject("DeathText");
        textObj.transform.SetParent(fadeCanvasObj.transform, false);
        TMPro.TextMeshProUGUI deathText = textObj.AddComponent<TMPro.TextMeshProUGUI>();
        deathText.text = "HAS MUERTO\n\nPresiona 'R' para reiniciar";
        deathText.alignment = TMPro.TextAlignmentOptions.Center;
        deathText.color = new Color(1f, 0.2f, 0.2f, 0f); // Rojo, pero empieza transparente
        deathText.fontSize = 40;
        RectTransform textRT = deathText.GetComponent<RectTransform>();
        textRT.anchorMin = Vector2.zero;
        textRT.anchorMax = Vector2.one;
        textRT.offsetMin = Vector2.zero;
        textRT.offsetMax = Vector2.zero;

        // 4. Mover la cámara a 3ra persona y oscurecer la pantalla
        mainCam = Camera.main;
        SimplePlayerController playerCtrl = GetComponent<SimplePlayerController>();
        if (mainCam == null && playerCtrl != null && playerCtrl.playerCamera != null)
        {
            mainCam = playerCtrl.playerCamera.GetComponent<Camera>();
        }

        if (mainCam != null)
        {
            Vector3 targetCamPos = transform.position + Vector3.up * 4f - transform.forward * 4f;
            float camMoveTime = 4.5f; // Transición mucho más lenta (4.5 segundos)
            float camElapsed = 0f;
            Vector3 startCamPos = mainCam.transform.position;

            while (camElapsed < camMoveTime)
            {
                camElapsed += Time.unscaledDeltaTime;
                float t = camElapsed / camMoveTime;
                mainCam.transform.position = Vector3.Lerp(startCamPos, targetCamPos, t);
                mainCam.transform.LookAt(transform.position);

                // Transición a negro semitransparente (alfa = 0.75f) para que se siga viendo Yamcha al fondo
                if (flashImage != null) 
                {
                    flashImage.color = Color.Lerp(new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0.75f), t);
                }
                
                // Mostrar texto a la misma velocidad suave
                if (deathText != null)
                {
                    deathText.color = new Color(1f, 0.2f, 0.2f, Mathf.Lerp(0f, 1f, t));
                }
                yield return null;
            }
        }

        // (El Canvas de derrota ya se creó dinámicamente arriba)

        // 5. Orbitar la cámara alrededor del jugador
        while (true)
        {
            if (mainCam != null)
            {
                mainCam.transform.RotateAround(transform.position, Vector3.up, 20f * Time.deltaTime);
                mainCam.transform.LookAt(transform.position);
            }

            // Reiniciar con R
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.rKey.wasPressedThisFrame)
            {
                Time.timeScale = 1f; // Restaurar por si acaso
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            }

            yield return null;
        }
    }
}
