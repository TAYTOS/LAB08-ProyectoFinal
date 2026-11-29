using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum ShakeEventType
{
    ShakeEfectivo,      // Temblor inmediato
    ShakeMultiple,      // Varias réplicas encadenadas (2-4)
    ShakeCronometrado   // Aviso previo con cuenta regresiva y luego temblor
}

public enum EntitySpawnEventType
{
    Infestacion,        // Se llena de entidades negativas (hostiles)
    Rugido,             // Aparecen pocas entidades, tanto negativas como positivas
    Caza                // Aparecen pocas negativas cerca del jugador para darle caza
}

/// <summary>
/// Gestiona eventos dinámicos del mundo: Temblores/Terremotos (Efectivo, Múltiple, Cronometrado)
/// y Apariciones de Entidades (Infestación, Rugido, Caza).
/// </summary>
public class WorldEventsManager : MonoBehaviour
{
    public static WorldEventsManager Instance { get; private set; }

    [Header("Eventos de Temblores / Terremotos")]
    [Tooltip("Si está desactivado, solo se programan al usar paneles (keynotes).")]
    public bool enableQuakeEvents = false;
    public float minQuakeInterval = 40f;
    public float maxQuakeInterval = 75f;
    public float quakeWarningSeconds = 3f;

    [Header("Eventos de Aparición de Entidades")]
    [Tooltip("Si está desactivado, solo se programan al usar paneles (keynotes).")]
    public bool enableEntitySpawnEvents = false;
    public float minSpawnEventInterval = 45f;
    public float maxSpawnEventInterval = 80f;

    public bool IsQuakeWarningActive { get; private set; }
    public float QuakeWarningCountdown { get; private set; }
    public bool IsQuakeActive { get; private set; }

    private float nextQuakeTimer;
    private float nextSpawnEventTimer;

    void Awake()
    {
        Instance = this;
        nextQuakeTimer = Random.Range(minQuakeInterval * 0.6f, maxQuakeInterval);
        nextSpawnEventTimer = Random.Range(minSpawnEventInterval * 0.7f, maxSpawnEventInterval);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Update()
    {
        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen) return;

        if (enableQuakeEvents && !IsQuakeActive && !IsQuakeWarningActive)
        {
            nextQuakeTimer -= Time.deltaTime;
            if (nextQuakeTimer <= 0f)
            {
                TriggerQuakeEvent((ShakeEventType)Random.Range(0, 3));
                nextQuakeTimer = Random.Range(minQuakeInterval, maxQuakeInterval);
            }
        }

        if (enableEntitySpawnEvents && ProceduralLevelGenerator.currentLevel > 0)
        {
            nextSpawnEventTimer -= Time.deltaTime;
            if (nextSpawnEventTimer <= 0f)
            {
                TriggerEntitySpawnEvent((EntitySpawnEventType)Random.Range(0, 3));
                nextSpawnEventTimer = Random.Range(minSpawnEventInterval, maxSpawnEventInterval);
            }
        }
    }

    /// <summary>
    /// Programa uno de los 3 tipos de eventos (Cambio de Orientación, Temblor/Terremoto o Aparición de Entidades)
    /// al utilizar un Panel (Keynote).
    /// </summary>
    public void TriggerRandomPanelEvent()
    {
        int family = ProceduralLevelGenerator.IsGravityChangeEnabled ? Random.Range(0, 3) : Random.Range(1, 3);
        if (family == 0 && GravityEventManager.Instance != null)
        {
            GravityEventManager.Instance.StartGravityEvent((GravityEventType)Random.Range(0, 5));
        }
        else if (family == 1)
        {
            TriggerQuakeEvent((ShakeEventType)Random.Range(0, 3));
        }
        else
        {
            TriggerEntitySpawnEvent((EntitySpawnEventType)Random.Range(0, 3));
        }
    }

    public void TriggerQuakeEvent(ShakeEventType type)
    {
        switch (type)
        {
            case ShakeEventType.ShakeEfectivo:
                StartCoroutine(QuakeRoutine(1, 0f, 0.22f, 2.2f, "¡TERREMOTO REPENTINO!"));
                break;
            case ShakeEventType.ShakeMultiple:
                int waves = Random.Range(2, 5);
                StartCoroutine(QuakeRoutine(waves, 0f, 0.18f, 1.5f, $"¡RÉPLICAS SÍSMICAS ({waves} temblores)!"));
                break;
            case ShakeEventType.ShakeCronometrado:
                StartCoroutine(QuakeRoutine(1, quakeWarningSeconds, 0.26f, 2.6f, "¡TERREMOTO INMINENTE!"));
                break;
        }
    }

    IEnumerator QuakeRoutine(int waves, float warningDelay, float intensity, float waveDuration, string message)
    {
        if (warningDelay > 0f)
        {
            IsQuakeWarningActive = true;
            QuakeWarningCountdown = warningDelay;
            if (AnxietyUI.Instance != null)
                AnxietyUI.Instance.MostrarNotificacionTrauma($"{message} ({warningDelay:0}s)", new Color(1f, 0.72f, 0.28f));

            while (QuakeWarningCountdown > 0f)
            {
                QuakeWarningCountdown -= Time.deltaTime;
                yield return null;
            }
            IsQuakeWarningActive = false;
        }
        else if (AnxietyUI.Instance != null)
        {
            AnxietyUI.Instance.MostrarNotificacionTrauma(message, new Color(1f, 0.55f, 0.2f));
        }

        IsQuakeActive = true;
        // En réplicas sísmicas múltiples (alta tensión), puede emerger un Demonio
        if (waves >= 2 && ProceduralLevelGenerator.currentLevel > 0 && Random.value < 0.45f)
        {
            RoomData[] quakeRooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
            SpawnEventDemonios(quakeRooms, 1);
        }
        for (int i = 0; i < waves; i++)
        {
            if (SimplePlayerController.Instance != null)
                SimplePlayerController.Instance.AddCameraShake(intensity, waveDuration);
            if (AnxietyManager.Instance != null)
                AnxietyManager.Instance.AddAnxiety(4f);
            yield return new WaitForSeconds(waveDuration + (i < waves - 1 ? Random.Range(1.2f, 2.5f) : 0f));
        }
        IsQuakeActive = false;
    }

    public void TriggerEntitySpawnEvent(EntitySpawnEventType type)
    {
        ProceduralLevelGenerator gen = ProceduralLevelGenerator.Instance;
        if (gen == null || EntityManager.Instance == null || gen.enemyPrefabs == null || gen.enemyPrefabs.Length == 0)
            return;

        List<GameObject> hostiles = new List<GameObject>();
        List<GameObject> positives = new List<GameObject>();
        for (int i = 0; i < gen.enemyPrefabs.Length; i++)
        {
            GameObject p = gen.enemyPrefabs[i];
            if (p == null) continue;
            if (p.GetComponent<CienpiesPeludoGigante>() != null || p.GetComponent<CienpiesPequeno>() != null)
                positives.Add(p);
            else
                hostiles.Add(p);
        }

        if (hostiles.Count == 0) hostiles.Add(gen.enemyPrefabs[0]);

        Transform playerT = SimplePlayerController.Instance != null ? SimplePlayerController.Instance.transform : null;
        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        if (rooms == null || rooms.Length == 0) return;

        switch (type)
        {
            case EntitySpawnEventType.Infestacion:
                // Infestación: genera Monstruos en zonas oscuras/grandes, Demonios cazadores y Fantasmas Corrompidos
                SpawnEventMonstruos(rooms, Random.Range(1, 3));
                SpawnEventDemonios(rooms, Random.Range(1, 3));
                SpawnEventCorruptedGhosts(rooms, Random.Range(2, 4), playerT, false);
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma("¡EVENTO: INFESTACIÓN! Monstruos y Demonios invaden el sector.", new Color(1f, 0.25f, 0.25f));
                break;

            case EntitySpawnEventType.Rugido:
                // Rugido: aparecen pocas entidades (Monstruo en zona oscura/grande o Demonio) + positivas (Hadas Madrinas)
                if (Random.value < 0.55f)
                    SpawnEventMonstruos(rooms, 1);
                else
                    SpawnEventDemonios(rooms, 1);
                if (rooms.Length > 0)
                {
                    RoomData fairyRoom = rooms[Random.Range(0, rooms.Length)];
                    if (fairyRoom != null)
                        HadaMadrina.SpawnGroupInRoom(fairyRoom.FloorCenter, fairyRoom.floorElevation, fairyRoom.RoomSize.y, null, 5, 8);
                }
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma("¡UN RUGIDO RESUENA! Presencias diversas emergen en la distancia.", new Color(0.95f, 0.78f, 0.32f));
                break;

            case EntitySpawnEventType.Caza:
                // Caza (alta tensión): aparece un Demonio cazador y Fantasmas Corrompidos cerca del jugador
                SpawnEventDemonios(rooms, 1);
                SpawnEventCorruptedGhosts(rooms, Random.Range(2, 3), playerT, true);
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma("¡EVENTO: CAZA! Un Demonio y entidades hostiles te acechan.", new Color(1f, 0.15f, 0.35f));
                break;
        }
    }

    void SpawnEventMonstruos(RoomData[] rooms, int count)
    {
        if (ProceduralLevelGenerator.Instance == null || rooms == null) return;
        GameObject prefab = ProceduralLevelGenerator.Instance.ResolveMonstruoPrefab();
        List<RoomData> candidates = new List<RoomData>();
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            if (ProceduralLevelGenerator.Instance.IsWithinSafeRoomRadius(r.MovementBounds.center, 30f)) continue;
            candidates.Add(r);
        }
        if (candidates.Count == 0) return;

        // Priorizar zonas oscuras y gigantescas/grandes
        candidates.Sort((a, b) =>
        {
            float scoreA = a.illuminationLevel * 200f - a.areaSize;
            float scoreB = b.illuminationLevel * 200f - b.areaSize;
            return scoreA.CompareTo(scoreB);
        });

        for (int i = 0; i < Mathf.Min(count, candidates.Count); i++)
        {
            RoomData chosen = candidates[i];
            Vector3 grav = GravityEventManager.GetGravityVector(chosen.roomOrientation).normalized;
            Vector3 spawnPos = chosen.MovementBounds.center;
            if (Physics.Raycast(spawnPos, grav, out RaycastHit hit, 14f, 1 << 6, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point - grav * 0.05f;
            MonstruoEntidad.Create(spawnPos, prefab, -grav, null);
        }
    }

    void SpawnEventDemonios(RoomData[] rooms, int count)
    {
        if (ProceduralLevelGenerator.Instance == null || rooms == null) return;
        GameObject prefab = ProceduralLevelGenerator.Instance.ResolveDemonioPrefab();
        List<RoomData> candidates = new List<RoomData>();
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            if (ProceduralLevelGenerator.Instance.IsWithinSafeRoomRadius(r.MovementBounds.center, 30f)) continue;
            candidates.Add(r);
        }
        if (candidates.Count == 0) return;

        for (int i = 0; i < count; i++)
        {
            RoomData chosen = candidates[Random.Range(0, candidates.Count)];
            Vector3 grav = GravityEventManager.GetGravityVector(chosen.roomOrientation).normalized;
            Vector3 spawnPos = chosen.MovementBounds.center;
            if (Physics.Raycast(spawnPos, grav, out RaycastHit hit, 14f, 1 << 6, QueryTriggerInteraction.Ignore))
                spawnPos = hit.point - grav * 0.25f;
            DemonioEntidad.Create(spawnPos, prefab, -grav, null);
        }
    }

    void SpawnEventCorruptedGhosts(RoomData[] rooms, int count, Transform playerT, bool nearPlayer)
    {
        if (ProceduralLevelGenerator.Instance == null || rooms == null) return;
        GameObject prefab = ProceduralLevelGenerator.Instance.ResolveCorruptedGhostPrefab();
        List<RoomData> candidates = new List<RoomData>();
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            if (ProceduralLevelGenerator.Instance.IsWithinSafeRoomRadius(r.MovementBounds.center, 30f)) continue;
            candidates.Add(r);
        }
        if (candidates.Count == 0) return;

        if (nearPlayer && playerT != null)
        {
            Vector3 pPos = playerT.position;
            candidates.Sort((a, b) => (a.MovementBounds.center - pPos).sqrMagnitude.CompareTo((b.MovementBounds.center - pPos).sqrMagnitude));
        }

        for (int i = 0; i < count; i++)
        {
            RoomData chosen = nearPlayer
                ? candidates[Mathf.Min(i, Mathf.Min(2, candidates.Count - 1))]
                : candidates[Random.Range(0, candidates.Count)];
            FantasmaCorrompido.Create(chosen.MovementBounds.center, prefab, null);
        }
    }

    void SpawnFromPool(List<GameObject> prefabs, RoomData[] rooms, int count, Transform playerT, bool nearPlayer)
    {
        if (prefabs == null || prefabs.Count == 0 || count <= 0) return;

        List<RoomData> candidates = new List<RoomData>();
        for (int i = 0; i < rooms.Length; i++)
        {
            RoomData r = rooms[i];
            if (r == null || r.archetype == RoomArchetype.SafeRoom) continue;
            if (ProceduralLevelGenerator.Instance != null && ProceduralLevelGenerator.Instance.IsWithinSafeRoomRadius(r.FloorCenter, 30f)) continue;
            candidates.Add(r);
        }
        if (candidates.Count == 0) return;

        if (nearPlayer && playerT != null)
        {
            Vector3 pPos = playerT.position;
            candidates.Sort((a, b) => (a.FloorCenter - pPos).sqrMagnitude.CompareTo((b.FloorCenter - pPos).sqrMagnitude));
        }

        int spawned = 0;
        for (int i = 0; i < count; i++)
        {
            RoomData chosen = nearPlayer
                ? candidates[Mathf.Min(i, Mathf.Min(2, candidates.Count - 1))]
                : candidates[Random.Range(0, candidates.Count)];
            GameObject prefab = prefabs[Random.Range(0, prefabs.Count)];
            Vector3 offset = new Vector3(Random.Range(-1.5f, 1.5f), 0f, Random.Range(-1.5f, 1.5f));
            if (EntityManager.Instance.SpawnEntity(prefab, chosen.FloorCenter + offset, Quaternion.identity, null, chosen, false) != null)
                spawned++;
        }
    }
}
