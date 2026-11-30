using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestor de Renderizado Dinámico y Culling Inteligente para entornos tipo Backrooms.
/// Combina Frustum Culling, proximidad de seguridad (core radius), adyacencia BFS (portales)
/// y Niebla Atmosférica Progresiva para eliminar completamente el pop-in visual
/// garantizando 60-120+ FPS en laberintos gigantescos.
/// </summary>
public class DynamicLevelRenderer : MonoBehaviour
{
    public static DynamicLevelRenderer Instance { get; private set; }

    [Header("Distancias de Renderizado Dinámico")]
    [Tooltip("Distancia máxima en metros a la que se procesan habitaciones.")]
    public float maxRenderDistance = 95f;

    [Tooltip("Radio de proximidad absoluta. Toda habitación dentro de este radio siempre estará visible sin importar la dirección de la cámara.")]
    public float coreProximityRadius = 45f;

    [Tooltip("Distancia máxima para cálculo de luces dinámicas (Point/Spot). Más allá de este umbral las luces se atenúan/apagan para ahorrar draw calls en GPU sin afectar la geometría en la niebla.")]
    public float maxLightDistance = 55f;

    [Header("Renderizado Multi-Capa (Multi-Layer)")]
    [Tooltip("Activa la visibilidad garantizada entre pisos/capas verticales para evitar huecos negros al mirar por rampas, atrios o fosas.")]
    public bool enableInterLayerRendering = true;
    [Tooltip("Radio de proximidad para habitaciones en capas verticales adyacentes (piso superior o inferior).")]
    public float interLayerProximityRadius = 60f;
    [Tooltip("Diferencia máxima de capas que se renderizan simultáneamente respecto al piso del jugador.")]
    public int maxLayerDifference = 1;

    private readonly HashSet<RoomData> reusableRoomsToShow = new HashSet<RoomData>();
    private readonly Queue<KeyValuePair<RoomData, int>> reusableBfsQueue = new Queue<KeyValuePair<RoomData, int>>();

    [Header("Niebla Atmosférica Backrooms (Culling Oculto)")]
    [Tooltip("Activa la niebla lineal que disuelve suavemente las habitaciones a la distancia para eliminar cualquier pop-in visual.")]
    public bool enableBackroomsFog = true;
    public float fogStartDistance = 25f;
    public float fogEndDistance = 75f;
    [Tooltip("Color de la niebla atmosférica (amarillo-ocre liminal clásico).")]
    public Color backroomsFogColor = new Color(0.14f, 0.13f, 0.09f);

    [Header("Culling Avanzado")]
    [Tooltip("Activa la prueba de Frustum Culling con los 6 planos de la cámara principal.")]
    public bool useFrustumCulling = true;

    [Tooltip("Profundidad de adyacencia (BFS) desde la habitación del jugador.")]
    [Range(1, 4)]
    public int adjacencyDepth = 3;

    [Tooltip("Intervalo entre comprobaciones de visibilidad en segundos.")]
    public float updateInterval = 0.10f;

    [Header("Debug")]
    public int activeRoomsCount = 0;
    public int totalRoomsCount = 0;

    private float timer = 0f;
    private Transform playerTransform;
    private Camera mainCamera;
    private RoomData[] allRooms;
    private Plane[] cameraFrustumPlanes = new Plane[6];
    private HashSet<RoomData> visibleRooms = new HashSet<RoomData>();

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        LocatePlayerAndCamera();
        ApplyAtmosphericFog();
        RefreshRoomList();
    }

    public void LocatePlayerAndCamera()
    {
        if (playerTransform == null || !playerTransform.gameObject.activeInHierarchy)
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) playerTransform = player.transform;
            else if (SimplePlayerController.Instance != null) playerTransform = SimplePlayerController.Instance.transform;
            else
            {
                SimplePlayerController spc = FindFirstObjectByType<SimplePlayerController>();
                if (spc != null) playerTransform = spc.transform;
            }
        }

        if (mainCamera == null || !mainCamera.gameObject.activeInHierarchy)
        {
            if (SimplePlayerController.Instance != null && SimplePlayerController.Instance.playerCamera != null)
            {
                mainCamera = SimplePlayerController.Instance.playerCamera.GetComponent<Camera>();
            }

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (mainCamera == null && playerTransform != null)
            {
                mainCamera = playerTransform.GetComponentInChildren<Camera>();
            }
        }
    }

    public void ApplyAtmosphericFog()
    {
        // Oscuridad ambiental real: salas sin focos quedan verdaderamente oscuras
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.015f, 0.015f, 0.018f, 1f);
        RenderSettings.ambientIntensity = 0.05f;

        if (!enableBackroomsFog) return;

        Color darkFog = new Color(0.03f, 0.03f, 0.025f, 1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = fogStartDistance;
        RenderSettings.fogEndDistance = fogEndDistance;
        RenderSettings.fogColor = darkFog;

        if (mainCamera == null) LocatePlayerAndCamera();
        if (mainCamera != null)
        {
            mainCamera.clearFlags = CameraClearFlags.SolidColor;
            mainCamera.backgroundColor = darkFog;
        }
    }

    public void RefreshRoomList()
    {
        allRooms = FindObjectsByType<RoomData>(FindObjectsSortMode.None);
        totalRoomsCount = allRooms != null ? allRooms.Length : 0;
    }

    public void OnLevelGenerated(List<ProceduralLevelGenerator.BSPNode> leafNodes, List<RoomData> rooms)
    {
        if (rooms != null && rooms.Count > 0)
        {
            allRooms = rooms.ToArray();
            totalRoomsCount = allRooms.Length;
        }
        else
        {
            RefreshRoomList();
        }

        LocatePlayerAndCamera();
        ApplyAtmosphericFog();
        RefreshVisibility();
    }

    void LateUpdate()
    {
        timer += Time.deltaTime;
        if (timer >= updateInterval)
        {
            timer = 0f;
            RefreshVisibility();
        }
    }

    /// <summary>
    /// Ejecuta el pipeline de renderizado dinámico: BFS por adyacencia + Core Proximity + Frustum Culling + Light LOD.
    /// </summary>
    public void RefreshVisibility()
    {
        if (playerTransform == null || mainCamera == null)
        {
            LocatePlayerAndCamera();
            if (playerTransform == null) return;
        }

        if (allRooms == null || allRooms.Length == 0)
        {
            RefreshRoomList();
            if (allRooms == null || allRooms.Length == 0) return;
        }

        Vector3 playerPos = playerTransform.position;

        // 1. Obtener los planos del frustum de la cámara si está activo
        bool hasFrustum = false;
        if (useFrustumCulling && mainCamera != null)
        {
            GeometryUtility.CalculateFrustumPlanes(mainCamera, cameraFrustumPlanes);
            hasFrustum = true;
        }

        // 2. Identificar la capa vertical actual del jugador y su habitación correspondiente
        int playerLayer = 0;
        if (ProceduralLevelGenerator.Instance != null)
        {
            playerLayer = ProceduralLevelGenerator.Instance.GetPlayerCurrentLayer(playerPos);
        }
        else
        {
            playerLayer = Mathf.Max(0, Mathf.FloorToInt((playerPos.y + 2f) / 6f));
        }

        RoomData currentRoom = null;
        float closestDistSq = float.MaxValue;
        RoomData fallbackClosestRoom = null;
        float fallbackDistSq = float.MaxValue;
        RoomData anyLayerClosestRoom = null;

        foreach (var r in allRooms)
        {
            if (r == null) continue;

            // Comprobación exacta espacial (con validación de altura Y y padding)
            if (r.ContainsMovementPoint(playerPos, 0.5f) || (r.layerIndex == playerLayer && r.VisualBounds.Contains(playerPos)))
            {
                if (r.layerIndex == playerLayer)
                {
                    currentRoom = r;
                    break;
                }
                else if (currentRoom == null)
                {
                    currentRoom = r; // Candidato preliminar
                }
            }

            float dSq = (r.FloorCenter - playerPos).sqrMagnitude;
            if (r.layerIndex == playerLayer && dSq < closestDistSq)
            {
                closestDistSq = dSq;
                fallbackClosestRoom = r;
            }
            if (dSq < fallbackDistSq)
            {
                fallbackDistSq = dSq;
                anyLayerClosestRoom = r;
            }
        }

        if (currentRoom == null) currentRoom = fallbackClosestRoom ?? anyLayerClosestRoom;

        reusableRoomsToShow.Clear();
        reusableBfsQueue.Clear();
        HashSet<RoomData> roomsToShow = reusableRoomsToShow;

        // 3. Adyacencia BFS (habitaciones inmediatamente conectadas por puertas, pasillos y rampas verticales)
        if (currentRoom != null)
        {
            reusableBfsQueue.Enqueue(new KeyValuePair<RoomData, int>(currentRoom, 0));
            roomsToShow.Add(currentRoom);

            while (reusableBfsQueue.Count > 0)
            {
                var current = reusableBfsQueue.Dequeue();
                RoomData node = current.Key;
                int depth = current.Value;

                if (depth < adjacencyDepth)
                {
                    foreach (var adj in node.adjacentRooms)
                    {
                        if (adj != null && !roomsToShow.Contains(adj))
                        {
                            roomsToShow.Add(adj);
                            if (depth + 1 < adjacencyDepth)
                            {
                                reusableBfsQueue.Enqueue(new KeyValuePair<RoomData, int>(adj, depth + 1));
                            }
                        }
                    }
                }
            }
        }

        // 4. Proximidad de seguridad (core radius), Visibilidad entre Capas y Frustum Culling
        float maxDistSq = maxRenderDistance * maxRenderDistance;
        // Mantener las superficies que aún pueden verse antes del final de la niebla.
        float stableDistance = enableBackroomsFog ? Mathf.Min(maxRenderDistance, fogEndDistance + 5f) : maxRenderDistance;
        float stableDistSq = stableDistance * stableDistance;
        Vector3 viewPosition = mainCamera != null ? mainCamera.transform.position : playerPos;
        float coreRadiusSq = coreProximityRadius * coreProximityRadius;
        float interLayerRadiusSq = interLayerProximityRadius * interLayerProximityRadius;

        foreach (var r in allRooms)
        {
            if (r == null) continue;

            if (r.isAlwaysRendered)
            {
                roomsToShow.Add(r);
                continue;
            }

            Vector3 center = r.FloorCenter;
            float distSq = (center - playerPos).sqrMagnitude;
            int layerDiff = Mathf.Abs(r.layerIndex - playerLayer);

            // Siempre visible si está en el radio nuclear dentro del mismo piso
            if (layerDiff == 0 && distSq <= coreRadiusSq)
            {
                roomsToShow.Add(r);
                continue;
            }

            // VISIBILIDAD ENTRE CAPAS GARANTIZADA:
            // Toda habitación en un piso adyacente (L-1 o L+1) dentro de interLayerProximityRadius
            // se mantiene 100% visible para evitar huecos negros al mirar por rampas, desniveles, atrios o fosas.
            if (enableInterLayerRendering && layerDiff <= maxLayerDifference && distSq <= interLayerRadiusSq)
            {
                roomsToShow.Add(r);
                continue;
            }

            float surfaceDistSq = r.VisualBounds.SqrDistance(viewPosition);
            if (surfaceDistSq <= stableDistSq)
            {
                roomsToShow.Add(r);
                continue;
            }

            // Solo se usa la dirección de cámara fuera de la franja visible estable.
            if (surfaceDistSq <= maxDistSq)
            {
                if (hasFrustum)
                {
                    // Comprobar con los límites visuales completos (cubre paredes, fosas y techos con margen de seguridad)
                    if (GeometryUtility.TestPlanesAABB(cameraFrustumPlanes, r.VisualBounds))
                    {
                        roomsToShow.Add(r);
                    }
                }
                else
                {
                    roomsToShow.Add(r);
                }
            }
        }

        // 5. Aplicar visibilidad y gestión de luces por LOD
        float maxLightDistSq = maxLightDistance * maxLightDistance;
        int activeCount = 0;

        foreach (var r in allRooms)
        {
            if (r == null) continue;
            bool isVisible = roomsToShow.Contains(r) || r.isAlwaysRendered;

            r.SetGeometryVisible(isVisible);

            if (isVisible)
            {
                activeCount++;
                float dSq = (r.FloorCenter - playerPos).sqrMagnitude;
                bool lightsOn = (dSq <= maxLightDistSq) || r.isAlwaysRendered;
                r.SetLightsVisible(lightsOn);
            }
        }

        visibleRooms = roomsToShow;
        activeRoomsCount = activeCount;
    }

    /// <summary>
    /// Consulta si una habitación se encuentra actualmente activa en el sistema de renderizado.
    /// </summary>
    public bool IsRoomVisible(RoomData room)
    {
        return room != null && visibleRooms.Contains(room);
    }
}
