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
    public float moveSpeed = 3.2f;
    public float wanderStrength = 0.85f;
    public float sisterSwapDistance = 3.5f;

    [Header("Orientación y Visibilidad Aleatoria")]
    public float orientationChangeMin = 6f;
    public float orientationChangeMax = 14f;
    public float visibleMinDuration = 3f;
    public float visibleMaxDuration = 6.5f;
    public float invisibleMinDuration = 2f;
    public float invisibleMaxDuration = 5f;

    public List<Vector3> loopWaypoints = new List<Vector3>();
    private int currentWaypointIndex = 0;
    private float swapCooldownUntil = 0f;
    private float nextOrientationChange;
    private Quaternion targetOrientationOffset = Quaternion.identity;
    private Quaternion currentOrientationOffset = Quaternion.identity;

    private float visibilityTimer;
    private bool isVisible = true;
    private Renderer[] renderers;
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

        isVisible = true;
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
    }

    public void InitializeLoop(Vector3 startPoint)
    {
        loopWaypoints.Clear();
        loopWaypoints.Add(startPoint);

        RoomData[] rooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        List<RoomData> emptyLit = new List<RoomData>();
        List<RoomData> otherLit = new List<RoomData>();

        if (rooms != null)
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                RoomData r = rooms[i];
                if (r == null || r.archetype == RoomArchetype.Dark || r.illuminationLevel <= 0.05f) continue;
                if (r.archetype == RoomArchetype.Empty) emptyLit.Add(r);
                else otherLit.Add(r);
            }
        }

        // Priorizar salas vacías iluminadas para el bucle de guardia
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

        // 1. Visibilidad aleatoria por unos cuantos segundos
        visibilityTimer -= Time.deltaTime;
        if (visibilityTimer <= 0f)
        {
            isVisible = !isVisible;
            visibilityTimer = isVisible
                ? Random.Range(visibleMinDuration, visibleMaxDuration)
                : Random.Range(invisibleMinDuration, invisibleMaxDuration);
            SetRenderersVisible(isVisible);
        }

        // 2. Cambiar orientación libremente a su antojo (sin gravedad)
        if (Time.time >= nextOrientationChange)
        {
            nextOrientationChange = Time.time + Random.Range(orientationChangeMin, orientationChangeMax);
            RoomGravityOrientation randOrient = (RoomGravityOrientation)Random.Range(0, 6);
            Vector3 up = -GravityEventManager.GetGravityVector(randOrient);
            targetOrientationOffset = randOrient == RoomGravityOrientation.DeCabeza
                ? Quaternion.AngleAxis(180f, Vector3.forward)
                : Quaternion.FromToRotation(Vector3.up, up);
        }
        currentOrientationOffset = Quaternion.Slerp(currentOrientationOffset, targetOrientationOffset, Time.deltaTime * 2.5f);

        // 3. Patrulla en bucle con Wandering suave (atraviesa paredes libremente)
        if (loopWaypoints.Count > 0)
        {
            Vector3 target = loopWaypoints[currentWaypointIndex];
            Vector3 toTarget = target - transform.position;
            if (toTarget.sqrMagnitude < 1.2f)
            {
                currentWaypointIndex = (currentWaypointIndex + 1) % loopWaypoints.Count;
                target = loopWaypoints[currentWaypointIndex];
                toTarget = target - transform.position;
            }

            Vector3 wander = new Vector3(
                Mathf.Sin(Time.time * 1.3f + GetInstanceID() * 0.1f),
                Mathf.Cos(Time.time * 1.7f + GetInstanceID() * 0.2f) * 0.5f,
                Mathf.Cos(Time.time * 1.1f + GetInstanceID() * 0.3f)) * wanderStrength;

            Vector3 moveDir = (toTarget.normalized + wander * 0.35f).normalized;
            transform.position += moveDir * (moveSpeed * Time.deltaTime);

            if (moveDir.sqrMagnitude > 0.01f)
            {
                Quaternion look = Quaternion.LookRotation(moveDir, Vector3.up) * currentOrientationOffset;
                transform.rotation = Quaternion.Slerp(transform.rotation, look, Time.deltaTime * 4f);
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

    void SetRenderersVisible(bool visible)
    {
        if (renderers == null) return;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].GetComponentInParent<Canvas>() == null)
                renderers[i].enabled = visible;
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
