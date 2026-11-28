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

    public void AddAnxiety(float amount)
    {
        if (isDead || (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsEmpowered)) return;
        HadaMadrina.UpdateGlobalPlayerFairyBuff();
        if (HadaMadrina.IsPlayerInvulnerableToAnxiety) return; // Buff de 25+ Hadas Madrinas en 5m
        float gain = Mathf.Max(0f, amount);
        if (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsMeditationProtected)
        {
            gain *= 0.05f; // Pastilla de meditación: protege la subida de ansiedad en un 95%
        }
        currentAnxiety = Mathf.Clamp(currentAnxiety + gain, 0f, maxAnxiety);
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
                AddAnxiety(35f); // Incremento considerable inmediato de ansiedad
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
            AddAnxiety(35f); // Aumento considerable del nivel de ansiedad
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

    public bool IsUnderPhobiaEffect(PhobiaType phobia)
    {
        if (currentRoom == null || currentRoom.archetype == RoomArchetype.SafeRoom) return false;
        switch (phobia)
        {
            case PhobiaType.Claustrophobia:
                return currentRoom.areaSize < 40f;
            case PhobiaType.Nyctophobia:
                return currentRoom.illuminationLevel < 0.4f;
            case PhobiaType.Agoraphobia:
                return currentRoom.areaSize > 150f || currentRoom.entranceCount >= 3;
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
        if (currentRoom == null || Mathf.Abs(transform.position.y - currentRoom.floorElevation) > 3.2f || !currentRoom.ContainsMovementPoint(transform.position, -1.5f))
        {
            Collider[] hits = Physics.OverlapSphere(transform.position + Vector3.up * 0.5f, 2.2f);
            RoomData found = null;
            float bestDistSq = float.MaxValue;
            foreach (var h in hits) {
                RoomData rd = h.GetComponent<RoomData>() ?? h.GetComponentInParent<RoomData>();
                if (rd != null && Mathf.Abs(transform.position.y - rd.floorElevation) <= 3.2f) {
                    float d = (rd.FloorCenter - transform.position).sqrMagnitude;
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
            if (currentAnxiety >= maxAnxiety)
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
        CalculateEnvironmentalAnxiety();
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
            // Ansiedad crítica: Filtro rojizo constante, menos colores y apagado
            targetWeight = 1f;
            targetSaturation = -30f;
            targetColor = new Color(1f, 0.2f, 0.2f); 
            targetExposure = -1.2f;
        }
        else if (rate > 0f || currentAnxiety > 10f) // Si gana ansiedad O ya tiene algo acumulado
        {
            // Combinar la tasa de ganancia con la ansiedad acumulada para que no desaparezca de golpe
            float rateIntensity = Mathf.Clamp01(rate / 15f); 
            float accumIntensity = Mathf.Clamp01(currentAnxiety / criticalThreshold);
            
            float intensity = Mathf.Max(rateIntensity * 0.5f, accumIntensity);

            targetWeight = Mathf.Clamp01(intensity + 0.3f); // Siempre encendido si hay ansiedad
            targetSaturation = Mathf.Lerp(0f, -60f, intensity);
            targetColor = Color.Lerp(Color.white, new Color(1f, 0.3f, 0.3f), intensity); // Rojo más notorio
            targetExposure = Mathf.Lerp(0f, -0.8f, intensity); // Apagado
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

    void CalculateEnvironmentalAnxiety()
    {
        if (PlayerPowerState.Instance != null && PlayerPowerState.Instance.IsEmpowered)
        {
            if (activeGlitchWalls.Count > 0) LimpiarParedesParanoia();
            return;
        }

        // Actualizar siempre el conteo de Hadas Madrinas cercanas (incluso en puertas/rampas donde currentRoom == null)
        HadaMadrina.UpdateGlobalPlayerFairyBuff();
        if (currentRoom == null)
        {
            float fairyCalm = HadaMadrina.IsPlayerInvulnerableToAnxiety ? 18f : HadaMadrina.PlayerRecoveryBonusPerSecond;
            if (fairyCalm > 0f)
                currentAnxiety = Mathf.Clamp(currentAnxiety - fairyCalm * Time.deltaTime, 0f, maxAnxiety);
            return;
        }

        // Si estamos en un espacio seguro, la ansiedad baja rápidamente y no se activan fobias
        if (currentRoom.archetype == RoomArchetype.SafeRoom)
        {
            float safeRoomAnxietyChange = -50f; 
            currentAnxiety = Mathf.Clamp(currentAnxiety + safeRoomAnxietyChange * Time.deltaTime, 0f, maxAnxiety);
            if (activeGlitchWalls.Count > 0) LimpiarParedesParanoia();
            return;
        }

        // Por defecto, si el ambiente es normal, el jugador se recupera según su tasa base
        float anxietyChange = -baseRecoveryRate; 

        // Evaluamos fobias basadas en el cuarto ponderadas por su efectividad (Presuntivo = 50%, Efectivo = 100%)
        // Tasas calibradas para superar baseRecoveryRate (8/s) en Efectivo y presionar en Presuntivo
        float claFactor = GetPhobiaEffectiveness(PhobiaType.Claustrophobia);
        if (claFactor > 0f && currentRoom.areaSize < 40f)
            anxietyChange += 14f * claFactor;

        float nycFactor = GetPhobiaEffectiveness(PhobiaType.Nyctophobia);
        if (nycFactor > 0f && currentRoom.illuminationLevel < 0.4f)
            anxietyChange += 16f * nycFactor;

        float agoFactor = GetPhobiaEffectiveness(PhobiaType.Agoraphobia);
        if (agoFactor > 0f && (currentRoom.areaSize > 150f || currentRoom.entranceCount >= 3))
            anxietyChange += 12f * agoFactor;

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
        currentAnxiety = Mathf.Clamp(currentAnxiety + anxietyChange * Time.deltaTime, 0f, maxAnxiety);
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
                AddAnxiety(maxAnxiety * 0.08f * 0.2f);
                LastFearReason = "Mirada prolongada a una entidad hostil";
                if (!HasTrauma(PhobiaType.Nyctophobia))
                {
                    InflictEffectiveTrauma(PhobiaType.Nyctophobia, "Mirada prolongada al horror de la entidad");
                }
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
                        AddAnxiety(maxAnxiety * 0.02f * 0.2f);
                        if (!HasTrauma(PhobiaType.Claustrophobia))
                        {
                            InflictEffectiveTrauma(PhobiaType.Claustrophobia, "Acecho cercano de criatura hostil");
                        }
                        break;
                    }
                }
            }
        }
    }

    void CheckConsequences()
    {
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

        if (currentAnxiety >= entitySpawnThreshold && !hasTriggeredEntity)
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
        
        // Al sufrir un evento de pánico crítico, el colapso mental genera un Trauma Efectivo
        if (!HasTrauma(PhobiaType.Agoraphobia))
        {
            InflictEffectiveTrauma(PhobiaType.Agoraphobia, "Crisis de pánico agorafóbico");
        }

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
        if (entityPrefabToSpawn != null)
        {
            // Spawnear entidad en un punto "ciego" (detrás del jugador)
            Vector3 spawnPos = transform.position - transform.forward * 8f;
            
            // Ajustamos al Y de la sala
            spawnPos.y = 0f;
            if (EntityManager.Instance != null)
                EntityManager.Instance.SpawnEntity(entityPrefabToSpawn, spawnPos, Quaternion.identity, null, currentRoom, false);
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
