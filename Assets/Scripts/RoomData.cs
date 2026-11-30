using UnityEngine;
using System.Collections.Generic;

public enum RoomCategory
{
    HabitacionSegura,
    HabitacionComun,
    ColumnasUniformes,
    ColumnasIrregulares,
    CorredorSimple,
    Almacen,
    Galeria
}

public enum RoomSizeTier
{
    Pequena = 1, // Máximo 1 sala conectable por cara
    Mediana = 2, // Máximo 2 salas conectables por cara
    Grande = 3   // Máximo 3 salas conectables por cara
}

public enum RoomArchetype
{
    Normal,
    Claustrophobic,
    Batophobic,
    SuperIlluminated,
    Dark,
    Empty,
    Cluttered,
    SafeRoom
}

public class RoomData : MonoBehaviour
{
    [Header("Arquetipo")]
    public RoomCategory roomCategory = RoomCategory.HabitacionComun;
    public RoomSizeTier sizeTier = RoomSizeTier.Pequena;
    public RoomArchetype archetype = RoomArchetype.Normal;
    public int MaxConnectionsPerFace => (int)sizeTier;
    [Range(0f, 1f)]
    public float archetypeIntensity = 0f;

    [Header("Capa Vertical (Layer)")]
    public int layerIndex = 0;
    public float floorElevation = 0f;
    public RoomGravityOrientation roomOrientation = RoomGravityOrientation.Normal;

    [Header("Propiedades de la Habitación")]
    public float areaSize;
    public int entranceCount;
    [Range(0f, 1f)]
    public float illuminationLevel = 1.0f; // 1 = Brillante, 0 = Oscuridad total
    
    [Header("Estado del Jugador")]
    public bool isVisited = false;
    
    [Header("Optimización")]
    public GameObject geometryContainer;
    public bool isAlwaysRendered = false;
    
    [HideInInspector]
    public List<RoomData> adjacentRooms = new List<RoomData>();

    [SerializeField] private Bounds movementBounds;
    [SerializeField] private Bounds safeBounds;
    public Bounds SafeBounds => safeBounds.size.sqrMagnitude > 0f ? safeBounds : MovementBounds;

    public void ConfigureSafeBounds(Bounds bounds) { safeBounds = bounds; }
    [SerializeField] private Bounds visualBounds;
    private Renderer[] roomRenderers;
    private Light[] roomLights;
    private bool? geometryVisible;

    public void SetGeometryVisible(bool visible)
    {
        if (geometryContainer == null || geometryVisible == visible) return;
        geometryVisible = visible;
        if (roomRenderers == null) roomRenderers = geometryContainer.GetComponentsInChildren<Renderer>(true);
        if (roomLights == null) roomLights = geometryContainer.GetComponentsInChildren<Light>(true);

        // Los colliders físicos se mantienen 100% activos y sólidos siempre en todo el nivel.
        // Solo alternamos la componente de renderizado (MeshRenderer) y las luces para optimizar GPU.
        foreach (Renderer renderer in roomRenderers)
        {
            if (renderer != null)
            {
                renderer.enabled = visible;
                renderer.forceRenderingOff = false;
            }
        }
        foreach (Light light in roomLights)
        {
            if (light != null) light.enabled = visible;
        }
        cachedLightsVisible = visible;
    }

    private bool? cachedLightsVisible;

    public void SetLightsVisible(bool visible)
    {
        if (cachedLightsVisible.HasValue && cachedLightsVisible.Value == visible) return;
        cachedLightsVisible = visible;

        if (roomLights == null && geometryContainer != null)
            roomLights = geometryContainer.GetComponentsInChildren<Light>(true);

        if (roomLights != null)
        {
            for (int i = 0; i < roomLights.Length; i++)
            {
                if (roomLights[i] != null) roomLights[i].enabled = visible;
            }
        }
    }
    public Bounds MovementBounds
    {
        get
        {
            if (movementBounds.size.x > 0f) return movementBounds;
            Collider volume = GetComponent<Collider>();
            return volume != null ? volume.bounds : new Bounds(transform.position, new Vector3(8f, 6f, 8f));
        }
    }

    /// <summary>
    /// Límites visuales completos de la habitación para Frustum Culling.
    /// Abarcan toda la superficie geométrica (incluyendo paredes, fosas y techos altos) con margen de seguridad.
    /// </summary>
    public Bounds VisualBounds
    {
        get
        {
            if (visualBounds.size.x > 0f) return visualBounds;
            Bounds mb = MovementBounds;
            return new Bounds(mb.center, new Vector3(mb.size.x + 8f, Mathf.Max(mb.size.y, 8f) + 6f, mb.size.z + 8f));
        }
    }

    public Vector3 FloorCenter => new Vector3(MovementBounds.center.x, floorElevation, MovementBounds.center.z);
    public Vector3 RoomSize => MovementBounds.size;

    public void ConfigureMovementBounds(Bounds bounds) { movementBounds = bounds; }
    public void ConfigureVisualBounds(Bounds bounds) { visualBounds = bounds; }

    public bool ContainsMovementPoint(Vector3 point, float padding = 0f)
    {
        Bounds bounds = MovementBounds;
        float margin = Mathf.Max(0f, padding);
        float verticalTolerance = 0.35f; // Holgura justa sin invadir la capa superior o inferior
        return point.x >= bounds.min.x + margin && point.x <= bounds.max.x - margin
            && point.z >= bounds.min.z + margin && point.z <= bounds.max.z - margin
            && point.y >= bounds.min.y - verticalTolerance && point.y <= bounds.max.y + verticalTolerance;
    }

    void OnTriggerEnter(Collider other)
    {
        if (other.isTrigger) return;
        if (other.CompareTag("Player") || other.name.Contains("Player") || other.name.Contains("Jugador"))
        {
            isVisited = true;
            // Si la habitación se visita, los cuartos adyacentes se consideran "conocidos"
        }
    }
}
