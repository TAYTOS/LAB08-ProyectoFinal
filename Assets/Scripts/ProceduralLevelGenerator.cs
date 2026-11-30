using System.Collections.Generic;
using UnityEngine;
using Unity.AI.Navigation;

[System.Serializable]
public class ArchetypeSettings
{
    public RoomArchetype archetype;
    [Range(0f, 1f), Tooltip("Probabilidad base de aparición.")]
    public float baseProbability = 0.1f;
    
    [Range(0f, 1f), Tooltip("Pico de similitud: Qué tan extremo es el arquetipo (ej. densidad de pilares o cantidad de props).")]
    public float similarityPeak = 1f; 
    
    [Tooltip("Distribución en el nivel. X=0 es cerca al inicio, X=1 es cerca al final del mapa.")]
    public AnimationCurve distributionCurve = AnimationCurve.Constant(0, 1, 1);
}

[System.Serializable]
public class LevelProgressionSettings
{
    [Header("Nivel 0 (Tutorial)")]
    public int level0MapWidth = 44;
    public int level0MapDepth = 44;
    public int level0Keynotes = 1;
    public int level0Enemies = 0; // Sin enemigos en el tutorial por defecto

    [Header("Nivel Base (Nivel 1 en adelante)")]
    public int baseMapWidth = 52;
    public int baseMapDepth = 52;
    public int baseKeynotes = 5;
    public int baseEnemies = 1;

    [Header("Subida por Nivel (Escalado)")]
    [Tooltip("Cuánto crece el tamaño del laberinto por cada nivel extra después del 1")]
    public int mapSizeIncreasePerLevel = 0; // Por defecto 0 para mantener tu lógica original, pero puedes subirlo
    [Tooltip("Cuántas misiones/keynotes extra se añaden por cada nivel extra después del 1")]
    public int keynotesIncreasePerLevel = 1;
    [Tooltip("Cuántos enemigos extra se añaden por cada nivel extra después del 1")]
    public int enemiesIncreasePerLevel = 1;
    [Header("Límites del Juego")]
    [Tooltip("El nivel máximo que se puede jugar. Al pasarlo, se termina el juego.")]
    public int maxLevel = 3;
}

[System.Serializable]
public class PerlinLayersSettings
{
    [Header("Escala del Ruido (Zoom)")]
    [Tooltip("Valores bajos crean biomas enormes. Valores altos crean parches pequeños.")]
    public float spaceScale = 0.03f;
    public float illuminationScale = 0.05f;
    public float clutterScale = 0.04f;
    
    [Header("Umbrales de Espacio (Batofobia)")]
    public float batophobicThreshold = 0.75f;
    public float claustrophobicThreshold = 0.25f;
    [Tooltip("Controla cómo se escala la altura. Útil para mantener techos bajos hasta llegar al umbral batofóbico.")]
    public AnimationCurve heightCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("Umbrales de Iluminación")]
    public float darkThreshold = 0.25f;
    public float superIlluminatedThreshold = 0.8f;
    [Tooltip("Controla la intensidad de las luces. Eje Y debe ir de 0.2 a 1.0 aprox.")]
    public AnimationCurve illuminationCurve = AnimationCurve.Linear(0f, 1f, 1f, 0.2f); // Invertida por defecto

    [Header("Umbrales de Aglomeración")]
    public float emptyThreshold = 0.25f;
    public float clutteredThreshold = 0.75f;
    [Tooltip("Controla el peso de aglomeración. Curva plana abajo y pico al final hace que los muebles se concentren solo en zonas críticas.")]
    public AnimationCurve clutterCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    [Header("Offsets (Generados automáticamente)")]
    public float spaceOffset;
    public float illuminationOffset;
    public float clutterOffset;
}

public class ProceduralLevelGenerator : MonoBehaviour
{
    [Header("Capas de Generación Procedural (Dimensiones)")]
    public PerlinLayersSettings perlinLayers = new PerlinLayersSettings();

    [Header("Configuración de Progresión de Niveles")]
    public LevelProgressionSettings progressionSettings = new LevelProgressionSettings();

    [Header("Generación con Semilla Determinista")]
    [Tooltip("Activa esto para generar una semilla aleatoria nueva cada vez que se inicie o regenere el nivel.")]
    public bool useRandomSeed = true;
    [Tooltip("Texto o número que actúa como semilla determinista de generación.")]
    public string levelSeed = "MI_SEMILLA";
    [Tooltip("Semilla numérica resultante calculada para el nivel actual.")]
    [SerializeField] private int seedActual;
    public int SeedActual => seedActual;

    [Header("Configuración del Mapa")]
    [Tooltip("Ancho del mapa en celdas")]
    public int mapWidth = 40;
    [Tooltip("Profundidad del mapa en celdas")]
    public int mapDepth = 40;
    [Tooltip("Tamaño mínimo de cada habitación (4 = pasillos estrechos)")]
    public int minRoomSize = 4;
    [Tooltip("Tamaño real de cada celda en unidades de Unity")]
    public float cellSize = 2f; 
    [Tooltip("Altura mínima (cuartos pequeños)")]
    public float minWallHeight = 3f;
    [Tooltip("Altura máxima (cuartos gigantes)")]
    public float maxWallHeight = 10f;

    [Header("Dimensiones 3D y Capas Verticales (3D Layers)")]
    [Tooltip("Condicionamiento de altura máxima que puede alcanzar la estructura (por defecto 80).")]
    public float maxLevelHeight = 80f;
    [Tooltip("Cantidad máxima de capas/pisos (Layers). Layer 1 equivale a que el piso es plano.")]
    [Range(1, 8)]
    public int maxLayers = 3;
    [Tooltip("Altura entre cada piso/capa vertical.")]
    public float layerHeight = 6f;
    [Tooltip("Si está activo, primero se escoge aleatoriamente la ubicación del Start Room donde aparece el jugador y luego se expande el nivel.")]
    public bool escogerStartRoomPrimero = true;

    [Header("Micro-Desniveles (Mismo Layer)")]
    [Tooltip("Desnivel vertical máximo permitido entre cuartos dentro de la misma capa.")]
    public float maxMicroDesnivel = 0.8f;
    [Tooltip("Probabilidad de que un cuarto dentro de la misma capa aplique un micro-desnivel sutil.")]
    [Range(0f, 1f)]
    public float probabilidadMicroDesnivel = 0.35f;

    [Header("Generación 3D - Multi-Layer y Rectángulos Consecutivos")]
    [Tooltip("Genera el nivel formando rectángulos consecutivos con Start/End Room pre-posicionados, Final Rooms fijos y Halls subdivididos.")]
    public bool usarRectangulosConsecutivos = true;
    [Tooltip("Distancia mínima relativa entre Start Room y End Room (0 a 1).")]
    [Range(0.2f, 0.8f)]
    public float distanciaMinimaStartEnd = 0.45f;
    [Tooltip("Tamaño mínimo de los rectángulos generados consecutivamente.")]
    public int tamanoMinimoRectangulo = 4;
    [Tooltip("Tamaño máximo de los rectángulos generados consecutivamente.")]
    public int tamanoMaximoRectangulo = 8;
    [Tooltip("Umbral de dimensión para que un cuarto sea clasificado como Hall (marco para subdivisiones).")]
    public int umbralDimensionHall = 7;

    [Header("Grosores de Paredes Aleatorios por Partición")]
    [Tooltip("Grosor mínimo de pared entre habitaciones o particiones (en celdas).")]
    [Range(1, 3)] public int grosorParedMinimo = 1;
    [Tooltip("Grosor máximo de pared entre habitaciones o particiones (en celdas).")]
    [Range(1, 4)] public int grosorParedMaximo = 3;

    [Header("Expansión Arbórea (Tree Generation)")]
    [Tooltip("Profundidad máxima de ramificación secundaria del árbol de cuartos.")]
    [Range(1, 6)] public int profundidadMaximaArbol = 4;
    [Tooltip("Probabilidad base de que una habitación genere una bifurcación o rama secundaria.")]
    [Range(0.2f, 0.95f)] public float probabilidadRamificacion = 0.65f;
    [Tooltip("Máximo de ramas hijas que pueden salir de un solo cuarto.")]
    [Range(1, 3)] public int maxHijosPorCuarto = 2;
    [Tooltip("Probabilidad de conectar dos ramas cercanas para crear rutas circulares / atajos.")]
    [Range(0f, 0.5f)] public float probabilidadConexionesCruzadas = 0.20f;

    [Header("Conexiones Verticales (Abajo y Arriba)")]
    [Tooltip("Tamaño mínimo de la entrada vertical (en celdas).")]
    public int tamanoMinimoEntradaVertical = 2;
    [Tooltip("Tamaño máximo de la entrada vertical (en celdas).")]
    public int tamanoMaximoEntradaVertical = 4;
    
    [Header("Arquetipos de Habitaciones")]
    public List<ArchetypeSettings> archetypeSettings = new List<ArchetypeSettings>();

    [Header("Variedad Procedural")]
    [Tooltip("Probabilidad de forzar un corte extremo para crear pasadizos largos (0 a 1)")]
    public float chanceCorridor = 0.25f;

    [Header("Sistema de Iluminación")]
    [Tooltip("Probabilidad (0 a 1) de que una habitación tenga luz. Valores bajos crean zonas de oscuridad total.")]
    [Range(0f, 1f)] public float lightDensity = 0.8f;

    [Header("Prefabs (Opcional)")]
    [Tooltip("Si están vacíos, se usarán Cubos generados por código.")]
    public GameObject wallPrefab;
    public GameObject floorPrefab;

    [Header("Materiales (Opcional)")]
    [Tooltip("Si usas los cubos por código, aquí puedes asignarles materiales (texturas, normal maps, etc.)")]
    public Material wallMaterial;
    public Material floorMaterial;
    public Material ceilingMaterial;

    [Header("Misiones (Keynotes)")]
    [Tooltip("Prefab del Panel de Misiones para pegar en la pared")]
    public GameObject keynotePrefab;
    [Tooltip("Cantidad exacta de Keynotes que se generarán en el laberinto.")]
    public int numberOfKeynotes = 5;

    [Header("Entidades del Nivel (Global - Legacy)")]
    [Tooltip("Desactivado por defecto para no generar entidades de la versión anterior (La Luz, Maniquí, Ciempiés legacy).")]
    public bool spawnLegacyEntities = false;
    [Tooltip("Prefabs de las entidades legacy (ej. La Luz, Anomalías, Maniquíes).")]
    public GameObject[] enemyPrefabs;
    [Tooltip("Total de entidades a instanciar en todo el laberinto al iniciar la partida.")]
    public int totalEnemiesInLevel = 1;
    public bool roomEntitiesEnabled = true;
    public int enemiesPerRoom = 1;
    private NavMeshSurface navigationSurface;
    private bool rebuildPending;

    [Header("Ciempiés (Entidades Especiales)")]
    public GameObject cienpiesPeludoPrefab;
    public GameObject cienpiesPequenoPrefab;
    public int cantidadCienpiesPequenos = 2;
    public bool spawnCienpiesPeludo = true;
    public bool spawnCienpiesPequenos = true;

    [Header("Maniquí Luminoso (Entidad Sensible a la Luz)")]
    public GameObject maniquiLuminosoPrefab;
    public bool spawnManiquiLuminoso = true;

    [Header("Entidades Especiales (Fantasmas, Maniquí, Monstruo, Demonio)")]
    [Tooltip("Prefab/modelo para el Fantasmita Protector (scary-halloween-ghost).")]
    public GameObject fantasmitaProtectorPrefab;
    [Tooltip("Prefab/modelo para el Fantasma Corrompido (boo-but-scary).")]
    public GameObject fantasmaCorrompidoPrefab;
    [Tooltip("Prefab/modelo para el Maniquí (Goalkeeper Idle.fbx).")]
    public GameObject maniquiGoalkeeperPrefab;
    [Tooltip("Prefab/modelo para el Monstruo (Horror_Tale_3_Tom.fbx).")]
    public GameObject monstruoScaryPrefab;
    [Tooltip("Prefab/modelo para el Demonio (mounstro_caminar.fbx).")]
    public GameObject demonioCaminarPrefab;
    public GameObject gatitoTetricoPrefab;
    [Header("Animaciones y Shaders Empaquetados para Build")]
    public AnimationClip demonioWalkClip;
    public Avatar demonioAvatar;
    public AnimationClip monstruoWalkClip;
    public Avatar monstruoAvatar;
    public Shader urpLitShaderRef;
    public Shader urpUnlitShaderRef;

    [Header("Arquitectura 3D (Rampas, Puentes, Plataformas y Desfiladeros)")]
    [Tooltip("Activa la generación procedural de habitaciones con desniveles, desfiladeros, puentes, plataformas elevadas y rampas.")]
    public bool generarArquitectura3D = true;
    [Tooltip("Probabilidad (0 a 1) de que una habitación elegible tenga arquitectura 3D (reducido para priorizar rampitas sutiles).")]
    [Range(0f, 1f)] public float probabilidadHabitacion3D = 0.12f;
    [Tooltip("Cantidad mínima garantizada de habitaciones con arquitectura 3D.")]
    public int minimoHabitaciones3D = 0;

    [Header("Objetos de Entorno Aleatorios")]
    [Tooltip("Activa o desactiva la generación de objetos/props aleatorios en las habitaciones.")]
    public bool enableEnvironmentObjects = true;
    [Tooltip("Prefabs de props (sillas, mesas, monitores, etc.)")]
    public GameObject[] objectPrefabs;
    [Tooltip("Cantidad MÍNIMA TOTAL de objetos que aparecerán en todo el nivel")]
    public int minTotalObjects = 22;
    [Tooltip("Cantidad MÁXIMA TOTAL de objetos que aparecerán en todo el nivel")]
    public int maxTotalObjects = 48;
    [Tooltip("Escala mínima aleatoria de los objetos generados")]
    public float minObjectScale = 0.5f;
    [Tooltip("Escala máxima aleatoria de los objetos generados")]
    public float maxObjectScale = 4f;
    [Tooltip("Probabilidad (0 a 1) de que un objeto aleatorio aparezca pegado al techo (boca abajo).")]
    [Range(0f, 1f)] public float ceilingObjectProbability = 0.25f;
    [Tooltip("Probabilidad (0 a 1) de que un objeto aleatorio aparezca pegado a una pared o columna (rotado 90°).")]
    [Range(0f, 1f)] public float wallObjectProbability = 0.25f;

    [Header("Flags de Mecánicas de Juego")]
    [Tooltip("Activa o desactiva las mecánicas de cambio de gravedad 6D (eventos, anclas y salas rotadas).")]
    public bool enableGravityChangeMechanics = true;
    [Tooltip("Activa o desactiva las mecánicas de escalamiento en paredes (si ambas flags están desactivadas, el nivel se genera en un solo plano navegable).")]
    public bool enableClimbingMechanics = true;

    public static bool IsGravityChangeEnabled => Instance == null || Instance.enableGravityChangeMechanics;
    public static bool IsClimbingEnabled => Instance == null || Instance.enableClimbingMechanics;

    [Header("Orientación de Cuartos (6 Direcciones)")]
    [Tooltip("Activa la generación 3D isotrópica real (grilla voxel [x, y, z] + BoundsInt) completamente agnóstica a los ejes X, Y, Z.")]
    public bool usarGeneracion3DIsotropica = true;
    [Tooltip("Tamaño del cubo voxel 3D (en celdas por eje X, Y, Z).")]
    public int isoGridSize = 34;
    [Tooltip("Activa la generación 3D volumétrica por capas (fallback si isotrópica está desactivada).")]
    public bool usarGeneracion3DVolumetrica = true;
    [Tooltip("Probabilidad (0 a 1) de que una sala se genere rotada en una de las otras 5 orientaciones (de cabeza, izquierda, derecha, frente, detrás) manteniendo sus puertas conectadas.")]
    [Range(0f, 1f)] public float probabilidadCuartoRotado = 0.55f;

    [Header("Altura Aleatoria de Keynotes")]
    [Tooltip("Altura mínima relativa al suelo para generar keynotes en paredes y columnas.")]
    public float keynoteMinHeight = 1.2f;
    [Tooltip("Altura máxima relativa al suelo (limitada por la altura del techo de cada sala).")]
    public float keynoteMaxHeight = 3.2f;

    private HashSet<Vector2Int> pillarCells = new HashSet<Vector2Int>();
    
    [Header("Marcadores Visuales")]
    public Color startRoomColor = Color.green;
    public Color safeZoneColor = Color.blue;

    [Header("Debug")]
    [Tooltip("Activa para ver los volúmenes de las habitaciones en la ventana de Scene (amarillo = luz, gris = oscuridad)")]
    public bool showDebugZones = false;

    private BSPNode startRoom;
    private BSPNode endRoom;

    public enum CellType { Empty, Floor, Wall, Door, Chasm, Bridge }
    public enum RoomStructureType { FinalRoom, Hall }
    public CellType[,] grid;
    // Grilla segregada por capa para visualización precisa del mapa/minimapa por piso
    public CellType[,,] gridPorLayer;
    // Grilla voxel 3D isotrópica [x, y, z] completamente agnóstica a los 3 ejes
    public CellType[,,] voxelGrid;
    private int isoSizeX, isoSizeY, isoSizeZ;
    private List<BSPNode> leafNodes;
    private GameObject levelParent;

    public class BSPNode
    {
        public RectInt space;
        public RectInt room;
        public BSPNode left, right;
        public bool splitHorizontal;
        public int splitPoint;
        public GameObject geometryContainer; // Raíz del chunk (para el culling general)
        public GameObject staticContainer;   // Paredes, Suelos, Techos (Marcados como Static)
        public GameObject dynamicContainer;  // Props, Luces, Entidades
        
        // --- Capas de Ruido de Perlin ---
        public float noiseSpace;
        public float noiseIllumination;
        public float noiseClutter;

        public float roomHeight;
        public RoomArchetype archetype = RoomArchetype.Normal;
        public float archetypeIntensity = 0f;

        // --- Atributos 3D Multi-Layer / Voxel 3D Isotrópico ---
        public int layerIndex = 0;       // 0 = Layer 1 (Plano base y=0)
        public BoundsInt room3D;         // Volumen 3D exacto [x, y, z, sx, sy, sz] en modo isotrópico
        public bool hasRoom3D = false;
        public RoomGravityOrientation roomOrientation = RoomGravityOrientation.Normal;
        public RoomCategory roomCategory = RoomCategory.HabitacionComun;
        public RoomSizeTier sizeTier = RoomSizeTier.Pequena;
        public float floorElevation = 0f; // Elevación en Y del suelo

        // --- Atributos Estructurales (Fase 2: FinalRooms y Halls) ---
        public RoomStructureType structureType = RoomStructureType.FinalRoom;
        public List<BSPNode> subRooms = new List<BSPNode>();

        // --- Atributos de Expansión Arbórea (Tree Generation) ---
        public int treeDepth = 0;
        public int branchDepth = 0; // 0 = Tronco principal, 1 = Rama secundaria, 2 = Sub-rama, etc.
        public bool isTrunk = false;
        public List<BSPNode> treeChildren = new List<BSPNode>();
    }

    public class ConexionVertical
    {
        public BSPNode cuartoInferior;
        public BSPNode cuartoSuperior;
        public RectInt zonaEntrada; // Posición y tamaño calculados aleatoriamente
        public float anchoRampa;
    }
    public List<ConexionVertical> conexionesVerticales = new List<ConexionVertical>();
    public List<InfoHabitacion3D> plan3D = new List<InfoHabitacion3D>();
    public List<RoomData> allRoomData = new List<RoomData>();

    public class RampitaInfo
    {
        public Vector3 inicio;
        public Vector3 fin;
        public float ancho;
        public Transform parent;
    }
    public List<RampitaInfo> rampitasDeUnion = new List<RampitaInfo>();

    public void RegistrarRampita(BSPNode nodoRef, Vector3 pInicio, Vector3 pFin, float ancho)
    {
        Transform pTransform = (nodoRef != null && nodoRef.staticContainer != null)
            ? nodoRef.staticContainer.transform
            : (levelParent != null ? levelParent.transform : null);

        rampitasDeUnion.Add(new RampitaInfo
        {
            inicio = pInicio,
            fin = pFin,
            ancho = ancho,
            parent = pTransform
        });
    }

    public bool TryGetStartRoomGridCenter(out int gx, out int gz)
    {
        if (startRoom != null)
        {
            gx = Mathf.Clamp(Mathf.RoundToInt(startRoom.room.center.x), 0, mapWidth - 1);
            gz = Mathf.Clamp(Mathf.RoundToInt(startRoom.room.center.y), 0, mapDepth - 1);
            return true;
        }
        gx = 0;
        gz = 0;
        return false;
    }

    public bool TryGetStartRoomData(out RoomData roomData)
    {
        roomData = null;
        if (startRoom == null || leafNodes == null || allRoomData == null) return false;

        int startIndex = leafNodes.IndexOf(startRoom);
        if (startIndex < 0 || startIndex >= allRoomData.Count) return false;

        roomData = allRoomData[startIndex];
        return roomData != null;
    }

    public bool TryGetNextRoomTowardStart(RoomData currentRoom, out RoomData nextRoom)
    {
        nextRoom = null;
        if (currentRoom == null || !TryGetStartRoomData(out RoomData startData) || currentRoom == startData)
            return false;

        Queue<RoomData> roomsToVisit = new Queue<RoomData>();
        Dictionary<RoomData, RoomData> previousRoom = new Dictionary<RoomData, RoomData>();
        roomsToVisit.Enqueue(startData);
        previousRoom[startData] = null;

        while (roomsToVisit.Count > 0)
        {
            RoomData room = roomsToVisit.Dequeue();
            if (room == currentRoom) break;
            if (room.adjacentRooms == null) continue;

            for (int i = 0; i < room.adjacentRooms.Count; i++)
            {
                RoomData adjacent = room.adjacentRooms[i];
                if (adjacent == null || previousRoom.ContainsKey(adjacent)) continue;
                previousRoom[adjacent] = room;
                roomsToVisit.Enqueue(adjacent);
            }
        }

        if (!previousRoom.ContainsKey(currentRoom)) return false;

        RoomData step = currentRoom;
        while (previousRoom[step] != null && previousRoom[step] != startData)
            step = previousRoom[step];

        if (previousRoom[step] != startData) return false;
        nextRoom = step;
        return true;
    }

    public static ProceduralLevelGenerator Instance;
    
    [Header("Progresión del Juego")]
    public static int currentLevel = 0; // Se mantiene entre recargas de escena

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>
    /// Calcula un hash entero determinista de 32 bits a partir de cualquier texto usando FNV-1a.
    /// Es completamente estable e idéntico en todas las plataformas y sesiones (evita la aleatoriedad de string.GetHashCode()).
    /// </summary>
    public static int ObtenerHashDeterminista(string texto)
    {
        if (string.IsNullOrEmpty(texto)) return 0;
        if (int.TryParse(texto, out int num)) return num;

        unchecked
        {
            uint hash = 2166136261;
            for (int i = 0; i < texto.Length; i++)
            {
                hash ^= texto[i];
                hash *= 16777619;
            }
            return (int)(hash & 0x7FFFFFFF);
        }
    }

    /// <summary>
    /// Inicializa la semilla determinista del generador pseudoaleatorio y deriva offsets únicos para Perlin Noise.
    /// </summary>
    public void InicializarSemilla()
    {
        if (useRandomSeed || string.IsNullOrEmpty(levelSeed))
        {
            seedActual = (int)(System.DateTime.Now.Ticks & 0x7FFFFFFF);
            levelSeed = seedActual.ToString();
        }
        else
        {
            seedActual = ObtenerHashDeterminista(levelSeed);
        }

        // Semilla efectiva combinada con el nivel de progresión (reproducibilidad por nivel)
        int seedEfectiva = seedActual + (currentLevel * 10007);

        // Inicializar el PRNG de Unity
        UnityEngine.Random.InitState(seedEfectiva);

        // Derivar offsets de ruido de Perlin de forma determinista para la semilla
        System.Random prng = new System.Random(seedEfectiva);
        perlinLayers.spaceOffset = (float)(prng.NextDouble() * 10000.0);
        perlinLayers.illuminationOffset = (float)(prng.NextDouble() * 10000.0);
        perlinLayers.clutterOffset = (float)(prng.NextDouble() * 10000.0);

        Debug.Log($"<b>[Semilla de Generación]</b> Nivel {currentLevel} inicializado con semilla '{levelSeed}' (Hash={seedActual}, SeedEfectiva={seedEfectiva}). Reproducibilidad 100% garantizada.");
    }

    [ContextMenu("Regenerar con Semilla Actual")]
    public void RegenerarConSemillaActual()
    {
        useRandomSeed = false;
        GenerateLevel();
    }

    [ContextMenu("Regenerar con Nueva Semilla Aleatoria")]
    public void RegenerarConNuevaSemilla()
    {
        useRandomSeed = true;
        levelSeed = "";
        GenerateLevel();
    }

    public void SetSeed(string newSeed)
    {
        levelSeed = newSeed;
        useRandomSeed = false;
        GenerateLevel();
    }

    void Start()
    {
        GameplayFeatureInstaller.Install();
        ConfigurarDificultadNivel();
        ConfigurarEntornoOscuro();
        GenerateLevel();
    }

    void ConfigurarDificultadNivel()
    {
        Debug.Log("Iniciando Nivel " + currentLevel);
        
        if (currentLevel == 0)
        {
            // Nivel 0 (Tutorial/Introducción)
            mapWidth = progressionSettings.level0MapWidth;
            mapDepth = progressionSettings.level0MapDepth;
            numberOfKeynotes = progressionSettings.level0Keynotes;
            totalEnemiesInLevel = progressionSettings.level0Enemies;
        }
        else
        {
            // Nivel 1 en adelante (Niveles reales)
            int levelScale = (currentLevel - 1);
            
            mapWidth = progressionSettings.baseMapWidth + (levelScale * progressionSettings.mapSizeIncreasePerLevel);
            mapDepth = progressionSettings.baseMapDepth + (levelScale * progressionSettings.mapSizeIncreasePerLevel);
            
            // Aumentar las keynotes y enemigos según el nivel
            numberOfKeynotes = progressionSettings.baseKeynotes + (levelScale * progressionSettings.keynotesIncreasePerLevel); 
            totalEnemiesInLevel = progressionSettings.baseEnemies + (levelScale * progressionSettings.enemiesIncreasePerLevel);
        }

        // Registrar entidades del nivel en el pool global (Maniquí y Ciempiés como entidades vivas del juego)
        RegistrarPrefabEnEntidades(maniquiLuminosoPrefab, "ManiquiLuminoso");
        if (spawnCienpiesPeludo)
        {
            RegistrarPrefabEnEntidades(cienpiesPeludoPrefab, "CienpiesPeludoGigante");
        }
        if (spawnCienpiesPequenos)
        {
            RegistrarPrefabEnEntidades(cienpiesPequenoPrefab, "CienpiesPequeno");
        }
    }

    void RegistrarPrefabEnEntidades(GameObject prefabAsignado, string recursoNombre)
    {
        GameObject prefab = prefabAsignado ?? Resources.Load<GameObject>(recursoNombre);
        if (prefab == null) return;

        bool found = false;
        if (enemyPrefabs != null)
        {
            foreach (var p in enemyPrefabs)
            {
                if (p != null && (p == prefab || p.name == prefab.name || p.name == recursoNombre))
                {
                    found = true;
                    break;
                }
            }
        }
        if (!found)
        {
            List<GameObject> list = enemyPrefabs != null ? new List<GameObject>(enemyPrefabs) : new List<GameObject>();
            list.Add(prefab);
            enemyPrefabs = list.ToArray();
        }
    }

    void ConfigurarEntornoOscuro()
    {
        // 1. Oscuridad ambiental real para que los cuartos sin foco sean genuinamente oscuros
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        Color ambientMurk = new Color(0.014f, 0.013f, 0.012f);
        RenderSettings.ambientLight = ambientMurk;
        RenderSettings.ambientIntensity = 0.25f;
        RenderSettings.reflectionIntensity = 0f;
        RenderSettings.skybox = null; // Quitar el material del cielo

        // 2. Apagar cualquier Luz Direccional (El Sol de Unity)
        Light[] todasLasLuces = FindObjectsOfType<Light>();
        foreach (Light luz in todasLasLuces)
        {
            if (luz.type == LightType.Directional)
            {
                luz.enabled = false;
                Debug.Log("Luz Direccional apagada automáticamente para asegurar la oscuridad.");
            }
        }

        // 3. Forzar que TODAS las cámaras rendericen el fondo de la niebla Backrooms
        Color bgFog = new Color(0.14f, 0.13f, 0.09f);
        Camera[] cameras = FindObjectsOfType<Camera>();
        foreach (Camera cam in cameras)
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bgFog;
            if (cam.farClipPlane < 180f) cam.farClipPlane = 180f;
        }
        
        // 4. Instalar y configurar el sistema de Renderizado Dinámico y Niebla Backrooms
        DynamicLevelRenderer dynRenderer = GetComponent<DynamicLevelRenderer>();
        if (dynRenderer == null) dynRenderer = gameObject.AddComponent<DynamicLevelRenderer>();
        dynRenderer.backroomsFogColor = bgFog;
        dynRenderer.ApplyAtmosphericFog();
    }

    public void GenerateLevel()
    {
        InicializarSemilla();
        if (EntityManager.Instance != null) EntityManager.Instance.ClearAllEntities();
        // Limpiamos el nivel anterior si volvemos a generar
        if (levelParent != null) { levelParent.SetActive(false); Destroy(levelParent); }
        navigationSurface = null;
        levelParent = new GameObject("Environment_Backrooms");

        // Asegurar lienzo suficiente en modo 3D
        if (usarGeneracion3DIsotropica)
        {
            int sz = Mathf.Clamp(isoGridSize, 26, 44);
            mapWidth = sz;
            mapDepth = sz;
            cellSize = Mathf.Max(cellSize, 2.5f);
        }
        else if (usarGeneracion3DVolumetrica)
        {
            mapWidth = Mathf.Max(mapWidth, 44);
            mapDepth = Mathf.Max(mapDepth, 44);
        }

        grid = new CellType[mapWidth, mapDepth];
        for (int x = 0; x < mapWidth; x++)
            for (int z = 0; z < mapDepth; z++)
                grid[x, z] = CellType.Empty;

        leafNodes = new List<BSPNode>();
        conexionesVerticales.Clear();
        rampitasDeUnion.Clear();

        if (usarGeneracion3DIsotropica)
        {
            GenerarLaberinto3DIsotropico();
        }
        else if (usarGeneracion3DVolumetrica)
        {
            GenerarLaberinto3DVolumetrico();
        }
        else if (usarRectangulosConsecutivos)
        {
            // NUEVO PROCEDIMIENTO 3D:
            // 1. Start Room se posiciona al inicio (en la capa base, Layer 1 plano) sin cuarto de salida final
            EscogerStartRoomAleatorio();

            // 2. Generación procedural en la misma capa formando rectángulos consecutivos (FinalRooms y Halls)
            GenerarNivelMismaCapaRectangulosConsecutivos();
        }
        else
        {
            // Procedimiento BSP anterior (fallback)
            if (escogerStartRoomPrimero)
            {
                EscogerStartRoomAleatorio();
            }
            else
            {
                startRoom = null;
            }

            // 1. Ejecutamos la Partición Espacial (BSP)
            BSPNode root = new BSPNode { space = new RectInt(0, 0, mapWidth, mapDepth) };
            SplitNode(root);

            // 2. Definimos qué celdas son Suelo y cuáles Pared
            CreateRooms(root);

            // Si pre-seleccionamos el startRoom, asegurar que esté integrado en leafNodes y grilla
            if (escogerStartRoomPrimero && startRoom != null)
            {
                if (!leafNodes.Contains(startRoom))
                {
                    leafNodes.Insert(0, startRoom);
                }
                for (int x = startRoom.room.x; x < startRoom.room.x + startRoom.room.width; x++)
                {
                    for (int z = startRoom.room.y; z < startRoom.room.y + startRoom.room.height; z++)
                    {
                        if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                            grid[x, z] = CellType.Floor;
                    }
                }
            }
            
            // 3. Conectamos las habitaciones excavando Puertas en las paredes
            CreateCorridors(root);
        }
        
        // 3.5 Forzar Paredes de Contención en el Borde Absoluto del Mapa
        for (int x = 0; x < mapWidth; x++)
        {
            grid[x, 0] = CellType.Wall;
            grid[x, mapDepth - 1] = CellType.Wall;
        }
        for (int z = 0; z < mapDepth; z++)
        {
            grid[0, z] = CellType.Wall;
            grid[mapWidth - 1, z] = CellType.Wall;
        }
        
        // 4. Asignamos Arquetipos (y calculamos el Ruido de Perlin por cuarto)
        AssignArchetypes();

        // 4.5. FUSIONAR CUARTOS BATOFÓBICOS
        // Si dos cuartos adyacentes son colosales (Batofóbicos), eliminamos la pared que los separa
        FuseBatophobicRooms();
        
        // --- NUEVA LÓGICA: Seleccionar cuartos especiales y forzar su geometría cerrada ---
        SelectSpecialRooms();

        // --- ARQUITECTURA 3D: Planificar Desfiladeros, Puentes, Plataformas y Rampas ---
        if (plan3D == null) plan3D = new List<InfoHabitacion3D>();
        else plan3D.Clear();

        if (generarArquitectura3D && !usarGeneracion3DVolumetrica && !usarGeneracion3DIsotropica)
        {
            plan3D = Procedural3DArchitecture.PlanificarHabitaciones3D(
                this, leafNodes, grid, startRoom, endRoom,
                probabilidadHabitacion3D, minimoHabitaciones3D);
        }
        
        // --- NUEVA LÓGICA: Preparar contenedores de Chunking Separados ---
        for (int i = 0; i < leafNodes.Count; i++)
        {
            GameObject container = new GameObject("Chunk_" + i);
            container.transform.SetParent(levelParent.transform);
            
            // Contenedor Estático para Geometría
            GameObject staticCont = new GameObject("StaticGeometry");
            staticCont.transform.SetParent(container.transform);
            staticCont.isStatic = true;

            // Contenedor Dinámico para Props, Luces y Objetos
            GameObject dynamicCont = new GameObject("DynamicObjects");
            dynamicCont.transform.SetParent(container.transform);

            leafNodes[i].geometryContainer = container;
            leafNodes[i].staticContainer = staticCont;
            leafNodes[i].dynamicContainer = dynamicCont;

            // Propagar contenedores a las sub-habitaciones (subRooms) para evitar NullReferenceException en BuildPhysicalLevel
            if (leafNodes[i].subRooms != null)
            {
                for (int s = 0; s < leafNodes[i].subRooms.Count; s++)
                {
                    BSPNode sub = leafNodes[i].subRooms[s];
                    if (sub == null) continue;
                    sub.geometryContainer = container;
                    sub.staticContainer = staticCont;
                    sub.dynamicContainer = dynamicCont;
                }
            }
        }

        // 4. Instanciamos los objetos 3D y los metemos en sus Chunks
        BuildPhysicalLevel();
        
        // 4.5. Construir Arquitectura 3D legacy solo si no estamos en modo 3D Volumétrico ni Isotrópico
        if (!usarGeneracion3DVolumetrica && !usarGeneracion3DIsotropica && plan3D != null && plan3D.Count > 0)
        {
            Procedural3DArchitecture.ConstruirGeometria3D(this, plan3D, grid, levelParent.transform);
        }
        
        // 4.6. Construir rampas físicas solo en el modo legacy (en 3D las salas son agnósticas a la orientación)
        if (!usarGeneracion3DVolumetrica && !usarGeneracion3DIsotropica)
        {
            ConstruirConexionesVerticalesFisicas();
        }
        
        // 5. Spawn de Trampas, Llaves y zonas especiales (Start/End)
        SpawnElements();
        BuildGridPorLayer();

        // 6. Optimización de mallas y construcción de NavMesh
        // SRP Batcher maneja el batching automáticamente permitiendo culling limpio de MeshRenderers
        BuildNavMesh();
        RepositionPlayerToStartRoom();

        // 6.5. Notificar al Gestor de Renderizado Dinámico con el jugador ya ubicado en Start Room
        if (DynamicLevelRenderer.Instance != null)
        {
            DynamicLevelRenderer.Instance.OnLevelGenerated(leafNodes, allRoomData);
        }
        
        // 7. --- SPAWN GLOBAL DE ENTIDADES AL FINALIZAR EL NIVEL ---
        if (spawnLegacyEntities)
        {
            SpawnGlobalEntities();
            SpawnManiquiLuminoso();
        }
        SpawnCalmingPills();
        SpawnSpecialEntities3D();
        // Nota: Los ciempiés ahora forman parte del pool global de entidades vivas del nivel (enemyPrefabs / EntityManager)
    }

    void SpawnGlobalEnemies()
    {
        SpawnGlobalEntities();
    }

    public bool IsWithinSafeRoomRadius(Vector3 pos, float radius = 30f)
    {
        if (leafNodes == null) return false;
        float rSq = radius * radius;
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n.archetype != RoomArchetype.SafeRoom) continue;
            Vector3 c = new Vector3(n.room.center.x * cellSize, n.floorElevation, n.room.center.y * cellSize);
            if ((c - pos).sqrMagnitude <= rSq) return true;
        }
        return false;
    }

    void SpawnGlobalEntities()
    {
        if (enemyPrefabs == null || enemyPrefabs.Length == 0 || leafNodes.Count < 2) return;

        int spawned = 0;
        int attempts = 0; // Para evitar bucles infinitos

        while (spawned < totalEnemiesInLevel && attempts < 200)
        {
            attempts++;
            BSPNode node = leafNodes[Random.Range(0, leafNodes.Count)];
            
            // Evitamos spawnear en cuartos seguros o dentro de un radio de 50m de cualquier habitación segura
            if (node.archetype == RoomArchetype.SafeRoom) continue;

            RectInt s = node.room;
            // Calcular una posición al azar dentro del interior de la habitación
            Vector3 pos = new Vector3(
                (s.x + Random.Range(1, Mathf.Max(2, s.width - 1))) * cellSize,
                node.floorElevation + 0.5f,
                (s.y + Random.Range(1, Mathf.Max(2, s.height - 1))) * cellSize
            );
            if (IsWithinSafeRoomRadius(pos, 30f)) continue;

            if (UnityEngine.AI.NavMesh.SamplePosition(pos, out UnityEngine.AI.NavMeshHit hit, 4f, UnityEngine.AI.NavMesh.AllAreas))
            {
                pos = hit.position;
            }

            GameObject prefab = enemyPrefabs[Random.Range(0, enemyPrefabs.Length)];
            
            GameObject spawnedEntity;
            if (EntityManager.Instance != null)
            {
                spawnedEntity = EntityManager.Instance.SpawnEntity(prefab, pos, Quaternion.identity, levelParent.transform);
            }
            else
            {
                spawnedEntity = Instantiate(prefab, pos, Quaternion.identity, levelParent.transform);
            }
            if (spawnedEntity != null) spawned++;
        }
    }

    void BuildNavMesh()
    {
        if (levelParent == null) return;
        if (navigationSurface == null) navigationSurface = levelParent.AddComponent<NavMeshSurface>();
        navigationSurface.collectObjects = CollectObjects.Children;
        navigationSurface.useGeometry = UnityEngine.AI.NavMeshCollectGeometry.PhysicsColliders;
        navigationSurface.layerMask = ~((1 << 8) | (1 << 9) | (1 << 10));
        // Los FBX de muebles pueden tener Read/Write desactivado. PhysX dispone de
        // sus colisiones cocinadas, pero el constructor de NavMesh necesita vértices
        // legibles. Un collider simple conserva un obstáculo válido también en build.
        foreach (MeshCollider meshCollider in levelParent.GetComponentsInChildren<MeshCollider>(true))
        {
            if (!meshCollider.enabled || meshCollider.sharedMesh == null || meshCollider.sharedMesh.isReadable) continue;
            BoxCollider proxy = meshCollider.GetComponent<BoxCollider>();
            if (proxy == null)
            {
                proxy = meshCollider.gameObject.AddComponent<BoxCollider>();
                proxy.center = meshCollider.sharedMesh.bounds.center;
                proxy.size = meshCollider.sharedMesh.bounds.size;
                proxy.isTrigger = meshCollider.isTrigger;
            }
            meshCollider.enabled = false;
        }
        Physics.SyncTransforms();
        navigationSurface.BuildNavMesh();
    }

    public void RequestNavigationRebuild()
    {
        if (!rebuildPending && isActiveAndEnabled) StartCoroutine(RebuildNavigationAfterChanges());
    }

    System.Collections.IEnumerator RebuildNavigationAfterChanges()
    {
        rebuildPending = true;
        yield return null;
        BuildNavMesh();

        // Notificar al Gestor de Renderizado Dinámico sin teletransportar al jugador
        if (DynamicLevelRenderer.Instance != null)
        {
            DynamicLevelRenderer.Instance.RefreshVisibility();
        }
        rebuildPending = false;
        foreach (EnemyAIController enemy in FindObjectsByType<EnemyAIController>(FindObjectsSortMode.None))
            enemy.InvalidateNavigation();
    }

    void SpawnCalmingPills()
    {
        RoomData[] rooms = levelParent.GetComponentsInChildren<RoomData>();
        for (int i = 0; i < rooms.Length; i++)
        {
            if (rooms[i].archetype == RoomArchetype.SafeRoom)
            {
                // En habitación segura puede generarse o no una pastilla (50%)
                if (Random.value > 0.5f) continue;
            }
            else if (i % 8 != 0)
            {
                continue;
            }
            Vector3 desired = rooms[i].FloorCenter + Vector3.right * 1.5f;
            if (EntityManager.TryFindNavigablePoint(desired, rooms[i], out Vector3 position))
            {
                PillPowerMode pillMode = (PillPowerMode)(i % 3);
                PillType pillType = (rooms[i].illuminationLevel < 0.35f && Random.value < 0.50f)
                    ? PillType.Luz
                    : (PillType)(i % 4);
                CalmingPill.Create(position, levelParent.transform, pillMode, pillType);
            }
        }
    }

    void SpawnManiquiLuminoso()
    {
        if (!spawnManiquiLuminoso || leafNodes == null || leafNodes.Count < 2) return;

        // Buscar una habitación que no sea el spawn inicial ni safe room ni dentro de 50m de una habitación segura
        List<BSPNode> validNodes = new List<BSPNode>();
        foreach (var n in leafNodes)
        {
            if (n == startRoom || n == endRoom || n.archetype == RoomArchetype.SafeRoom) continue;
            Vector3 c = new Vector3((n.room.x + n.room.width * 0.5f) * cellSize, n.floorElevation + 0.5f, (n.room.y + n.room.height * 0.5f) * cellSize);
            if (IsWithinSafeRoomRadius(c, 20f)) continue;
            validNodes.Add(n);
        }
        if (validNodes.Count == 0) return;

        BSPNode targetNode = validNodes[Random.Range(0, validNodes.Count)];
        RectInt s = targetNode.room;
        Vector3 pos = new Vector3((s.x + s.width * 0.5f) * cellSize, targetNode.floorElevation + 0.5f, (s.y + s.height * 0.5f) * cellSize);
        if (UnityEngine.AI.NavMesh.SamplePosition(pos, out UnityEngine.AI.NavMeshHit hit, 5f, UnityEngine.AI.NavMesh.AllAreas))
        {
            pos = hit.position;
        }

        GameObject prefab = maniquiLuminosoPrefab ?? Resources.Load<GameObject>("ManiquiLuminoso");
        if (prefab != null)
        {
            if (EntityManager.Instance != null)
                EntityManager.Instance.SpawnEntity(prefab, pos, Quaternion.identity, levelParent.transform);
            else
                Instantiate(prefab, pos, Quaternion.identity, levelParent.transform);
        }
    }

    public GameObject ResolveProtectorGhostPrefab()
    {
        if (fantasmitaProtectorPrefab != null) return fantasmitaProtectorPrefab;
#if UNITY_EDITOR
        fantasmitaProtectorPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/scary-halloween-ghost/source/Ghost2.fbx");
        if (fantasmitaProtectorPrefab != null) return fantasmitaProtectorPrefab;
#endif
        return Resources.Load<GameObject>("Ghost2");
    }

    public GameObject ResolveCorruptedGhostPrefab()
    {
        if (fantasmaCorrompidoPrefab != null) return fantasmaCorrompidoPrefab;
#if UNITY_EDITOR
        fantasmaCorrompidoPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/boo-but-scary/source/Sketchfab_Boo.fbx");
        if (fantasmaCorrompidoPrefab != null) return fantasmaCorrompidoPrefab;
#endif
        return Resources.Load<GameObject>("Sketchfab_Boo");
    }

    public GameObject ResolveManiquiPrefab()
    {
        if (maniquiGoalkeeperPrefab != null) return maniquiGoalkeeperPrefab;
#if UNITY_EDITOR
        maniquiGoalkeeperPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Goalkeeper Idle.fbx");
        if (maniquiGoalkeeperPrefab != null) return maniquiGoalkeeperPrefab;
#endif
        return Resources.Load<GameObject>("Goalkeeper Idle");
    }

    public GameObject ResolveMonstruoPrefab()
    {
        if (monstruoScaryPrefab != null) return monstruoScaryPrefab;
#if UNITY_EDITOR
        monstruoScaryPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/scary-monster/source/Horror_Tale_3_Tom.fbx");
        if (monstruoScaryPrefab != null) return monstruoScaryPrefab;
#endif
        return Resources.Load<GameObject>("Horror_Tale_3_Tom");
    }

    public GameObject ResolveDemonioPrefab()
    {
        if (demonioCaminarPrefab != null) return demonioCaminarPrefab;
#if UNITY_EDITOR
        demonioCaminarPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/mounstro_caminar.fbx");
        if (demonioCaminarPrefab != null) return demonioCaminarPrefab;
#endif
        return Resources.Load<GameObject>("mounstro_caminar");
    }

    public GameObject ResolveGatitoTetricoPrefab()
    {
        if (gatitoTetricoPrefab != null) return gatitoTetricoPrefab;
#if UNITY_EDITOR
        gatitoTetricoPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gato tetrico/Zombie Walk.prefab");
        if (gatitoTetricoPrefab != null) return gatitoTetricoPrefab;
        gatitoTetricoPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gato tetrico/Zombie Walk.fbx");
        if (gatitoTetricoPrefab != null) return gatitoTetricoPrefab;
#endif
        return Resources.Load<GameObject>("Zombie Walk");
    }

    void SpawnSpecialEntities3D()
    {
        if (leafNodes == null || leafNodes.Count < 2) return;
        Physics.SyncTransforms();

        GameObject protectorPrefab = ResolveProtectorGhostPrefab();
        GameObject corruptedPrefab = ResolveCorruptedGhostPrefab();

        List<BSPNode> highClutterRooms = new List<BSPNode>();
        List<BSPNode> darkRooms = new List<BSPNode>();

        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom || n.archetype == RoomArchetype.SafeRoom) continue;

            bool isDark = (n.archetype == RoomArchetype.Dark || n.noiseIllumination >= lightDensity);
            if (isDark)
            {
                darkRooms.Add(n);
            }
            else if (n.archetype == RoomArchetype.Cluttered || n.noiseClutter > 0.55f)
            {
                highClutterRooms.Add(n);
            }
        }

        // 1. Fantasmitas Protectores (2-3) en habitaciones con alta densidad de objetos (fuera de 50m de salas seguras)
        int protectorCount = Mathf.Min(Mathf.Max(1, highClutterRooms.Count), 3);
        int protectorSpawned = 0;
        for (int i = 0; i < highClutterRooms.Count && protectorSpawned < protectorCount; i++)
        {
            BSPNode n = highClutterRooms[i];
            Vector3 pos = new Vector3(n.room.center.x * cellSize, n.floorElevation + 1.8f, n.room.center.y * cellSize);
            if (IsWithinSafeRoomRadius(pos, 30f)) continue;
            FantasmitaProtector.Create(pos, protectorPrefab, levelParent.transform);
            protectorSpawned++;
        }

        // 1b. Fantasmitas Protectores guardianes y guías de las Hadas en Habitaciones Seguras (hasta 2)
        int safeGuardians = 0;
        for (int i = 0; i < leafNodes.Count && safeGuardians < 2; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n.archetype != RoomArchetype.SafeRoom) continue;
            Vector3 safePos = new Vector3(
                (n.room.x + (n.room.width - 1) * 0.5f) * cellSize,
                n.floorElevation + Mathf.Min(2.2f, n.roomHeight * 0.6f),
                (n.room.y + (n.room.height - 1) * 0.5f) * cellSize);
            FantasmitaProtector.Create(safePos, protectorPrefab, levelParent.transform);
            safeGuardians++;
        }

        // 2. Fantasmas Corrompidos (boo-but-scary) en las salas con MENOR densidad lumínica (fuera de 20m de salas seguras)
        List<BSPNode> lowestLightRooms = new List<BSPNode>();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom || n.archetype == RoomArchetype.SafeRoom) continue;
            Vector3 cPos = new Vector3(n.room.center.x * cellSize, n.floorElevation + n.roomHeight * 0.5f, n.room.center.y * cellSize);
            if (IsWithinSafeRoomRadius(cPos, 30f)) continue;
            lowestLightRooms.Add(n);
        }

        // Ordenar por menor densidad lumínica real (primero salas sin luz, luego menor illuminationLevel, priorizando estrechas)
        lowestLightRooms.Sort((a, b) =>
        {
            float lumA = (a.archetype == RoomArchetype.Dark || a.noiseIllumination >= lightDensity)
                ? 0f : perlinLayers.illuminationCurve.Evaluate(a.noiseIllumination);
            float lumB = (b.archetype == RoomArchetype.Dark || b.noiseIllumination >= lightDensity)
                ? 0f : perlinLayers.illuminationCurve.Evaluate(b.noiseIllumination);
            int cmp = lumA.CompareTo(lumB);
            if (cmp != 0) return cmp;
            return (a.room.width * a.room.height).CompareTo(b.room.width * b.room.height);
        });

        int corruptedCount = Mathf.Min(lowestLightRooms.Count, currentLevel > 0 ? 3 : 2);
        for (int i = 0; i < corruptedCount; i++)
        {
            BSPNode n = lowestLightRooms[i];
            Vector3 pos = new Vector3(n.room.center.x * cellSize, n.floorElevation + n.roomHeight * 0.5f, n.room.center.y * cellSize);
            FantasmaCorrompido.Create(pos, corruptedPrefab, levelParent.transform);
        }

        // 3. Fotones de Oscuridad en las salas con menor densidad lumínica (fuera de 20m de salas seguras)
        int fotonCount = Mathf.Min(lowestLightRooms.Count, 3);
        for (int i = 0; i < fotonCount; i++)
        {
            BSPNode n = lowestLightRooms[i];
            Vector3 pos = new Vector3(n.room.center.x * cellSize, n.floorElevation + n.roomHeight * 0.5f, n.room.center.y * cellSize);
            FotonDeOscuridad.Create(pos, levelParent.transform);
        }

        // 4. Colonias de Ciempiés (agnósticos a la gravedad) en habitaciones estrechas o bastante grandes
        List<BSPNode> cienpiesRooms = new List<BSPNode>();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom || n.archetype == RoomArchetype.SafeRoom) continue;
            bool esEstrecha = n.roomCategory == RoomCategory.CorredorSimple || Mathf.Min(n.room.width, n.room.height) <= 4;
            bool esMuyGrande = n.sizeTier == RoomSizeTier.Grande || n.roomCategory == RoomCategory.Almacen
                || n.roomCategory == RoomCategory.Galeria || (n.room.width * n.room.height >= 64);
            if (!esEstrecha && !esMuyGrande) continue;

            Vector3 center = new Vector3(n.room.center.x * cellSize, n.floorElevation + n.roomHeight * 0.5f, n.room.center.y * cellSize);
            if (IsWithinSafeRoomRadius(center, 30f)) continue;
            cienpiesRooms.Add(n);
        }

        int maxColonies = Mathf.Min(cienpiesRooms.Count, 3);
        for (int i = 0; i < maxColonies; i++)
        {
            BSPNode n = cienpiesRooms[i];
            RectInt r = n.room;
            Vector3 center = new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, n.floorElevation + n.roomHeight * 0.5f, (r.y + (r.height - 1) * 0.5f) * cellSize);
            Bounds rb = new Bounds(center, new Vector3(r.width * cellSize, n.roomHeight, r.height * cellSize));
            CienpiesEnjambre.SpawnColonyInRoom(center, rb, levelParent.transform, 8, 14);
        }

        // 5. Maniquíes (Goalkeeper Idle.fbx): se generan por igual en las salas, adoptando LUZ u OSCURIDAD según luminosidad
        GameObject maniquiModel = ResolveManiquiPrefab();
        List<BSPNode> maniquiPool = new List<BSPNode>();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom || n.archetype == RoomArchetype.SafeRoom) continue;
            Vector3 center = new Vector3((n.room.x + (n.room.width - 1) * 0.5f) * cellSize, n.floorElevation + n.roomHeight * 0.5f, (n.room.y + (n.room.height - 1) * 0.5f) * cellSize);
            if (IsWithinSafeRoomRadius(center, 30f)) continue;
            maniquiPool.Add(n);
        }

        int maniquiTarget = Mathf.Min(maniquiPool.Count, 5);
        for (int i = 0; i < maniquiTarget; i++)
        {
            int pick = Random.Range(0, maniquiPool.Count);
            BSPNode n = maniquiPool[pick];
            maniquiPool.RemoveAt(pick);

            RectInt r = n.room;
            Vector3 grav = GravityEventManager.GetGravityVector(n.roomOrientation).normalized;
            Vector3 upNormal = -grav;
            float roomW = r.width * cellSize;
            float roomD = r.height * cellSize;
            float roomH = Mathf.Max(3.5f, n.roomHeight);
            float maxRay = Mathf.Max(roomW, Mathf.Max(roomD, roomH)) + 3f;
            float minX = (r.x + 0.7f) * cellSize;
            float maxX = Mathf.Max(minX, (r.x + r.width - 1.7f) * cellSize);
            float minZ = (r.y + 0.7f) * cellSize;
            float maxZ = Mathf.Max(minZ, (r.y + r.height - 1.7f) * cellSize);
            float minY = n.floorElevation + 0.7f;
            float maxY = Mathf.Max(minY, n.floorElevation + roomH - 0.7f);

            bool foundSolidFloor = false;
            Vector3 spawnPos = Vector3.zero;
            for (int attempt = 0; attempt < 16; attempt++)
            {
                Vector3 probe = attempt == 0
                    ? new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, n.floorElevation + roomH * 0.5f, (r.y + (r.height - 1) * 0.5f) * cellSize)
                    : new Vector3(Random.Range(minX, maxX), Random.Range(minY, maxY), Random.Range(minZ, maxZ));

                if (!Physics.Raycast(probe, grav, out RaycastHit floorHit, maxRay, 1 << 6, QueryTriggerInteraction.Ignore))
                    continue;
                if (Vector3.Dot(floorHit.normal, upNormal) < 0.85f)
                    continue;

                Vector3 cand = floorHit.point;
                // Verificar que el cuerpo completo del maniquí quepa libre de muros y muebles
                if (Physics.CheckCapsule(cand + upNormal * 0.45f, cand + upNormal * 1.65f, 0.38f, ~(1 << 8), QueryTriggerInteraction.Ignore))
                    continue;

                spawnPos = cand;
                foundSolidFloor = true;
                break;
            }

            if (!foundSolidFloor) continue;

            bool isLightRoom = n.archetype != RoomArchetype.Dark && n.noiseIllumination < lightDensity;
            ManiquiEntidad.Create(spawnPos, maniquiModel, isLightRoom, upNormal, levelParent.transform);
        }

        // 6. Gatitos Tétricos (4-6 en habitaciones con alta densidad de objetos, caminan por suelos, paredes y techos)
        GameObject gatitoModel = ResolveGatitoTetricoPrefab();
        List<BSPNode> catPool = new List<BSPNode>();
        List<BSPNode> fallbackCatPool = new List<BSPNode>();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom || n.archetype == RoomArchetype.SafeRoom) continue;
            bool highObjectDensity = n.archetype == RoomArchetype.Cluttered
                || n.noiseClutter >= 0.55f
                || n.roomCategory == RoomCategory.Almacen
                || n.roomCategory == RoomCategory.Galeria;
            if (highObjectDensity) catPool.Add(n);
            else fallbackCatPool.Add(n);
        }
        // Ordenar por mayor densidad de objetos (noiseClutter descendente)
        catPool.Sort((a, b) => b.noiseClutter.CompareTo(a.noiseClutter));
        if (catPool.Count < 4)
        {
            fallbackCatPool.Sort((a, b) => b.noiseClutter.CompareTo(a.noiseClutter));
            for (int f = 0; f < fallbackCatPool.Count && catPool.Count < 4; f++)
                catPool.Add(fallbackCatPool[f]);
        }

        int catTarget = Mathf.Min(catPool.Count, Random.Range(4, 7));
        for (int i = 0; i < catTarget; i++)
        {
            BSPNode n = catPool[i];

            RectInt r = n.room;
            Vector3 grav = GravityEventManager.GetGravityVector(n.roomOrientation).normalized;
            Vector3 upNormal = -grav;
            float roomW = r.width * cellSize;
            float roomD = r.height * cellSize;
            float roomH = Mathf.Max(3.5f, n.roomHeight);
            float maxRay = Mathf.Max(roomW, Mathf.Max(roomD, roomH)) + 3f;
            float minX = (r.x + 0.7f) * cellSize;
            float maxX = Mathf.Max(minX, (r.x + r.width - 1.7f) * cellSize);
            float minZ = (r.y + 0.7f) * cellSize;
            float maxZ = Mathf.Max(minZ, (r.y + r.height - 1.7f) * cellSize);
            float minY = n.floorElevation + 0.7f;
            float maxY = Mathf.Max(minY, n.floorElevation + roomH - 0.7f);

            bool foundFloor = false;
            Vector3 catPos = Vector3.zero;
            for (int attempt = 0; attempt < 14; attempt++)
            {
                Vector3 probe = attempt == 0
                    ? new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, n.floorElevation + roomH * 0.5f, (r.y + (r.height - 1) * 0.5f) * cellSize)
                    : new Vector3(Random.Range(minX, maxX), Random.Range(minY, maxY), Random.Range(minZ, maxZ));

                if (!Physics.Raycast(probe, grav, out RaycastHit floorHit, maxRay, 1 << 6, QueryTriggerInteraction.Ignore))
                    continue;
                if (Vector3.Dot(floorHit.normal, upNormal) < 0.85f)
                    continue;
                if (Physics.CheckSphere(floorHit.point + upNormal * 0.45f, 0.35f, ~(1 << 6 | 1 << 8), QueryTriggerInteraction.Ignore))
                    continue;

                catPos = floorHit.point;
                foundFloor = true;
                break;
            }
            if (!foundFloor) continue;
            GatitoTetrico.Create(catPos, gatitoModel, upNormal, levelParent.transform);
        }
        // Nota: MonstruoEntidad y DemonioEntidad NO se generan naturalmente (solo al morir un Maniquí o en eventos Rugido / Infestación)
    }

    void SpawnCienpiesPeludo()
    {
        if (!spawnCienpiesPeludo || leafNodes == null || leafNodes.Count < 2) return;

        // Buscar una habitación espaciosa o pasillo largo para el spawn
        BSPNode spawnNode = null;
        int maxArea = 0;
        foreach (var node in leafNodes)
        {
            if (node == startRoom || node.archetype == RoomArchetype.SafeRoom) continue;
            int area = node.room.width * node.room.height;
            if (area > maxArea)
            {
                maxArea = area;
                spawnNode = node;
            }
        }

        if (spawnNode == null) spawnNode = leafNodes[leafNodes.Count / 2];

        Vector3 spawnPos = new Vector3(
            (spawnNode.room.x + spawnNode.room.width * 0.5f) * cellSize,
            0.5f,
            (spawnNode.room.y + spawnNode.room.height * 0.5f) * cellSize
        );

        if (UnityEngine.AI.NavMesh.SamplePosition(spawnPos, out UnityEngine.AI.NavMeshHit hit, 5f, UnityEngine.AI.NavMesh.AllAreas))
        {
            spawnPos = hit.position;
        }

        GameObject obj = null;
        if (cienpiesPeludoPrefab != null)
        {
            obj = Instantiate(cienpiesPeludoPrefab, spawnPos, Quaternion.identity, levelParent.transform);
        }
        else
        {
            GameObject resPrefab = Resources.Load<GameObject>("CienpiesPeludoGigante");
            if (resPrefab != null)
            {
                obj = Instantiate(resPrefab, spawnPos, Quaternion.identity, levelParent.transform);
            }
            else
            {
                obj = new GameObject("Cienpies_Peludo_Gigante");
                obj.transform.position = spawnPos;
                obj.transform.SetParent(levelParent.transform);
                obj.AddComponent<UnityEngine.AI.NavMeshAgent>();
                obj.AddComponent<CienpiesPeludoGigante>();
            }
        }
        if (obj != null && EntityManager.Instance != null)
        {
            EntityManager.Instance.RegisterEntity(obj, false);
        }
    }

    void SpawnCienpiesPequenos()
    {
        if (!spawnCienpiesPequenos || leafNodes == null || leafNodes.Count < 2) return;

        GameObject resMiniPrefab = cienpiesPequenoPrefab ?? Resources.Load<GameObject>("CienpiesPequeno");

        int creados = 0;
        for (int i = 0; i < cantidadCienpiesPequenos && i < leafNodes.Count; i++)
        {
            BSPNode node = leafNodes[Random.Range(0, leafNodes.Count)];
            if (node == startRoom || node.archetype == RoomArchetype.SafeRoom) continue;

            Vector3 pos = new Vector3(
                (node.room.x + Random.Range(1, Mathf.Max(2, node.room.width - 1))) * cellSize,
                0.2f,
                (node.room.y + Random.Range(1, Mathf.Max(2, node.room.height - 1))) * cellSize
            );

            if (UnityEngine.AI.NavMesh.SamplePosition(pos, out UnityEngine.AI.NavMeshHit hit, 4f, UnityEngine.AI.NavMesh.AllAreas))
            {
                GameObject mini = null;
                if (resMiniPrefab != null)
                {
                    mini = Instantiate(resMiniPrefab, hit.position, Quaternion.Euler(0, Random.Range(0, 360), 0), levelParent.transform);
                }
                else
                {
                    mini = new GameObject($"Cienpies_Pequeno_{creados + 1}");
                    mini.transform.position = hit.position;
                    mini.transform.SetParent(levelParent.transform);
                    mini.AddComponent<UnityEngine.AI.NavMeshAgent>();
                    mini.AddComponent<CienpiesPequeno>();
                }
                if (mini != null && EntityManager.Instance != null)
                {
                    EntityManager.Instance.RegisterEntity(mini, false);
                }
                creados++;
            }
        }
    }

    void SplitNode(BSPNode node)
    {
        // --- NUEVA LÓGICA: Cuarto Batofóbico (Gigante) ---
        if (node.space.width < mapWidth && node.space.height < mapDepth)
        {
            float depthProgress = (float)node.space.y / mapDepth;
            ArchetypeSettings batoSettings = archetypeSettings.Find(s => s.archetype == RoomArchetype.Batophobic);
            if (batoSettings != null)
            {
                float prob = batoSettings.baseProbability * batoSettings.distributionCurve.Evaluate(depthProgress);
                if (Random.value < prob)
                {
                    node.archetype = RoomArchetype.Batophobic;
                    node.archetypeIntensity = batoSettings.similarityPeak;
                    leafNodes.Add(node);
                    return;
                }
            }
        }

        // Si el espacio es lo suficientemente grande, lo dividimos en dos
        if (node.space.width > minRoomSize * 2 || node.space.height > minRoomSize * 2)
        {
            bool splitHorizontal = Random.value > 0.5f;
            if (node.space.width < minRoomSize * 2) splitHorizontal = true;
            else if (node.space.height < minRoomSize * 2) splitHorizontal = false;

            // --- NUEVA LÓGICA: Forzar Pasadizos ---
            bool forceCorridor = Random.value < chanceCorridor;

            node.splitHorizontal = splitHorizontal;

            if (splitHorizontal)
            {
                int split = Random.Range(minRoomSize, node.space.height - minRoomSize);
                if (forceCorridor) split = Random.value > 0.5f ? minRoomSize : node.space.height - minRoomSize;
                
                node.splitPoint = split;
                node.left = new BSPNode { space = new RectInt(node.space.x, node.space.y, node.space.width, split) };
                node.right = new BSPNode { space = new RectInt(node.space.x, node.space.y + split, node.space.width, node.space.height - split) };
            }
            else
            {
                int split = Random.Range(minRoomSize, node.space.width - minRoomSize);
                if (forceCorridor) split = Random.value > 0.5f ? minRoomSize : node.space.width - minRoomSize;
                
                node.splitPoint = split;
                node.left = new BSPNode { space = new RectInt(node.space.x, node.space.y, split, node.space.height) };
                node.right = new BSPNode { space = new RectInt(node.space.x + split, node.space.y, node.space.width - split, node.space.height) };
            }

            SplitNode(node.left);
            SplitNode(node.right);
        }
        else
        {
            leafNodes.Add(node); // Es una habitación final
        }
    }

    void AssignArchetypes()
    {
        // Los offsets de Perlin se derivan determinísticamente de la semilla en InicializarSemilla()
        if (perlinLayers.spaceOffset == 0f && perlinLayers.illuminationOffset == 0f)
        {
            perlinLayers.spaceOffset = Random.Range(0f, 10000f);
            perlinLayers.illuminationOffset = Random.Range(0f, 10000f);
            perlinLayers.clutterOffset = Random.Range(0f, 10000f);
        }

        foreach (BSPNode node in leafNodes)
        {
            // Coordenadas absolutas del centro del cuarto (usado para muestrear el ruido contínuo)
            float centerX = (node.room.x + node.room.width / 2f) * cellSize;
            float centerZ = (node.room.y + node.room.height / 2f) * cellSize;

            // 1. Muestrear las 3 dimensiones (capas) de Ruido de Perlin [0.0 - 1.0]
            node.noiseSpace = Mathf.PerlinNoise(centerX * perlinLayers.spaceScale + perlinLayers.spaceOffset, centerZ * perlinLayers.spaceScale + perlinLayers.spaceOffset);
            node.noiseIllumination = Mathf.PerlinNoise(centerX * perlinLayers.illuminationScale + perlinLayers.illuminationOffset, centerZ * perlinLayers.illuminationScale + perlinLayers.illuminationOffset);
            node.noiseClutter = Mathf.PerlinNoise(centerX * perlinLayers.clutterScale + perlinLayers.clutterOffset, centerZ * perlinLayers.clutterScale + perlinLayers.clutterOffset);

            // 2. Altura de techo estandarizada estilo Backrooms (en modo 3D conserva sus dimensiones 3D)
            if (!usarGeneracion3DVolumetrica && !usarGeneracion3DIsotropica)
            {
                node.roomHeight = (node.noiseSpace > perlinLayers.batophobicThreshold) ? 5.8f : 3.8f;
            }

            // 2.2 Orientación aleatoria de la sala (en modo 3D isotrópico ya se definió al permutar dimensiones X/Y/Z)
            if (!usarGeneracion3DIsotropica)
            {
                if (node != startRoom && node.archetype != RoomArchetype.SafeRoom && probabilidadCuartoRotado > 0f && Random.value < probabilidadCuartoRotado)
                {
                    node.roomOrientation = GravityEventManager.GetRandomOrientation(RoomGravityOrientation.Normal);
                }
                else
                {
                    node.roomOrientation = RoomGravityOrientation.Normal;
                }
            }
            if (node.subRooms != null)
            {
                for (int s = 0; s < node.subRooms.Count; s++)
                {
                    if (node.subRooms[s] != null) node.subRooms[s].roomOrientation = node.roomOrientation;
                }
            }

            // 2.5 Configuración de Capa Vertical 3D (Layer 1 = Plano base)
            if (!usarRectangulosConsecutivos && !usarGeneracion3DVolumetrica && !usarGeneracion3DIsotropica)
            {
                if (maxLayers > 1)
                {
                    if (node == startRoom)
                    {
                        node.layerIndex = 0;
                    }
                    else
                    {
                        node.layerIndex = Mathf.FloorToInt(node.noiseSpace * maxLayers) % maxLayers;
                    }
                    float hCapa = Mathf.Min(layerHeight, maxLevelHeight / maxLayers);
                    node.floorElevation = node.layerIndex * hCapa;
                }
                else
                {
                    node.layerIndex = 0;
                    node.floorElevation = 0f;
                }
            }

            // 3. Asignar el Arquetipo Clásico dominante (por compatibilidad con triggers de ansiedad y el mapa)
            if (node.archetype == RoomArchetype.Normal)
            {
                if (node.noiseSpace > perlinLayers.batophobicThreshold)
                {
                    node.archetype = RoomArchetype.Batophobic;
                    node.archetypeIntensity = (node.noiseSpace - perlinLayers.batophobicThreshold) / (1f - perlinLayers.batophobicThreshold);
                }
                else if (node.noiseSpace < perlinLayers.claustrophobicThreshold)
                {
                    // Los corredores y pasillos largos jamás deben ser claustrofóbicos para evitar que pilares bloqueen la circulación
                    if (Mathf.Min(node.room.width, node.room.height) <= 3)
                    {
                        node.archetype = RoomArchetype.Normal;
                        node.archetypeIntensity = 0f;
                    }
                    else
                    {
                        node.archetype = RoomArchetype.Claustrophobic;
                        node.archetypeIntensity = (perlinLayers.claustrophobicThreshold - node.noiseSpace) / perlinLayers.claustrophobicThreshold;
                    }
                }
                else if (node.noiseClutter > perlinLayers.clutteredThreshold)
                {
                    node.archetype = RoomArchetype.Cluttered;
                    node.archetypeIntensity = (node.noiseClutter - perlinLayers.clutteredThreshold) / (1f - perlinLayers.clutteredThreshold);
                }
                else if (node.noiseClutter < perlinLayers.emptyThreshold)
                {
                    node.archetype = RoomArchetype.Empty;
                    node.archetypeIntensity = 1f;
                }
                else if (node.noiseIllumination < perlinLayers.darkThreshold)
                {
                    node.archetype = RoomArchetype.Dark;
                    node.archetypeIntensity = 1f;
                }
                else if (node.noiseIllumination > perlinLayers.superIlluminatedThreshold)
                {
                    node.archetype = RoomArchetype.SuperIlluminated;
                    node.archetypeIntensity = 1f;
                }
            }
        }
    }

    void FuseBatophobicRooms()
    {
        for (int x = 1; x < mapWidth - 1; x++)
        {
            for (int z = 1; z < mapDepth - 1; z++)
            {
                if (grid[x, z] == CellType.Wall)
                {
                    // Comprobar Horizontal (Izquierda a Derecha)
                    if (grid[x - 1, z] == CellType.Floor && grid[x + 1, z] == CellType.Floor)
                    {
                        BSPNode leftNode = GetNodeAt(x - 1, z);
                        BSPNode rightNode = GetNodeAt(x + 1, z);
                        if (leftNode != null && rightNode != null && leftNode.archetype == RoomArchetype.Batophobic && rightNode.archetype == RoomArchetype.Batophobic)
                        {
                            grid[x, z] = CellType.Floor;
                            continue; // Ya lo convertimos a suelo, pasamos al siguiente
                        }
                    }
                    // Comprobar Vertical (Arriba a Abajo)
                    if (grid[x, z - 1] == CellType.Floor && grid[x, z + 1] == CellType.Floor)
                    {
                        BSPNode downNode = GetNodeAt(x, z - 1);
                        BSPNode upNode = GetNodeAt(x, z + 1);
                        if (downNode != null && upNode != null && downNode.archetype == RoomArchetype.Batophobic && upNode.archetype == RoomArchetype.Batophobic)
                        {
                            grid[x, z] = CellType.Floor;
                        }
                    }
                }
            }
        }
    }

    private BSPNode GetNodeAt(int x, int z)
    {
        foreach (BSPNode node in leafNodes)
        {
            if (x >= node.room.x && x < node.room.x + node.room.width &&
                z >= node.room.y && z < node.room.y + node.room.height)
            {
                return node;
            }
            if (node.subRooms != null)
            {
                foreach (BSPNode sub in node.subRooms)
                {
                    if (x >= sub.room.x && x < sub.room.x + sub.room.width &&
                        z >= sub.room.y && z < sub.room.y + sub.room.height)
                    {
                        return sub;
                    }
                }
            }
        }
        return null;
    }

    void CreateRooms(BSPNode node)
    {
        if (node.left == null && node.right == null)
        {
            int roomWidth = Random.Range(minRoomSize, node.space.width - 1);
            int roomDepth = Random.Range(minRoomSize, node.space.height - 1);
            int roomX = node.space.x + Random.Range(1, node.space.width - roomWidth);
            int roomY = node.space.y + Random.Range(1, node.space.height - roomDepth);
            
            node.room = new RectInt(roomX, roomY, roomWidth, roomDepth);
            
            node.roomHeight = 3.8f;

            for (int x = node.space.x; x < node.space.x + node.space.width; x++)
            {
                for (int z = node.space.y; z < node.space.y + node.space.height; z++)
                {
                    if (x < 0 || x >= mapWidth || z < 0 || z >= mapDepth) continue;

                    if (x < node.room.x || x >= node.room.x + node.room.width ||
                        z < node.room.y || z >= node.room.y + node.room.height)
                    {
                        grid[x, z] = CellType.Wall;
                    }
                    else
                    {
                        grid[x, z] = CellType.Floor;
                    }
                }
            }
        }
        else
        {
            CreateRooms(node.left);
            CreateRooms(node.right);
        }
    }

    void CreateCorridors(BSPNode node)
    {
        if (node.left != null && node.right != null)
        {
            CreateCorridors(node.left);
            CreateCorridors(node.right);

            Vector2Int centerA = GetRoomCenter(node.left);
            Vector2Int centerB = GetRoomCenter(node.right);

            // Elegir aleatoriamente si vamos primero en X y luego en Z, o al revés
            if (Random.value > 0.5f)
            {
                CarveCorridor(centerA.x, centerB.x, centerA.y, true); // X primero
                CarveCorridor(centerA.y, centerB.y, centerB.x, false); // Z despues
            }
            else
            {
                CarveCorridor(centerA.y, centerB.y, centerA.x, false); // Z primero
                CarveCorridor(centerA.x, centerB.x, centerB.y, true); // X despues
            }
        }
    }

    Vector2Int GetRoomCenter(BSPNode node)
    {
        if (node.left == null && node.right == null)
        {
            return new Vector2Int(node.room.x + node.room.width / 2, node.room.y + node.room.height / 2);
        }
        else
        {
            // Tomamos el centro de una de sus hojas
            return Random.value > 0.5f ? GetRoomCenter(node.left) : GetRoomCenter(node.right);
        }
    }

    void CarveCorridor(int start, int end, int constant, bool isX)
    {
        int min = Mathf.Min(start, end);
        int max = Mathf.Max(start, end);
        
        // El grosor del pasillo (3 celdas = 12m para corredores amplios tipo Backrooms)
        int corridorWidth = 3;

        for (int i = min; i <= max; i++)
        {
            for (int w = 0; w < corridorWidth; w++)
            {
                int x = isX ? i : constant + w;
                int z = isX ? constant + w : i;

                // Evitar que los pasillos rompan las paredes exteriores del mapa
                x = Mathf.Clamp(x, 1, mapWidth - 2);
                z = Mathf.Clamp(z, 1, mapDepth - 2);

                if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                {
                    // Convertir muros en puertas/pasillos
                    if (grid[x, z] == CellType.Wall || grid[x, z] == CellType.Empty)
                    {
                        grid[x, z] = CellType.Door;
                    }
                }
            }
        }
    }

    public BSPNode GetNodeForCell(int x, int z)
    {
        Vector2Int pos = new Vector2Int(x, z);
        foreach (var node in leafNodes)
        {
            if (node.subRooms != null && node.subRooms.Count > 0)
            {
                foreach (var sub in node.subRooms)
                {
                    if (sub.space.Contains(pos) || sub.room.Contains(pos)) return sub;
                }
            }
            if (node.space.Contains(pos) || node.room.Contains(pos)) return node;
        }

        // Si la celda es un pasillo o conexión externa a los cuartos, asociar a la habitación más cercana
        BSPNode nearest = null;
        float minDst = float.MaxValue;
        foreach (var node in leafNodes)
        {
            Vector2 center = new Vector2(node.room.center.x, node.room.center.y);
            float dst = (center - new Vector2(x, z)).sqrMagnitude;
            if (dst < minDst)
            {
                minDst = dst;
                nearest = node;
            }
        }
        return nearest;
    }

    bool CeldaCercaDePuerta(int cx, int cz, int radio = 2)
    {
        for (int dx = -radio; dx <= radio; dx++)
        {
            for (int dz = -radio; dz <= radio; dz++)
            {
                int nx = cx + dx;
                int nz = cz + dz;
                if (nx >= 0 && nx < mapWidth && nz >= 0 && nz < mapDepth)
                {
                    if (grid[nx, nz] == CellType.Door) return true;
                }
            }
        }
        return false;
    }

    void BuildPhysicalLevel()
    {
        pillarCells.Clear();
        if (usarGeneracion3DIsotropica && voxelGrid != null)
        {
            BuildPhysicalLevel3DIsotropico();
            return;
        }
        if (usarGeneracion3DVolumetrica && gridPorLayer != null)
        {
            BuildPhysicalLevel3DVolumetrico();
            return;
        }
        // OPTIMIZACIÓN: Crear los materiales UNA SOLA VEZ o usar los asignados en el inspector
        Material sharedFloorMat = floorMaterial != null ? floorMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (floorMaterial == null) {
            sharedFloorMat.color = new Color(0.8f, 0.8f, 0.7f);
            sharedFloorMat.SetFloat("_Smoothness", 0f);
        }
        
        Material sharedCeilingMat = ceilingMaterial != null ? ceilingMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (ceilingMaterial == null) {
            sharedCeilingMat.color = new Color(0.2f, 0.2f, 0.2f);
            sharedCeilingMat.SetFloat("_Smoothness", 0f);
        }

        Material sharedWallMat = wallMaterial != null ? wallMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (wallMaterial == null) {
            sharedWallMat.color = new Color(0.9f, 0.8f, 0.6f);
            sharedWallMat.SetFloat("_Smoothness", 0f);
        }

        for (int x = 0; x < mapWidth; x++)
        {
            for (int z = 0; z < mapDepth; z++)
            {
                if (grid[x, z] == CellType.Empty) continue;

                // Encontrar a qué habitación (Chunk) pertenece esta celda
                BSPNode node = GetNodeForCell(x, z);
                Transform parentTransform = (node != null && node.staticContainer != null) ? node.staticContainer.transform : levelParent.transform;
                float currentHeight = node != null ? node.roomHeight : minWallHeight;
                float currentFloorY = node != null ? node.floorElevation : 0f;
                Vector3 pos = new Vector3(x * cellSize, currentFloorY, z * cellSize);

                bool isWall = (grid[x, z] == CellType.Wall);
                bool isFloorOrDoor = (grid[x, z] == CellType.Floor || grid[x, z] == CellType.Door);
                bool esCorredor = (node != null && (node.room.width <= 4 || node.room.height <= 4));

                // 1. Pilares en habitaciones claustrofóbicas: espaciado generoso, NUNCA en corredores ni cerca de puertas
                if (!esCorredor && !CeldaCercaDePuerta(x, z, 2) && grid[x, z] == CellType.Floor && node != null && node.archetype == RoomArchetype.Claustrophobic)
                {
                    int rx = x - node.room.x;
                    int rz = z - node.room.y;
                    if (rx >= 2 && rx <= node.room.width - 3 && rz >= 2 && rz <= node.room.height - 3)
                    {
                        if (rx % 4 == 0 && rz % 4 == 0 && Random.value < 0.35f)
                        {
                            isWall = true;
                            pillarCells.Add(new Vector2Int(x, z));
                        }
                    }
                }

                // 2. Salas enormes y vestíbulos monumentales con cuadrícula de columnas gruesas (Imágenes 1 y 2)
                // Se garantiza al menos 3 celdas (12m) de margen perimetral y NINGUNA columna a menos de 3 celdas de una puerta
                if (!esCorredor && !CeldaCercaDePuerta(x, z, 3) && grid[x, z] == CellType.Floor && node != null && node.room.width >= 9 && node.room.height >= 9 && node != startRoom && node != endRoom)
                {
                    int rx = x - node.room.x;
                    int rz = z - node.room.y;
                    if (rx >= 3 && rx <= node.room.width - 4 && rz >= 3 && rz <= node.room.height - 4)
                    {
                        if (rx % 4 == 0 && rz % 4 == 0)
                        {
                            isWall = true;
                            pillarCells.Add(new Vector2Int(x, z));
                        }
                    }
                }

                if (isFloorOrDoor)
                {
                    if (floorPrefab != null)
                    {
                        GameObject inst = Instantiate(floorPrefab, pos, Quaternion.identity, parentTransform);
                        inst.isStatic = true;
                        inst.layer = 6; // Asignar capa 'Room'
                    }
                    else
                    {
                        // Suelo continuo (omitiendo el hueco donde sube la rampa al cuarto superior)
                        RoomGravityOrientation cellOrient = node != null ? node.roomOrientation : RoomGravityOrientation.Normal;
                        Material bottomMat = cellOrient == RoomGravityOrientation.Normal ? sharedFloorMat
                            : (cellOrient == RoomGravityOrientation.DeCabeza ? sharedCeilingMat : sharedWallMat);
                        Material topMat = cellOrient == RoomGravityOrientation.Normal ? sharedCeilingMat
                            : (cellOrient == RoomGravityOrientation.DeCabeza ? sharedFloorMat : sharedWallMat);

                        bool esHuecoSueloVertical = EsCeldaDeConexionVertical(x, z, node, true);
                        if (!esHuecoSueloVertical)
                        {
                            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            floor.transform.position = pos + Vector3.down * 0.5f;
                            floor.transform.localScale = new Vector3(cellSize, 1f, cellSize);
                            floor.transform.SetParent(parentTransform);
                            floor.GetComponent<Renderer>().sharedMaterial = bottomMat;
                            floor.isStatic = true;
                            floor.layer = 6; // Asignar capa 'Room'
                        }

                        // Si el suelo está en una capa elevada (Y > 0), generar faldón de apoyo en bordes con desnivel
                        // para evitar huecos abiertos al vacío debajo de las habitaciones altas
                        if (currentFloorY > 0.1f)
                        {
                            int[][] faldonOffsets = { new int[]{0,1}, new int[]{0,-1}, new int[]{-1,0}, new int[]{1,0} };
                            for (int f = 0; f < 4; f++)
                            {
                                int fnx = x + faldonOffsets[f][0];
                                int fnz = z + faldonOffsets[f][1];
                                float vecinoFloorY = 0f;
                                bool requiereFaldon = false;

                                if (fnx >= 0 && fnx < mapWidth && fnz >= 0 && fnz < mapDepth)
                                {
                                    if (grid[fnx, fnz] == CellType.Empty)
                                    {
                                        requiereFaldon = true;
                                        vecinoFloorY = 0f;
                                    }
                                    else
                                    {
                                        BSPNode vecinoNode = GetNodeForCell(fnx, fnz);
                                        if (vecinoNode != null && vecinoNode.floorElevation < currentFloorY - 0.2f)
                                        {
                                            requiereFaldon = true;
                                            vecinoFloorY = vecinoNode.floorElevation;
                                        }
                                    }
                                }
                                else
                                {
                                    requiereFaldon = true;
                                    vecinoFloorY = 0f;
                                }

                                // NUNCA generar faldón si esta celda o la vecina es una puerta (pasaje/conexión)
                                // ni si hay una rampa de unión entre ellas
                                if (grid[x, z] == CellType.Door || (fnx >= 0 && fnx < mapWidth && fnz >= 0 && fnz < mapDepth && grid[fnx, fnz] == CellType.Door))
                                {
                                    requiereFaldon = false;
                                }
                                if (EsCeldaDeConexionVertical(x, z, node, true) || EsCeldaDeConexionVertical(x, z, node, false))
                                {
                                    requiereFaldon = false;
                                }

                                if (requiereFaldon && currentFloorY > vecinoFloorY)
                                {
                                    float hFaldon = currentFloorY - vecinoFloorY;
                                    Vector3 dirFaldon = new Vector3(faldonOffsets[f][0], 0, faldonOffsets[f][1]);
                                    Vector3 posFaldon = pos + dirFaldon * (cellSize * 0.5f) + Vector3.down * (hFaldon * 0.5f);
                                    Vector3 escalaFaldon = faldonOffsets[f][0] != 0
                                        ? new Vector3(0.4f, hFaldon, cellSize)
                                        : new Vector3(cellSize, hFaldon, 0.4f);

                                    GameObject faldon = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                    faldon.name = $"FloorSkirt_{x}_{z}_{f}";
                                    faldon.transform.position = posFaldon;
                                    faldon.transform.localScale = escalaFaldon;
                                    // Emparentar a levelParent para que sea estructura permanente entre capas
                                    faldon.transform.SetParent(levelParent.transform);
                                    faldon.GetComponent<Renderer>().sharedMaterial = sharedWallMat;
                                    faldon.isStatic = true;
                                    faldon.layer = 6;
                                }
                            }
                        }
                        
                        // Techo sólido (Cubo delgado con caras superior e inferior visibles; se omite en el hueco de subida de la rampa)
                        bool esHuecoEntradaVertical = EsCeldaDeConexionVertical(x, z, node, false);
                        if (!esHuecoEntradaVertical)
                        {
                            GameObject ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            ceiling.transform.position = pos + Vector3.up * (currentHeight + 0.1f);
                            ceiling.transform.localScale = new Vector3(cellSize, 0.2f, cellSize);
                            ceiling.transform.SetParent(parentTransform);
                            ceiling.GetComponent<Renderer>().sharedMaterial = topMat;
                            ceiling.isStatic = true;
                            ceiling.layer = 6; // Asignar capa 'Room'
                        }

                        // Faldón de Techo (CeilingSkirt): si una celda vecina transitable (Floor o Door) tiene un techo
                        // más alto que el actual, construir tabique vertical para cerrar el hueco hasta ese techo
                        // y evitar ver el vacío exterior negro/escalonado entre habitaciones.
                        float currentCeilingY = currentFloorY + currentHeight;
                        int[][] cSkirtOffsets = { new int[]{0,1}, new int[]{0,-1}, new int[]{-1,0}, new int[]{1,0} };
                        for (int cs = 0; cs < 4; cs++)
                        {
                            int csnx = x + cSkirtOffsets[cs][0];
                            int csnz = z + cSkirtOffsets[cs][1];
                            if (csnx >= 0 && csnx < mapWidth && csnz >= 0 && csnz < mapDepth)
                            {
                                if (grid[csnx, csnz] == CellType.Floor || grid[csnx, csnz] == CellType.Door)
                                {
                                    BSPNode vecinoNode = GetNodeForCell(csnx, csnz);
                                    if (vecinoNode != null)
                                    {
                                        float vecinoCeilingY = vecinoNode.floorElevation + vecinoNode.roomHeight;
                                        if (vecinoCeilingY > currentCeilingY + 0.15f)
                                        {
                                            float hSkirt = vecinoCeilingY - currentCeilingY;
                                            Vector3 dirSkirt = new Vector3(cSkirtOffsets[cs][0], 0, cSkirtOffsets[cs][1]);
                                            Vector3 posSkirt = pos + dirSkirt * (cellSize * 0.5f) + Vector3.up * (currentHeight + hSkirt * 0.5f);
                                            Vector3 escalaSkirt = cSkirtOffsets[cs][0] != 0
                                                ? new Vector3(0.4f, hSkirt, cellSize)
                                                : new Vector3(cellSize, hSkirt, 0.4f);

                                            GameObject cskirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                            cskirt.name = $"CeilingSkirt_{x}_{z}_{cs}";
                                            cskirt.transform.position = posSkirt;
                                            cskirt.transform.localScale = escalaSkirt;
                                            cskirt.transform.SetParent(levelParent.transform);
                                            cskirt.GetComponent<Renderer>().sharedMaterial = sharedWallMat;
                                            cskirt.isStatic = true;
                                            cskirt.layer = 6;
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // MARCO Y DINTEL SÓLIDO PARA PUERTAS:
                    // Construye viga/pared sólida sobre el vano de paso, cerrando cualquier espacio abierto hasta el techo
                    // Solo cuando la puerta realmente limita con paredes, y asegurando que la base del dintel
                    // quede al menos 2.8m por encima del suelo más alto para que NUNCA bloquee el paso del jugador.
                    if (grid[x, z] == CellType.Door)
                    {
                        bool bordeaPared = false;
                        float maxFloorEntorno = currentFloorY;
                        float dintelMaxY = currentFloorY + currentHeight;

                        int[][] doorOffsets = { new int[]{0,1}, new int[]{0,-1}, new int[]{-1,0}, new int[]{1,0} };
                        for (int d = 0; d < 4; d++)
                        {
                            int dnx = x + doorOffsets[d][0];
                            int dnz = z + doorOffsets[d][1];
                            if (dnx >= 0 && dnx < mapWidth && dnz >= 0 && dnz < mapDepth)
                            {
                                if (grid[dnx, dnz] == CellType.Wall) bordeaPared = true;
                                if (grid[dnx, dnz] == CellType.Floor || grid[dnx, dnz] == CellType.Door)
                                {
                                    BSPNode neighborNode = GetNodeForCell(dnx, dnz);
                                    if (neighborNode != null)
                                    {
                                        maxFloorEntorno = Mathf.Max(maxFloorEntorno, neighborNode.floorElevation);
                                        dintelMaxY = Mathf.Max(dintelMaxY, neighborNode.floorElevation + neighborNode.roomHeight);
                                    }
                                }
                            }
                        }

                        if (bordeaPared)
                        {
                            float doorClearance = 2.8f;
                            float dintelMinY = maxFloorEntorno + doorClearance;
                            float dintelTotalHeight = dintelMaxY - dintelMinY;
                            if (dintelTotalHeight > 0.15f)
                            {
                                GameObject lintelObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                lintelObj.name = $"DoorLintel_{x}_{z}";
                                lintelObj.transform.position = new Vector3(x * cellSize, dintelMinY + (dintelTotalHeight * 0.5f), z * cellSize);
                                lintelObj.transform.localScale = new Vector3(cellSize, dintelTotalHeight, cellSize);
                                lintelObj.transform.SetParent(levelParent.transform);
                                lintelObj.GetComponent<Renderer>().sharedMaterial = sharedWallMat;
                                lintelObj.isStatic = true;
                                lintelObj.layer = 6; // Capa 'Room'
                            }
                        }
                    }
                }
                else if (grid[x, z] == CellType.Chasm || grid[x, z] == CellType.Bridge)
                {
                    // Techo superior sobre zonas 3D (Desfiladeros y Puentes)
                    GameObject ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    ceiling.transform.position = pos + Vector3.up * (currentHeight + 0.1f);
                    ceiling.transform.localScale = new Vector3(cellSize, 0.2f, cellSize);
                    ceiling.transform.SetParent(parentTransform);
                    ceiling.GetComponent<Renderer>().sharedMaterial = sharedCeilingMat;
                    ceiling.isStatic = true;
                    ceiling.layer = 6;
                }
                
                if (isWall)
                {
                    if (wallPrefab != null)
                    {
                        GameObject inst = Instantiate(wallPrefab, pos + Vector3.up * (currentHeight/2f), Quaternion.identity, levelParent.transform);
                        inst.isStatic = true;
                        inst.layer = 6; // Asignar capa 'Room'
                    }
                    else
                    {
                        // Muro sólido continuo con PrimitiveType.Cube para garantizar caras completas (frente, laterales y parte superior)
                        // y cubrir cualquier desnivel vertical entre habitaciones de distintas capas sin huecos visuales.
                        float minY = currentFloorY;
                        float maxY = currentFloorY + currentHeight;

                        int[][] wallOffsets = { new int[]{0,1}, new int[]{0,-1}, new int[]{-1,0}, new int[]{1,0} };
                        for (int i = 0; i < 4; i++)
                        {
                            int nx = x + wallOffsets[i][0];
                            int nz = z + wallOffsets[i][1];
                            if (nx >= 0 && nx < mapWidth && nz >= 0 && nz < mapDepth)
                            {
                                if (grid[nx, nz] == CellType.Floor || grid[nx, nz] == CellType.Door || grid[nx, nz] == CellType.Bridge || grid[nx, nz] == CellType.Chasm)
                                {
                                    BSPNode neighborNode = GetNodeForCell(nx, nz);
                                    if (neighborNode != null)
                                    {
                                        minY = Mathf.Min(minY, neighborNode.floorElevation);
                                        maxY = Mathf.Max(maxY, neighborNode.floorElevation + neighborNode.roomHeight);
                                    }
                                }
                            }
                        }

                        float wallTotalHeight = Mathf.Max(currentHeight, maxY - minY);
                        Vector3 wallPos = new Vector3(x * cellSize, minY + (wallTotalHeight / 2f), z * cellSize);

                        GameObject wallObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        wallObj.name = $"Wall_{x}_{z}";
                        wallObj.transform.position = wallPos;
                        wallObj.transform.localScale = new Vector3(cellSize, wallTotalHeight, cellSize);
                        // Los muros pertenecen a levelParent para que jamás se desvanezcan al hacer culling de habitaciones distantes
                        wallObj.transform.SetParent(levelParent.transform);
                        wallObj.GetComponent<Renderer>().sharedMaterial = ResolveOrientedWallMaterial(x, z, sharedWallMat, sharedFloorMat, sharedCeilingMat);
                        wallObj.isStatic = true;
                        wallObj.layer = 6; // Capa 'Room'
                    }
                }
            }
        }
    }

    private Material safeRoomWallMat;
    private Material baseboardMat;

    Material GetOrCreateSafeRoomWallMaterial()
    {
        if (safeRoomWallMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            safeRoomWallMat = new Material(s);
            Color pastel = new Color(0.76f, 0.89f, 0.84f, 1f); // Color suave relajante para habitaciones seguras
            if (safeRoomWallMat.HasProperty("_BaseColor")) safeRoomWallMat.SetColor("_BaseColor", pastel);
            if (safeRoomWallMat.HasProperty("_Color")) safeRoomWallMat.color = pastel;
            safeRoomWallMat.SetFloat("_Smoothness", 0.1f);
        }
        return safeRoomWallMat;
    }

    Material GetOrCreateBaseboardMaterial()
    {
        if (baseboardMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            baseboardMat = new Material(s);
            Color darkTrim = new Color(0.14f, 0.13f, 0.11f, 1f);
            if (baseboardMat.HasProperty("_BaseColor")) baseboardMat.SetColor("_BaseColor", darkTrim);
            if (baseboardMat.HasProperty("_Color")) baseboardMat.color = darkTrim;
            baseboardMat.SetFloat("_Smoothness", 0.05f);
        }
        return baseboardMat;
    }

    Material ResolveOrientedWallMaterial(int x, int z, Material defaultWall, Material floorMat, Material ceilingMat, int layer = 0)
    {
        bool use3D = usarGeneracion3DVolumetrica && gridPorLayer != null;
        int[] dx = { -1, 1, 0, 0 };
        int[] dz = { 0, 0, -1, 1 };
        for (int i = 0; i < 4; i++)
        {
            int nx = x + dx[i];
            int nz = z + dz[i];
            if (nx < 0 || nx >= mapWidth || nz < 0 || nz >= mapDepth) continue;
            CellType nc = use3D ? GetCellTypeAt(nx, nz, layer) : grid[nx, nz];
            if (nc != CellType.Floor && nc != CellType.Door && nc != CellType.Bridge) continue;
            BSPNode neighbor = use3D ? GetNodeForCellInLayer(nx, nz, layer) : GetNodeForCell(nx, nz);
            if (neighbor == null) continue;

            // Primero resolver si este muro es el SUELO o el TECHO real en salas rotadas lateralmente
            if (neighbor.roomOrientation != RoomGravityOrientation.Normal && neighbor.roomOrientation != RoomGravityOrientation.DeCabeza)
            {
                Vector3 toWall = new Vector3(-dx[i], 0f, -dz[i]);
                Vector3 gravDir = GravityEventManager.GetGravityVector(neighbor.roomOrientation);
                if (Vector3.Dot(toWall, gravDir) > 0.5f) return floorMat;
                if (Vector3.Dot(toWall, -gravDir) > 0.5f) return ceilingMat;
            }

            if (neighbor.archetype == RoomArchetype.SafeRoom)
            {
                return GetOrCreateSafeRoomWallMaterial();
            }
        }
        return defaultWall;
    }

    // =========================================================================
    // GENERACIÓN 3D ISOTRÓPICA REAL (GRILLA VOXEL [x, y, z] + BoundsInt EN 6 EJES)
    // Completamente agnóstica a X, Y y Z: sin capas planas, sin doble techo, 0 Z-fighting
    // =========================================================================

    static Vector3Int PermuteRoomDimensions(int localW, int localD, int localH, RoomGravityOrientation orient)
    {
        switch (orient)
        {
            case RoomGravityOrientation.Izquierda:
            case RoomGravityOrientation.Derecha:
                // Suelo/Techo en eje X -> la altura local va en X, planta en Y x Z
                return new Vector3Int(localH, localW, localD);
            case RoomGravityOrientation.Frente:
            case RoomGravityOrientation.Detras:
                // Suelo/Techo en eje Z -> la altura local va en Z, planta en X x Y
                return new Vector3Int(localW, localD, localH);
            case RoomGravityOrientation.DeCabeza:
            case RoomGravityOrientation.Normal:
            default:
                // Suelo/Techo en eje Y -> la altura local va en Y, planta en X x Z
                return new Vector3Int(localW, localH, localD);
        }
    }

    BSPNode CreateIsoRoomNode(BoundsInt b3D, RoomCategory cat, RoomSizeTier tier, RoomGravityOrientation orient, RoomArchetype arch = RoomArchetype.Normal)
    {
        return new BSPNode
        {
            room3D = b3D,
            hasRoom3D = true,
            room = new RectInt(b3D.x, b3D.z, b3D.size.x, b3D.size.z),
            space = new RectInt(b3D.x - 1, b3D.z - 1, b3D.size.x + 2, b3D.size.z + 2),
            layerIndex = b3D.y,
            floorElevation = b3D.y * cellSize,
            roomHeight = b3D.size.y * cellSize,
            roomCategory = cat,
            sizeTier = tier,
            roomOrientation = orient,
            archetype = arch,
            structureType = RoomStructureType.FinalRoom
        };
    }

    bool HaySolapamiento3D(BoundsInt cand)
    {
        if (cand.x < 2 || cand.y < 2 || cand.z < 2
            || cand.xMax >= isoSizeX - 2 || cand.yMax >= isoSizeY - 2 || cand.zMax >= isoSizeZ - 2)
            return true;

        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || !n.hasRoom3D) continue;
            BoundsInt r = n.room3D;
            // Dejar al menos 1 celda de muro compartido entre salas en los 3 ejes
            bool ovX = cand.x < r.xMax + 1 && cand.xMax + 1 > r.x;
            bool ovY = cand.y < r.yMax + 1 && cand.yMax + 1 > r.y;
            bool ovZ = cand.z < r.zMax + 1 && cand.zMax + 1 > r.z;
            if (ovX && ovY && ovZ) return true;
        }
        return false;
    }

    void MarcarCuarto3D(BoundsInt b)
    {
        for (int x = b.x - 1; x <= b.xMax; x++)
        {
            if (x < 0 || x >= isoSizeX) continue;
            for (int y = b.y - 1; y <= b.yMax; y++)
            {
                if (y < 0 || y >= isoSizeY) continue;
                for (int z = b.z - 1; z <= b.zMax; z++)
                {
                    if (z < 0 || z >= isoSizeZ) continue;
                    bool borde = (x == b.x - 1 || x == b.xMax || y == b.y - 1 || y == b.yMax || z == b.z - 1 || z == b.zMax);
                    if (borde)
                    {
                        if (voxelGrid[x, y, z] == CellType.Empty)
                            voxelGrid[x, y, z] = CellType.Wall;
                    }
                    else
                    {
                        voxelGrid[x, y, z] = CellType.Floor;
                    }
                }
            }
        }
    }

    int GetMaxConnectionsForFace3D(BSPNode node, Vector3Int dir)
    {
        if (node == null) return 1;
        if (node.roomCategory == RoomCategory.CorredorSimple)
        {
            Vector3Int sz = node.room3D.size;
            // En corredores, las caras laterales largas permiten hasta 3 conexiones y los extremos 1
            bool alongX = sz.x >= sz.y && sz.x >= sz.z;
            bool alongY = sz.y >= sz.x && sz.y >= sz.z;
            bool isEnd = (alongX && dir.x != 0) || (alongY && dir.y != 0) || (!alongX && !alongY && dir.z != 0);
            return isEnd ? 1 : 3;
        }
        return Mathf.Clamp((int)node.sizeTier, 1, 3);
    }

    int CountConnectionsOnFace3D(BSPNode node, Vector3Int dir)
    {
        if (node == null || !node.hasRoom3D || voxelGrid == null) return 0;
        BoundsInt b = node.room3D;
        int doors = 0;

        // Contar grupos conexos de celdas Door en esa cara usando un mini flood-fill 2D
        int uStart, uEnd, vStart, vEnd, fixedCoord, axis;
        if (dir.x != 0)
        {
            axis = 0; fixedCoord = dir.x > 0 ? b.xMax : (b.x - 1);
            uStart = b.y; uEnd = b.yMax; vStart = b.z; vEnd = b.zMax;
        }
        else if (dir.y != 0)
        {
            axis = 1; fixedCoord = dir.y > 0 ? b.yMax : (b.y - 1);
            uStart = b.x; uEnd = b.xMax; vStart = b.z; vEnd = b.zMax;
        }
        else
        {
            axis = 2; fixedCoord = dir.z > 0 ? b.zMax : (b.z - 1);
            uStart = b.x; uEnd = b.xMax; vStart = b.y; vEnd = b.yMax;
        }

        int uLen = uEnd - uStart;
        int vLen = vEnd - vStart;
        if (uLen <= 0 || vLen <= 0) return 0;
        bool[,] visited = new bool[uLen, vLen];

        for (int iu = 0; iu < uLen; iu++)
        {
            for (int iv = 0; iv < vLen; iv++)
            {
                if (visited[iu, iv]) continue;
                int gx = axis == 0 ? fixedCoord : uStart + iu;
                int gy = axis == 1 ? fixedCoord : (axis == 0 ? uStart + iu : vStart + iv);
                int gz = axis == 2 ? fixedCoord : vStart + iv;
                if (gx < 0 || gx >= isoSizeX || gy < 0 || gy >= isoSizeY || gz < 0 || gz >= isoSizeZ) continue;
                if (voxelGrid[gx, gy, gz] != CellType.Door) continue;

                doors++;
                Queue<Vector2Int> q = new Queue<Vector2Int>();
                q.Enqueue(new Vector2Int(iu, iv));
                visited[iu, iv] = true;
                while (q.Count > 0)
                {
                    Vector2Int cur = q.Dequeue();
                    int[] du = { 1, -1, 0, 0 };
                    int[] dv = { 0, 0, 1, -1 };
                    for (int k = 0; k < 4; k++)
                    {
                        int nu = cur.x + du[k];
                        int nv = cur.y + dv[k];
                        if (nu < 0 || nu >= uLen || nv < 0 || nv >= vLen || visited[nu, nv]) continue;
                        int nx = axis == 0 ? fixedCoord : uStart + nu;
                        int ny = axis == 1 ? fixedCoord : (axis == 0 ? uStart + nu : vStart + nv);
                        int nz = axis == 2 ? fixedCoord : vStart + nv;
                        if (voxelGrid[nx, ny, nz] == CellType.Door)
                        {
                            visited[nu, nv] = true;
                            q.Enqueue(new Vector2Int(nu, nv));
                        }
                    }
                }
            }
        }
        return doors;
    }

    int CountTotalExitsIso3D(BSPNode node)
    {
        if (node == null || !node.hasRoom3D) return 0;
        return CountConnectionsOnFace3D(node, Vector3Int.right)
             + CountConnectionsOnFace3D(node, Vector3Int.left)
             + CountConnectionsOnFace3D(node, Vector3Int.up)
             + CountConnectionsOnFace3D(node, Vector3Int.down)
             + CountConnectionsOnFace3D(node, Vector3Int.forward)
             + CountConnectionsOnFace3D(node, Vector3Int.back);
    }

    bool TryOpenDoorBetween3D(BSPNode a, BSPNode b)
    {
        BoundsInt ba = a.room3D;
        BoundsInt bb = b.room3D;

        // Comparten cara en X
        if (ba.xMax + 1 == bb.x || bb.xMax + 1 == ba.x)
        {
            int wallX = (ba.xMax + 1 == bb.x) ? ba.xMax : bb.xMax;
            int minY = Mathf.Max(ba.y, bb.y), maxY = Mathf.Min(ba.yMax, bb.yMax);
            int minZ = Mathf.Max(ba.z, bb.z), maxZ = Mathf.Min(ba.zMax, bb.zMax);
            if (maxY - minY < 1 || maxZ - minZ < 1) return false;
            for (int y = minY; y < maxY; y++)
                for (int z = minZ; z < maxZ; z++)
                    if (voxelGrid[wallX, y, z] == CellType.Door) return false;
            int dy = Mathf.Min(2, maxY - minY);
            int dz = Mathf.Min(2, maxZ - minZ);
            int sy = (!enableGravityChangeMechanics && !enableClimbingMechanics)
                ? minY
                : minY + (maxY - minY - dy) / 2;
            int sz = minZ + (maxZ - minZ - dz) / 2;
            for (int y = sy; y < sy + dy; y++)
                for (int z = sz; z < sz + dz; z++)
                    voxelGrid[wallX, y, z] = CellType.Door;
            return true;
        }
        // Comparten cara en Y
        if (ba.yMax + 1 == bb.y || bb.yMax + 1 == ba.y)
        {
            if (!enableGravityChangeMechanics && !enableClimbingMechanics) return false;
            int wallY = (ba.yMax + 1 == bb.y) ? ba.yMax : bb.yMax;
            int minX = Mathf.Max(ba.x, bb.x), maxX = Mathf.Min(ba.xMax, bb.xMax);
            int minZ = Mathf.Max(ba.z, bb.z), maxZ = Mathf.Min(ba.zMax, bb.zMax);
            if (maxX - minX < 1 || maxZ - minZ < 1) return false;
            for (int x = minX; x < maxX; x++)
                for (int z = minZ; z < maxZ; z++)
                    if (voxelGrid[x, wallY, z] == CellType.Door) return false;
            int dx = Mathf.Min(2, maxX - minX);
            int dz = Mathf.Min(2, maxZ - minZ);
            int sx = minX + (maxX - minX - dx) / 2;
            int sz = minZ + (maxZ - minZ - dz) / 2;
            for (int x = sx; x < sx + dx; x++)
                for (int z = sz; z < sz + dz; z++)
                    voxelGrid[x, wallY, z] = CellType.Door;
            return true;
        }
        // Comparten cara en Z
        if (ba.zMax + 1 == bb.z || bb.zMax + 1 == ba.z)
        {
            int wallZ = (ba.zMax + 1 == bb.z) ? ba.zMax : bb.zMax;
            int minX = Mathf.Max(ba.x, bb.x), maxX = Mathf.Min(ba.xMax, bb.xMax);
            int minY = Mathf.Max(ba.y, bb.y), maxY = Mathf.Min(ba.yMax, bb.yMax);
            if (maxX - minX < 1 || maxY - minY < 1) return false;
            for (int x = minX; x < maxX; x++)
                for (int y = minY; y < maxY; y++)
                    if (voxelGrid[x, y, wallZ] == CellType.Door) return false;
            int dx = Mathf.Min(2, maxX - minX);
            int dy = Mathf.Min(2, maxY - minY);
            int sx = minX + (maxX - minX - dx) / 2;
            int sy = (!enableGravityChangeMechanics && !enableClimbingMechanics)
                ? minY
                : minY + (maxY - minY - dy) / 2;
            for (int x = sx; x < sx + dx; x++)
                for (int y = sy; y < sy + dy; y++)
                    voxelGrid[x, y, wallZ] = CellType.Door;
            return true;
        }
        return false;
    }

    void GenerarLaberinto3DIsotropico()
    {
        int sz = Mathf.Clamp(isoGridSize, 26, 44);
        isoSizeX = sz;
        isoSizeY = sz;
        isoSizeZ = sz;
        mapWidth = sz;
        mapDepth = sz;
        maxLayers = 1;
        layerHeight = cellSize;

        voxelGrid = new CellType[isoSizeX, isoSizeY, isoSizeZ];
        for (int x = 0; x < isoSizeX; x++)
            for (int y = 0; y < isoSizeY; y++)
                for (int z = 0; z < isoSizeZ; z++)
                    voxelGrid[x, y, z] = CellType.Empty;

        // 1. Start Room (Habitación Segura, orientación aleatoria 0..5 solo si cambio de gravedad está activo)
        bool allowGravity = enableGravityChangeMechanics;
        bool allowVertical = enableGravityChangeMechanics || enableClimbingMechanics;

        RoomGravityOrientation startOrient = allowGravity
            ? (RoomGravityOrientation)Random.Range(0, 6)
            : RoomGravityOrientation.Normal;
        Vector3Int startDims = PermuteRoomDimensions(3, 3, 2, startOrient);
        Vector3Int startMin = new Vector3Int((isoSizeX - startDims.x) / 2, (isoSizeY - startDims.y) / 2, (isoSizeZ - startDims.z) / 2);
        startRoom = CreateIsoRoomNode(new BoundsInt(startMin, startDims), RoomCategory.HabitacionSegura, RoomSizeTier.Pequena, startOrient, RoomArchetype.SafeRoom);
        endRoom = null;
        leafNodes.Add(startRoom);
        MarcarCuarto3D(startRoom.room3D);

        // 2. Expansión 3D isotrópica (6 direcciones si hay gravedad o escalamiento; solo 4 horizontales si ambos están desactivados)
        Vector3Int[] dirs6 = {
            Vector3Int.right, Vector3Int.left,
            Vector3Int.up, Vector3Int.down,
            Vector3Int.forward, Vector3Int.back
        };
        Vector3Int[] dirs4Horiz = {
            Vector3Int.right, Vector3Int.left,
            Vector3Int.forward, Vector3Int.back
        };
        List<BSPNode> frontier = new List<BSPNode> { startRoom };
        int targetRooms = Mathf.Clamp(sz, 24, 38);
        int giantRoomsCreated = 0;
        int attempts = 0;

        while (leafNodes.Count < targetRooms && attempts < targetRooms * 42 && frontier.Count > 0)
        {
            attempts++;
            BSPNode padre = frontier[Random.Range(0, frontier.Count)];
            bool padreEsCorredor = padre.roomCategory == RoomCategory.CorredorSimple;

            // Categoría y tamaño (Pequeña 1/cara, Mediana 2/cara, Grande/Gigantesca 3/cara)
            float catRoll = Random.value;
            RoomCategory plannedCat;
            RoomSizeTier plannedTier;
            bool forceGiant = giantRoomsCreated < 2 && leafNodes.Count >= 1 && attempts < 180;
            if (forceGiant)
            {
                plannedCat = (giantRoomsCreated == 0) ? RoomCategory.Galeria : RoomCategory.Almacen;
                plannedTier = RoomSizeTier.Grande;
            }
            else if (padreEsCorredor && catRoll < 0.50f) { plannedCat = RoomCategory.CorredorSimple; plannedTier = RoomSizeTier.Pequena; }
            else if (catRoll < 0.18f) { plannedCat = RoomCategory.CorredorSimple; plannedTier = RoomSizeTier.Pequena; }
            else if (catRoll < 0.33f) { plannedCat = RoomCategory.ColumnasUniformes; plannedTier = RoomSizeTier.Mediana; }
            else if (catRoll < 0.48f) { plannedCat = RoomCategory.ColumnasIrregulares; plannedTier = RoomSizeTier.Mediana; }
            else if (catRoll < 0.60f) { plannedCat = RoomCategory.Almacen; plannedTier = RoomSizeTier.Grande; }
            else if (catRoll < 0.72f) { plannedCat = RoomCategory.Galeria; plannedTier = RoomSizeTier.Grande; }
            else
            {
                plannedCat = RoomCategory.HabitacionComun;
                plannedTier = Random.value < 0.65f ? RoomSizeTier.Pequena : RoomSizeTier.Mediana;
            }

            // Elegir orientación 6D aleatoria solo si enableGravityChangeMechanics está activo
            RoomGravityOrientation plannedOrient = (allowGravity && (Random.value < probabilidadCuartoRotado || plannedCat == RoomCategory.ColumnasIrregulares))
                ? (RoomGravityOrientation)Random.Range(0, 6)
                : RoomGravityOrientation.Normal;

            int localW, localD, localH;
            if (plannedCat == RoomCategory.CorredorSimple)
            {
                // Corredor largo (7..11 celdas = 17.5..27.5m), estrecho y bajo (2x2); al permutar puede ser vertical en Y!
                int largo = Random.Range(7, 12);
                bool alongLocalW = Random.value < 0.5f;
                localW = alongLocalW ? largo : 2;
                localD = alongLocalW ? 2 : largo;
                localH = 2;
            }
            else if (plannedCat == RoomCategory.Almacen)
            {
                int minG = forceGiant ? 9 : 7;
                int maxG = forceGiant ? 12 : 10;
                localW = Random.Range(minG, maxG);
                localD = Random.Range(minG, maxG);
                localH = Random.value < 0.30f ? Random.Range(3, 5) : 2;
            }
            else if (plannedCat == RoomCategory.Galeria)
            {
                int minG = forceGiant ? 9 : 7;
                int maxG = forceGiant ? 12 : 10;
                localW = Random.Range(minG, maxG);
                localD = Random.Range(minG, maxG);
                localH = forceGiant ? Random.Range(5, 7) : Random.Range(4, 6); // 10m - 15m de altura real
            }
            else if (plannedCat == RoomCategory.ColumnasUniformes || plannedCat == RoomCategory.ColumnasIrregulares)
            {
                localW = Random.Range(5, 7);
                localD = Random.Range(5, 7);
                localH = Random.Range(3, 5);
            }
            else
            {
                if (plannedTier == RoomSizeTier.Pequena)
                {
                    localW = Random.Range(3, 5);
                    localD = Mathf.Clamp(localW + Random.Range(-1, 2), 3, 4);
                    localH = Random.Range(2, 4);
                }
                else
                {
                    localW = Random.Range(5, 7);
                    localD = Mathf.Clamp(localW + Random.Range(-1, 2), 5, 6);
                    localH = Random.Range(3, 5);
                }
            }

            Vector3Int dims = PermuteRoomDimensions(localW, localD, localH, plannedOrient);

            // Elegir dirección entre las 6 (o solo 4 horizontales si no hay gravedad ni escalamiento)
            Vector3Int dir;
            if (padreEsCorredor && Random.value < 0.65f)
            {
                Vector3Int psz = padre.room3D.size;
                if (psz.x >= psz.y && psz.x >= psz.z) dir = Random.value < 0.5f ? Vector3Int.right : Vector3Int.left;
                else if (allowVertical && psz.y >= psz.x && psz.y >= psz.z) dir = Random.value < 0.5f ? Vector3Int.up : Vector3Int.down;
                else dir = Random.value < 0.5f ? Vector3Int.forward : Vector3Int.back;
            }
            else
            {
                dir = allowVertical ? dirs6[Random.Range(0, 6)] : dirs4Horiz[Random.Range(0, 4)];
            }

            int maxFace = GetMaxConnectionsForFace3D(padre, dir);
            if (CountConnectionsOnFace3D(padre, dir) >= maxFace) continue;

            // Posicionar usando slots a lo largo de la cara elegida en los 2 ejes tangentes
            BoundsInt pb = padre.room3D;
            int slotU = Random.Range(0, maxFace);
            int slotV = Random.Range(0, maxFace);
            float tU = (slotU + 0.5f) / maxFace;
            float tV = (slotV + 0.5f) / maxFace;

            int cx, cy, cz;
            if (dir.x != 0)
            {
                cx = dir.x > 0 ? pb.xMax + 1 : pb.x - dims.x - 1;
                cy = !allowVertical
                    ? startMin.y
                    : (!allowGravity ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tU)) - dims.y / 2, pb.y, pb.y + 1) : Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tU)) - dims.y / 2);
                cz = Mathf.RoundToInt(Mathf.Lerp(pb.z, pb.zMax, tV)) - dims.z / 2;
            }
            else if (dir.y != 0)
            {
                cy = dir.y > 0 ? pb.yMax + 1 : pb.y - dims.y - 1;
                cx = Mathf.RoundToInt(Mathf.Lerp(pb.x, pb.xMax, tU)) - dims.x / 2;
                cz = Mathf.RoundToInt(Mathf.Lerp(pb.z, pb.zMax, tV)) - dims.z / 2;
            }
            else
            {
                cz = dir.z > 0 ? pb.zMax + 1 : pb.z - dims.z - 1;
                cx = Mathf.RoundToInt(Mathf.Lerp(pb.x, pb.xMax, tU)) - dims.x / 2;
                cy = !allowVertical
                    ? startMin.y
                    : (!allowGravity ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tV)) - dims.y / 2, pb.y, pb.y + 1) : Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tV)) - dims.y / 2);
            }

            BoundsInt cand = new BoundsInt(new Vector3Int(cx, cy, cz), dims);
            if (HaySolapamiento3D(cand)) continue;

            BSPNode nuevo = CreateIsoRoomNode(cand, plannedCat, plannedTier, plannedOrient);
            MarcarCuarto3D(cand);
            if (!TryOpenDoorBetween3D(padre, nuevo))
            {
                // Si no se pudo abrir puerta real hacia el padre, revertir para no crear nunca una sala aislada
                for (int rx = cand.x; rx < cand.xMax; rx++)
                    for (int ry = cand.y; ry < cand.yMax; ry++)
                        for (int rz = cand.z; rz < cand.zMax; rz++)
                            if (rx >= 0 && rx < isoSizeX && ry >= 0 && ry < isoSizeY && rz >= 0 && rz < isoSizeZ)
                                voxelGrid[rx, ry, rz] = CellType.Empty;
                continue;
            }
            leafNodes.Add(nuevo);
            frontier.Add(nuevo);
            if (localW >= 9 || localD >= 9) giantRoomsCreated++;
        }

        // 3. Crear bucles 3D en las 6 direcciones y garantizar mínimos de salidas (Mediana >= 3, Grande >= 5)
        CrearBuclesYMinimosIsotropicos3D();

        // 4. Verificación BFS de conectividad total desde startRoom: 0 salas aisladas garantizado
        GarantizarConectividadTotalIso3D();

        // Proyección 2D básica en el plano medio para compatibilidad con sistemas legacy
        int midY = Mathf.Clamp(startRoom.room3D.y, 0, isoSizeY - 1);
        for (int x = 0; x < mapWidth; x++)
            for (int z = 0; z < mapDepth; z++)
                grid[x, z] = voxelGrid[x, midY, z];
    }

    bool HasDoorBetween3D(BSPNode a, BSPNode b)
    {
        BoundsInt ba = a.room3D;
        BoundsInt bb = b.room3D;

        if (ba.xMax + 1 == bb.x || bb.xMax + 1 == ba.x)
        {
            int wallX = (ba.xMax + 1 == bb.x) ? ba.xMax : bb.xMax;
            int minY = Mathf.Max(ba.y, bb.y), maxY = Mathf.Min(ba.yMax, bb.yMax);
            int minZ = Mathf.Max(ba.z, bb.z), maxZ = Mathf.Min(ba.zMax, bb.zMax);
            for (int y = minY; y < maxY; y++)
                for (int z = minZ; z < maxZ; z++)
                    if (wallX >= 0 && wallX < isoSizeX && y >= 0 && y < isoSizeY && z >= 0 && z < isoSizeZ
                        && voxelGrid[wallX, y, z] == CellType.Door) return true;
        }
        if (ba.yMax + 1 == bb.y || bb.yMax + 1 == ba.y)
        {
            int wallY = (ba.yMax + 1 == bb.y) ? ba.yMax : bb.yMax;
            int minX = Mathf.Max(ba.x, bb.x), maxX = Mathf.Min(ba.xMax, bb.xMax);
            int minZ = Mathf.Max(ba.z, bb.z), maxZ = Mathf.Min(ba.zMax, bb.zMax);
            for (int x = minX; x < maxX; x++)
                for (int z = minZ; z < maxZ; z++)
                    if (x >= 0 && x < isoSizeX && wallY >= 0 && wallY < isoSizeY && z >= 0 && z < isoSizeZ
                        && voxelGrid[x, wallY, z] == CellType.Door) return true;
        }
        if (ba.zMax + 1 == bb.z || bb.zMax + 1 == ba.z)
        {
            int wallZ = (ba.zMax + 1 == bb.z) ? ba.zMax : bb.zMax;
            int minX = Mathf.Max(ba.x, bb.x), maxX = Mathf.Min(ba.xMax, bb.xMax);
            int minY = Mathf.Max(ba.y, bb.y), maxY = Mathf.Min(ba.yMax, bb.yMax);
            for (int x = minX; x < maxX; x++)
                for (int y = minY; y < maxY; y++)
                    if (x >= 0 && x < isoSizeX && y >= 0 && y < isoSizeY && wallZ >= 0 && wallZ < isoSizeZ
                        && voxelGrid[x, y, wallZ] == CellType.Door) return true;
        }
        return false;
    }

    void GarantizarConectividadTotalIso3D()
    {
        if (startRoom == null || leafNodes == null || leafNodes.Count <= 1) return;

        // 1. BFS desde startRoom por puertas reales
        HashSet<BSPNode> reachable = new HashSet<BSPNode>();
        Queue<BSPNode> q = new Queue<BSPNode>();
        reachable.Add(startRoom);
        q.Enqueue(startRoom);

        bool changed = true;
        while (changed)
        {
            while (q.Count > 0)
            {
                BSPNode cur = q.Dequeue();
                for (int i = 0; i < leafNodes.Count; i++)
                {
                    BSPNode other = leafNodes[i];
                    if (other == null || !other.hasRoom3D || reachable.Contains(other)) continue;
                    if (HasDoorBetween3D(cur, other))
                    {
                        reachable.Add(other);
                        q.Enqueue(other);
                    }
                }
            }

            // 2. Intentar abrir puerta directa hacia cualquier sala todavía no alcanzable
            changed = false;
            for (int i = 0; i < leafNodes.Count; i++)
            {
                BSPNode isolated = leafNodes[i];
                if (isolated == null || !isolated.hasRoom3D || reachable.Contains(isolated)) continue;

                foreach (BSPNode ok in reachable)
                {
                    if (TryOpenDoorBetween3D(ok, isolated))
                    {
                        reachable.Add(isolated);
                        q.Enqueue(isolated);
                        changed = true;
                        break;
                    }
                }
            }
        }

        // 3. Purgar cualquier sala residual que no pueda conectarse al grafo principal (0 salas aisladas)
        int removed = 0;
        for (int i = leafNodes.Count - 1; i >= 0; i--)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom) continue;
            if (!reachable.Contains(n))
            {
                BoundsInt b = n.room3D;
                for (int x = b.x; x < b.xMax; x++)
                    for (int y = b.y; y < b.yMax; y++)
                        for (int z = b.z; z < b.zMax; z++)
                            if (x >= 0 && x < isoSizeX && y >= 0 && y < isoSizeY && z >= 0 && z < isoSizeZ)
                                voxelGrid[x, y, z] = CellType.Empty;
                leafNodes.RemoveAt(i);
                removed++;
            }
        }

        if (removed > 0)
            Debug.Log($"[Conectividad 3D] Se eliminaron {removed} salas aisladas para garantizar 100% de conectividad desde StartRoom.");
    }

    void CrearBuclesYMinimosIsotropicos3D()
    {
        // A) Bucles entre salas ya adyacentes en cualquiera de los 3 ejes (X, Y o Z)
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode a = leafNodes[i];
            if (a == null || !a.hasRoom3D) continue;
            for (int j = i + 1; j < leafNodes.Count; j++)
            {
                BSPNode b = leafNodes[j];
                if (b == null || !b.hasRoom3D) continue;
                bool needsMore = (a.sizeTier == RoomSizeTier.Grande && CountTotalExitsIso3D(a) < 5)
                              || (a.sizeTier == RoomSizeTier.Mediana && CountTotalExitsIso3D(a) < 3)
                              || (b.sizeTier == RoomSizeTier.Grande && CountTotalExitsIso3D(b) < 5)
                              || (b.sizeTier == RoomSizeTier.Mediana && CountTotalExitsIso3D(b) < 3);
                if (needsMore || Random.value < 0.55f)
                {
                    TryOpenDoorBetween3D(a, b);
                }
            }
        }

        // B) Si alguna sala Mediana (<3 salidas) o Grande (<5 salidas) aún necesita salidas, adjuntar satélites en cualquiera de las 6 caras
        Vector3Int[] dirs6 = {
            Vector3Int.right, Vector3Int.left,
            Vector3Int.up, Vector3Int.down,
            Vector3Int.forward, Vector3Int.back
        };
        int baseCount = leafNodes.Count;
        for (int i = 0; i < baseCount; i++)
        {
            BSPNode node = leafNodes[i];
            if (node == null || !node.hasRoom3D) continue;
            int minExits = node.sizeTier == RoomSizeTier.Grande ? 5 : (node.sizeTier == RoomSizeTier.Mediana ? 3 : 0);
            if (minExits <= 0) continue;

            int satAttempts = 0;
            while (CountTotalExitsIso3D(node) < minExits && satAttempts < 36)
            {
                satAttempts++;
                Vector3Int dir = dirs6[satAttempts % 6];
                int maxFace = GetMaxConnectionsForFace3D(node, dir);
                if (CountConnectionsOnFace3D(node, dir) >= maxFace) continue;

                RoomGravityOrientation satOrient = (RoomGravityOrientation)Random.Range(0, 6);
                Vector3Int dims = PermuteRoomDimensions(Random.Range(3, 5), Random.Range(3, 5), 2, satOrient);
                BoundsInt pb = node.room3D;
                float tU = (Random.Range(0, maxFace) + 0.5f) / maxFace;
                float tV = (Random.Range(0, maxFace) + 0.5f) / maxFace;

                int cx, cy, cz;
                if (dir.x != 0)
                {
                    cx = dir.x > 0 ? pb.xMax + 1 : pb.x - dims.x - 1;
                    cy = Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tU)) - dims.y / 2;
                    cz = Mathf.RoundToInt(Mathf.Lerp(pb.z, pb.zMax, tV)) - dims.z / 2;
                }
                else if (dir.y != 0)
                {
                    cy = dir.y > 0 ? pb.yMax + 1 : pb.y - dims.y - 1;
                    cx = Mathf.RoundToInt(Mathf.Lerp(pb.x, pb.xMax, tU)) - dims.x / 2;
                    cz = Mathf.RoundToInt(Mathf.Lerp(pb.z, pb.zMax, tV)) - dims.z / 2;
                }
                else
                {
                    cz = dir.z > 0 ? pb.zMax + 1 : pb.z - dims.z - 1;
                    cx = Mathf.RoundToInt(Mathf.Lerp(pb.x, pb.xMax, tU)) - dims.x / 2;
                    cy = Mathf.RoundToInt(Mathf.Lerp(pb.y, pb.yMax, tV)) - dims.y / 2;
                }

                BoundsInt cand = new BoundsInt(new Vector3Int(cx, cy, cz), dims);
                if (HaySolapamiento3D(cand)) continue;

                BSPNode sat = CreateIsoRoomNode(cand, RoomCategory.HabitacionComun, RoomSizeTier.Pequena, satOrient);
                leafNodes.Add(sat);
                MarcarCuarto3D(cand);
                TryOpenDoorBetween3D(node, sat);
            }
        }
    }

    BSPNode GetNodeAtVoxel(int x, int y, int z)
    {
        Vector3Int p = new Vector3Int(x, y, z);
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n != null && n.hasRoom3D && n.room3D.Contains(p)) return n;
        }
        return null;
    }

    Material ResolveVoxelWallMaterial(int x, int y, int z, Material defaultWall, Material floorMat, Material ceilingMat)
    {
        int[] dx = { -1, 1, 0, 0, 0, 0 };
        int[] dy = { 0, 0, -1, 1, 0, 0 };
        int[] dz = { 0, 0, 0, 0, -1, 1 };
        bool touchesSafe = false;

        for (int i = 0; i < 6; i++)
        {
            int nx = x + dx[i], ny = y + dy[i], nz = z + dz[i];
            if (nx < 0 || nx >= isoSizeX || ny < 0 || ny >= isoSizeY || nz < 0 || nz >= isoSizeZ) continue;
            CellType nc = voxelGrid[nx, ny, nz];
            if (nc != CellType.Floor && nc != CellType.Door) continue;
            BSPNode neighbor = GetNodeAtVoxel(nx, ny, nz);
            if (neighbor == null) continue;

            // Vector desde la celda interior vecina hacia este muro
            Vector3 toWall = new Vector3(-dx[i], -dy[i], -dz[i]);
            Vector3 gravDir = GravityEventManager.GetGravityVector(neighbor.roomOrientation);
            if (Vector3.Dot(toWall, gravDir) > 0.5f) return floorMat;
            if (Vector3.Dot(toWall, -gravDir) > 0.5f) return ceilingMat;
            if (neighbor.archetype == RoomArchetype.SafeRoom) touchesSafe = true;
        }
        return touchesSafe ? GetOrCreateSafeRoomWallMaterial() : defaultWall;
    }

    void BuildPhysicalLevel3DIsotropico()
    {
        Material sharedFloorMat = floorMaterial != null ? floorMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (floorMaterial == null) { sharedFloorMat.color = new Color(0.8f, 0.8f, 0.7f); sharedFloorMat.SetFloat("_Smoothness", 0f); }

        Material sharedCeilingMat = ceilingMaterial != null ? ceilingMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (ceilingMaterial == null) { sharedCeilingMat.color = new Color(0.2f, 0.2f, 0.2f); sharedCeilingMat.SetFloat("_Smoothness", 0f); }

        Material sharedWallMat = wallMaterial != null ? wallMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (wallMaterial == null) { sharedWallMat.color = new Color(0.9f, 0.8f, 0.6f); sharedWallMat.SetFloat("_Smoothness", 0f); }

        int[] dx = { -1, 1, 0, 0, 0, 0 };
        int[] dy = { 0, 0, -1, 1, 0, 0 };
        int[] dz = { 0, 0, 0, 0, -1, 1 };

        // Instanciar solo las celdas Wall visibles (adyacentes en 6 caras a al menos un Floor o Door): 0 doble techo, 0 Z-fighting
        for (int x = 0; x < isoSizeX; x++)
        {
            for (int y = 0; y < isoSizeY; y++)
            {
                for (int z = 0; z < isoSizeZ; z++)
                {
                    if (voxelGrid[x, y, z] != CellType.Wall) continue;

                    bool exposed = false;
                    for (int i = 0; i < 6; i++)
                    {
                        int nx = x + dx[i], ny = y + dy[i], nz = z + dz[i];
                        if (nx < 0 || nx >= isoSizeX || ny < 0 || ny >= isoSizeY || nz < 0 || nz >= isoSizeZ) continue;
                        CellType nc = voxelGrid[nx, ny, nz];
                        if (nc == CellType.Floor || nc == CellType.Door) { exposed = true; break; }
                    }
                    if (!exposed) continue;

                    GameObject block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    block.name = $"VoxelWall_{x}_{y}_{z}";
                    block.transform.position = new Vector3(x * cellSize, (y + 0.5f) * cellSize, z * cellSize);
                    block.transform.localScale = Vector3.one * cellSize;
                    block.transform.SetParent(levelParent.transform);
                    block.GetComponent<Renderer>().sharedMaterial = ResolveVoxelWallMaterial(x, y, z, sharedWallMat, sharedFloorMat, sharedCeilingMat);
                    block.isStatic = true;
                    block.layer = 6;
                }
            }
        }

        // Construir zócalo 6D, columnas y arquitectura específica por categoría
        Material trimMat = GetOrCreateBaseboardMaterial();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null) continue;
            ConstruirZocaloOrientacion6D(n, trimMat);
            if (n.roomCategory == RoomCategory.ColumnasUniformes)
                ConstruirColumnasUniformes(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.ColumnasIrregulares)
                ConstruirColumnasIrregulares(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.Almacen)
                ConstruirPilaresAlmacen(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.Galeria)
                ConstruirArquitecturaGaleria(n, sharedFloorMat, sharedWallMat);
        }
    }

    // =========================================================================
    // GENERACIÓN 3D VOLUMÉTRICA REAL (GRILLA [layer, x, z] EN 6 DIRECCIONES)
    // =========================================================================
    BSPNode GetNodeForCellInLayer(int x, int z, int layer)
    {
        Vector2Int pos = new Vector2Int(x, z);
        BSPNode fallback = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n.layerIndex != layer) continue;
            if (n.room.Contains(pos) || n.space.Contains(pos)) return n;
            Vector2 c = n.room.center;
            float d = (c.x - x) * (c.x - x) + (c.y - z) * (c.y - z);
            if (d < bestDist) { bestDist = d; fallback = n; }
        }
        return fallback;
    }

    bool HaySolapamientoEnLayer(RectInt candidato, int layer)
    {
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n.layerIndex != layer) continue;
            RectInt r = n.room;
            // Dejar al menos 1 celda de muro entre cuartos del mismo layer
            bool overlapX = candidato.x < r.xMax + 1 && candidato.xMax + 1 > r.x;
            bool overlapZ = candidato.y < r.yMax + 1 && candidato.yMax + 1 > r.y;
            if (overlapX && overlapZ) return true;
        }
        return false;
    }

    void MarcarCuartoEnLayer3D(RectInt r, int layer)
    {
        for (int x = r.x - 1; x <= r.xMax; x++)
        {
            for (int z = r.y - 1; z <= r.yMax; z++)
            {
                if (x < 0 || x >= mapWidth || z < 0 || z >= mapDepth) continue;
                bool borde = (x == r.x - 1 || x == r.xMax || z == r.y - 1 || z == r.yMax);
                if (borde)
                {
                    if (gridPorLayer[layer, x, z] == CellType.Empty)
                        gridPorLayer[layer, x, z] = CellType.Wall;
                }
                else
                {
                    gridPorLayer[layer, x, z] = CellType.Floor;
                }
            }
        }
    }

    int GetMaxConnectionsForFace(BSPNode node, Vector2Int dir)
    {
        if (node == null) return 1;
        if (node.roomCategory == RoomCategory.CorredorSimple)
        {
            bool alongX = node.room.width >= node.room.height;
            // En corredores, los lados largos permiten hasta 3 conexiones y los extremos 1
            bool isLongSide = (alongX && dir.y != 0) || (!alongX && dir.x != 0);
            return isLongSide ? 3 : 1;
        }
        return Mathf.Clamp((int)node.sizeTier, 1, 3);
    }

    int CountConnectionsOnFace(BSPNode node, Vector2Int dir)
    {
        if (node == null || gridPorLayer == null) return 0;
        RectInt r = node.room;
        int layer = node.layerIndex;
        int count = 0;
        bool inDoor = false;

        if (dir.x != 0)
        {
            int wallX = dir.x > 0 ? r.xMax : (r.x - 1);
            if (wallX < 0 || wallX >= mapWidth) return 0;
            for (int z = r.y; z < r.yMax; z++)
            {
                if (z < 0 || z >= mapDepth) continue;
                if (gridPorLayer[layer, wallX, z] == CellType.Door)
                {
                    if (!inDoor) { count++; inDoor = true; }
                }
                else inDoor = false;
            }
        }
        else
        {
            int wallZ = dir.y > 0 ? r.yMax : (r.y - 1);
            if (wallZ < 0 || wallZ >= mapDepth) return 0;
            for (int x = r.x; x < r.xMax; x++)
            {
                if (x < 0 || x >= mapWidth) continue;
                if (gridPorLayer[layer, x, wallZ] == CellType.Door)
                {
                    if (!inDoor) { count++; inDoor = true; }
                }
                else inDoor = false;
            }
        }
        return count;
    }

    void GenerarLaberinto3DVolumetrico()
    {
        int numLayers = Mathf.Clamp(Mathf.Max(2, maxLayers), 2, 4);
        maxLayers = numLayers;
        float hCapa = 5.6f;
        float hTecho = 5.0f;
        layerHeight = hCapa;

        gridPorLayer = new CellType[numLayers, mapWidth, mapDepth];
        for (int l = 0; l < numLayers; l++)
            for (int x = 0; x < mapWidth; x++)
                for (int z = 0; z < mapDepth; z++)
                    gridPorLayer[l, x, z] = CellType.Empty;

        // 1. Crear Start Room cerca del centro en Layer 0 (Zona Segura, tamaño Pequeña/Mediana, orientación Normal)
        int startW = Mathf.Clamp(4, 4, mapWidth - 6);
        int startD = Mathf.Clamp(4, 4, mapDepth - 6);
        int startX = Mathf.Clamp((mapWidth - startW) / 2, 2, mapWidth - startW - 2);
        int startZ = Mathf.Clamp((mapDepth - startD) / 2, 2, mapDepth - startD - 2);

        startRoom = new BSPNode
        {
            space = new RectInt(startX - 1, startZ - 1, startW + 2, startD + 2),
            room = new RectInt(startX, startZ, startW, startD),
            layerIndex = 0,
            floorElevation = 0f,
            roomHeight = hTecho,
            archetype = RoomArchetype.SafeRoom,
            roomCategory = RoomCategory.HabitacionSegura,
            sizeTier = RoomSizeTier.Pequena,
            roomOrientation = RoomGravityOrientation.Normal,
            structureType = RoomStructureType.FinalRoom
        };
        endRoom = null;
        leafNodes.Add(startRoom);
        MarcarCuartoEnLayer3D(startRoom.room, 0);

        // 2. Expansión volumétrica 3D en las 6 direcciones (+X, -X, +Z, -Z, +Y arriba, -Y abajo)
        int targetRooms = Mathf.Clamp((mapWidth + mapDepth) / 2, 20, 42);
        List<BSPNode> frontier = new List<BSPNode> { startRoom };
        Vector2Int[] dirs2D = { new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1) };

        int maxDimX = Mathf.Max(8, mapWidth - 6);
        int maxDimZ = Mathf.Max(8, mapDepth - 6);
        int giantRoomsCreated = 0;

        int attempts = 0;
        while (leafNodes.Count < targetRooms && attempts < targetRooms * 36 && frontier.Count > 0)
        {
            attempts++;
            BSPNode padre = frontier[Random.Range(0, frontier.Count)];

            // Planificar categoría y tamaño por regla de conexiones por cara:
            // Pequeña (1/cara): 3-4 celdas | Mediana (2/cara): 6-8 celdas | Grande/Gigantesca (3/cara): 10-18 celdas
            bool padreEsCorredor = padre.roomCategory == RoomCategory.CorredorSimple;
            float catRoll = Random.value;
            RoomCategory plannedCat;
            RoomSizeTier plannedTier;
            bool forceGiant = giantRoomsCreated < 2 && leafNodes.Count >= 1 && attempts < 140;
            if (forceGiant)
            {
                plannedCat = (giantRoomsCreated == 0) ? RoomCategory.Galeria : RoomCategory.Almacen;
                plannedTier = RoomSizeTier.Grande;
            }
            else if (padreEsCorredor && catRoll < 0.55f) { plannedCat = RoomCategory.CorredorSimple; plannedTier = RoomSizeTier.Pequena; }
            else if (catRoll < 0.18f) { plannedCat = RoomCategory.CorredorSimple; plannedTier = RoomSizeTier.Pequena; }
            else if (catRoll < 0.32f) { plannedCat = RoomCategory.ColumnasUniformes; plannedTier = RoomSizeTier.Mediana; }
            else if (catRoll < 0.45f) { plannedCat = RoomCategory.ColumnasIrregulares; plannedTier = RoomSizeTier.Mediana; }
            else if (catRoll < 0.59f) { plannedCat = RoomCategory.Almacen; plannedTier = RoomSizeTier.Grande; }
            else if (catRoll < 0.72f) { plannedCat = RoomCategory.Galeria; plannedTier = RoomSizeTier.Grande; }
            else
            {
                plannedCat = RoomCategory.HabitacionComun;
                plannedTier = Random.value < 0.65f ? RoomSizeTier.Pequena : RoomSizeTier.Mediana;
            }

            int w, d;
            float plannedHeight = hTecho;
            bool corridorAlongX = Random.value < 0.5f;
            if (padreEsCorredor) corridorAlongX = padre.room.width >= padre.room.height;

            if (plannedCat == RoomCategory.CorredorSimple)
            {
                // Corredores largos como una sala Grande (11..16 celdas = 22m-32m), pero estrechos y bajos
                int minLargo = Mathf.Min(11, Mathf.Min(maxDimX, maxDimZ));
                int maxLargo = Mathf.Clamp(17, minLargo + 1, Mathf.Min(maxDimX, maxDimZ) + 1);
                int largo = Random.Range(minLargo, maxLargo);
                int ancho = Random.Range(2, 4);
                w = corridorAlongX ? largo : ancho;
                d = corridorAlongX ? ancho : largo;
                plannedHeight = 3.2f; // No muy alto ni ancho, solo largo
            }
            else if (plannedCat == RoomCategory.Almacen)
            {
                // Tamaño GRANDE a GIGANTESCO (3 salas por cara): 10..18 celdas (20m - 36m)
                int minG = forceGiant ? 14 : 10;
                int maxG = forceGiant ? 19 : 15;
                int loX = Mathf.Min(minG, maxDimX);
                int hiX = Mathf.Clamp(maxG, loX + 1, maxDimX + 1);
                int loZ = Mathf.Min(minG, maxDimZ);
                int hiZ = Mathf.Clamp(maxG, loZ + 1, maxDimZ + 1);
                w = Random.Range(loX, hiX);
                d = Random.Range(loZ, hiZ);
                plannedHeight = Random.value < 0.30f ? hTecho : 3.9f; // Normalmente bajo, a veces alto
            }
            else if (plannedCat == RoomCategory.Galeria)
            {
                // Tamaño GRANDE a GIGANTESCO (3 salas por cara) y extensa altura: 10..18 celdas (20m - 36m)
                int minG = forceGiant ? 14 : 10;
                int maxG = forceGiant ? 19 : 15;
                int loX = Mathf.Min(minG, maxDimX);
                int hiX = Mathf.Clamp(maxG, loX + 1, maxDimX + 1);
                int loZ = Mathf.Min(minG, maxDimZ);
                int hiZ = Mathf.Clamp(maxG, loZ + 1, maxDimZ + 1);
                w = Random.Range(loX, hiX);
                d = Random.Range(loZ, hiZ);
                plannedHeight = hTecho;
            }
            else if (plannedCat == RoomCategory.ColumnasUniformes || plannedCat == RoomCategory.ColumnasIrregulares)
            {
                // Tamaño MEDIANO (2 salas por cara): 6..8 celdas
                int lo = Mathf.Min(6, Mathf.Min(maxDimX, maxDimZ));
                int hi = Mathf.Clamp(9, lo + 1, Mathf.Min(maxDimX, maxDimZ) + 1);
                w = Random.Range(lo, hi);
                d = Random.Range(lo, hi);
            }
            else
            {
                // Habitación Común: proporciones cercanas a un cubo (|w - d| <= 1)
                if (plannedTier == RoomSizeTier.Pequena)
                {
                    w = Random.Range(3, 5); // 3..4 celdas (6..8m, cercano a cubo con h=4.6-5m)
                    d = Mathf.Clamp(w + Random.Range(-1, 2), 3, 4);
                }
                else
                {
                    w = Random.Range(6, Mathf.Min(8, maxDimX + 1));
                    d = Mathf.Clamp(w + Random.Range(-1, 2), 6, Mathf.Min(8, maxDimZ));
                }
            }

            // 28% de probabilidad de apilar un cuarto directamente ARRIBA (+Y) o ABAJO (-Y) en otro layer
            bool tryVertical = numLayers > 1 && Random.value < 0.28f;
            if (tryVertical)
            {
                int deltaL = (padre.layerIndex == 0) ? 1 : (padre.layerIndex == numLayers - 1 ? -1 : (Random.value < 0.5f ? 1 : -1));
                int targetLayer = padre.layerIndex + deltaL;
                if (targetLayer < 0 || targetLayer >= numLayers) continue;

                int candX = Mathf.Clamp(padre.room.x + Random.Range(-1, 2), 2, mapWidth - w - 2);
                int candZ = Mathf.Clamp(padre.room.y + Random.Range(-1, 2), 2, mapDepth - d - 2);
                RectInt cand = new RectInt(candX, candZ, w, d);

                // Asegurar solapamiento real >= 3x3 sobre el cuarto padre
                int ovW = Mathf.Min(padre.room.xMax, cand.xMax) - Mathf.Max(padre.room.x, cand.x);
                int ovD = Mathf.Min(padre.room.yMax, cand.yMax) - Mathf.Max(padre.room.y, cand.y);
                if (ovW < 3 || ovD < 3 || HaySolapamientoEnLayer(cand, targetLayer)) continue;

                BSPNode nuevo = new BSPNode
                {
                    space = new RectInt(cand.x - 1, cand.y - 1, cand.width + 2, cand.height + 2),
                    room = cand,
                    layerIndex = targetLayer,
                    floorElevation = targetLayer * hCapa,
                    roomHeight = plannedHeight,
                    roomCategory = plannedCat,
                    sizeTier = plannedTier,
                    archetype = RoomArchetype.Normal,
                    structureType = RoomStructureType.FinalRoom
                };
                leafNodes.Add(nuevo);
                frontier.Add(nuevo);
                MarcarCuartoEnLayer3D(cand, targetLayer);

                // Crear conexión vertical 2x2 directamente en la intersección real entre ambos cuartos apilados
                int ovMinX = Mathf.Max(padre.room.x, cand.x);
                int ovMaxX = Mathf.Min(padre.room.xMax, cand.xMax);
                int ovMinZ = Mathf.Max(padre.room.y, cand.y);
                int ovMaxZ = Mathf.Min(padre.room.yMax, cand.yMax);
                int holeX = Random.Range(ovMinX, Mathf.Max(ovMinX + 1, ovMaxX - 1));
                int holeZ = Random.Range(ovMinZ, Mathf.Max(ovMinZ + 1, ovMaxZ - 1));
                RectInt zona = new RectInt(holeX, holeZ, 2, 2);

                BSPNode bajo = padre.layerIndex < nuevo.layerIndex ? padre : nuevo;
                BSPNode alto = padre.layerIndex < nuevo.layerIndex ? nuevo : padre;
                conexionesVerticales.Add(new ConexionVertical
                {
                    cuartoInferior = bajo,
                    cuartoSuperior = alto,
                    zonaEntrada = zona,
                    anchoRampa = Mathf.Clamp(2 * cellSize * 0.75f, 2.0f, 3.0f)
                });
                for (int x = zona.x; x < zona.xMax; x++)
                    for (int z = zona.y; z < zona.yMax; z++)
                    {
                        gridPorLayer[bajo.layerIndex, x, z] = CellType.Bridge;
                        gridPorLayer[alto.layerIndex, x, z] = CellType.Bridge;
                    }
            }
            else
            {
                // Expansión horizontal (+X, -X, +Z, -Z) respetando el máximo de conexiones por cara (1/2/3)
                Vector2Int dir;
                if (padreEsCorredor && Random.value < 0.72f)
                {
                    if (padre.room.width >= padre.room.height)
                        dir = Random.value < 0.5f ? new Vector2Int(1, 0) : new Vector2Int(-1, 0);
                    else
                        dir = Random.value < 0.5f ? new Vector2Int(0, 1) : new Vector2Int(0, -1);
                }
                else
                {
                    dir = dirs2D[Random.Range(0, 4)];
                }

                int maxFaceConns = GetMaxConnectionsForFace(padre, dir);
                if (CountConnectionsOnFace(padre, dir) >= maxFaceConns) continue;

                // Elegir uno de los slots a lo largo de la cara para permitir 1, 2 o 3 salas vecinas por cara
                int slotIdx = Random.Range(0, maxFaceConns);
                float slotT = (slotIdx + 0.5f) / maxFaceConns;

                int candX = padre.room.x;
                int candZ = padre.room.y;
                if (dir.x > 0) candX = padre.room.xMax + 1;
                else if (dir.x < 0) candX = padre.room.x - w - 1;
                else if (dir.y > 0) candZ = padre.room.yMax + 1;
                else candZ = padre.room.y - d - 1;

                if (dir.x != 0)
                {
                    int targetCenterZ = Mathf.RoundToInt(Mathf.Lerp(padre.room.y, padre.room.yMax, slotT));
                    candZ = Mathf.Clamp(targetCenterZ - d / 2, 2, mapDepth - d - 2);
                }
                else
                {
                    int targetCenterX = Mathf.RoundToInt(Mathf.Lerp(padre.room.x, padre.room.xMax, slotT));
                    candX = Mathf.Clamp(targetCenterX - w / 2, 2, mapWidth - w - 2);
                }

                if (candX < 2 || candZ < 2 || candX + w >= mapWidth - 2 || candZ + d >= mapDepth - 2) continue;
                RectInt cand = new RectInt(candX, candZ, w, d);
                if (HaySolapamientoEnLayer(cand, padre.layerIndex)) continue;

                BSPNode nuevo = new BSPNode
                {
                    space = new RectInt(cand.x - 1, cand.y - 1, cand.width + 2, cand.height + 2),
                    room = cand,
                    layerIndex = padre.layerIndex,
                    floorElevation = padre.layerIndex * hCapa,
                    roomHeight = plannedHeight,
                    roomCategory = plannedCat,
                    sizeTier = plannedTier,
                    archetype = RoomArchetype.Normal,
                    structureType = RoomStructureType.FinalRoom
                };
                leafNodes.Add(nuevo);
                frontier.Add(nuevo);
                if (w >= 13 || d >= 13) giantRoomsCreated++;
                MarcarCuartoEnLayer3D(cand, padre.layerIndex);

                // Abrir puerta simétrica (1-2 celdas) en el muro compartido entre padre y nuevo
                int layer = padre.layerIndex;
                if (dir.x != 0)
                {
                    int wallX = dir.x > 0 ? padre.room.xMax : (padre.room.x - 1);
                    int minZ = Mathf.Max(padre.room.y, cand.y);
                    int maxZ = Mathf.Min(padre.room.yMax, cand.yMax);
                    int len = maxZ - minZ;
                    if (len >= 1)
                    {
                        int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                        int startDoor = minZ + (len - dw) / 2;
                        for (int dz = 0; dz < dw; dz++)
                            gridPorLayer[layer, wallX, startDoor + dz] = CellType.Door;
                    }
                }
                else
                {
                    int wallZ = dir.y > 0 ? padre.room.yMax : (padre.room.y - 1);
                    int minX = Mathf.Max(padre.room.x, cand.x);
                    int maxX = Mathf.Min(padre.room.xMax, cand.xMax);
                    int len = maxX - minX;
                    if (len >= 1)
                    {
                        int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                        int startDoor = minX + (len - dw) / 2;
                        for (int dx = 0; dx < dw; dx++)
                            gridPorLayer[layer, startDoor + dx, wallZ] = CellType.Door;
                    }
                }
            }
        }

        // 3. Crear bucles cortos, bucles pequeños e interconexiones múltiples (horizontales y verticales 3D)
        CrearBuclesEInterconexiones3D(numLayers);

        // 3.5 Garantizar mínimo de salidas: salas Medianas >= 3 salidas, salas Grandes >= 5 salidas
        GarantizarSalidasMinimasSalas3D(numLayers, hCapa, hTecho);

        // Asegurar que toda sala con conexión vertical hacia arriba tenga altura estándar hTecho (evita doble techo en el hueco)
        for (int c = 0; c < conexionesVerticales.Count; c++)
        {
            if (conexionesVerticales[c].cuartoInferior != null && conexionesVerticales[c].cuartoInferior.roomHeight < hTecho)
                conexionesVerticales[c].cuartoInferior.roomHeight = hTecho;
        }

        // Elevar a altura monumental (11m - 14.5m) las Galerías (y Almacenes altos) que no tienen otra sala encima
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null) continue;
            bool esGaleria = n.roomCategory == RoomCategory.Galeria;
            bool esAlmacenAlto = n.roomCategory == RoomCategory.Almacen && n.roomHeight >= hTecho - 0.1f;
            if (!esGaleria && !esAlmacenAlto) continue;

            bool tieneSalaEncima = false;
            if (n.layerIndex + 1 < numLayers)
            {
                for (int j = 0; j < leafNodes.Count; j++)
                {
                    BSPNode other = leafNodes[j];
                    if (other != null && other.layerIndex > n.layerIndex && n.space.Overlaps(other.space))
                    {
                        tieneSalaEncima = true;
                        break;
                    }
                }
            }
            if (!tieneSalaEncima)
            {
                bool esColosal = n.room.width >= 13 || n.room.height >= 13;
                n.roomHeight = esGaleria
                    ? (esColosal ? Random.Range(11.5f, 14.5f) : Random.Range(8.5f, 11.0f))
                    : Random.Range(7.8f, 10.2f);
            }
        }

        // Proyectar Layer 0 a la grilla 2D legacy para compatibilidad con sistemas secundarios
        for (int x = 0; x < mapWidth; x++)
            for (int z = 0; z < mapDepth; z++)
                grid[x, z] = gridPorLayer[0, x, z];
    }

    int CountTotalExits3D(BSPNode node)
    {
        if (node == null) return 0;
        int total = CountConnectionsOnFace(node, Vector2Int.right)
            + CountConnectionsOnFace(node, Vector2Int.left)
            + CountConnectionsOnFace(node, Vector2Int.up)
            + CountConnectionsOnFace(node, Vector2Int.down);

        if (conexionesVerticales != null)
        {
            for (int i = 0; i < conexionesVerticales.Count; i++)
            {
                if (conexionesVerticales[i].cuartoInferior == node || conexionesVerticales[i].cuartoSuperior == node)
                    total++;
            }
        }
        return total;
    }

    void GarantizarSalidasMinimasSalas3D(int numLayers, float hCapa, float hTecho)
    {
        Vector2Int[] dirs = { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
        int initialCount = leafNodes.Count;

        for (int i = 0; i < initialCount; i++)
        {
            BSPNode node = leafNodes[i];
            if (node == null) continue;
            int minExits = node.sizeTier == RoomSizeTier.Grande ? 5 : (node.sizeTier == RoomSizeTier.Mediana ? 3 : 0);
            if (minExits <= 0) continue;

            // Paso A: Abrir puertas con cualquier sala vecina existente (horizontal o vertical) que aún no esté conectada
            for (int j = 0; j < leafNodes.Count && CountTotalExits3D(node) < minExits; j++)
            {
                BSPNode other = leafNodes[j];
                if (other == null || other == node) continue;

                if (other.layerIndex == node.layerIndex)
                {
                    int layer = node.layerIndex;
                    bool shareX = (node.room.xMax + 1 == other.room.x) || (other.room.xMax + 1 == node.room.x);
                    if (shareX)
                    {
                        Vector2Int dirA = (node.room.xMax + 1 == other.room.x) ? Vector2Int.right : Vector2Int.left;
                        if (CountConnectionsOnFace(node, dirA) < GetMaxConnectionsForFace(node, dirA))
                        {
                            int wallX = (node.room.xMax + 1 == other.room.x) ? node.room.xMax : other.room.xMax;
                            int minZ = Mathf.Max(node.room.y, other.room.y);
                            int maxZ = Mathf.Min(node.room.yMax, other.room.yMax);
                            int len = maxZ - minZ;
                            if (len >= 1)
                            {
                                bool exists = false;
                                for (int z = minZ; z < maxZ; z++)
                                    if (gridPorLayer[layer, wallX, z] == CellType.Door) { exists = true; break; }
                                if (!exists)
                                {
                                    int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                                    int startDoor = minZ + (len - dw) / 2;
                                    for (int dz = 0; dz < dw; dz++)
                                        gridPorLayer[layer, wallX, startDoor + dz] = CellType.Door;
                                }
                            }
                        }
                    }

                    bool shareZ = (node.room.yMax + 1 == other.room.y) || (other.room.yMax + 1 == node.room.y);
                    if (shareZ && CountTotalExits3D(node) < minExits)
                    {
                        Vector2Int dirA = (node.room.yMax + 1 == other.room.y) ? Vector2Int.up : Vector2Int.down;
                        if (CountConnectionsOnFace(node, dirA) < GetMaxConnectionsForFace(node, dirA))
                        {
                            int wallZ = (node.room.yMax + 1 == other.room.y) ? node.room.yMax : other.room.yMax;
                            int minX = Mathf.Max(node.room.x, other.room.x);
                            int maxX = Mathf.Min(node.room.xMax, other.room.xMax);
                            int len = maxX - minX;
                            if (len >= 1)
                            {
                                bool exists = false;
                                for (int x = minX; x < maxX; x++)
                                    if (gridPorLayer[layer, x, wallZ] == CellType.Door) { exists = true; break; }
                                if (!exists)
                                {
                                    int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                                    int startDoor = minX + (len - dw) / 2;
                                    for (int dx = 0; dx < dw; dx++)
                                        gridPorLayer[layer, startDoor + dx, wallZ] = CellType.Door;
                                }
                            }
                        }
                    }
                }
                else if (Mathf.Abs(node.layerIndex - other.layerIndex) == 1)
                {
                    int ovMinX = Mathf.Max(node.room.x, other.room.x);
                    int ovMaxX = Mathf.Min(node.room.xMax, other.room.xMax);
                    int ovMinZ = Mathf.Max(node.room.y, other.room.y);
                    int ovMaxZ = Mathf.Min(node.room.yMax, other.room.yMax);
                    if (ovMaxX - ovMinX >= 2 && ovMaxZ - ovMinZ >= 2)
                    {
                        BSPNode bajo = node.layerIndex < other.layerIndex ? node : other;
                        BSPNode alto = node.layerIndex < other.layerIndex ? other : node;
                        bool exists = false;
                        for (int c = 0; c < conexionesVerticales.Count; c++)
                            if (conexionesVerticales[c].cuartoInferior == bajo && conexionesVerticales[c].cuartoSuperior == alto) { exists = true; break; }
                        if (!exists)
                        {
                            int holeX = Random.Range(ovMinX, Mathf.Max(ovMinX + 1, ovMaxX - 1));
                            int holeZ = Random.Range(ovMinZ, Mathf.Max(ovMinZ + 1, ovMaxZ - 1));
                            RectInt zona = new RectInt(holeX, holeZ, 2, 2);
                            conexionesVerticales.Add(new ConexionVertical
                            {
                                cuartoInferior = bajo,
                                cuartoSuperior = alto,
                                zonaEntrada = zona,
                                anchoRampa = Mathf.Clamp(2 * cellSize * 0.75f, 2.0f, 3.0f)
                            });
                            for (int x = zona.x; x < zona.xMax; x++)
                                for (int z = zona.y; z < zona.yMax; z++)
                                {
                                    gridPorLayer[bajo.layerIndex, x, z] = CellType.Bridge;
                                    gridPorLayer[alto.layerIndex, x, z] = CellType.Bridge;
                                }
                        }
                    }
                }
            }

            // Paso B: Si aún faltan salidas, adjuntar salas pequeñas satélite en los slots libres de las 4 caras
            int satAttempts = 0;
            while (CountTotalExits3D(node) < minExits && satAttempts < 24)
            {
                satAttempts++;
                Vector2Int dir = dirs[satAttempts % 4];
                int maxFace = GetMaxConnectionsForFace(node, dir);
                if (CountConnectionsOnFace(node, dir) >= maxFace) continue;

                int w = Random.Range(3, 5);
                int d = Random.Range(3, 5);
                int slotIdx = Random.Range(0, maxFace);
                float slotT = (slotIdx + 0.5f) / maxFace;

                int candX = node.room.x;
                int candZ = node.room.y;
                if (dir.x > 0) candX = node.room.xMax + 1;
                else if (dir.x < 0) candX = node.room.x - w - 1;
                else if (dir.y > 0) candZ = node.room.yMax + 1;
                else candZ = node.room.y - d - 1;

                if (dir.x != 0)
                    candZ = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(node.room.y, node.room.yMax, slotT)) - d / 2, 2, mapDepth - d - 2);
                else
                    candX = Mathf.Clamp(Mathf.RoundToInt(Mathf.Lerp(node.room.x, node.room.xMax, slotT)) - w / 2, 2, mapWidth - w - 2);

                if (candX < 2 || candZ < 2 || candX + w >= mapWidth - 2 || candZ + d >= mapDepth - 2) continue;
                RectInt cand = new RectInt(candX, candZ, w, d);
                if (HaySolapamientoEnLayer(cand, node.layerIndex)) continue;

                BSPNode sat = new BSPNode
                {
                    space = new RectInt(cand.x - 1, cand.y - 1, cand.width + 2, cand.height + 2),
                    room = cand,
                    layerIndex = node.layerIndex,
                    floorElevation = node.layerIndex * hCapa,
                    roomHeight = hTecho,
                    roomCategory = RoomCategory.HabitacionComun,
                    sizeTier = RoomSizeTier.Pequena,
                    archetype = RoomArchetype.Normal,
                    structureType = RoomStructureType.FinalRoom
                };
                leafNodes.Add(sat);
                MarcarCuartoEnLayer3D(cand, node.layerIndex);

                int layer = node.layerIndex;
                if (dir.x != 0)
                {
                    int wallX = dir.x > 0 ? node.room.xMax : (node.room.x - 1);
                    int minZ = Mathf.Max(node.room.y, cand.y);
                    int maxZ = Mathf.Min(node.room.yMax, cand.yMax);
                    int len = maxZ - minZ;
                    if (len >= 1)
                    {
                        int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                        int startDoor = minZ + (len - dw) / 2;
                        for (int dz = 0; dz < dw; dz++)
                            gridPorLayer[layer, wallX, startDoor + dz] = CellType.Door;
                    }
                }
                else
                {
                    int wallZ = dir.y > 0 ? node.room.yMax : (node.room.y - 1);
                    int minX = Mathf.Max(node.room.x, cand.x);
                    int maxX = Mathf.Min(node.room.xMax, cand.xMax);
                    int len = maxX - minX;
                    if (len >= 1)
                    {
                        int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                        int startDoor = minX + (len - dw) / 2;
                        for (int dx = 0; dx < dw; dx++)
                            gridPorLayer[layer, startDoor + dx, wallZ] = CellType.Door;
                    }
                }
            }
        }
    }

    void CrearBuclesEInterconexiones3D(int numLayers)
    {
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode a = leafNodes[i];
            if (a == null) continue;
            for (int j = i + 1; j < leafNodes.Count; j++)
            {
                BSPNode b = leafNodes[j];
                if (b == null) continue;

                // A) Bucles horizontales en el mismo layer (interconectado múltiple / bucles pequeños y cortos)
                if (a.layerIndex == b.layerIndex)
                {
                    int layer = a.layerIndex;
                    // Comparten muro vertical en X (separación exacta de 1 celda)
                    bool shareX = (a.room.xMax + 1 == b.room.x) || (b.room.xMax + 1 == a.room.x);
                    if (shareX)
                    {
                        Vector2Int dirA = (a.room.xMax + 1 == b.room.x) ? Vector2Int.right : Vector2Int.left;
                        Vector2Int dirB = -dirA;
                        if (CountConnectionsOnFace(a, dirA) < GetMaxConnectionsForFace(a, dirA)
                            && CountConnectionsOnFace(b, dirB) < GetMaxConnectionsForFace(b, dirB))
                        {
                            int wallX = (a.room.xMax + 1 == b.room.x) ? a.room.xMax : b.room.xMax;
                            int minZ = Mathf.Max(a.room.y, b.room.y);
                            int maxZ = Mathf.Min(a.room.yMax, b.room.yMax);
                            int len = maxZ - minZ;
                            if (len >= 2)
                            {
                                bool alreadyConnected = false;
                                for (int z = minZ; z < maxZ; z++)
                                    if (gridPorLayer[layer, wallX, z] == CellType.Door) { alreadyConnected = true; break; }
                                if (!alreadyConnected && Random.value < 0.55f)
                                {
                                    int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                                    int startDoor = minZ + (len - dw) / 2;
                                    for (int dz = 0; dz < dw; dz++)
                                        gridPorLayer[layer, wallX, startDoor + dz] = CellType.Door;
                                }
                            }
                        }
                    }

                    // Comparten muro horizontal en Z (separación exacta de 1 celda)
                    bool shareZ = (a.room.yMax + 1 == b.room.y) || (b.room.yMax + 1 == a.room.y);
                    if (shareZ)
                    {
                        Vector2Int dirA = (a.room.yMax + 1 == b.room.y) ? Vector2Int.up : Vector2Int.down;
                        Vector2Int dirB = -dirA;
                        if (CountConnectionsOnFace(a, dirA) < GetMaxConnectionsForFace(a, dirA)
                            && CountConnectionsOnFace(b, dirB) < GetMaxConnectionsForFace(b, dirB))
                        {
                            int wallZ = (a.room.yMax + 1 == b.room.y) ? a.room.yMax : b.room.yMax;
                            int minX = Mathf.Max(a.room.x, b.room.x);
                            int maxX = Mathf.Min(a.room.xMax, b.room.xMax);
                            int len = maxX - minX;
                            if (len >= 2)
                            {
                                bool alreadyConnected = false;
                                for (int x = minX; x < maxX; x++)
                                    if (gridPorLayer[layer, x, wallZ] == CellType.Door) { alreadyConnected = true; break; }
                                if (!alreadyConnected && Random.value < 0.55f)
                                {
                                    int dw = Mathf.Clamp(len >= 4 ? 2 : 1, 1, len);
                                    int startDoor = minX + (len - dw) / 2;
                                    for (int dx = 0; dx < dw; dx++)
                                        gridPorLayer[layer, startDoor + dx, wallZ] = CellType.Door;
                                }
                            }
                        }
                    }
                }
                // B) Bucles verticales entre layers adyacentes apilados
                else if (Mathf.Abs(a.layerIndex - b.layerIndex) == 1)
                {
                    int ovMinX = Mathf.Max(a.room.x, b.room.x);
                    int ovMaxX = Mathf.Min(a.room.xMax, b.room.xMax);
                    int ovMinZ = Mathf.Max(a.room.y, b.room.y);
                    int ovMaxZ = Mathf.Min(a.room.yMax, b.room.yMax);
                    if (ovMaxX - ovMinX >= 2 && ovMaxZ - ovMinZ >= 2)
                    {
                        BSPNode bajo = a.layerIndex < b.layerIndex ? a : b;
                        BSPNode alto = a.layerIndex < b.layerIndex ? b : a;
                        bool exists = false;
                        for (int c = 0; c < conexionesVerticales.Count; c++)
                        {
                            if (conexionesVerticales[c].cuartoInferior == bajo && conexionesVerticales[c].cuartoSuperior == alto)
                            { exists = true; break; }
                        }
                        if (!exists && Random.value < 0.35f)
                        {
                            int holeX = Random.Range(ovMinX, Mathf.Max(ovMinX + 1, ovMaxX - 1));
                            int holeZ = Random.Range(ovMinZ, Mathf.Max(ovMinZ + 1, ovMaxZ - 1));
                            RectInt zona = new RectInt(holeX, holeZ, 2, 2);
                            conexionesVerticales.Add(new ConexionVertical
                            {
                                cuartoInferior = bajo,
                                cuartoSuperior = alto,
                                zonaEntrada = zona,
                                anchoRampa = Mathf.Clamp(2 * cellSize * 0.75f, 2.0f, 3.0f)
                            });
                            for (int x = zona.x; x < zona.xMax; x++)
                                for (int z = zona.y; z < zona.yMax; z++)
                                {
                                    gridPorLayer[bajo.layerIndex, x, z] = CellType.Bridge;
                                    gridPorLayer[alto.layerIndex, x, z] = CellType.Bridge;
                                }
                        }
                    }
                }
            }
        }
    }

    void BuildPhysicalLevel3DVolumetrico()
    {
        Material sharedFloorMat = floorMaterial != null ? floorMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (floorMaterial == null) { sharedFloorMat.color = new Color(0.8f, 0.8f, 0.7f); sharedFloorMat.SetFloat("_Smoothness", 0f); }

        Material sharedCeilingMat = ceilingMaterial != null ? ceilingMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (ceilingMaterial == null) { sharedCeilingMat.color = new Color(0.2f, 0.2f, 0.2f); sharedCeilingMat.SetFloat("_Smoothness", 0f); }

        Material sharedWallMat = wallMaterial != null ? wallMaterial : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        if (wallMaterial == null) { sharedWallMat.color = new Color(0.9f, 0.8f, 0.6f); sharedWallMat.SetFloat("_Smoothness", 0f); }

        int numLayers = gridPorLayer.GetLength(0);
        float hCapa = layerHeight;
        // Grosor 0.26f deja 8 cm de separación interna entre techo de capa L (4.60..4.86) y suelo de capa L+1 (4.94..5.20) -> 0 Z-fighting
        float slabThickness = 0.26f;

        for (int l = 0; l < numLayers; l++)
        {
            float baseFloorY = l * hCapa;
            for (int x = 0; x < mapWidth; x++)
            {
                for (int z = 0; z < mapDepth; z++)
                {
                    CellType cType = gridPorLayer[l, x, z];
                    if (cType == CellType.Empty) continue;

                    BSPNode node = GetNodeForCellInLayer(x, z, l);
                    Transform parentTransform = (node != null && node.staticContainer != null) ? node.staticContainer.transform : levelParent.transform;
                    float currentHeight = node != null ? node.roomHeight : (hCapa - slabThickness);
                    float currentFloorY = node != null ? node.floorElevation : baseFloorY;
                    Vector3 pos = new Vector3(x * cellSize, currentFloorY, z * cellSize);

                    if (cType == CellType.Floor || cType == CellType.Door || cType == CellType.Bridge)
                    {
                        RoomGravityOrientation orient = node != null ? node.roomOrientation : RoomGravityOrientation.Normal;
                        Material sideWallMat = (node != null && node.archetype == RoomArchetype.SafeRoom)
                            ? GetOrCreateSafeRoomWallMaterial()
                            : sharedWallMat;
                        Material bottomMat = orient == RoomGravityOrientation.Normal ? sharedFloorMat
                            : (orient == RoomGravityOrientation.DeCabeza ? sharedCeilingMat : sideWallMat);
                        Material topMat = orient == RoomGravityOrientation.Normal ? sharedCeilingMat
                            : (orient == RoomGravityOrientation.DeCabeza ? sharedFloorMat : sideWallMat);

                        // Suelo (omitido solo en el hueco vertical hacia el cuarto inferior)
                        bool huecoSuelo = EsCeldaDeConexionVertical(x, z, node, true);
                        if (!huecoSuelo)
                        {
                            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            floor.transform.position = pos + Vector3.down * (slabThickness * 0.5f);
                            floor.transform.localScale = new Vector3(cellSize, slabThickness, cellSize);
                            floor.transform.SetParent(parentTransform);
                            floor.GetComponent<Renderer>().sharedMaterial = bottomMat;
                            floor.isStatic = true;
                            floor.layer = 6;
                        }

                        // Techo (omitido en huecos verticales y cuando la capa superior ya cubre esta celda con su losa de suelo -> evita doble techo)
                        bool huecoTecho = EsCeldaDeConexionVertical(x, z, node, false);
                        bool cubiertoPorPisoSuperior = false;
                        if (!huecoTecho && l + 1 < numLayers && currentHeight >= hCapa - 0.8f)
                        {
                            CellType upperCell = gridPorLayer[l + 1, x, z];
                            if (upperCell == CellType.Floor || upperCell == CellType.Door || upperCell == CellType.Bridge)
                            {
                                BSPNode upperNode = GetNodeForCellInLayer(x, z, l + 1);
                                if (!EsCeldaDeConexionVertical(x, z, upperNode, true))
                                {
                                    cubiertoPorPisoSuperior = true;
                                }
                            }
                        }
                        if (!huecoTecho && !cubiertoPorPisoSuperior)
                        {
                            GameObject ceiling = GameObject.CreatePrimitive(PrimitiveType.Cube);
                            ceiling.transform.position = pos + Vector3.up * (currentHeight + slabThickness * 0.5f);
                            ceiling.transform.localScale = new Vector3(cellSize, slabThickness, cellSize);
                            ceiling.transform.SetParent(parentTransform);
                            ceiling.GetComponent<Renderer>().sharedMaterial = topMat;
                            ceiling.isStatic = true;
                            ceiling.layer = 6;
                        }

                        // Cerrar cualquier desnivel de techo entre salas contiguas (ej. Corredor 3.2m junto a Galería 4.6m)
                        float curCeilY = currentFloorY + currentHeight;
                        int[] sdx = { 1, -1, 0, 0 };
                        int[] sdz = { 0, 0, 1, -1 };
                        for (int sIdx = 0; sIdx < 4; sIdx++)
                        {
                            int nx = x + sdx[sIdx];
                            int nz = z + sdz[sIdx];
                            if (nx < 0 || nx >= mapWidth || nz < 0 || nz >= mapDepth) continue;
                            CellType nc = gridPorLayer[l, nx, nz];
                            if (nc != CellType.Floor && nc != CellType.Door && nc != CellType.Bridge) continue;
                            BSPNode nNode = GetNodeForCellInLayer(nx, nz, l);
                            if (nNode == null) continue;
                            float nCeilY = nNode.floorElevation + nNode.roomHeight;
                            if (nCeilY > curCeilY + 0.15f)
                            {
                                float gapH = nCeilY - curCeilY + slabThickness;
                                Vector3 skirtPos = pos + new Vector3(sdx[sIdx] * (cellSize * 0.5f), currentHeight + gapH * 0.5f, sdz[sIdx] * (cellSize * 0.5f));
                                Vector3 skirtScale = sdx[sIdx] != 0
                                    ? new Vector3(0.35f, gapH, cellSize)
                                    : new Vector3(cellSize, gapH, 0.35f);
                                GameObject skirt = GameObject.CreatePrimitive(PrimitiveType.Cube);
                                skirt.name = $"CeilClosure_L{l}_{x}_{z}";
                                skirt.transform.position = skirtPos;
                                skirt.transform.localScale = skirtScale;
                                skirt.transform.SetParent(levelParent.transform);
                                skirt.GetComponent<Renderer>().sharedMaterial = sharedWallMat;
                                skirt.isStatic = true;
                                skirt.layer = 6;
                            }
                        }
                    }
                    else if (cType == CellType.Wall)
                    {
                        // Si alguna sala vecina en este layer tiene techo alto (ej. Galería 7.4m), extender el muro para cerrarla
                        float wallH = hCapa - 0.02f;
                        int[] wdx = { 1, -1, 0, 0 };
                        int[] wdz = { 0, 0, 1, -1 };
                        for (int wi = 0; wi < 4; wi++)
                        {
                            int wnx = x + wdx[wi];
                            int wnz = z + wdz[wi];
                            if (wnx < 0 || wnx >= mapWidth || wnz < 0 || wnz >= mapDepth) continue;
                            CellType wnc = gridPorLayer[l, wnx, wnz];
                            if (wnc == CellType.Floor || wnc == CellType.Door || wnc == CellType.Bridge)
                            {
                                BSPNode wn = GetNodeForCellInLayer(wnx, wnz, l);
                                if (wn != null && wn.roomHeight + slabThickness * 2f > wallH)
                                    wallH = wn.roomHeight + slabThickness * 2f;
                            }
                        }

                        GameObject wallObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        wallObj.name = $"Wall_L{l}_{x}_{z}";
                        wallObj.transform.position = new Vector3(x * cellSize, baseFloorY + (wallH * 0.5f) - slabThickness, z * cellSize);
                        wallObj.transform.localScale = new Vector3(cellSize, wallH, cellSize);
                        wallObj.transform.SetParent(levelParent.transform);
                        wallObj.GetComponent<Renderer>().sharedMaterial = ResolveOrientedWallMaterial(x, z, sharedWallMat, sharedFloorMat, sharedCeilingMat, l);
                        wallObj.isStatic = true;
                        wallObj.layer = 6;
                    }
                }
            }
        }

        // Construir columnas, zócalo de orientación (rodapié en el suelo real) y arquitectura específica por categoría de sala
        Material trimMat = GetOrCreateBaseboardMaterial();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null) continue;
            ConstruirZocaloOrientacion6D(n, trimMat);
            if (n.roomCategory == RoomCategory.ColumnasUniformes)
                ConstruirColumnasUniformes(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.ColumnasIrregulares)
                ConstruirColumnasIrregulares(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.Almacen)
                ConstruirPilaresAlmacen(n, sharedWallMat);
            else if (n.roomCategory == RoomCategory.Galeria)
                ConstruirArquitecturaGaleria(n, sharedFloorMat, sharedWallMat);
        }
    }

    /// <summary>
    /// Crea un rodapié/zócalo sutil alrededor del SUELO REAL de la sala según su orientación 6D,
    /// haciendo inmediatamente legible cuál es el suelo y cuál el techo al entrar a cualquier cuarto.
    /// </summary>
    void ConstruirZocaloOrientacion6D(BSPNode node, Material trimMat)
    {
        if (node == null || trimMat == null) return;
        RectInt r = node.room;
        Transform parent = node.staticContainer != null ? node.staticContainer.transform : levelParent.transform;
        float minX = (r.x - 0.48f) * cellSize;
        float maxX = (r.xMax - 0.52f) * cellSize;
        float minZ = (r.y - 0.48f) * cellSize;
        float maxZ = (r.yMax - 0.52f) * cellSize;
        float spanX = Mathf.Max(0.5f, maxX - minX);
        float spanZ = Mathf.Max(0.5f, maxZ - minZ);
        float spanY = Mathf.Max(1.0f, node.roomHeight - 0.08f);
        Vector3 roomCenter = new Vector3((minX + maxX) * 0.5f, node.floorElevation + node.roomHeight * 0.5f, (minZ + maxZ) * 0.5f);

        Vector3 grav = GravityEventManager.GetGravityVector(node.roomOrientation).normalized;
        Vector3 roomUp = -grav;
        float localH = Mathf.Abs(roomUp.y) > 0.5f ? node.roomHeight : (Mathf.Abs(roomUp.x) > 0.5f ? spanX : spanZ);
        float widthX = Mathf.Abs(roomUp.x) > 0.5f ? spanY : spanX;
        float depthZ = Mathf.Abs(roomUp.z) > 0.5f ? spanY : spanZ;

        GameObject trimRoot = new GameObject("Orientation_Baseboard");
        trimRoot.transform.SetParent(parent, false);
        trimRoot.transform.position = roomCenter + grav * (localH * 0.5f);
        trimRoot.transform.rotation = Quaternion.FromToRotation(Vector3.up, roomUp);

        float halfW = widthX * 0.5f;
        float halfD = depthZ * 0.5f;
        float trimH = 0.22f;
        float trimT = 0.08f;

        CreateTrimPiece(trimRoot.transform, "Trim_S", new Vector3(0f, trimH * 0.5f, -halfD), new Vector3(widthX, trimH, trimT), trimMat);
        CreateTrimPiece(trimRoot.transform, "Trim_N", new Vector3(0f, trimH * 0.5f, halfD), new Vector3(widthX, trimH, trimT), trimMat);
        CreateTrimPiece(trimRoot.transform, "Trim_W", new Vector3(-halfW, trimH * 0.5f, 0f), new Vector3(trimT, trimH, depthZ), trimMat);
        CreateTrimPiece(trimRoot.transform, "Trim_E", new Vector3(halfW, trimH * 0.5f, 0f), new Vector3(trimT, trimH, depthZ), trimMat);
    }

    void CreateTrimPiece(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat)
    {
        GameObject piece = GameObject.CreatePrimitive(PrimitiveType.Cube);
        piece.name = name;
        Destroy(piece.GetComponent<Collider>());
        piece.transform.SetParent(parent, false);
        piece.transform.localPosition = localPos;
        piece.transform.localScale = scale;
        piece.GetComponent<Renderer>().sharedMaterial = mat;
        piece.isStatic = true;
        piece.layer = 6;
    }

    void GetRoomCeilingSurface(BSPNode node, out Vector3 ceilingCenter, out Vector3 inwardNormal, out Bounds ceilingBounds, out Vector3 panelScale)
    {
        RectInt r = node.room;
        float minX = (r.x - 0.5f) * cellSize;
        float maxX = (r.xMax - 0.5f) * cellSize;
        float minZ = (r.y - 0.5f) * cellSize;
        float maxZ = (r.yMax - 0.5f) * cellSize;
        float minY = node.floorElevation;
        float maxY = node.floorElevation + node.roomHeight;
        float midX = (minX + maxX) * 0.5f;
        float midY = (minY + maxY) * 0.5f;
        float midZ = (minZ + maxZ) * 0.5f;
        float spanX = Mathf.Max(2f, maxX - minX - 1.5f);
        float spanY = Mathf.Max(2f, maxY - minY - 1.2f);
        float spanZ = Mathf.Max(2f, maxZ - minZ - 1.5f);

        inwardNormal = GravityEventManager.GetGravityVector(node.roomOrientation).normalized;
        panelScale = new Vector3(cellSize * 0.65f, 0.08f, cellSize * 0.65f);

        switch (node.roomOrientation)
        {
            case RoomGravityOrientation.DeCabeza:
                ceilingCenter = new Vector3(midX, minY + 0.04f, midZ);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(spanX, 0.5f, spanZ));
                break;
            case RoomGravityOrientation.Izquierda: // Suelo en minX, techo en maxX
                ceilingCenter = new Vector3(maxX - 0.04f, midY, midZ);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(0.5f, spanY, spanZ));
                break;
            case RoomGravityOrientation.Derecha: // Suelo en maxX, techo en minX
                ceilingCenter = new Vector3(minX + 0.04f, midY, midZ);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(0.5f, spanY, spanZ));
                break;
            case RoomGravityOrientation.Frente: // Suelo en maxZ, techo en minZ
                ceilingCenter = new Vector3(midX, midY, minZ + 0.04f);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(spanX, spanY, 0.5f));
                break;
            case RoomGravityOrientation.Detras: // Suelo en minZ, techo en maxZ
                ceilingCenter = new Vector3(midX, midY, maxZ - 0.04f);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(spanX, spanY, 0.5f));
                break;
            case RoomGravityOrientation.Normal:
            default:
                ceilingCenter = new Vector3(midX, maxY - 0.04f, midZ);
                ceilingBounds = new Bounds(ceilingCenter, new Vector3(spanX, 0.5f, spanZ));
                break;
        }
    }

    bool TrySnapCuadroToSolidCeiling(Vector3 desiredPos, Vector3 ceilingNormal, Bounds ceilingBounds, Vector3 panelScale, out Vector3 snappedPos)
    {
        snappedPos = desiredPos;
        Vector3 n = ceilingNormal.normalized;
        Quaternion panelRot = Quaternion.FromToRotation(Vector3.down, n);
        Vector3 right = panelRot * Vector3.right * (panelScale.x * 0.34f);
        Vector3 fwd = panelRot * Vector3.forward * (panelScale.z * 0.34f);
        Vector3[] cornerOffsets = { right + fwd, right - fwd, -right + fwd, -right - fwd };
        int roomMask = 1 << 6;

        for (int attempt = 0; attempt < 15; attempt++)
        {
            Vector3 cand = desiredPos;
            if (attempt > 0)
            {
                float margin = 0.75f;
                float cx = Mathf.Abs(n.x) > 0.5f ? desiredPos.x : Random.Range(ceilingBounds.min.x + margin, Mathf.Max(ceilingBounds.min.x + margin, ceilingBounds.max.x - margin));
                float cy = Mathf.Abs(n.y) > 0.5f ? desiredPos.y : Random.Range(ceilingBounds.min.y + margin, Mathf.Max(ceilingBounds.min.y + margin, ceilingBounds.max.y - margin));
                float cz = Mathf.Abs(n.z) > 0.5f ? desiredPos.z : Random.Range(ceilingBounds.min.z + margin, Mathf.Max(ceilingBounds.min.z + margin, ceilingBounds.max.z - margin));
                cand = new Vector3(cx, cy, cz);
            }

            Vector3 origin = cand + n * 0.45f;
            if (!Physics.Raycast(origin, -n, out RaycastHit centerHit, 0.95f, roomMask, QueryTriggerInteraction.Ignore))
                continue;

            bool allCornersSupported = true;
            for (int c = 0; c < 4; c++)
            {
                if (!Physics.Raycast(origin + cornerOffsets[c], -n, out RaycastHit cHit, 0.95f, roomMask, QueryTriggerInteraction.Ignore)
                    || Mathf.Abs(cHit.distance - centerHit.distance) > 0.25f)
                {
                    allCornersSupported = false;
                    break;
                }
            }

            if (allCornersSupported)
            {
                snappedPos = centerHit.point + n * 0.045f;
                return true;
            }
        }
        return false;
    }

    bool TryFindFirstDoorWorldPos(BSPNode node, out Vector3 doorPos)
    {
        doorPos = Vector3.zero;
        if (node == null) return false;

        if (usarGeneracion3DIsotropica && voxelGrid != null && node.hasRoom3D)
        {
            BoundsInt b = node.room3D;
            for (int y = b.y; y < b.yMax; y++)
            {
                for (int x = b.x; x < b.xMax; x++)
                {
                    if (b.z - 1 >= 0 && voxelGrid[x, y, b.z - 1] == CellType.Door)
                    { doorPos = new Vector3(x * cellSize, (y + 0.5f) * cellSize, (b.z - 0.5f) * cellSize); return true; }
                    if (b.zMax < isoSizeZ && voxelGrid[x, y, b.zMax] == CellType.Door)
                    { doorPos = new Vector3(x * cellSize, (y + 0.5f) * cellSize, (b.zMax - 0.5f) * cellSize); return true; }
                }
                for (int z = b.z; z < b.zMax; z++)
                {
                    if (b.x - 1 >= 0 && voxelGrid[b.x - 1, y, z] == CellType.Door)
                    { doorPos = new Vector3((b.x - 0.5f) * cellSize, (y + 0.5f) * cellSize, z * cellSize); return true; }
                    if (b.xMax < isoSizeX && voxelGrid[b.xMax, y, z] == CellType.Door)
                    { doorPos = new Vector3((b.xMax - 0.5f) * cellSize, (y + 0.5f) * cellSize, z * cellSize); return true; }
                }
            }
            for (int x = b.x; x < b.xMax; x++)
                for (int z = b.z; z < b.zMax; z++)
                {
                    if (b.y - 1 >= 0 && voxelGrid[x, b.y - 1, z] == CellType.Door)
                    { doorPos = new Vector3(x * cellSize, b.y * cellSize, z * cellSize); return true; }
                    if (b.yMax < isoSizeY && voxelGrid[x, b.yMax, z] == CellType.Door)
                    { doorPos = new Vector3(x * cellSize, b.yMax * cellSize, z * cellSize); return true; }
                }
            return false;
        }

        RectInt r = node.room;
        int l = node.layerIndex;
        float midY = node.floorElevation + node.roomHeight * 0.5f;

        for (int x = r.x; x < r.xMax; x++)
        {
            if (GetCellTypeAt(x, r.y - 1, l) == CellType.Door)
            { doorPos = new Vector3(x * cellSize, midY, (r.y - 0.5f) * cellSize); return true; }
            if (GetCellTypeAt(x, r.yMax, l) == CellType.Door)
            { doorPos = new Vector3(x * cellSize, midY, (r.yMax - 0.5f) * cellSize); return true; }
        }
        for (int z = r.y; z < r.yMax; z++)
        {
            if (GetCellTypeAt(r.x - 1, z, l) == CellType.Door)
            { doorPos = new Vector3((r.x - 0.5f) * cellSize, midY, z * cellSize); return true; }
            if (GetCellTypeAt(r.xMax, z, l) == CellType.Door)
            { doorPos = new Vector3((r.xMax - 0.5f) * cellSize, midY, z * cellSize); return true; }
        }
        return false;
    }

    void ConstruirPilaresAlmacen(BSPNode node, Material colMat)
    {
        RectInt r = node.room;
        Transform parent = node.staticContainer != null ? node.staticContainer.transform : levelParent.transform;
        float minX = (r.x - 0.5f) * cellSize;
        float maxX = (r.xMax - 0.5f) * cellSize;
        float minZ = (r.y - 0.5f) * cellSize;
        float maxZ = (r.yMax - 0.5f) * cellSize;
        float floorY = node.floorElevation;
        float roomH = node.roomHeight;
        int pillarCount = Random.Range(2, 5);
        float thickness = 1.05f;

        // Respetar el eje suelo<->techo de la orientación real de la sala
        bool alongX = node.roomOrientation == RoomGravityOrientation.Izquierda || node.roomOrientation == RoomGravityOrientation.Derecha;
        bool alongZ = node.roomOrientation == RoomGravityOrientation.Frente || node.roomOrientation == RoomGravityOrientation.Detras;

        for (int i = 0; i < pillarCount; i++)
        {
            int cx = r.x + Random.Range(1, Mathf.Max(2, r.width - 1));
            int cz = r.y + Random.Range(1, Mathf.Max(2, r.height - 1));
            Vector2Int cell = new Vector2Int(cx, cz);
            if (pillarCells.Contains(cell) || EsCeldaDeConexionVertical(cx, cz, node, true)) continue;
            pillarCells.Add(cell);

            if (alongX)
            {
                float py = floorY + Random.Range(1.2f, Mathf.Max(1.4f, roomH - 1.2f));
                SpawnFaceToFaceColumn(parent, $"AlmacenPillar_X_{i}",
                    new Vector3((minX + maxX) * 0.5f, py, cz * cellSize),
                    new Vector3(maxX - minX, thickness, thickness), colMat);
            }
            else if (alongZ)
            {
                float py = floorY + Random.Range(1.2f, Mathf.Max(1.4f, roomH - 1.2f));
                SpawnFaceToFaceColumn(parent, $"AlmacenPillar_Z_{i}",
                    new Vector3(cx * cellSize, py, (minZ + maxZ) * 0.5f),
                    new Vector3(thickness, thickness, maxZ - minZ), colMat);
            }
            else
            {
                SpawnFaceToFaceColumn(parent, $"AlmacenPillar_Y_{i}",
                    new Vector3(cx * cellSize, floorY + roomH * 0.5f, cz * cellSize),
                    new Vector3(thickness, roomH, thickness), colMat);
            }
        }
    }

    void ConstruirArquitecturaGaleria(BSPNode node, Material floorMat, Material colMat)
    {
        RectInt r = node.room;
        Transform parent = node.staticContainer != null ? node.staticContainer.transform : levelParent.transform;
        float minX = (r.x - 0.5f) * cellSize;
        float maxX = (r.xMax - 0.5f) * cellSize;
        float minZ = (r.y - 0.5f) * cellSize;
        float maxZ = (r.yMax - 0.5f) * cellSize;
        float floorY = node.floorElevation;
        float roomH = node.roomHeight;
        Vector3 roomCenter = new Vector3((minX + maxX) * 0.5f, floorY + roomH * 0.5f, (minZ + maxZ) * 0.5f);

        // Construir la galería en un contenedor orientado al suelo real de la sala (funciona en las 6 orientaciones)
        Vector3 grav = GravityEventManager.GetGravityVector(node.roomOrientation).normalized;
        Vector3 roomUp = -grav;
        Quaternion orientRot = Quaternion.FromToRotation(Vector3.up, roomUp);

        // Calcular dimensiones locales (ancho, alto, profundidad) en el marco orientado
        float spanX = maxX - minX;
        float spanZ = maxZ - minZ;
        float localH = Mathf.Abs(roomUp.y) > 0.5f ? roomH : (Mathf.Abs(roomUp.x) > 0.5f ? spanX : spanZ);
        float localW = Mathf.Abs(roomUp.x) > 0.5f ? roomH : spanX;
        float localD = Mathf.Abs(roomUp.z) > 0.5f ? roomH : spanZ;

        // Punto base en el centro del suelo real de la sala
        Vector3 realFloorCenter = roomCenter + grav * (localH * 0.5f);
        GameObject galRoot = new GameObject("Galeria_Arquitectura_6D");
        galRoot.transform.SetParent(parent, false);
        galRoot.transform.position = realFloorCenter;
        galRoot.transform.rotation = orientRot;

        bool esGigante = localH >= 9f || localW >= 24f || localD >= 24f;
        float platH = esGigante ? Mathf.Clamp(localH * 0.30f, 2.8f, 4.0f) : Mathf.Clamp(localH * 0.34f, 1.8f, 2.6f);
        float platW = esGigante ? Mathf.Clamp(localW * 0.36f, 6.0f, 11.5f) : Mathf.Clamp(localW * 0.34f, 3.6f, 7.5f);
        float platD = esGigante ? Mathf.Clamp(localD * 0.34f, 5.5f, 10.5f) : Mathf.Clamp(localD * 0.32f, 3.2f, 6.5f);

        // Posicionar la plataforma cerca de la primera entrada real detectada (en coordenadas locales de galRoot)
        Vector3 platLocalPos = new Vector3(-platW * 0.2f, platH, 0f);
        if (TryFindFirstDoorWorldPos(node, out Vector3 doorWorld))
        {
            Vector3 doorLocal = galRoot.transform.InverseTransformPoint(doorWorld);
            float maxOffX = Mathf.Max(0.5f, localW * 0.5f - platW * 0.5f - 1.2f);
            float maxOffZ = Mathf.Max(0.5f, localD * 0.5f - platD * 0.5f - 1.2f);
            platLocalPos = new Vector3(
                Mathf.Clamp(doorLocal.x * 0.55f, -maxOffX, maxOffX),
                platH,
                Mathf.Clamp(doorLocal.z * 0.55f, -maxOffZ, maxOffZ));
        }

        // 1. Plataforma elevada con 4 soportes firmes hacia el suelo real
        GameObject plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
        plat.name = "Galeria_Plataforma";
        plat.transform.SetParent(galRoot.transform, false);
        plat.transform.localPosition = platLocalPos;
        plat.transform.localScale = new Vector3(platW, 0.26f, platD);
        plat.GetComponent<Renderer>().sharedMaterial = floorMat;
        plat.isStatic = true;
        plat.layer = 6;

        float lx = platW * 0.44f;
        float lz = platD * 0.44f;
        Vector3[] legOffsets = {
            new Vector3(-lx, -platH * 0.5f, -lz),
            new Vector3( lx, -platH * 0.5f, -lz),
            new Vector3(-lx, -platH * 0.5f,  lz),
            new Vector3( lx, -platH * 0.5f,  lz)
        };
        for (int li = 0; li < 4; li++)
        {
            GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leg.name = $"Galeria_Soporte_{li}";
            leg.transform.SetParent(galRoot.transform, false);
            leg.transform.localPosition = platLocalPos + legOffsets[li];
            leg.transform.localScale = new Vector3(0.36f, platH, 0.36f);
            leg.GetComponent<Renderer>().sharedMaterial = colMat;
            leg.isStatic = true;
            leg.layer = 6;
        }

        // 2. Pseudo-escaleras (5 a 8 peldaños según la altura de la plataforma)
        int steps = esGigante ? 8 : 5;
        float stepH = platH / steps;
        float stepDepth = 0.72f;
        float stairDir = (platLocalPos.x <= 0f) ? 1f : -1f;
        Vector3 stairBase = platLocalPos + new Vector3(stairDir * (platW * 0.5f + stepDepth * 0.5f), -platH, 0f);
        for (int s = 0; s < steps; s++)
        {
            float h = stepH * (s + 1);
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = $"Galeria_Peldano_{s}";
            step.transform.SetParent(galRoot.transform, false);
            step.transform.localPosition = stairBase + new Vector3(stairDir * (steps - 1 - s) * stepDepth, h * 0.5f, 0f);
            step.transform.localScale = new Vector3(stepDepth, h, Mathf.Min(2.4f, platD * 0.7f));
            step.GetComponent<Renderer>().sharedMaterial = floorMat;
            step.isStatic = true;
            step.layer = 6;
        }

        // 3. Pilares auxiliares cerca de la subida para auxiliarse al escalar
        int auxPillars = esGigante ? Random.Range(4, 7) : Random.Range(2, 4);
        for (int i = 0; i < auxPillars; i++)
        {
            float px = Mathf.Clamp(stairBase.x + stairDir * (i * 1.6f), -localW * 0.42f, localW * 0.42f);
            float pz = (i % 2 == 0 ? 1f : -1f) * Mathf.Min(localD * 0.36f, platD * 0.5f + 1.4f);
            GameObject aux = GameObject.CreatePrimitive(PrimitiveType.Cube);
            aux.name = $"GaleriaPillar_{i}";
            aux.transform.SetParent(galRoot.transform, false);
            aux.transform.localPosition = new Vector3(px, localH * 0.5f, pz);
            aux.transform.localScale = new Vector3(0.9f, localH, 0.9f);
            aux.GetComponent<Renderer>().sharedMaterial = colMat;
            aux.isStatic = true;
            aux.layer = 6;
        }
    }

    void ConstruirColumnasUniformes(BSPNode node, Material colMat)
    {
        RectInt r = node.room;
        Transform parent = node.staticContainer != null ? node.staticContainer.transform : levelParent.transform;
        float floorY = node.floorElevation;
        float roomH = node.roomHeight;
        float minX = (r.x - 0.5f) * cellSize;
        float maxX = (r.xMax - 0.5f) * cellSize;
        float minZ = (r.y - 0.5f) * cellSize;
        float maxZ = (r.yMax - 0.5f) * cellSize;
        float spanX = maxX - minX;
        float spanZ = maxZ - minZ;
        // Columnas GRANDES en salas medianas (1.3m - 1.9m de grosor)
        float thickness = Mathf.Clamp(cellSize * 0.75f, 1.3f, 1.9f);

        // Una sola orientación para todas las columnas de la sala (de una cara a la cara opuesta según el eje del techo)
        int axis = 0; // 0 = Y (suelo<->techo), 1 = X (oeste<->este), 2 = Z (sur<->norte)
        int ceilingSign = 1; // +1 = cara positiva es el techo, -1 = cara negativa es el techo
        switch (node.roomOrientation)
        {
            case RoomGravityOrientation.DeCabeza: axis = 0; ceilingSign = -1; break;
            case RoomGravityOrientation.Izquierda: axis = 1; ceilingSign = 1; break;
            case RoomGravityOrientation.Derecha: axis = 1; ceilingSign = -1; break;
            case RoomGravityOrientation.Frente: axis = 2; ceilingSign = -1; break;
            case RoomGravityOrientation.Detras: axis = 2; ceilingSign = 1; break;
            default: axis = 0; ceilingSign = 1; break;
        }

        // Generar hasta 6 posiciones espaciadas uniformemente en el plano perpendicular al eje
        int created = 0;
        int gridA = 3;
        int gridB = 2;
        for (int ia = 0; ia < gridA && created < 6; ia++)
        {
            float fa = (ia + 1f) / (gridA + 1f);
            for (int ib = 0; ib < gridB && created < 6; ib++)
            {
                float fb = (ib + 1f) / (gridB + 1f);

                // Estado aleatorio: Completa (50%), Partida pegada al techo (25%), Faltante (25%)
                float stateRoll = Random.value;
                if (stateRoll < 0.25f) continue;
                bool isSplit = stateRoll < 0.50f;
                float lengthRatio = isSplit ? Random.Range(0.45f, 0.72f) : 1f;

                Vector3 colPos;
                Vector3 colScale;
                if (axis == 0) // Suelo <-> Techo
                {
                    float len = roomH * lengthRatio;
                    float yPos = ceilingSign > 0 ? (floorY + roomH - len * 0.5f) : (floorY + len * 0.5f);
                    colPos = new Vector3(Mathf.Lerp(minX + 1.5f, maxX - 1.5f, fa), yPos, Mathf.Lerp(minZ + 1.5f, maxZ - 1.5f, fb));
                    colScale = new Vector3(thickness, len, thickness);
                }
                else if (axis == 1) // Cara Oeste <-> Cara Este
                {
                    float len = spanX * lengthRatio;
                    float xPos = ceilingSign > 0 ? (maxX - len * 0.5f) : (minX + len * 0.5f);
                    colPos = new Vector3(xPos, Mathf.Lerp(floorY + 1.1f, floorY + roomH - 1.1f, fb), Mathf.Lerp(minZ + 1.5f, maxZ - 1.5f, fa));
                    colScale = new Vector3(len, thickness, thickness);
                }
                else // Cara Sur <-> Cara Norte
                {
                    float len = spanZ * lengthRatio;
                    float zPos = ceilingSign > 0 ? (maxZ - len * 0.5f) : (minZ + len * 0.5f);
                    colPos = new Vector3(Mathf.Lerp(minX + 1.5f, maxX - 1.5f, fa), Mathf.Lerp(floorY + 1.1f, floorY + roomH - 1.1f, fb), zPos);
                    colScale = new Vector3(thickness, thickness, len);
                }

                GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cube);
                col.name = isSplit ? $"UniformCol_Split_{created}" : $"UniformCol_Full_{created}";
                col.transform.SetParent(parent, false);
                col.transform.position = colPos;
                col.transform.localScale = colScale;
                col.GetComponent<Renderer>().sharedMaterial = colMat;
                col.isStatic = true;
                col.layer = 6;
                created++;
            }
        }
    }

    void ConstruirColumnasIrregulares(BSPNode node, Material colMat)
    {
        RectInt r = node.room;
        Transform parent = node.staticContainer != null ? node.staticContainer.transform : levelParent.transform;
        float floorY = node.floorElevation;
        float roomH = node.roomHeight;
        float minX = (r.x - 0.5f) * cellSize;
        float maxX = (r.xMax - 0.5f) * cellSize;
        float minZ = (r.y - 0.5f) * cellSize;
        float maxZ = (r.yMax - 0.5f) * cellSize;
        float spanX = maxX - minX;
        float spanZ = maxZ - minZ;

        // Grosor GRANDE dependiente del tamaño de la habitación (1.1m - 2.1m)
        float minDim = Mathf.Min(r.width, r.height);
        float thickness = Mathf.Clamp(minDim * 0.22f, 1.1f, 2.1f);
        float minGap = 1.15f; // Espacio garantizado entre columnas incluso entre ejes distintos (X, Y, Z)
        int maxCols = Random.Range(3, 8); // Máximo 7 columnas

        List<Bounds> usedBounds3D = new List<Bounds>();

        int created = 0;
        int attempts = 0;
        while (created < maxCols && attempts < 80)
        {
            attempts++;
            int axis = Random.Range(0, 3); // 0 = Y (suelo<->techo), 1 = X (oeste<->este), 2 = Z (sur<->norte)

            Vector3 colPos;
            Vector3 colScale;
            string colName;
            if (axis == 0)
            {
                float px = Random.Range(minX + 1.5f, maxX - 1.5f);
                float pz = Random.Range(minZ + 1.5f, maxZ - 1.5f);
                colPos = new Vector3(px, floorY + roomH * 0.5f, pz);
                colScale = new Vector3(thickness, roomH, thickness);
                colName = $"IrregularCol_Y_{created}";
            }
            else if (axis == 1)
            {
                float py = Random.Range(floorY + 1.1f, floorY + roomH - 1.1f);
                float pz = Random.Range(minZ + 1.5f, maxZ - 1.5f);
                colPos = new Vector3((minX + maxX) * 0.5f, py, pz);
                colScale = new Vector3(spanX, thickness, thickness);
                colName = $"IrregularCol_X_{created}";
            }
            else
            {
                float px = Random.Range(minX + 1.5f, maxX - 1.5f);
                float py = Random.Range(floorY + 1.1f, floorY + roomH - 1.1f);
                colPos = new Vector3(px, py, (minZ + maxZ) * 0.5f);
                colScale = new Vector3(thickness, thickness, spanZ);
                colName = $"IrregularCol_Z_{created}";
            }

            Bounds candidatePadded = new Bounds(colPos, colScale + Vector3.one * (minGap * 2f));
            bool overlapsAny = false;
            for (int b = 0; b < usedBounds3D.Count; b++)
            {
                if (usedBounds3D[b].Intersects(candidatePadded)) { overlapsAny = true; break; }
            }
            if (overlapsAny) continue;

            usedBounds3D.Add(new Bounds(colPos, colScale));
            SpawnFaceToFaceColumn(parent, colName, colPos, colScale, colMat);
            created++;
        }
    }

    bool IsTooClose2D(List<Vector2> list, Vector2 candidate, float minDist)
    {
        float minSq = minDist * minDist;
        for (int i = 0; i < list.Count; i++)
            if ((list[i] - candidate).sqrMagnitude < minSq) return true;
        return false;
    }

    void SpawnFaceToFaceColumn(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject col = GameObject.CreatePrimitive(PrimitiveType.Cube);
        col.name = name;
        col.transform.SetParent(parent, false);
        col.transform.position = pos;
        col.transform.localScale = scale;
        col.GetComponent<Renderer>().sharedMaterial = mat;
        col.isStatic = true;
        col.layer = 6;
    }

    int GetEntranceCount(BSPNode node)
    {
        RectInt r = node.room;
        int count = 0;

        // Borde Inferior (y)
        bool inDoor = false;
        for(int x = r.x; x < r.x + r.width; x++) {
            if (x >= 0 && x < mapWidth && r.y >= 0 && r.y < mapDepth && grid[x, r.y] == CellType.Door) {
                if (!inDoor) { count++; inDoor = true; }
            } else inDoor = false;
        }

        // Borde Superior (y + height - 1)
        inDoor = false;
        for(int x = r.x; x < r.x + r.width; x++) {
            if (x >= 0 && x < mapWidth && r.y + r.height - 1 >= 0 && r.y + r.height - 1 < mapDepth && grid[x, r.y + r.height - 1] == CellType.Door) {
                if (!inDoor) { count++; inDoor = true; }
            } else inDoor = false;
        }

        // Borde Izquierdo (x)
        inDoor = false;
        for(int z = r.y; z < r.y + r.height; z++) {
            if (z >= 0 && z < mapDepth && r.x >= 0 && r.x < mapWidth && grid[r.x, z] == CellType.Door) {
                if (!inDoor) { count++; inDoor = true; }
            } else inDoor = false;
        }

        // Borde Derecho (x + width - 1)
        inDoor = false;
        for(int z = r.y; z < r.y + r.height; z++) {
            if (z >= 0 && z < mapDepth && r.x + r.width - 1 >= 0 && r.x + r.width - 1 < mapWidth && grid[r.x + r.width - 1, z] == CellType.Door) {
                if (!inDoor) { count++; inDoor = true; }
            } else inDoor = false;
        }

        return count;
    }

    /// <summary>
    /// Reposiciona al jugador de forma segura en el centro del Start Room sobre el suelo firme.
    /// </summary>
    public void RepositionPlayerToStartRoom()
    {
        if (startRoom == null) return;
        RectInt sr = startRoom.room;
        Vector3 roomMid = new Vector3(
            (sr.x + (sr.width - 1) / 2f) * cellSize,
            startRoom.floorElevation + startRoom.roomHeight * 0.5f,
            (sr.y + (sr.height - 1) / 2f) * cellSize
        );
        // Ubicar al jugador sobre el suelo real de la orientación aleatoria de startRoom
        Vector3 grav = GravityEventManager.GetGravityVector(startRoom.roomOrientation).normalized;
        float halfSpan = Mathf.Abs(grav.y) > 0.5f
            ? startRoom.roomHeight * 0.5f
            : (Mathf.Abs(grav.x) > 0.5f ? sr.width * cellSize * 0.5f : sr.height * cellSize * 0.5f);
        Vector3 playerSpawnCenter = roomMid + grav * Mathf.Max(0f, halfSpan - 1.2f);

        GameObject player = GameObject.FindGameObjectWithTag("Player");
        if (player != null)
        {
            SimplePlayerController spc = player.GetComponent<SimplePlayerController>();
            if (spc != null)
            {
                spc.TeleportTo(playerSpawnCenter);
            }
            else
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.position = playerSpawnCenter;
                Physics.SyncTransforms();
                if (cc != null) cc.enabled = true;
            }
        }

        // El jugador comparte la orientación de la sala segura elegida como spawn
        if (GravityEventManager.Instance != null)
        {
            GravityEventManager.Instance.SetBaseOrientationSilent(startRoom.roomOrientation);
        }
        else if (player != null)
        {
            SimplePlayerController spcOrient = player.GetComponent<SimplePlayerController>();
            if (spcOrient != null) spcOrient.SetGravityOrientation(startRoom.roomOrientation);
        }

        // Actualizar el gestor de renderizado dinámico con la nueva posición del jugador
        if (DynamicLevelRenderer.Instance != null)
        {
            DynamicLevelRenderer.Instance.LocatePlayerAndCamera();
            DynamicLevelRenderer.Instance.RefreshVisibility();
        }
    }

    /// <summary>
    /// NUEVO PROCEDIMIENTO 3D (Fase 2): Posiciona tanto el Start Room como el End Room
    /// aleatoriamente al inicio en la misma capa base (Layer 1, Y=0), garantizando que sean Final Rooms fijos,
    /// sin solapamiento destructivo y con una distancia de separación adecuada para generar el nivel entre ellos.
    /// </summary>
    void EscogerStartEndRoomsAleatorios()
    {
        int margen = 3;

        // 1. Elegir Start Room (Lobby amplio y abierto para spawn)
        int startW = Random.Range(6, 9);
        int startD = Random.Range(6, 9);
        int maxStartX = Mathf.Max(margen + 1, mapWidth - startW - margen);
        int maxStartZ = Mathf.Max(margen + 1, mapDepth - startD - margen);

        int startX = Random.Range(margen, maxStartX);
        int startZ = Random.Range(margen, maxStartZ);

        startRoom = new BSPNode
        {
            space = new RectInt(startX - 1, startZ - 1, startW + 2, startD + 2),
            room = new RectInt(startX, startZ, startW, startD),
            layerIndex = 0,
            floorElevation = 0f,
            roomHeight = 3.8f,
            archetype = RoomArchetype.SafeRoom,
            structureType = RoomStructureType.FinalRoom
        };

        // 2. Elegir End Room (Final Room fijo de meta)
        int endW = Random.Range(tamanoMinimoRectangulo, Mathf.Min(tamanoMaximoRectangulo, 6) + 1);
        int endD = Random.Range(tamanoMinimoRectangulo, Mathf.Min(tamanoMaximoRectangulo, 6) + 1);
        float minSeparacion = Mathf.Max(8f, Mathf.Min(mapWidth, mapDepth) * distanciaMinimaStartEnd);

        int bestEndX = margen;
        int bestEndZ = margen;
        float bestDist = -1f;

        // Intentar hasta 60 posiciones aleatorias que respeten la distancia y no se solapen
        bool posicionValida = false;
        for (int intento = 0; intento < 60; intento++)
        {
            int testX = Random.Range(margen, Mathf.Max(margen + 1, mapWidth - endW - margen));
            int testZ = Random.Range(margen, Mathf.Max(margen + 1, mapDepth - endD - margen));
            RectInt testRect = new RectInt(testX, testZ, endW, endD);

            // Validar que no se solape con startRoom (con margen extra de 2 celdas de separación)
            RectInt startMarginRect = new RectInt(startX - 2, startZ - 2, startW + 4, startD + 4);
            if (testRect.Overlaps(startMarginRect)) continue;

            float dist = Vector2.Distance(
                new Vector2(startX + startW * 0.5f, startZ + startD * 0.5f),
                new Vector2(testX + endW * 0.5f, testZ + endD * 0.5f)
            );

            if (dist > bestDist)
            {
                bestDist = dist;
                bestEndX = testX;
                bestEndZ = testZ;
            }

            if (dist >= minSeparacion)
            {
                bestEndX = testX;
                bestEndZ = testZ;
                posicionValida = true;
                break;
            }
        }

        if (!posicionValida)
        {
            // Ubicar en la esquina más lejana a startRoom
            int cornerX = (startX > mapWidth / 2) ? margen : mapWidth - endW - margen;
            int cornerZ = (startZ > mapDepth / 2) ? margen : mapDepth - endD - margen;
            bestEndX = Mathf.Clamp(cornerX, margen, mapWidth - endW - margen);
            bestEndZ = Mathf.Clamp(cornerZ, margen, mapDepth - endD - margen);
        }

        endRoom = new BSPNode
        {
            space = new RectInt(bestEndX - 1, bestEndZ - 1, endW + 2, endD + 2),
            room = new RectInt(bestEndX, bestEndZ, endW, endD),
            layerIndex = 0,
            floorElevation = 0f,
            roomHeight = 3.8f,
            archetype = RoomArchetype.SafeRoom,
            structureType = RoomStructureType.FinalRoom
        };

        // 3. Registrar ambos cuartos especiales
        leafNodes.Add(startRoom);
        leafNodes.Add(endRoom);

        // 4. Marcar celdas de suelo en la grilla para ambos cuartos
        MarcarHabitacionEnGrilla(startRoom.room);
        MarcarHabitacionEnGrilla(endRoom.room);

        // 5. Posicionar de inmediato al jugador en el centro de Start Room
        RepositionPlayerToStartRoom();

        Debug.Log($"<b>[Generación 3D - Fase 2]</b> Start Room ({startX},{startZ} [{startW}x{startD}]) y End Room ({bestEndX},{bestEndZ} [{endW}x{endD}]) posicionados al inicio en Layer 1 (Y=0). Distancia={Vector2.Distance(new Vector2(startX,startZ), new Vector2(bestEndX,bestEndZ)):F1} celdas.");
    }

    /// <summary>
    /// Determina la capa vertical (Layer 1 .. N) de un nuevo cuarto dependiendo del layer de su cuarto raíz/padre.
    /// Garantiza de forma estricta que jamás supere la cantidad máxima de layers configurada (maxLayers).
    /// </summary>
    int DeterminarLayerHijo(int layerPadre)
    {
        if (maxLayers <= 1) return 0;

        int targetLayer = layerPadre;
        float r = Random.value;
        // Reducción drástica de saltos de capa: 80% de las habitaciones permanecen en el mismo layer
        // Solo un 10% sube 1 piso y 10% baja 1 piso de forma controlada y gradual
        if (r < 0.10f)
        {
            targetLayer = layerPadre + 1; // Subir un piso
        }
        else if (r < 0.20f)
        {
            targetLayer = layerPadre - 1; // Bajar un piso
        }
        else
        {
            targetLayer = layerPadre; // Mismo layer
        }

        // REGLA ESTRICTA: No existe forma en que un cuarto supere la cantidad máxima de layers
        return Mathf.Clamp(targetLayer, 0, maxLayers - 1);
    }

    /// <summary>
    /// Comprueba si una celda (x, z) corresponde a la abertura/entrada de una conexión vertical.
    /// Si esParaSuelo es true, comprueba si debe omitirse el suelo en el cuarto superior para no tapar la rampa.
    /// Si esParaSuelo es false, comprueba si debe omitirse el techo en el cuarto inferior para no chocar con la rampa.
    /// </summary>
    bool EsCeldaDeConexionVertical(int x, int z, BSPNode node, bool esParaSuelo = false)
    {
        if (conexionesVerticales == null || conexionesVerticales.Count == 0) return false;
        Vector2Int p = new Vector2Int(x, z);
        foreach (var cv in conexionesVerticales)
        {
            if (cv.zonaEntrada.Contains(p))
            {
                if (esParaSuelo && (node == null || cv.cuartoSuperior == node || (node.floorElevation >= cv.cuartoSuperior.floorElevation - 0.5f)))
                    return true;
                if (!esParaSuelo && (node == null || cv.cuartoInferior == node || (node.floorElevation <= cv.cuartoInferior.floorElevation + 0.5f)))
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Crea una conexión navegable vertical entre un cuarto inferior y uno superior SOLO si el cuarto superior
    /// se superpone realmente encima del inferior (al menos 2x2 celdas). Devuelve false si no es candidato válido.
    /// </summary>
    bool CrearConexionVerticalEntreCuartos(BSPNode a, BSPNode b)
    {
        BSPNode bajo = (a.floorElevation <= b.floorElevation) ? a : b;
        BSPNode alto = (a.floorElevation > b.floorElevation) ? a : b;

        // Validar que realmente exista un cuarto encima del cuarto inferior (solapamiento 2D >= 2x2 celdas)
        int overlapMinX = Mathf.Max(bajo.room.x, alto.room.x);
        int overlapMaxX = Mathf.Min(bajo.room.xMax, alto.room.xMax);
        int overlapMinZ = Mathf.Max(bajo.room.y, alto.room.y);
        int overlapMaxZ = Mathf.Min(bajo.room.yMax, alto.room.yMax);
        int overlapW = overlapMaxX - overlapMinX;
        int overlapD = overlapMaxZ - overlapMinZ;

        if (overlapW < 2 || overlapD < 2)
        {
            return false;
        }

        // 1. Tamaño aleatorio de la entrada vertical estrictamente dentro del solapamiento real
        int maxW = Mathf.Clamp(overlapW, 2, tamanoMaximoEntradaVertical);
        int maxD = Mathf.Clamp(overlapD, 2, tamanoMaximoEntradaVertical);
        int minW = Mathf.Clamp(tamanoMinimoEntradaVertical, 2, maxW);
        int minD = Mathf.Clamp(tamanoMinimoEntradaVertical, 2, maxD);

        int entradaW = Random.Range(minW, maxW + 1);
        int entradaD = Random.Range(minD, maxD + 1);

        // 2. Posición de la entrada vertical garantizada dentro del área compartida entre ambos cuartos
        int entradaX = Random.Range(overlapMinX, overlapMaxX - entradaW + 1);
        int entradaZ = Random.Range(overlapMinZ, overlapMaxZ - entradaD + 1);

        RectInt zonaEntrada = new RectInt(entradaX, entradaZ, entradaW, entradaD);

        // 3. Registrar conexión vertical
        ConexionVertical cv = new ConexionVertical
        {
            cuartoInferior = bajo,
            cuartoSuperior = alto,
            zonaEntrada = zonaEntrada,
            anchoRampa = Mathf.Clamp(entradaW * cellSize * 0.8f, 1.8f, 3.2f)
        };
        conexionesVerticales.Add(cv);

        // 4. Marcar celdas de la entrada como transitables en la grilla
        for (int x = zonaEntrada.x; x < zonaEntrada.xMax; x++)
        {
            for (int z = zonaEntrada.y; z < zonaEntrada.yMax; z++)
            {
                if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                {
                    grid[x, z] = CellType.Door;
                }
            }
        }

        // 5. Trazar pasillos de enlace conectando el centro de la habitación baja con la entrada y la alta
        Vector2Int cBajo = new Vector2Int(bajo.room.x + bajo.room.width / 2, bajo.room.y + bajo.room.height / 2);
        Vector2Int cEntrada = new Vector2Int(zonaEntrada.x + zonaEntrada.width / 2, zonaEntrada.y + zonaEntrada.height / 2);
        Vector2Int cAlto = new Vector2Int(alto.room.x + alto.room.width / 2, alto.room.y + alto.room.height / 2);

        CarveCorridor(cBajo.x, cEntrada.x, cBajo.y, true);
        CarveCorridor(cBajo.y, cEntrada.y, cEntrada.x, false);
        CarveCorridor(cEntrada.x, cAlto.x, cEntrada.y, true);
        CarveCorridor(cEntrada.y, cAlto.y, cAlto.x, false);

        Debug.Log($"<b>[Conexión Vertical 3D]</b> Entre {bajo.room} (Layer {bajo.layerIndex + 1}) y {alto.room} (Layer {alto.layerIndex + 1}). Entrada en ({entradaX}, {entradaZ}) de tamaño {entradaW}x{entradaD}.");
        return true;
    }

    /// <summary>
    /// Instancia físicamente las rampas inclinadas entre pisos y las rampitas suaves en micro-desniveles del mismo layer.
    /// </summary>
    void ConstruirConexionesVerticalesFisicas()
    {
        if (usarGeneracion3DVolumetrica) return;
        Material matRampa = Resources.Load<Material>("Materials/Arquitectura3D_Rampa");
        if (matRampa == null) matRampa = floorMaterial != null ? floorMaterial : wallMaterial;

        // 1. Construir rampas grandes entre capas principales (si existen)
        if (conexionesVerticales != null)
        {
            foreach (var cv in conexionesVerticales)
            {
                if (cv.cuartoInferior == null || cv.cuartoSuperior == null) continue;

                // Las rampas conectan ambas capas y deben pertenecer a levelParent para que nunca sean destruidas/ocultadas por culling
                Transform parent = levelParent.transform;

                // Punto bajo: en el centro de la zona de entrada en la capa inferior
                Vector3 pBajo = new Vector3(
                    (cv.zonaEntrada.x + cv.zonaEntrada.width * 0.5f) * cellSize,
                    cv.cuartoInferior.floorElevation,
                    (cv.zonaEntrada.y + cv.zonaEntrada.height * 0.5f) * cellSize
                );

                // Punto alto: hacia el interior de la habitación superior
                Vector3 pAlto = new Vector3(
                    (cv.cuartoSuperior.room.center.x) * cellSize,
                    cv.cuartoSuperior.floorElevation,
                    (cv.cuartoSuperior.room.center.y) * cellSize
                );

                // Evitar que la rampa sea excesivamente larga limitando la distancia horizontal
                Vector3 offsetHoriz = pAlto - pBajo;
                offsetHoriz.y = 0f;
                float maxDistRampa = Mathf.Max(cv.zonaEntrada.width, cv.zonaEntrada.height) * cellSize * 2.2f;
                if (offsetHoriz.magnitude > maxDistRampa && offsetHoriz.sqrMagnitude > 0.01f)
                {
                    pAlto = pBajo + offsetHoriz.normalized * maxDistRampa + Vector3.up * (cv.cuartoSuperior.floorElevation - cv.cuartoInferior.floorElevation);
                }
                else
                {
                    pAlto.y = cv.cuartoSuperior.floorElevation;
                }

                // Construir la rampa navegable
                Procedural3DArchitecture.CrearRampa(parent, pBajo, pAlto, cv.anchoRampa, matRampa, true);
            }
        }

        // 2. Construir pequeñas rampitas de unión en micro-desniveles del mismo piso
        if (rampitasDeUnion != null)
        {
            foreach (var r in rampitasDeUnion)
            {
                // Emparentar a levelParent para que las rampas de conexión entre cuartos nunca se oculten por culling
                Transform parent = levelParent != null ? levelParent.transform : (r.parent != null ? r.parent : transform);
                Procedural3DArchitecture.CrearRampa(parent, r.inicio, r.fin, r.ancho, matRampa, false);
            }
        }
    }

    /// <summary>
    /// Genera el nivel como un árbol jerárquico (Tree Expansion) a partir de la Start Room sin requerir un cuarto de meta final.
    /// El tronco principal se expande orgánicamente a través del mapa, y a partir de este se expanden ramas secundarias
    /// y sub-ramas con capas de 1..N Layers, micro-desniveles con rampitas y grosores aleatorios por partición.
    /// </summary>
    void GenerarNivelMismaCapaRectangulosConsecutivos()
    {
        int margen = 2;
        startRoom.treeDepth = 0;
        startRoom.branchDepth = 0;
        startRoom.isTrunk = true;

        List<BSPNode> cadenaPrincipal = new List<BSPNode> { startRoom };
        BSPNode habitacionActual = startRoom;

        // Longitud del tronco principal que recorre el mapa
        int maxPasos = Mathf.Clamp((mapWidth + mapDepth) / 4, 18, 45);
        int pasos = 0;

        // Dirección preferida de exploración hacia el centro o cuadrante opuesto
        Vector2 centro = new Vector2(mapWidth * 0.5f, mapDepth * 0.5f);
        Vector2 posActualV2 = new Vector2(startRoom.room.center.x, startRoom.room.center.y);
        Vector2 dirExploracion = (centro - posActualV2).normalized;
        if (dirExploracion.sqrMagnitude < 0.05f) dirExploracion = Random.insideUnitCircle.normalized;

        while (pasos < maxPasos)
        {
            pasos++;
            // Curvatura orgánica en el avance del tronco
            Vector2 dirSiguiente = (dirExploracion + Random.insideUnitCircle * 0.5f).normalized;
            List<Vector2Int> direcciones = ObtenerDireccionesCandidatas(dirSiguiente);

            bool colocado = false;
            foreach (Vector2Int dir in direcciones)
            {
                BSPNode nuevoNodo = IntentarColocarHabitacionHija(habitacionActual, dir, margen, true);
                if (nuevoNodo != null)
                {
                    habitacionActual.treeChildren.Add(nuevoNodo);
                    cadenaPrincipal.Add(nuevoNodo);
                    habitacionActual = nuevoNodo;
                    colocado = true;
                    break;
                }
            }

            if (!colocado)
            {
                // Si la dirección elegida está bloqueada, probar otra dirección
                dirExploracion = Random.insideUnitCircle.normalized;
                if (cadenaPrincipal.Count >= 10 && pasos > 15) break;
            }
        }

        // EXPANDIR EL NIVEL COMO UN ÁRBOL (Tree Branching: ramas secundarias, sub-ramas y atajos)
        GenerarExpansionArborea(cadenaPrincipal, margen);

        // Construir paredes de cierre en el perímetro de cada habitación y bordes del mapa
        ConstruirParedesPerimetrales();
    }

    /// <summary>
    /// Intenta colocar una habitación adyacente a un padre en una dirección dada.
    /// Aplica alineación coordinada en el eje perpendicular (solapamiento mínimo de 4 celdas),
    /// asignación de Layer (1..N sin superar maxLayers), micro-desnivel, tipo estructural y conexión navegable.
    /// </summary>
    BSPNode IntentarColocarHabitacionHija(BSPNode padre, Vector2Int dir, int margen, bool esTrunk = false)
    {
        if (padre == null) return null;

        int w = Random.Range(tamanoMinimoRectangulo, tamanoMaximoRectangulo + 1);
        int h = Random.Range(tamanoMinimoRectangulo, tamanoMaximoRectangulo + 1);

        // VARIEDAD ESPACIAL BACKROOMS: Salas Enormes, Largos Corredores y Habitaciones Estándar
        float tipoVariedad = Random.value;
        if (tipoVariedad < chanceCorridor)
        {
            // Corredor largo y espacioso tipo Backrooms (ancho 3 a 4 celdas = 12m a 16m, largo 10 a 22 celdas)
            if (dir.x != 0)
            {
                w = Random.Range(10, Mathf.Min(22, mapWidth - margen * 2));
                h = Random.Range(3, 5);
            }
            else
            {
                w = Random.Range(3, 5);
                h = Random.Range(10, Mathf.Min(22, mapDepth - margen * 2));
            }
        }
        else if (tipoVariedad < chanceCorridor + 0.35f)
        {
            // Vestíbulo / Sala Enorme con columnas (Imágenes 1 y 2): 10x10 a 16x16 celdas
            int dimGrand = Random.Range(10, Mathf.Min(tamanoMaximoRectangulo + 4, 18));
            w = Mathf.Min(dimGrand, mapWidth - margen * 2);
            h = Mathf.Min(Random.Range(Mathf.Max(8, dimGrand - 3), dimGrand + 2), mapDepth - margen * 2);
        }
        else
        {
            // Habitación estándar (5x5 a 9x9)
            w = Random.Range(tamanoMinimoRectangulo, Mathf.Min(tamanoMaximoRectangulo, 9) + 1);
            h = Random.Range(tamanoMinimoRectangulo, Mathf.Min(tamanoMaximoRectangulo, 9) + 1);
        }

        // Grosor aleatorio de pared por partición (entre cuartos)
        int grosorParedParticion = Random.Range(grosorParedMinimo, grosorParedMaximo + 1);
        int separacionExtra = grosorParedParticion - 1;

        int nuevoX = padre.room.x;
        int nuevoZ = padre.room.y;

        if (dir.x > 0)
        {
            nuevoX = padre.room.xMax + separacionExtra;
            // Coordinar alineación en el eje Z para garantizar solapamiento amplio y evitar desfases
            int centroZ = padre.room.y + (padre.room.height - h) / 2;
            int maxJitter = Mathf.Max(0, (Mathf.Min(padre.room.height, h) - 4) / 2);
            int jitter = maxJitter > 0 ? Random.Range(-maxJitter, maxJitter + 1) : 0;
            int minPermitidoZ = Mathf.Min(padre.room.y - h + 4, padre.room.yMax - 4);
            int maxPermitidoZ = Mathf.Max(padre.room.y - h + 4, padre.room.yMax - 4);
            nuevoZ = Mathf.Clamp(centroZ + jitter, minPermitidoZ, maxPermitidoZ);
        }
        else if (dir.x < 0)
        {
            nuevoX = padre.room.x - w - separacionExtra;
            // Coordinar alineación en el eje Z para garantizar solapamiento amplio y evitar desfases
            int centroZ = padre.room.y + (padre.room.height - h) / 2;
            int maxJitter = Mathf.Max(0, (Mathf.Min(padre.room.height, h) - 4) / 2);
            int jitter = maxJitter > 0 ? Random.Range(-maxJitter, maxJitter + 1) : 0;
            int minPermitidoZ = Mathf.Min(padre.room.y - h + 4, padre.room.yMax - 4);
            int maxPermitidoZ = Mathf.Max(padre.room.y - h + 4, padre.room.yMax - 4);
            nuevoZ = Mathf.Clamp(centroZ + jitter, minPermitidoZ, maxPermitidoZ);
        }
        else if (dir.y > 0)
        {
            nuevoZ = padre.room.yMax + separacionExtra;
            // Coordinar alineación en el eje X para garantizar solapamiento amplio y evitar desfases
            int centroX = padre.room.x + (padre.room.width - w) / 2;
            int maxJitter = Mathf.Max(0, (Mathf.Min(padre.room.width, w) - 4) / 2);
            int jitter = maxJitter > 0 ? Random.Range(-maxJitter, maxJitter + 1) : 0;
            int minPermitidoX = Mathf.Min(padre.room.x - w + 4, padre.room.xMax - 4);
            int maxPermitidoX = Mathf.Max(padre.room.x - w + 4, padre.room.xMax - 4);
            nuevoX = Mathf.Clamp(centroX + jitter, minPermitidoX, maxPermitidoX);
        }
        else if (dir.y < 0)
        {
            nuevoZ = padre.room.y - h - separacionExtra;
            // Coordinar alineación en el eje X para garantizar solapamiento amplio y evitar desfases
            int centroX = padre.room.x + (padre.room.width - w) / 2;
            int maxJitter = Mathf.Max(0, (Mathf.Min(padre.room.width, w) - 4) / 2);
            int jitter = maxJitter > 0 ? Random.Range(-maxJitter, maxJitter + 1) : 0;
            int minPermitidoX = Mathf.Min(padre.room.x - w + 4, padre.room.xMax - 4);
            int maxPermitidoX = Mathf.Max(padre.room.x - w + 4, padre.room.xMax - 4);
            nuevoX = Mathf.Clamp(centroX + jitter, minPermitidoX, maxPermitidoX);
        }

        nuevoX = Mathf.Clamp(nuevoX, margen, mapWidth - w - margen);
        nuevoZ = Mathf.Clamp(nuevoZ, margen, mapDepth - h - margen);

        RectInt rectCandidato = new RectInt(nuevoX, nuevoZ, w, h);
        if (Mathf.Min(rectCandidato.width, rectCandidato.height) < 3) return null;
        if (Mathf.Max(rectCandidato.width, rectCandidato.height) < tamanoMinimoRectangulo) return null;
        if (HaySolapamientoDestructivo(rectCandidato)) return null;

        // 1..N Layers dependiendo del layer actual de raíz (clamp estricto a [0, maxLayers - 1])
        int nuevoLayer = DeterminarLayerHijo(padre.layerIndex);
        float hCapa = Mathf.Min(layerHeight, maxLevelHeight / Mathf.Max(1, maxLayers));
        
        // Micro-desnivel sutil dentro del mismo layer (ej. 0m, 0.4m, 0.8m)
        float microDesnivel = (Random.value < probabilidadMicroDesnivel) ? (Mathf.Round(Random.Range(-maxMicroDesnivel, maxMicroDesnivel) * 2f) / 2f) : 0f;
        float elevacionY = Mathf.Max(0f, nuevoLayer * hCapa + microDesnivel);

        // Clasificación: Final Rooms vs Halls
        bool esHall = (w >= umbralDimensionHall && h >= umbralDimensionHall) || (w * h >= 38);
        RoomStructureType tipo = esHall ? RoomStructureType.Hall : RoomStructureType.FinalRoom;

        int nuevoBranchDepth = esTrunk ? 0 : (padre.isTrunk ? 1 : padre.branchDepth + 1);

        BSPNode nuevoNodo = new BSPNode
        {
            space = new RectInt(nuevoX - 1, nuevoZ - 1, w + 2, h + 2),
            room = rectCandidato,
            layerIndex = nuevoLayer,
            floorElevation = elevacionY,
            roomHeight = 3.8f,
            archetype = RoomArchetype.Normal,
            structureType = tipo,
            treeDepth = padre.treeDepth + 1,
            branchDepth = nuevoBranchDepth,
            isTrunk = esTrunk
        };

        // Preservar la gran mayoría de halls y salas monumentales abiertas (Imágenes 1 y 2)
        if (tipo == RoomStructureType.Hall && Random.value < 0.25f && w < 10 && h < 10)
        {
            SubdividirHall(nuevoNodo);
        }
        else
        {
            MarcarHabitacionEnGrilla(nuevoNodo.room);
        }

        // Conexión garantizada entre el cuarto padre y el nuevo
        ConectarHabitacionesGarantizado(padre, nuevoNodo);

        leafNodes.Add(nuevoNodo);
        return nuevoNodo;
    }

    /// <summary>
    /// Subdivide un Hall utilizando sus dimensiones como marco exterior.
    /// Crea sub-habitaciones clasificadas como FinalRooms con al menos una puerta interior de interconexión.
    /// El grosor de la pared divisoria se determina aleatoriamente por partición.
    /// </summary>
    void SubdividirHall(BSPNode hallNode)
    {
        RectInt r = hallNode.room;

        // Si es una sala grande o vestíbulo (>= 8x8), mantenerla íntegra como vestíbulo monumental con pilares (Imágenes 1 y 2)
        if (r.width >= 8 && r.height >= 8 && Random.value < 0.70f)
        {
            hallNode.structureType = RoomStructureType.FinalRoom;
            MarcarHabitacionEnGrilla(r);
            return;
        }

        bool splitHorizontal = r.height >= r.width;

        // Grosor aleatorio de pared por partición (tabique interior)
        int grosorTabique = Random.Range(grosorParedMinimo, grosorParedMaximo + 1);

        int minSubSize = 3;
        if (splitHorizontal)
        {
            if (r.height < minSubSize * 2 + grosorTabique)
                grosorTabique = Mathf.Max(1, r.height - minSubSize * 2);

            if (r.height < minSubSize * 2 + grosorTabique)
            {
                // Espacio interior insuficiente: se conserva íntegro como FinalRoom
                hallNode.structureType = RoomStructureType.FinalRoom;
                MarcarHabitacionEnGrilla(r);
                return;
            }

            int splitY = r.y + (r.height - grosorTabique) / 2;

            RectInt sub1 = new RectInt(r.x, r.y, r.width, splitY - r.y);
            RectInt sub2 = new RectInt(r.x, splitY + grosorTabique, r.width, r.yMax - (splitY + grosorTabique));

            // Micro-desnivel opcional entre las subdivisiones de un Hall en el mismo piso
            float microDesnivelSubH = (Random.value < probabilidadMicroDesnivel) ? (Random.value < 0.5f ? 0.4f : -0.4f) : 0f;
            float elevSub2H = Mathf.Max(0f, hallNode.floorElevation + microDesnivelSubH);

            BSPNode nodeSub1 = new BSPNode
            {
                space = sub1,
                room = sub1,
                layerIndex = hallNode.layerIndex,
                floorElevation = hallNode.floorElevation,
                roomHeight = hallNode.roomHeight,
                structureType = RoomStructureType.FinalRoom
            };
            BSPNode nodeSub2 = new BSPNode
            {
                space = sub2,
                room = sub2,
                layerIndex = hallNode.layerIndex,
                floorElevation = elevSub2H,
                roomHeight = hallNode.roomHeight,
                structureType = RoomStructureType.FinalRoom
            };

            hallNode.subRooms.Add(nodeSub1);
            hallNode.subRooms.Add(nodeSub2);

            MarcarHabitacionEnGrilla(sub1);
            MarcarHabitacionEnGrilla(sub2);

            // Tabique divisorio con grosor aleatorio y puerta de paso ancha centrada
            int doorWidthH = Mathf.Clamp(r.width >= 6 ? 3 : 2, 2, Mathf.Max(2, r.width - 2));
            int doorX = r.x + (r.width - doorWidthH) / 2;
            for (int t = 0; t < grosorTabique; t++)
            {
                int yActual = splitY + t;
                for (int x = r.x; x < r.xMax; x++)
                {
                    if (x >= doorX && x < doorX + doorWidthH)
                        grid[x, yActual] = CellType.Door;
                    else
                        grid[x, yActual] = CellType.Wall;
                }
            }

            // Si hay micro-desnivel entre ambas sub-habitaciones, registrar rampita en la puerta
            if (Mathf.Abs(nodeSub1.floorElevation - nodeSub2.floorElevation) >= 0.12f)
            {
                float doorXCentro = (doorX + doorWidthH * 0.5f) * cellSize;
                Vector3 pA = new Vector3(doorXCentro, nodeSub1.floorElevation, (splitY - 0.2f) * cellSize);
                Vector3 pB = new Vector3(doorXCentro, nodeSub2.floorElevation, (splitY + grosorTabique + 0.2f) * cellSize);
                RegistrarRampita(nodeSub1, pA, pB, doorWidthH * cellSize * 0.92f);
            }
        }
        else
        {
            if (r.width < minSubSize * 2 + grosorTabique)
                grosorTabique = Mathf.Max(1, r.width - minSubSize * 2);

            if (r.width < minSubSize * 2 + grosorTabique)
            {
                hallNode.structureType = RoomStructureType.FinalRoom;
                MarcarHabitacionEnGrilla(r);
                return;
            }

            int splitX = r.x + (r.width - grosorTabique) / 2;

            RectInt sub1 = new RectInt(r.x, r.y, splitX - r.x, r.height);
            RectInt sub2 = new RectInt(splitX + grosorTabique, r.y, r.xMax - (splitX + grosorTabique), r.height);

            // Micro-desnivel opcional entre las subdivisiones de un Hall en el mismo piso
            float microDesnivelSubV = (Random.value < probabilidadMicroDesnivel) ? (Random.value < 0.5f ? 0.4f : -0.4f) : 0f;
            float elevSub2V = Mathf.Max(0f, hallNode.floorElevation + microDesnivelSubV);

            BSPNode nodeSub1 = new BSPNode
            {
                space = sub1,
                room = sub1,
                layerIndex = hallNode.layerIndex,
                floorElevation = hallNode.floorElevation,
                roomHeight = hallNode.roomHeight,
                structureType = RoomStructureType.FinalRoom
            };
            BSPNode nodeSub2 = new BSPNode
            {
                space = sub2,
                room = sub2,
                layerIndex = hallNode.layerIndex,
                floorElevation = elevSub2V,
                roomHeight = hallNode.roomHeight,
                structureType = RoomStructureType.FinalRoom
            };

            hallNode.subRooms.Add(nodeSub1);
            hallNode.subRooms.Add(nodeSub2);

            MarcarHabitacionEnGrilla(sub1);
            MarcarHabitacionEnGrilla(sub2);

            // Tabique divisorio con grosor aleatorio y puerta de paso ancha centrada
            int doorWidthV = Mathf.Clamp(r.height >= 6 ? 3 : 2, 2, Mathf.Max(2, r.height - 2));
            int doorZ = r.y + (r.height - doorWidthV) / 2;
            for (int t = 0; t < grosorTabique; t++)
            {
                int xActual = splitX + t;
                for (int z = r.y; z < r.yMax; z++)
                {
                    if (z >= doorZ && z < doorZ + doorWidthV)
                        grid[xActual, z] = CellType.Door;
                    else
                        grid[xActual, z] = CellType.Wall;
                }
            }

            // Si hay micro-desnivel entre ambas sub-habitaciones, registrar rampita en la puerta
            if (Mathf.Abs(nodeSub1.floorElevation - nodeSub2.floorElevation) >= 0.12f)
            {
                float doorZCentro = (doorZ + doorWidthV * 0.5f) * cellSize;
                Vector3 pA = new Vector3((splitX - 0.2f) * cellSize, nodeSub1.floorElevation, doorZCentro);
                Vector3 pB = new Vector3((splitX + grosorTabique + 0.2f) * cellSize, nodeSub2.floorElevation, doorZCentro);
                RegistrarRampita(nodeSub1, pA, pB, doorWidthV * cellSize * 0.92f);
            }
        }
    }

    /// <summary>
    /// Garantiza al menos una conexión directa y navegable entre dos habitaciones consecutivas.
    /// Si comparten diferente layerIndex con desnivel mayor o igual a 2.5m, crea una conexión vertical.
    /// Si están en el mismo layerIndex o tienen micro-desniveles, traza puertas con rampitas suaves.
    /// </summary>
    void ConectarHabitacionesGarantizado(BSPNode a, BSPNode b)
    {
        if (a == null || b == null) return;

        float deltaElevacion = Mathf.Abs(a.floorElevation - b.floorElevation);

        // Si la diferencia vertical es grande (pisos distintos >= 2.5m), intentar conexión vertical SOLO si hay un cuarto encima
        if (deltaElevacion >= 2.5f)
        {
            if (CrearConexionVerticalEntreCuartos(a, b))
            {
                return;
            }

            // No existe cuarto superpuesto encima: nivelar al mismo piso y conectar con puerta horizontal normal
            BSPNode referencia = (a == startRoom || (b != startRoom && a.floorElevation <= b.floorElevation)) ? a : b;
            BSPNode ajustar = (referencia == a) ? b : a;
            ajustar.layerIndex = referencia.layerIndex;
            ajustar.floorElevation = referencia.floorElevation;
            if (ajustar.subRooms != null)
            {
                for (int s = 0; s < ajustar.subRooms.Count; s++)
                {
                    if (ajustar.subRooms[s] == null) continue;
                    ajustar.subRooms[s].layerIndex = referencia.layerIndex;
                    ajustar.subRooms[s].floorElevation = referencia.floorElevation;
                }
            }
        }

        RectInt rA = a.room;
        RectInt rB = b.room;

        // 1. Revisar si comparten pared vertical contigua o cercana (A a la izquierda de B, o B a la izquierda de A)
        bool aIzquierdaB = (rA.xMax <= rB.x && rB.x - rA.xMax <= 4);
        bool bIzquierdaA = (rB.xMax <= rA.x && rA.x - rB.xMax <= 4);

        if (aIzquierdaB || bIzquierdaA)
        {
            int overlapMinZ = Mathf.Max(rA.y, rB.y);
            int overlapMaxZ = Mathf.Min(rA.yMax, rB.yMax);
            int overlapLen = overlapMaxZ - overlapMinZ;

            if (overlapLen >= 1)
            {
                // Puerta generosa y ancha (2 a 3 celdas = 8m a 12m)
                int doorWidth = Mathf.Clamp(overlapLen >= 5 ? 3 : (overlapLen >= 2 ? 2 : 1), 1, overlapLen);
                int doorStart = overlapMinZ + (overlapLen - doorWidth) / 2;
                // Si hay holgura suficiente, alejar la puerta de las esquinas exteriores
                if (overlapLen >= doorWidth + 2)
                {
                    doorStart = Mathf.Clamp(doorStart, overlapMinZ + 1, overlapMaxZ - doorWidth - 1);
                }

                int minX = aIzquierdaB ? (rA.xMax - 1) : (rB.xMax - 1);
                int maxX = aIzquierdaB ? rB.x : rA.x;

                for (int x = minX; x <= maxX; x++)
                {
                    for (int dz = 0; dz < doorWidth; dz++)
                    {
                        int z = doorStart + dz;
                        if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                        {
                            grid[x, z] = CellType.Door;
                            if (a.layerIndex >= 0 && a.layerIndex < maxLayers && gridPorLayer != null)
                                gridPorLayer[a.layerIndex, x, z] = CellType.Door;
                            if (b.layerIndex >= 0 && b.layerIndex < maxLayers && gridPorLayer != null)
                                gridPorLayer[b.layerIndex, x, z] = CellType.Door;
                        }
                    }
                }

                // Si hay micro-desnivel en la misma capa, trazar rampita suave centrada en la puerta
                if (deltaElevacion >= 0.12f)
                {
                    float zCentro = (doorStart + doorWidth * 0.5f) * cellSize;
                    float xA = (aIzquierdaB ? minX - 0.2f : maxX + 1.2f) * cellSize;
                    float xB = (aIzquierdaB ? maxX + 1.2f : minX - 0.2f) * cellSize;
                    float ancho = doorWidth * cellSize * 0.92f;
                    RegistrarRampita(a, new Vector3(xA, a.floorElevation, zCentro), new Vector3(xB, b.floorElevation, zCentro), ancho);
                }
                return;
            }
        }

        // 2. Revisar si comparten pared horizontal contigua o cercana (A debajo de B, o B debajo de A)
        bool aAbajoB = (rA.yMax <= rB.y && rB.y - rA.yMax <= 4);
        bool bAbajoA = (rB.yMax <= rA.y && rA.y - rB.yMax <= 4);

        if (aAbajoB || bAbajoA)
        {
            int overlapMinX = Mathf.Max(rA.x, rB.x);
            int overlapMaxX = Mathf.Min(rA.xMax, rB.xMax);
            int overlapLen = overlapMaxX - overlapMinX;

            if (overlapLen >= 1)
            {
                // Puerta generosa y ancha (2 a 3 celdas = 8m a 12m)
                int doorWidth = Mathf.Clamp(overlapLen >= 5 ? 3 : (overlapLen >= 2 ? 2 : 1), 1, overlapLen);
                int doorStart = overlapMinX + (overlapLen - doorWidth) / 2;
                // Si hay holgura suficiente, alejar la puerta de las esquinas exteriores
                if (overlapLen >= doorWidth + 2)
                {
                    doorStart = Mathf.Clamp(doorStart, overlapMinX + 1, overlapMaxX - doorWidth - 1);
                }

                int minZ = aAbajoB ? (rA.yMax - 1) : (rB.yMax - 1);
                int maxZ = aAbajoB ? rB.y : rA.y;

                for (int z = minZ; z <= maxZ; z++)
                {
                    for (int dx = 0; dx < doorWidth; dx++)
                    {
                        int x = doorStart + dx;
                        if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                        {
                            grid[x, z] = CellType.Door;
                            if (a.layerIndex >= 0 && a.layerIndex < maxLayers && gridPorLayer != null)
                                gridPorLayer[a.layerIndex, x, z] = CellType.Door;
                            if (b.layerIndex >= 0 && b.layerIndex < maxLayers && gridPorLayer != null)
                                gridPorLayer[b.layerIndex, x, z] = CellType.Door;
                        }
                    }
                }

                // Si hay micro-desnivel en la misma capa, trazar rampita suave centrada en la puerta
                if (deltaElevacion >= 0.12f)
                {
                    float xCentro = (doorStart + doorWidth * 0.5f) * cellSize;
                    float zA = (aAbajoB ? minZ - 0.2f : maxZ + 1.2f) * cellSize;
                    float zB = (aAbajoB ? maxZ + 1.2f : minZ - 0.2f) * cellSize;
                    float ancho = doorWidth * cellSize * 0.92f;
                    RegistrarRampita(a, new Vector3(xCentro, a.floorElevation, zA), new Vector3(xCentro, b.floorElevation, zB), ancho);
                }
                return;
            }
        }

        // 3. Si no son contiguas, trazar un pasillo directo entre sus centros
        Vector2Int centerA = new Vector2Int(rA.x + rA.width / 2, rA.y + rA.height / 2);
        Vector2Int centerB = new Vector2Int(rB.x + rB.width / 2, rB.y + rB.height / 2);

        if (Random.value > 0.5f)
        {
            CarveCorridor(centerA.x, centerB.x, centerA.y, true);
            CarveCorridor(centerA.y, centerB.y, centerB.x, false);
        }
        else
        {
            CarveCorridor(centerA.y, centerB.y, centerA.x, false);
            CarveCorridor(centerA.x, centerB.x, centerB.y, true);
        }

        if (deltaElevacion >= 0.12f)
        {
            Vector3 pA = new Vector3(centerA.x * cellSize, a.floorElevation, centerA.y * cellSize);
            Vector3 pB = new Vector3(centerB.x * cellSize, b.floorElevation, centerB.y * cellSize);
            Vector3 dir = (pB - pA);
            dir.y = 0f;
            if (dir.sqrMagnitude > 4f)
            {
                Vector3 mitad = (pA + pB) * 0.5f;
                Vector3 rStart = mitad - dir.normalized * cellSize * 1.2f;
                rStart.y = a.floorElevation;
                Vector3 rEnd = mitad + dir.normalized * cellSize * 1.2f;
                rEnd.y = b.floorElevation;
                RegistrarRampita(a, rStart, rEnd, cellSize * 1.8f);
            }
        }
    }

    bool HaySolapamientoDestructivo(RectInt cand, BSPNode excludeNode = null)
    {
        foreach (BSPNode n in leafNodes)
        {
            if (n == excludeNode) continue;
            RectInt r = n.room;
            int xOverlap = Mathf.Max(0, Mathf.Min(cand.xMax, r.xMax) - Mathf.Max(cand.x, r.x));
            int yOverlap = Mathf.Max(0, Mathf.Min(cand.yMax, r.yMax) - Mathf.Max(cand.y, r.y));

            // Solapamiento interior estricto (> 0 en ambos ejes)
            if (xOverlap > 0 && yOverlap > 0)
            {
                return true;
            }
        }
        return false;
    }

    void MarcarHabitacionEnGrilla(RectInt r)
    {
        for (int x = r.x; x < r.xMax; x++)
        {
            for (int z = r.y; z < r.yMax; z++)
            {
                if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                {
                    grid[x, z] = CellType.Floor;
                }
            }
        }
    }

    List<Vector2Int> ObtenerDireccionesCandidatas(Vector2 dirPrincipal)
    {
        List<Vector2Int> dirs = new List<Vector2Int>();
        if (Mathf.Abs(dirPrincipal.x) >= Mathf.Abs(dirPrincipal.y))
        {
            dirs.Add(new Vector2Int(dirPrincipal.x > 0 ? 1 : -1, 0));
            dirs.Add(new Vector2Int(0, dirPrincipal.y >= 0 ? 1 : -1));
            dirs.Add(new Vector2Int(0, dirPrincipal.y >= 0 ? -1 : 1));
            dirs.Add(new Vector2Int(dirPrincipal.x > 0 ? -1 : 1, 0));
        }
        else
        {
            dirs.Add(new Vector2Int(0, dirPrincipal.y > 0 ? 1 : -1));
            dirs.Add(new Vector2Int(dirPrincipal.x >= 0 ? 1 : -1, 0));
            dirs.Add(new Vector2Int(dirPrincipal.x >= 0 ? -1 : 1, 0));
            dirs.Add(new Vector2Int(0, dirPrincipal.y > 0 ? -1 : 1));
        }
        return dirs;
    }

    /// <summary>
    /// Expande el nivel como una estructura arbórea orgánica (Tree Branching).
    /// El tronco principal conecta Start con End, y desde cualquier cuarto se pueden ramificar
    /// ramas secundarias y sub-ramas con profundidad progresiva, capas 1..N y atajos cruzados opcionales.
    /// </summary>
    void GenerarExpansionArborea(List<BSPNode> tronco, int margen)
    {
        Queue<BSPNode> colaExpansion = new Queue<BSPNode>();

        // Encolar habitaciones del tronco principal como puntos de origen de ramas secundarias
        foreach (var n in tronco)
        {
            if (n != endRoom) colaExpansion.Enqueue(n);
        }

        // Capacidad dinámica de cuartos basada en el tamaño del mapa (ampliada para poblar mapas grandes)
        int maxHabitacionesArbol = Mathf.Clamp((mapWidth * mapDepth) / 30, 25, 75);

        while (colaExpansion.Count > 0 && leafNodes.Count < maxHabitacionesArbol)
        {
            BSPNode padre = colaExpansion.Dequeue();
            if (padre == null || padre.branchDepth >= profundidadMaximaArbol) continue;

            // Determinar cuántas ramas hijas pueden brotar de este nodo
            int numHijosDeseados = 0;
            if (padre.isTrunk)
            {
                if (Random.value < probabilidadRamificacion)
                    numHijosDeseados = Random.Range(1, maxHijosPorCuarto + 1);
            }
            else
            {
                // La probabilidad de ramificar disminuye progresivamente con la profundidad de la rama
                float probProf = probabilidadRamificacion / (1f + (padre.branchDepth - 1) * 0.45f);
                if (Random.value < probProf)
                    numHijosDeseados = (padre.structureType == RoomStructureType.Hall) ? Random.Range(1, maxHijosPorCuarto + 1) : 1;
            }

            if (numHijosDeseados <= 0) continue;

            // Barajar direcciones ortogonales para una ramificación orgánica
            Vector2Int[] dirs = new Vector2Int[] { Vector2Int.right, Vector2Int.left, Vector2Int.up, Vector2Int.down };
            for (int d = 0; d < dirs.Length; d++)
            {
                int r = Random.Range(d, dirs.Length);
                Vector2Int tmp = dirs[d]; dirs[d] = dirs[r]; dirs[r] = tmp;
            }

            int hijosColocados = 0;
            foreach (Vector2Int dir in dirs)
            {
                if (hijosColocados >= numHijosDeseados || leafNodes.Count >= maxHabitacionesArbol) break;

                BSPNode hijo = IntentarColocarHabitacionHija(padre, dir, margen, false);
                if (hijo != null)
                {
                    padre.treeChildren.Add(hijo);
                    colaExpansion.Enqueue(hijo);
                    hijosColocados++;
                }
            }
        }

        // Conexiones cruzadas opcionales (Loops / Atajos) entre ramas adyacentes para enriquecer la navegación
        if (probabilidadConexionesCruzadas > 0.01f && leafNodes.Count >= 4)
        {
            for (int i = 0; i < leafNodes.Count; i++)
            {
                BSPNode nodeA = leafNodes[i];
                if (nodeA == startRoom || nodeA == endRoom) continue;

                for (int j = i + 1; j < leafNodes.Count; j++)
                {
                    BSPNode nodeB = leafNodes[j];
                    if (nodeB == startRoom || nodeB == endRoom) continue;

                    // Si ya están directamente conectadas en el árbol, saltar
                    if (nodeA.treeChildren.Contains(nodeB) || nodeB.treeChildren.Contains(nodeA)) continue;

                    // Comprobar si comparten frontera contigua o cercana
                    RectInt rA = nodeA.room;
                    RectInt rB = nodeB.room;
                    bool adyacenteX = (Mathf.Abs(rA.xMax - rB.x) <= 3 || Mathf.Abs(rB.xMax - rA.x) <= 3) 
                                      && (Mathf.Min(rA.yMax, rB.yMax) - Mathf.Max(rA.y, rB.y) >= 2);
                    bool adyacenteY = (Mathf.Abs(rA.yMax - rB.y) <= 3 || Mathf.Abs(rB.yMax - rA.y) <= 3) 
                                      && (Mathf.Min(rA.xMax, rB.xMax) - Mathf.Max(rA.x, rB.x) >= 2);

                    if ((adyacenteX || adyacenteY) && Random.value < probabilidadConexionesCruzadas)
                    {
                        ConectarHabitacionesGarantizado(nodeA, nodeB);
                    }
                }
            }
        }
    }

    void ConstruirParedesPerimetrales()
    {
        // 1. Toda celda vacía con vecino ortogonal transitable, o esquina diagonal de suelo, se convierte en pared
        for (int x = 0; x < mapWidth; x++)
        {
            for (int z = 0; z < mapDepth; z++)
            {
                if (grid[x, z] == CellType.Empty)
                {
                    bool tieneVecinoWalkable = false;
                    for (int dx = -1; dx <= 1 && !tieneVecinoWalkable; dx++)
                    {
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            if (dx == 0 && dz == 0) continue;

                            int nx = x + dx;
                            int nz = z + dz;
                            if (nx >= 0 && nx < mapWidth && nz >= 0 && nz < mapDepth)
                            {
                                CellType ct = grid[nx, nz];
                                bool esOrtogonal = (dx == 0 || dz == 0);

                                if (esOrtogonal)
                                {
                                    // Vecino ortogonal transitable: siempre requiere pared perimetral
                                    if (ct == CellType.Floor || ct == CellType.Door || ct == CellType.Bridge || ct == CellType.Chasm)
                                    {
                                        tieneVecinoWalkable = true;
                                        break;
                                    }
                                }
                                else
                                {
                                    // Vecino diagonal: solo si es Floor para sellar esquinas exteriores de cuartos.
                                    // NUNCA generar paredes en diagonales de celdas Door para no obstruir ni estrechar la entrada.
                                    if (ct == CellType.Floor)
                                    {
                                        tieneVecinoWalkable = true;
                                        break;
                                    }
                                }
                            }
                        }
                    }
                    if (tieneVecinoWalkable)
                    {
                        grid[x, z] = CellType.Wall;
                    }
                }
            }
        }

        // 2. Bordes absolutos del mapa cerrados como pared
        for (int x = 0; x < mapWidth; x++)
        {
            grid[x, 0] = CellType.Wall;
            grid[x, mapDepth - 1] = CellType.Wall;
        }
        for (int z = 0; z < mapDepth; z++)
        {
            grid[0, z] = CellType.Wall;
            grid[mapWidth - 1, z] = CellType.Wall;
        }
    }

    /// <summary>
    /// Procedimiento para Start Room: vestíbulo amplio de inicio y punto de retorno para escapar.
    /// </summary>
    void EscogerStartRoomAleatorio()
    {
        int startW = Random.Range(6, 9);
        int startD = Random.Range(6, 9);
        int margen = 3;
        int maxStartX = Mathf.Max(margen + 1, mapWidth - startW - margen);
        int maxStartZ = Mathf.Max(margen + 1, mapDepth - startD - margen);

        int startX = Random.Range(margen, maxStartX);
        int startZ = Random.Range(margen, maxStartZ);

        startRoom = new BSPNode
        {
            space = new RectInt(startX - 1, startZ - 1, startW + 2, startD + 2),
            room = new RectInt(startX, startZ, startW, startD),
            layerIndex = 0,
            floorElevation = 0f,
            roomHeight = 3.8f,
            archetype = RoomArchetype.SafeRoom,
            structureType = RoomStructureType.FinalRoom
        };

        endRoom = null;
        if (!leafNodes.Contains(startRoom)) leafNodes.Add(startRoom);
        MarcarHabitacionEnGrilla(startRoom.room);
        RepositionPlayerToStartRoom();
    }

    void SelectSpecialRooms()
    {
        if (leafNodes.Count < 1) return;

        // 1. Generar habitaciones seguras como candidatas de spawn (tamaño máximo Mediano, orientación completamente aleatoria 0..5)
        int safeCount = Mathf.Clamp(leafNodes.Count / 6, 1, 3);
        List<BSPNode> safeCandidates = new List<BSPNode>();
        if (startRoom != null)
        {
            startRoom.archetype = RoomArchetype.SafeRoom;
            startRoom.roomCategory = RoomCategory.HabitacionSegura;
            if (!usarGeneracion3DIsotropica)
                startRoom.roomOrientation = (RoomGravityOrientation)Random.Range(0, 6);
            safeCandidates.Add(startRoom);
        }

        List<BSPNode> eligibleSafe = new List<BSPNode>();
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || safeCandidates.Contains(n)) continue;
            // Máximo tamaño Mediano (<= 8x8 y no Grande/Almacén/Galería)
            bool esMaxMediano = n.sizeTier != RoomSizeTier.Grande
                && n.roomCategory != RoomCategory.Almacen
                && n.roomCategory != RoomCategory.Galeria
                && n.room.width <= 8 && n.room.height <= 8;
            if (esMaxMediano) eligibleSafe.Add(n);
        }

        while (safeCandidates.Count < safeCount && eligibleSafe.Count > 0)
        {
            int idx = Random.Range(0, eligibleSafe.Count);
            BSPNode cand = eligibleSafe[idx];
            eligibleSafe.RemoveAt(idx);
            cand.archetype = RoomArchetype.SafeRoom;
            cand.roomCategory = RoomCategory.HabitacionSegura;
            if (!usarGeneracion3DIsotropica)
                cand.roomOrientation = (RoomGravityOrientation)Random.Range(0, 6);
            safeCandidates.Add(cand);
        }

        // Elegir aleatoriamente una de las habitaciones seguras como punto de spawn del jugador
        startRoom = safeCandidates.Count > 0 ? safeCandidates[Random.Range(0, safeCandidates.Count)] : leafNodes[0];
        endRoom = null;

        // Preservar categorías ya asignadas en generación 3D (Corredor, Almacén, Galería, Columnas) y asignar solo las pendientes
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n.archetype == RoomArchetype.SafeRoom) continue;
            if (n.roomCategory == RoomCategory.ColumnasIrregulares)
            {
                // En columnas irregulares, el techo puede estar en cualquiera de las 6 caras solo si la gravedad 6D está activa
                n.roomOrientation = enableGravityChangeMechanics
                    ? (RoomGravityOrientation)Random.Range(0, 6)
                    : RoomGravityOrientation.Normal;
                continue;
            }
            if (n.roomCategory == RoomCategory.ColumnasUniformes || n.roomCategory == RoomCategory.CorredorSimple
                || n.roomCategory == RoomCategory.Almacen || n.roomCategory == RoomCategory.Galeria)
                continue;

            // Las salas de pilares/columnas no pueden ser pequeñas: requieren al menos tamaño medio (>= 6x6 celdas)
            bool esTamanoMedio = n.room.width >= 6 && n.room.height >= 6;
            if (!esTamanoMedio)
            {
                n.roomCategory = RoomCategory.HabitacionComun;
                continue;
            }

            float roll = Random.value;
            if (roll < 0.42f)
            {
                n.roomCategory = RoomCategory.HabitacionComun;
            }
            else if (roll < 0.72f)
            {
                n.roomCategory = RoomCategory.ColumnasUniformes;
            }
            else
            {
                n.roomCategory = RoomCategory.ColumnasIrregulares;
                n.roomOrientation = enableGravityChangeMechanics
                    ? (RoomGravityOrientation)Random.Range(0, 6)
                    : RoomGravityOrientation.Normal;
            }
        }
    }

    void ForceSafeRoomGeometry(BSPNode node)
    {
        // Se eliminó la reescritura de geometría para evitar islas.
    }

    void SpawnElements()
    {
        if (leafNodes.Count < 2) return;

        // Sincronizar colliders de geometría recién construida para validar soporte físico de CuadroDeLuz
        Physics.SyncTransforms();

        // Start y End room ya fueron calculados en SelectSpecialRooms()
        if (allRoomData == null) allRoomData = new List<RoomData>();
        else allRoomData.Clear();

        // 1. Generar los Triggers de RoomData para cada habitación
        for (int i = 0; i < leafNodes.Count; i++)
        {
            RectInt r = leafNodes[i].room;
            RectInt s = leafNodes[i].space;
            
            GameObject roomTrigger = new GameObject("RoomTrigger_" + i);
            roomTrigger.transform.SetParent(levelParent.transform);
            
            BoxCollider box = roomTrigger.AddComponent<BoxCollider>();
            box.isTrigger = true;
            
            // Trigger ajustado exactamente al volumen interior de la habitación (r) para que NUNCA sobresalga hacia salas contiguas
            Vector3 spaceCenter = new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, leafNodes[i].floorElevation + leafNodes[i].roomHeight * 0.5f, (r.y + (r.height - 1) * 0.5f) * cellSize);
            roomTrigger.transform.position = spaceCenter;
            box.size = new Vector3(Mathf.Max(1f, r.width * cellSize - 0.1f), Mathf.Max(1f, leafNodes[i].roomHeight - 0.1f), Mathf.Max(1f, r.height * cellSize - 0.1f));
            
            // Añadir Rigidbody cinemático al trigger para garantizar que CharacterController dispare OnTriggerEnter/Exit en Unity
            Rigidbody rbTrigger = roomTrigger.AddComponent<Rigidbody>();
            rbTrigger.isKinematic = true;
            rbTrigger.useGravity = false;
            
            RoomData rd = roomTrigger.AddComponent<RoomData>();
            rd.areaSize = r.width * r.height;
            rd.roomCategory = leafNodes[i].roomCategory;
            rd.sizeTier = leafNodes[i].sizeTier;
            rd.archetype = leafNodes[i].archetype;
            rd.archetypeIntensity = leafNodes[i].archetypeIntensity;
            rd.layerIndex = leafNodes[i].layerIndex;
            rd.floorElevation = leafNodes[i].floorElevation;
            rd.roomOrientation = leafNodes[i].roomOrientation;
            rd.ConfigureMovementBounds(new Bounds(
                new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, leafNodes[i].floorElevation + leafNodes[i].roomHeight * 0.5f,
                    (r.y + (r.height - 1) * 0.5f) * cellSize),
                new Vector3(Mathf.Max(cellSize, (r.width - 2) * cellSize), leafNodes[i].roomHeight,
                    Mathf.Max(cellSize, (r.height - 2) * cellSize))));

            // Configurar VisualBounds amplios para Frustum Culling (cubre espacio completo de la sala, paredes, techos y fosas)
            float extraDown = (leafNodes[i].layerIndex > 0) ? layerHeight : 0f;
            float extraUp = (leafNodes[i].archetype == RoomArchetype.Batophobic || leafNodes[i].roomHeight > 6f) ? 14f : 4f;
            Vector3 visualCenter = new Vector3(
                (s.x + s.width * 0.5f) * cellSize,
                leafNodes[i].floorElevation + (leafNodes[i].roomHeight * 0.5f) + ((extraUp - extraDown) * 0.5f),
                (s.y + s.height * 0.5f) * cellSize);
            Vector3 visualSize = new Vector3(
                (s.width * cellSize) + 8f,
                leafNodes[i].roomHeight + extraUp + extraDown + 4f,
                (s.height * cellSize) + 8f);
            rd.ConfigureVisualBounds(new Bounds(visualCenter, visualSize));
            RoomEntityManager population = roomTrigger.AddComponent<RoomEntityManager>();
            population.possibleEnemies = enemyPrefabs;
            population.maxEnemiesInRoom = enemiesPerRoom;
            population.allowSpawn = spawnLegacyEntities && roomEntitiesEnabled && currentLevel > 0
                && leafNodes[i] != endRoom && rd.archetype != RoomArchetype.SafeRoom
                && !IsWithinSafeRoomRadius(rd.FloorCenter, 30f);
            
            // Asignar el contenedor de geometría para culling (permanece bajo levelParent para garantizar colisionadores estáticos sólidos puros)
            rd.geometryContainer = leafNodes[i].geometryContainer;
            
            rd.entranceCount = GetEntranceCount(leafNodes[i]);
            
            if (leafNodes[i] == endRoom)
            {
                // Instanciar barreras en las puertas con validación de límites
                for(int x = r.x; x < r.x + r.width; x++) {
                    if (x >= 0 && x < mapWidth && r.y >= 0 && r.y < mapDepth && grid[x, r.y] == CellType.Door) InstanciarBarrera(x, r.y, leafNodes[i].dynamicContainer != null ? leafNodes[i].dynamicContainer.transform : levelParent.transform);
                    if (x >= 0 && x < mapWidth && r.y + r.height - 1 >= 0 && r.y + r.height - 1 < mapDepth && grid[x, r.y + r.height - 1] == CellType.Door) InstanciarBarrera(x, r.y + r.height - 1, leafNodes[i].dynamicContainer != null ? leafNodes[i].dynamicContainer.transform : levelParent.transform);
                }
                for(int z = r.y; z < r.y + r.height; z++) {
                    if (z >= 0 && z < mapDepth && r.x >= 0 && r.x < mapWidth && grid[r.x, z] == CellType.Door) InstanciarBarrera(r.x, z, leafNodes[i].dynamicContainer != null ? leafNodes[i].dynamicContainer.transform : levelParent.transform);
                    if (z >= 0 && z < mapDepth && r.x + r.width - 1 >= 0 && r.x + r.width - 1 < mapWidth && grid[r.x + r.width - 1, z] == CellType.Door) InstanciarBarrera(r.x + r.width - 1, z, leafNodes[i].dynamicContainer != null ? leafNodes[i].dynamicContainer.transform : levelParent.transform);
                }
            }

            if (leafNodes[i] == startRoom || leafNodes[i] == endRoom)
            {
                rd.isAlwaysRendered = true;
            }

            // Delimitar visualmente el perímetro exacto de todo cuarto seguro, plataforma cuadrada sólida y grupo de 5-8 Hadas Madrinas
            if (rd.archetype == RoomArchetype.SafeRoom)
            {
                DelimitarPerimetroCuartoSeguro(leafNodes[i]);
                if (leafNodes[i] != startRoom)
                {
                    MarkRoomSpecial(leafNodes[i], "SAFE PLATFORM", safeZoneColor);
                }
                HadaMadrina.SpawnGroupInRoom(
                    new Vector3(spaceCenter.x, leafNodes[i].floorElevation, spaceCenter.z),
                    leafNodes[i].floorElevation,
                    leafNodes[i].roomHeight,
                    levelParent.transform,
                    5, 8);
            }

            // NOTA: Eliminamos la lógica de convertir automáticamente todos los caminos muertos en cuartos seguros.
            // Ahora, los dead ends normales seguirán siendo terroríficos.

            // La decisión de si hay luz ahora usa la capa de Perlin (noiseIllumination)
            // Además, toda habitación dentro de un radio de 30m de una Habitación Segura es luminosa
            bool nearSafeRoom = IsWithinSafeRoomRadius(spaceCenter, 30f);
            bool hasLight = (leafNodes[i].noiseIllumination < lightDensity);

            if (leafNodes[i].archetype == RoomArchetype.SuperIlluminated || leafNodes[i].archetype == RoomArchetype.SafeRoom || nearSafeRoom) hasLight = true;
            else if (leafNodes[i].archetype == RoomArchetype.Dark) hasLight = false;

            if (hasLight)
            {
                // Intensidad basada en la Curva de Iluminación configurada en el Inspector
                rd.illuminationLevel = ProceduralLevelGenerator.Instance.perlinLayers.illuminationCurve.Evaluate(leafNodes[i].noiseIllumination);
                
                if (leafNodes[i].archetype == RoomArchetype.SuperIlluminated) rd.illuminationLevel = 1.0f;
                else if (leafNodes[i].archetype == RoomArchetype.SafeRoom) rd.illuminationLevel = 0.85f; // Habitación segura totalmente iluminada
                else if (nearSafeRoom) rd.illuminationLevel = Mathf.Max(rd.illuminationLevel, 0.52f);
                
                // ÚNICA iluminación real de la sala: Entidades Esenciales CuadroDeLuz en el TECHO REAL según roomOrientation
                Transform lightParent = leafNodes[i].dynamicContainer != null ? leafNodes[i].dynamicContainer.transform : levelParent.transform;
                GetRoomCeilingSurface(leafNodes[i], out Vector3 cuadroPos, out Vector3 ceilingNormal, out Bounds ceilingBounds, out Vector3 panelScale);

                float roomSpanX = r.width * cellSize;
                float roomSpanZ = r.height * cellSize;
                float roomSpanY = Mathf.Max(3.5f, leafNodes[i].roomHeight);
                float roomMaxDim = Mathf.Max(roomSpanX, Mathf.Max(roomSpanZ, roomSpanY));
                float ceilingToFloorDist = Mathf.Abs(ceilingNormal.y) > 0.5f
                    ? roomSpanY
                    : (Mathf.Abs(ceilingNormal.x) > 0.5f ? roomSpanX : roomSpanZ);

                float baseRange = Mathf.Max(roomMaxDim * 1.85f, ceilingToFloorDist * 2.25f);
                if (leafNodes[i].sizeTier == RoomSizeTier.Grande) baseRange = Mathf.Max(baseRange, 44f);
                float cuadroRange = Mathf.Clamp(baseRange, 20f, 72f);
                bool isSafe = leafNodes[i].archetype == RoomArchetype.SafeRoom;
                bool isHighLight = leafNodes[i].archetype == RoomArchetype.SuperIlluminated || rd.illuminationLevel >= 0.85f;
                float heightIntensityBoost = Mathf.Lerp(1.0f, 1.55f, Mathf.InverseLerp(7f, 20f, ceilingToFloorDist));
                // Curva equilibrada para oscuridad ambiental real: mínimo 1.2, promedio ~7.5 (lum=0.5), picos máximos 38 / 48
                float lumCurved = Mathf.Pow(Mathf.Clamp01(rd.illuminationLevel), 2.55f);
                float cuadroIntensity = (leafNodes[i].archetype == RoomArchetype.SuperIlluminated
                    ? 48f
                    : (isSafe ? 18f : Mathf.Lerp(1.2f, 38f, lumCurved))) * heightIntensityBoost;
                Color? cuadroColor = isSafe ? new Color(0.74f, 1f, 0.9f) : (Color?)null;

                Bounds roomVolBounds = new Bounds(
                    new Vector3((r.x + (r.width - 1) * 0.5f) * cellSize, leafNodes[i].floorElevation + leafNodes[i].roomHeight * 0.5f, (r.y + (r.height - 1) * 0.5f) * cellSize),
                    new Vector3(r.width * cellSize + 1f, leafNodes[i].roomHeight + 1f, r.height * cellSize + 1f));

                if (leafNodes[i].roomCategory == RoomCategory.Almacen)
                {
                    // Luz heterogénea en Almacenes (3-5 Cuadros de Luz anclados a superficie sólida del techo real)
                    int lightsAlmacen = Random.Range(3, 6);
                    Vector3 almacenScale = new Vector3(cellSize * 0.55f, 0.08f, cellSize * 0.55f);
                    for (int li = 0; li < lightsAlmacen; li++)
                    {
                        float hx = Mathf.Abs(ceilingNormal.x) > 0.5f ? cuadroPos.x : Random.Range(ceilingBounds.min.x + 0.8f, Mathf.Max(ceilingBounds.min.x + 0.8f, ceilingBounds.max.x - 0.8f));
                        float hy = Mathf.Abs(ceilingNormal.y) > 0.5f ? cuadroPos.y : Random.Range(ceilingBounds.min.y + 0.8f, Mathf.Max(ceilingBounds.min.y + 0.8f, ceilingBounds.max.y - 0.8f));
                        float hz = Mathf.Abs(ceilingNormal.z) > 0.5f ? cuadroPos.z : Random.Range(ceilingBounds.min.z + 0.8f, Mathf.Max(ceilingBounds.min.z + 0.8f, ceilingBounds.max.z - 0.8f));
                        Vector3 heteroPos = new Vector3(hx, hy, hz);
                        if (!TrySnapCuadroToSolidCeiling(heteroPos, ceilingNormal, ceilingBounds, almacenScale, out Vector3 snappedPos))
                            continue;
                        bool permanentStatic = (li == 0) || Random.value < 0.5f;
                        float randomRange = Mathf.Clamp(cuadroRange * Random.Range(0.85f, 1.45f), ceilingToFloorDist * 1.6f, 80f);
                        CuadroDeLuz.Create(
                            snappedPos,
                            almacenScale,
                            ceilingBounds,
                            lightParent,
                            cuadroIntensity * Random.Range(0.70f, 1.45f),
                            randomRange,
                            permanentStatic,
                            cuadroColor,
                            ceilingNormal,
                            roomVolBounds);
                    }
                }
                else
                {
                    // Distribuir Cuadros de Luz reales en cuadrícula sobre el techo relativo (anclados a superficie sólida)
                    Vector3 axisU, axisV;
                    float spanU, spanV;
                    if (Mathf.Abs(ceilingNormal.y) > 0.5f)
                    {
                        axisU = Vector3.right; spanU = ceilingBounds.size.x;
                        axisV = Vector3.forward; spanV = ceilingBounds.size.z;
                    }
                    else if (Mathf.Abs(ceilingNormal.x) > 0.5f)
                    {
                        axisU = Vector3.forward; spanU = ceilingBounds.size.z;
                        axisV = Vector3.up; spanV = ceilingBounds.size.y;
                    }
                    else
                    {
                        axisU = Vector3.right; spanU = ceilingBounds.size.x;
                        axisV = Vector3.up; spanV = ceilingBounds.size.y;
                    }

                    // Escalar la cantidad de Cuadros de Luz según tamaño Y densidad lumínica (rd.illuminationLevel)
                    float lumDensity = isSafe ? 1.0f : Mathf.Clamp01(rd.illuminationLevel);
                    int countU = spanU >= 22f ? 3 : (spanU >= 12f ? 2 : 1);
                    int countV = spanV >= 22f ? 3 : (spanV >= 12f ? 2 : 1);
                    if ((leafNodes[i].sizeTier == RoomSizeTier.Mediana || isHighLight) && countU == 1 && countV == 1)
                    {
                        if (spanU >= spanV) countU = 2; else countV = 2;
                    }
                    if (!isSafe && lumDensity < 0.42f)
                    {
                        // Densidad lumínica baja -> máximo 1 CuadroDeLuz tenue
                        countU = 1;
                        countV = 1;
                    }
                    else if (!isSafe && lumDensity < 0.72f)
                    {
                        // Densidad lumínica media -> acotar a máx 2 por eje
                        countU = Mathf.Min(countU, 2);
                        countV = Mathf.Min(countV, 2);
                    }

                    int totalFixtures = countU * countV;
                    // En alta luminosidad / SuperIlluminated mantener toda la potencia sin atenuar por cantidad de focos
                    float perIntensity = (isSafe || isHighLight)
                        ? cuadroIntensity
                        : (cuadroIntensity / Mathf.Pow(totalFixtures, 0.35f));
                    float perRange = isSafe ? Mathf.Max(cuadroRange, 22f) : cuadroRange;

                    for (int iu = 0; iu < countU; iu++)
                    {
                        float tu = countU == 1 ? 0f : Mathf.Lerp(-0.28f, 0.28f, iu / (float)(countU - 1));
                        for (int iv = 0; iv < countV; iv++)
                        {
                            float tv = countV == 1 ? 0f : Mathf.Lerp(-0.28f, 0.28f, iv / (float)(countV - 1));
                            Vector3 fPos = cuadroPos + axisU * (tu * spanU) + axisV * (tv * spanV);
                            if (!TrySnapCuadroToSolidCeiling(fPos, ceilingNormal, ceilingBounds, panelScale, out Vector3 snappedPos))
                                continue;
                            bool permanentStatic = isSafe || Random.value < 0.45f;
                            float randomPerRange = Mathf.Clamp(perRange * Random.Range(0.85f, 1.45f), ceilingToFloorDist * 1.6f, 80f);
                            CuadroDeLuz.Create(
                                snappedPos,
                                panelScale,
                                ceilingBounds,
                                lightParent,
                                perIntensity,
                                randomPerRange,
                                permanentStatic,
                                cuadroColor,
                                ceilingNormal,
                                roomVolBounds);
                        }
                    }
                }
            }
            else
            {
                // Cuarto sumido en la oscuridad total
                rd.illuminationLevel = 0f;
            }
            
            allRoomData.Add(rd);
        }

        // Conectar adyacencias considerando grosor de paredes entre cuartos consecutivos y conexiones verticales
        int maxDistAdyacencia = Mathf.Max(grosorParedMaximo + 4, 6);
        for (int i = 0; i < allRoomData.Count; i++)
        {
            for (int j = i + 1; j < allRoomData.Count; j++)
            {
                RectInt a = leafNodes[i].room;
                RectInt b = leafNodes[j].room;

                // Revisar si están separados por pared o pasillo cercano
                bool cercaX = (Mathf.Abs(a.xMax - b.xMin) <= maxDistAdyacencia || Mathf.Abs(a.xMin - b.xMax) <= maxDistAdyacencia)
                              && (Mathf.Max(a.yMin, b.yMin) < Mathf.Min(a.yMax, b.yMax) + maxDistAdyacencia);
                bool cercaY = (Mathf.Abs(a.yMax - b.yMin) <= maxDistAdyacencia || Mathf.Abs(a.yMin - b.yMax) <= maxDistAdyacencia)
                              && (Mathf.Max(a.xMin, b.xMin) < Mathf.Min(a.xMax, b.xMax) + maxDistAdyacencia);
                bool solapa = a.xMin < b.xMax + maxDistAdyacencia && a.xMax > b.xMin - maxDistAdyacencia
                           && a.yMin < b.yMax + maxDistAdyacencia && a.yMax > b.yMin - maxDistAdyacencia;

                if (cercaX || cercaY || solapa)
                {
                    allRoomData[i].adjacentRooms.Add(allRoomData[j]);
                    allRoomData[j].adjacentRooms.Add(allRoomData[i]);
                }
            }
        }

        // Conectar adyacencias explícitas para cuartos conectados por rampas verticales
        if (conexionesVerticales != null)
        {
            foreach (var cv in conexionesVerticales)
            {
                if (cv.cuartoInferior == null || cv.cuartoSuperior == null) continue;
                int idxBajo = leafNodes.IndexOf(cv.cuartoInferior);
                int idxAlto = leafNodes.IndexOf(cv.cuartoSuperior);
                if (idxBajo >= 0 && idxAlto >= 0 && idxBajo < allRoomData.Count && idxAlto < allRoomData.Count)
                {
                    allRoomData[idxBajo].isAlwaysRendered = true;
                    allRoomData[idxAlto].isAlwaysRendered = true;
                    if (!allRoomData[idxBajo].adjacentRooms.Contains(allRoomData[idxAlto]))
                        allRoomData[idxBajo].adjacentRooms.Add(allRoomData[idxAlto]);
                    if (!allRoomData[idxAlto].adjacentRooms.Contains(allRoomData[idxBajo]))
                        allRoomData[idxAlto].adjacentRooms.Add(allRoomData[idxBajo]);

                    // Propagar adyacencia a los vecinos inmediatos en ambas capas para que mirar a través
                    // de la rampa o portal vertical jamás deje huecos negros ni apague cuartos visibles
                    foreach (var vBajo in allRoomData[idxBajo].adjacentRooms)
                    {
                        if (vBajo != null && !allRoomData[idxAlto].adjacentRooms.Contains(vBajo))
                            allRoomData[idxAlto].adjacentRooms.Add(vBajo);
                    }
                    foreach (var vAlto in allRoomData[idxAlto].adjacentRooms)
                    {
                        if (vAlto != null && !allRoomData[idxBajo].adjacentRooms.Contains(vAlto))
                            allRoomData[idxBajo].adjacentRooms.Add(vAlto);
                    }
                }
            }
        }

        // Garantizar visibilidad continua para habitaciones con arquitectura 3D vertical (Pit Rooms, Atrios, Mezzanines)
        if (plan3D != null)
        {
            foreach (var info in plan3D)
            {
                if (info != null && info.node != null)
                {
                    int nodeIdx = leafNodes.IndexOf(info.node);
                    if (nodeIdx >= 0 && nodeIdx < allRoomData.Count)
                    {
                        allRoomData[nodeIdx].isAlwaysRendered = true;
                    }
                }
            }
        }

        MarkRoomSpecial(startRoom, "START ZONE", startRoomColor);
        // Nota: Se eliminó el cuarto final ("SAFE ZONE"). Ahora el escape se realiza retornando al punto de inicio.
        
        SpawnGravityAnchors();
        SpawnStairsForNoClimbMode();
        SpawnScatteredObjects();
        SpawnKeynotes();

        // Notificar al Gestor de Renderizado Dinámico con todas las habitaciones construidas
        if (DynamicLevelRenderer.Instance != null)
        {
            DynamicLevelRenderer.Instance.OnLevelGenerated(leafNodes, allRoomData);
        }
    }

    void SpawnGravityAnchors()
    {
        if (!enableGravityChangeMechanics || leafNodes == null || leafNodes.Count == 0) return;
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n == null || n == startRoom) continue;

            // Si no hay escalamiento, garantizar SIEMPRE un ancla en salas con salidas verticales (±Y) para poder subir/bajar por las paredes
            bool hasVerticalExit = !enableClimbingMechanics && n.hasRoom3D
                && (CountConnectionsOnFace3D(n, Vector3Int.up) > 0 || CountConnectionsOnFace3D(n, Vector3Int.down) > 0);
            bool shouldSpawn = hasVerticalExit || n.sizeTier == RoomSizeTier.Mediana || n.sizeTier == RoomSizeTier.Grande || Random.value < 0.35f;
            if (!shouldSpawn) continue;

            RectInt r = n.room;
            Vector3 roomMid = new Vector3(
                (r.x + (r.width - 1) * 0.5f) * cellSize,
                n.floorElevation + n.roomHeight * 0.5f,
                (r.y + (r.height - 1) * 0.5f) * cellSize);

            // Ubicar el ancla a altura alcanzable sobre el suelo real de esa sala
            Vector3 grav = GravityEventManager.GetGravityVector(n.roomOrientation).normalized;
            float halfSpan = Mathf.Abs(grav.y) > 0.5f
                ? n.roomHeight * 0.5f
                : (Mathf.Abs(grav.x) > 0.5f ? r.width * cellSize * 0.5f : r.height * cellSize * 0.5f);
            Vector3 anchorPos = roomMid + grav * Mathf.Max(0f, halfSpan - 1.55f);

            // Dirección objetivo: si es sala vertical sin escalamiento, priorizar pared lateral (Izq/Der/Frente/Detras) para caminar hacia arriba/abajo
            RoomGravityOrientation targetDir;
            if (hasVerticalExit)
            {
                RoomGravityOrientation[] lateralDirs = {
                    RoomGravityOrientation.Izquierda, RoomGravityOrientation.Derecha,
                    RoomGravityOrientation.Frente, RoomGravityOrientation.Detras
                };
                targetDir = lateralDirs[Random.Range(0, lateralDirs.Length)];
            }
            else
            {
                targetDir = Random.value < 0.55f
                    ? n.roomOrientation
                    : (RoomGravityOrientation)Random.Range(0, 6);
            }

            Transform parent = n.dynamicContainer != null ? n.dynamicContainer.transform : levelParent.transform;
            GravityAnchor.Create(anchorPos, targetDir, parent);
        }
    }

    /// <summary>
    /// Genera escaleras transitables SOLO cuando el escalamiento está desactivado (!enableClimbingMechanics).
    /// - Si la gravedad 6D está activa: solo se generan ocasionalmente (~35%, con tope) donde es pertinente
    ///   para no saturar el mapa y mantener el puzzle de buscar la orientación exacta de gravedad.
    /// - Si la gravedad 6D está desactivada: se genera una escalera en cada conexión vertical para garantizar 100% navegabilidad.
    /// </summary>
    void SpawnStairsForNoClimbMode()
    {
        if (enableClimbingMechanics || !usarGeneracion3DIsotropica || voxelGrid == null || leafNodes == null) return;

        int maxStairs = enableGravityChangeMechanics ? Mathf.Max(2, leafNodes.Count / 6) : leafNodes.Count;
        int stairsBuilt = 0;

        for (int i = 0; i < leafNodes.Count && stairsBuilt < maxStairs; i++)
        {
            BSPNode lower = leafNodes[i];
            if (lower == null || !lower.hasRoom3D) continue;
            BoundsInt bl = lower.room3D;
            if (bl.size.x < 3 || bl.size.z < 3) continue; // Necesita espacio mínimo para la escalera

            for (int j = 0; j < leafNodes.Count && stairsBuilt < maxStairs; j++)
            {
                if (i == j) continue;
                BSPNode upper = leafNodes[j];
                if (upper == null || !upper.hasRoom3D) continue;
                BoundsInt bu = upper.room3D;

                // Conexión vertical directa: techo de lower == muro compartido == suelo de upper
                if (bl.yMax + 1 != bu.y) continue;

                int wallY = bl.yMax;
                int minX = Mathf.Max(bl.x, bu.x), maxX = Mathf.Min(bl.xMax, bu.xMax);
                int minZ = Mathf.Max(bl.z, bu.z), maxZ = Mathf.Min(bl.zMax, bu.zMax);
                if (maxX <= minX || maxZ <= minZ) continue;

                // Buscar el centro de la abertura de puerta en wallY
                Vector3 doorSum = Vector3.zero;
                int doorCells = 0;
                for (int x = minX; x < maxX; x++)
                {
                    for (int z = minZ; z < maxZ; z++)
                    {
                        if (x >= 0 && x < isoSizeX && wallY >= 0 && wallY < isoSizeY && z >= 0 && z < isoSizeZ
                            && voxelGrid[x, wallY, z] == CellType.Door)
                        {
                            doorSum += new Vector3(x * cellSize, wallY * cellSize, z * cellSize);
                            doorCells++;
                        }
                    }
                }
                if (doorCells == 0) continue;

                // Si el modo gravedad está activado, generar solo de vez en cuando (~35%) cuando sea pertinente
                if (enableGravityChangeMechanics)
                {
                    bool pertinentOrient = lower.roomOrientation == RoomGravityOrientation.Normal
                        || lower.roomOrientation == RoomGravityOrientation.DeCabeza;
                    if (!pertinentOrient || Random.value > 0.35f) continue;
                }

                Vector3 doorCenter = doorSum / doorCells;
                float bottomY = bl.y * cellSize;
                float topY = bu.y * cellSize; // Nivel del suelo superior

                // Elegir dirección horizontal con más recorrido libre dentro de lower
                Vector3[] horizDirs = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
                float roomMinX = (bl.x - 0.3f) * cellSize, roomMaxX = (bl.xMax - 0.7f) * cellSize;
                float roomMinZ = (bl.z - 0.3f) * cellSize, roomMaxZ = (bl.zMax - 0.7f) * cellSize;
                Vector3 bestRunDir = Vector3.right;
                float bestAvail = -1f;
                for (int d = 0; d < 4; d++)
                {
                    Vector3 hd = horizDirs[d];
                    float avail = hd.x > 0.5f ? (roomMaxX - doorCenter.x)
                        : (hd.x < -0.5f ? (doorCenter.x - roomMinX)
                        : (hd.z > 0.5f ? (roomMaxZ - doorCenter.z) : (doorCenter.z - roomMinZ)));
                    if (avail > bestAvail) { bestAvail = avail; bestRunDir = hd; }
                }

                float runLength = Mathf.Clamp(bestAvail - 0.5f, cellSize * 1.15f, cellSize * 2.6f);
                Vector3 topEdge = new Vector3(doorCenter.x, topY, doorCenter.z) + bestRunDir * (cellSize * 0.35f);
                Vector3 bottomFoot = new Vector3(doorCenter.x, bottomY, doorCenter.z) + bestRunDir * (cellSize * 0.35f + runLength);

                Transform parent = lower.dynamicContainer != null ? lower.dynamicContainer.transform : levelParent.transform;
                BuildProceduralStaircase(bottomFoot, topEdge, cellSize * 0.72f, parent);
                stairsBuilt++;
            }
        }

        if (stairsBuilt > 0)
            Debug.Log($"[Escaleras] Se generaron {stairsBuilt} escaleras transitables (Modo sin escalamiento).");
    }

    void BuildProceduralStaircase(Vector3 bottomPoint, Vector3 topPoint, float stairWidth, Transform parent)
    {
        GameObject stairRoot = new GameObject("Escalera_Procedural");
        stairRoot.transform.SetParent(parent, false);
        stairRoot.layer = 6;

        Vector3 span = topPoint - bottomPoint;
        float height = Mathf.Abs(span.y);
        Vector3 horiz = new Vector3(span.x, 0f, span.z);
        float horizDist = Mathf.Max(0.8f, horiz.magnitude);
        Vector3 forward = horiz.normalized;
        Quaternion flatRot = Quaternion.LookRotation(forward, Vector3.up);

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material stepMat = new Material(shader);
        stepMat.color = new Color(0.24f, 0.25f, 0.28f);

        // 1. Peldaños visuales (sin collider individual para evitar tirones del CharacterController)
        int stepCount = Mathf.Clamp(Mathf.RoundToInt(height / 0.26f), 6, 22);
        float stepH = height / stepCount;
        float stepD = (horizDist / stepCount) * 1.15f;

        for (int s = 0; s < stepCount; s++)
        {
            float t = (s + 0.5f) / stepCount;
            Vector3 p = Vector3.Lerp(bottomPoint, topPoint, t);
            GameObject step = GameObject.CreatePrimitive(PrimitiveType.Cube);
            step.name = $"Peldano_{s}";
            Destroy(step.GetComponent<Collider>());
            step.layer = 6;
            step.transform.SetParent(stairRoot.transform, false);
            step.transform.SetPositionAndRotation(p - Vector3.up * (stepH * 0.5f), flatRot);
            step.transform.localScale = new Vector3(stairWidth, stepH, stepD);
            step.GetComponent<Renderer>().sharedMaterial = stepMat;
        }

        // 2. Collider invisible de rampa continua (layer 6) para subida/bajada 100% fluida
        GameObject rampCol = new GameObject("StairRampCollider");
        rampCol.layer = 6;
        rampCol.transform.SetParent(stairRoot.transform, false);
        float slopeLen = span.magnitude;
        rampCol.transform.position = (bottomPoint + topPoint) * 0.5f - Vector3.up * 0.12f;
        rampCol.transform.rotation = Quaternion.LookRotation(span.normalized, Vector3.up);
        BoxCollider bc = rampCol.AddComponent<BoxCollider>();
        bc.size = new Vector3(stairWidth, 0.22f, slopeLen + 0.3f);

        // 3. Largueros / pasamanos laterales visuales
        Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject rail = GameObject.CreatePrimitive(PrimitiveType.Cube);
            rail.name = side < 0 ? "Baranda_Izq" : "Baranda_Der";
            Destroy(rail.GetComponent<Collider>());
            rail.layer = 6;
            rail.transform.SetParent(stairRoot.transform, false);
            rail.transform.position = (bottomPoint + topPoint) * 0.5f + right * (side * stairWidth * 0.52f) + Vector3.up * 0.42f;
            rail.transform.rotation = Quaternion.LookRotation(span.normalized, Vector3.up);
            rail.transform.localScale = new Vector3(0.08f, 0.10f, slopeLen + 0.2f);
            rail.GetComponent<Renderer>().sharedMaterial = stepMat;
        }
    }

    GameObject CreateProceduralPropFallback(Vector3 pos, Quaternion rot, Transform parent)
    {
        int kind = Random.Range(0, 3);
        GameObject prop = GameObject.CreatePrimitive(PrimitiveType.Cube);
        prop.name = kind == 0 ? "Prop_Caja" : (kind == 1 ? "Prop_Archivador" : "Prop_MesaBloque");
        prop.transform.SetParent(parent, false);
        prop.transform.position = pos;
        prop.transform.rotation = rot;
        Vector3 dims = kind == 0
            ? new Vector3(0.95f, 0.95f, 0.95f)
            : (kind == 1 ? new Vector3(0.65f, 1.55f, 0.65f) : new Vector3(1.6f, 0.85f, 0.95f));
        prop.transform.localScale = dims;
        prop.transform.position += (rot * Vector3.up) * (dims.y * 0.5f);

        Renderer rend = prop.GetComponent<Renderer>();
        if (rend != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            Color c = kind == 0 ? new Color(0.45f, 0.34f, 0.22f) : (kind == 1 ? new Color(0.28f, 0.32f, 0.34f) : new Color(0.52f, 0.44f, 0.33f));
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.color = c;
            m.SetFloat("_Smoothness", 0.1f);
            rend.sharedMaterial = m;
        }
        return prop;
    }

    void SpawnScatteredObjects()
    {
        if (!enableEnvironmentObjects) return;
        bool hasPrefabs = objectPrefabs != null && objectPrefabs.Length > 0;

        // Clasificar TODAS las salas (excepto SafeRoom) por percentiles reales de noiseClutter
        // para garantizar siempre zonas claras de densidad NULA (vacías), BAJA, MEDIA y ALTA de objetos.
        List<BSPNode> nonSafeRooms = new List<BSPNode>();
        foreach (var node in leafNodes)
        {
            if (node == null || node.room.width < 2 || node.room.height < 2) continue;
            if (node.roomCategory != RoomCategory.HabitacionSegura && node.archetype != RoomArchetype.SafeRoom)
                nonSafeRooms.Add(node);
        }
        nonSafeRooms.Sort((a, b) => a.noiseClutter.CompareTo(b.noiseClutter));

        HashSet<BSPNode> nullDensityRooms = new HashSet<BSPNode>();
        HashSet<BSPNode> lowDensityRooms = new HashSet<BSPNode>();
        HashSet<BSPNode> highDensityRooms = new HashSet<BSPNode>();

        int nCount = nonSafeRooms.Count;
        int nullCutoff = Mathf.Max(1, Mathf.RoundToInt(nCount * 0.24f));   // ~24% densidad NULA (0 objetos -> salas vacías)
        int lowCutoff = Mathf.Max(nullCutoff + 1, Mathf.RoundToInt(nCount * 0.55f)); // ~31% densidad BAJA (1-2 objetos)
        int highStart = Mathf.Min(nCount - 1, Mathf.RoundToInt(nCount * 0.74f));     // ~26% densidad ALTA (abarrotadas)

        for (int idx = 0; idx < nCount; idx++)
        {
            BSPNode rn = nonSafeRooms[idx];
            if (rn.archetype == RoomArchetype.Empty || idx < nullCutoff)
            {
                nullDensityRooms.Add(rn);
                if (rn.archetype == RoomArchetype.Normal) rn.archetype = RoomArchetype.Empty;
            }
            else if (rn.archetype == RoomArchetype.Cluttered || idx >= highStart || rn.roomCategory == RoomCategory.Galeria)
            {
                highDensityRooms.Add(rn);
                if (rn.archetype == RoomArchetype.Normal) rn.archetype = RoomArchetype.Cluttered;
            }
            else if (idx < lowCutoff)
            {
                lowDensityRooms.Add(rn);
            }
        }

        int spawnedCount = 0;
        List<Vector3> placedInRoom = new List<Vector3>();

        foreach (BSPNode randomNode in leafNodes)
        {
            if (randomNode == null || randomNode.room.width < 2 || randomNode.room.height < 2) continue;
            if (nullDensityRooms.Contains(randomNode)) continue; // Densidad NULA: 0 objetos

            int spawnCount;
            if (randomNode.roomCategory == RoomCategory.HabitacionSegura || randomNode.archetype == RoomArchetype.SafeRoom)
            {
                spawnCount = Random.Range(1, 3); // Reducida y solo en esquinas
            }
            else if (highDensityRooms.Contains(randomNode))
            {
                // Zona de ALTA densidad de objetos (escalada al tamaño de la sala)
                if (randomNode.sizeTier == RoomSizeTier.Grande || randomNode.roomCategory == RoomCategory.Galeria || randomNode.roomCategory == RoomCategory.Almacen)
                    spawnCount = Random.Range(9, 15);
                else if (randomNode.sizeTier == RoomSizeTier.Mediana)
                    spawnCount = Random.Range(6, 10);
                else
                    spawnCount = Random.Range(4, 7);
            }
            else if (lowDensityRooms.Contains(randomNode))
            {
                // Zona de BAJA densidad de objetos
                spawnCount = Random.Range(1, 3);
            }
            else
            {
                // Zona de densidad MEDIA
                spawnCount = randomNode.sizeTier == RoomSizeTier.Grande ? Random.Range(4, 7) : Random.Range(2, 5);
            }

            placedInRoom.Clear();

            RectInt r = randomNode.room;
            Vector3 grav = GravityEventManager.GetGravityVector(randomNode.roomOrientation).normalized;
            Vector3 roomUp = -grav;
            float minX = (r.x - 0.35f) * cellSize;
            float maxX = (r.xMax - 0.65f) * cellSize;
            float minZ = (r.y - 0.35f) * cellSize;
            float maxZ = (r.yMax - 0.65f) * cellSize;
            float minY = randomNode.floorElevation + 0.35f;
            float maxY = randomNode.floorElevation + randomNode.roomHeight - 0.35f;

            for (int i = 0; i < spawnCount; i++)
            {
                bool placed = false;
                for (int attempt = 0; attempt < 8 && !placed; attempt++)
                {
                    // Punto interior aleatorio (o esquina si es Habitación Segura)
                    Vector3 probe;
                    if (randomNode.roomCategory == RoomCategory.HabitacionSegura)
                    {
                        int corner = (i + attempt) % 4;
                        float px = (corner == 0 || corner == 2) ? minX : maxX;
                        float pz = (corner == 0 || corner == 1) ? minZ : maxZ;
                        float py = Mathf.Lerp(minY, maxY, 0.5f);
                        probe = new Vector3(px, py, pz);
                    }
                    else
                    {
                        probe = new Vector3(
                            Random.Range(minX, Mathf.Max(minX, maxX)),
                            Random.Range(minY, Mathf.Max(minY, maxY)),
                            Random.Range(minZ, Mathf.Max(minZ, maxZ)));
                    }

                    // Elegir dirección de apoyo: suelo real (o pared lateral solo si la gravedad 6D está activa)
                    Vector3 supportDir = grav;
                    bool tryWall = enableGravityChangeMechanics
                        && randomNode.roomCategory != RoomCategory.HabitacionSegura
                        && wallObjectProbability > 0f && Random.value < wallObjectProbability;
                    if (tryWall)
                    {
                        Vector3[] orthoDirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
                        for (int a = 0; a < 6; a++)
                        {
                            Vector3 d = orthoDirs[Random.Range(0, 6)];
                            if (Vector3.Dot(d, -grav) > 0.5f) continue;
                            if (Mathf.Abs(Vector3.Dot(d, grav)) < 0.5f) { supportDir = d; break; }
                        }
                    }

                    // Raycast físico sobre la capa Room (6) para apoyar el objeto limpiamente sobre suelo o pared real
                    if (!Physics.Raycast(probe, supportDir, out RaycastHit hit, 14f, 1 << 6, QueryTriggerInteraction.Ignore))
                        continue;

                    Vector3 spawnPos = hit.point + hit.normal * 0.03f;
                    // Separación mínima entre objetos en la misma sala para evitar encimamientos
                    bool tooCloseObj = false;
                    for (int po = 0; po < placedInRoom.Count; po++)
                    {
                        if ((placedInRoom[po] - spawnPos).sqrMagnitude < 1.25f * 1.25f)
                        {
                            tooCloseObj = true;
                            break;
                        }
                    }
                    if (tooCloseObj) continue;

                    Quaternion spawnRot = Quaternion.FromToRotation(Vector3.up, hit.normal) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

                    // Evitar bloquear exactamente el punto de spawn del jugador en startRoom
                    if (startRoom != null && randomNode == startRoom)
                    {
                        Vector3 startMid = new Vector3(
                            (startRoom.room.x + (startRoom.room.width - 1) * 0.5f) * cellSize,
                            startRoom.floorElevation + startRoom.roomHeight * 0.5f,
                            (startRoom.room.y + (startRoom.room.height - 1) * 0.5f) * cellSize);
                        if (Vector3.Distance(spawnPos, startMid) <= 1.4f) continue;
                    }

                    // Emparentar a levelParent para que nunca desaparezcan por culling de chunks
                    Transform parentTransform = levelParent.transform;
                    GameObject selectedPrefab = hasPrefabs ? objectPrefabs[Random.Range(0, objectPrefabs.Length)] : null;

                    if (selectedPrefab != null)
                    {
                        GameObject inst = Instantiate(selectedPrefab, spawnPos, spawnRot, parentTransform);
                        inst.SetActive(true);
                        float randomScale = Mathf.Clamp(Random.Range(minObjectScale, maxObjectScale), 0.75f, 1.8f);
                        inst.transform.localScale = inst.transform.localScale * randomScale;

                        // Compensar si el pivote del prefab está en el centro y quedó parcialmente enterrado en la superficie
                        Renderer[] rs = inst.GetComponentsInChildren<Renderer>(true);
                        if (rs != null && rs.Length > 0)
                        {
                            Bounds b = rs[0].bounds;
                            for (int ri = 1; ri < rs.Length; ri++) b.Encapsulate(rs[ri].bounds);
                            float minProj = Vector3.Dot(b.center - hit.point, hit.normal) - Mathf.Abs(Vector3.Dot(b.extents, hit.normal));
                            if (minProj < 0f)
                                inst.transform.position += hit.normal * (-minProj + 0.02f);
                        }
                    }
                    else
                    {
                        CreateProceduralPropFallback(spawnPos, spawnRot, parentTransform);
                    }
                    placedInRoom.Add(spawnPos);
                    spawnedCount++;
                    placed = true;
                }
            }
        }
        Debug.Log($"[Objetos] {spawnedCount} objetos generados · Zonas Nula(Vacías)={nullDensityRooms.Count}, Baja={lowDensityRooms.Count}, Alta={highDensityRooms.Count}.");
    }

    bool TryPickWallSurfaceInRoom(BSPNode node, out Vector2Int floorCell, out Vector3 inwardNormal)
    {
        floorCell = default;
        inwardNormal = Vector3.forward;
        if (node == null) return false;

        RectInt r = node.room;
        List<KeyValuePair<Vector2Int, Vector3>> walls = new List<KeyValuePair<Vector2Int, Vector3>>();
        List<KeyValuePair<Vector2Int, Vector3>> columns = new List<KeyValuePair<Vector2Int, Vector3>>();

        int startX = Mathf.Max(0, r.x);
        int endX = Mathf.Min(mapWidth, r.x + r.width);
        int startZ = Mathf.Max(0, r.y);
        int endZ = Mathf.Min(mapDepth, r.y + r.height);

        for (int x = startX; x < endX; x++)
        {
            for (int z = startZ; z < endZ; z++)
            {
                Vector2Int cur = new Vector2Int(x, z);
                if (GetCellTypeAt(x, z, node.layerIndex) != CellType.Floor || pillarCells.Contains(cur)) continue;
                TryAddKeynoteSurface(x - 1, z, cur, Vector3.right, walls, columns, node.layerIndex);
                TryAddKeynoteSurface(x + 1, z, cur, Vector3.left, walls, columns, node.layerIndex);
                TryAddKeynoteSurface(x, z - 1, cur, Vector3.forward, walls, columns, node.layerIndex);
                TryAddKeynoteSurface(x, z + 1, cur, Vector3.back, walls, columns, node.layerIndex);
            }
        }

        List<KeyValuePair<Vector2Int, Vector3>> pool = (columns.Count > 0 && (walls.Count == 0 || Random.value < 0.35f)) ? columns : walls;
        if (pool.Count == 0) return false;

        var chosen = pool[Random.Range(0, pool.Count)];
        floorCell = chosen.Key;
        inwardNormal = chosen.Value;
        return true;
    }

    void TryAddKeynoteSurface(
        int neighborX, int neighborZ, Vector2Int floorCell, Vector3 inwardNormal,
        List<KeyValuePair<Vector2Int, Vector3>> wallList,
        List<KeyValuePair<Vector2Int, Vector3>> columnList,
        int layer = 0)
    {
        if (neighborX < 0 || neighborX >= mapWidth || neighborZ < 0 || neighborZ >= mapDepth) return;
        Vector2Int neighbor = new Vector2Int(neighborX, neighborZ);
        if (pillarCells.Contains(neighbor))
        {
            columnList.Add(new KeyValuePair<Vector2Int, Vector3>(floorCell, inwardNormal));
        }
        else if (GetCellTypeAt(neighborX, neighborZ, layer) == CellType.Wall)
        {
            wallList.Add(new KeyValuePair<Vector2Int, Vector3>(floorCell, inwardNormal));
        }
    }

    void SpawnKeynotes()
    {
        if (keynotePrefab == null) return;
        
        int requiredKeynotes = Mathf.Max(1, numberOfKeynotes);
        int eligibleRooms = Mathf.Max(1, leafNodes.Count - 1);
        // Fórmula de abundancia: generar ~55% de las salas (o al menos 3x los requeridos) para que el jugador encuentre
        // los paneles necesarios explorando orgánicamente sin tener que recorrer el 100% del laberinto
        int numKeynotes = Mathf.Clamp(
            Mathf.Max(requiredKeynotes * 3, Mathf.RoundToInt(eligibleRooms * 0.55f)),
            requiredKeynotes + 2,
            eligibleRooms);
        int spawned = 0;
        
        // Barajar cuartos
        List<BSPNode> shuffledNodes = new List<BSPNode>(leafNodes);
        for(int i = 0; i < shuffledNodes.Count; i++) {
            BSPNode temp = shuffledNodes[i]; int rIdx = Random.Range(i, shuffledNodes.Count);
            shuffledNodes[i] = shuffledNodes[rIdx]; shuffledNodes[rIdx] = temp;
        }

        foreach(var node in shuffledNodes)
        {
            if (spawned >= numKeynotes) break;
            if (node == startRoom || node == endRoom) continue; // No misiones en zonas seguras

            RectInt r = node.room;
            List<KeyValuePair<Vector2Int, Vector3>> possibleWalls = new List<KeyValuePair<Vector2Int, Vector3>>();
            List<KeyValuePair<Vector2Int, Vector3>> possibleColumns = new List<KeyValuePair<Vector2Int, Vector3>>();

            // Buscar celdas de piso libres adyacentes a paredes sólidas O columnas interiores (en el layer real del cuarto)
            int startX = Mathf.Max(0, r.x);
            int endX = Mathf.Min(mapWidth, r.x + r.width);
            int startZ = Mathf.Max(0, r.y);
            int endZ = Mathf.Min(mapDepth, r.y + r.height);
            int nodeLayer = node.layerIndex;

            for (int x = startX; x < endX; x++) {
                for (int z = startZ; z < endZ; z++) {
                    Vector2Int cur = new Vector2Int(x, z);
                    if (GetCellTypeAt(x, z, nodeLayer) != CellType.Floor || pillarCells.Contains(cur)) continue;

                    TryAddKeynoteSurface(x - 1, z, cur, Vector3.right, possibleWalls, possibleColumns, nodeLayer);
                    TryAddKeynoteSurface(x + 1, z, cur, Vector3.left, possibleWalls, possibleColumns, nodeLayer);
                    TryAddKeynoteSurface(x, z - 1, cur, Vector3.forward, possibleWalls, possibleColumns, nodeLayer);
                    TryAddKeynoteSurface(x, z + 1, cur, Vector3.back, possibleWalls, possibleColumns, nodeLayer);
                }
            }

            List<KeyValuePair<Vector2Int, Vector3>> chosenPool =
                (possibleColumns.Count > 0 && (possibleWalls.Count == 0 || Random.value < 0.45f))
                ? possibleColumns
                : possibleWalls;

            if (chosenPool.Count > 0)
            {
                // Elegir una cara de pared o columna aleatoria
                var chosen = chosenPool[Random.Range(0, chosenPool.Count)];
                Vector2Int cell = chosen.Key;
                Vector3 normal = chosen.Value; // Hacia adentro del cuarto

                // Altura aleatoria respetando la elevación del piso y el techo de la sala
                float minY = Mathf.Max(0.8f, keynoteMinHeight);
                float maxY = Mathf.Max(minY, Mathf.Min(keynoteMaxHeight, node.roomHeight - 0.75f));
                float spawnY = node.floorElevation + Random.Range(minY, maxY);

                // El centro de la celda de piso a la altura elegida
                Vector3 cellCenter = new Vector3(cell.x * cellSize, spawnY, cell.y * cellSize);
                
                // Mover hacia la pared o columna (en dirección opuesta a la normal)
                Vector3 spawnPos = cellCenter - normal * (cellSize * 0.48f);
                Quaternion rot = Quaternion.LookRotation(normal);

                GameObject keynote = Instantiate(keynotePrefab, spawnPos, rot);
                keynote.transform.SetParent(node.dynamicContainer != null ? node.dynamicContainer.transform : levelParent.transform);
                
                // Asignar eventos de panel con tasa reducida de Fobia Presuntiva (~20% fobia, ~55% registro, ~25% misión)
                Keynote kn = keynote.GetComponent<Keynote>();
                if (kn == null) kn = keynote.AddComponent<Keynote>();

                float eventRoll = Random.value;
                if (eventRoll < 0.20f)
                {
                    int phobiaPick = Random.Range(0, 7);
                    kn.eventType = KeynoteEventType.FobiaPresuntiva;
                    kn.missionText = "";
                    switch (phobiaPick)
                    {
                        case 0:
                            kn.storyTitle = "Registro · Foco en Penumbra";
                            kn.storyText = "\"La oscuridad aquí no está vacía: sientes que algo se mueve cuando no hay luz.\"";
                            kn.associatedPhobia = PhobiaType.Nyctophobia;
                            break;
                        case 1:
                            kn.storyTitle = "Registro · Salas Vacías";
                            kn.storyText = "\"Las habitaciones completamente vacías resuenan con un silencio insoportable.\"";
                            kn.associatedPhobia = PhobiaType.Agoraphobia;
                            break;
                        case 2:
                            kn.storyTitle = "Registro · Cuarto Estrecho";
                            kn.storyText = "\"El aire se vuelve denso en los cuartos pequeños y las paredes parecen cerrarse.\"";
                            kn.associatedPhobia = PhobiaType.Claustrophobia;
                            break;
                        case 3:
                            kn.storyTitle = "Registro · Abismo Vertical";
                            kn.storyText = "\"Mirar hacia abajo en los pozos gravitatorios te revuelve el estómago.\"";
                            kn.associatedPhobia = PhobiaType.Vertigo;
                            break;
                        case 4:
                            kn.storyTitle = "Registro · Inmensidad";
                            kn.storyText = "\"Los techos colosales de las salas gigantes te hacen sentir diminuto.\"";
                            kn.associatedPhobia = PhobiaType.Batophobia;
                            break;
                        case 5:
                            kn.storyTitle = "Registro · Desorden Inquietante";
                            kn.storyText = "\"Demasiados objetos fuera de lugar... cualquiera de ellos podría moverse.\"";
                            kn.associatedPhobia = PhobiaType.Ataxophobia;
                            break;
                        default:
                            kn.storyTitle = "Registro · Presencias Espectrales";
                            kn.storyText = "\"Siluetas translúcidas cruzan los muros en silencio observándote.\"";
                            kn.associatedPhobia = PhobiaType.Phasmophobia;
                            break;
                    }
                }
                else if (eventRoll < 0.45f)
                {
                    kn.eventType = KeynoteEventType.MisionExploracion;
                    kn.storyTitle = "Registro · Directiva Táctica";
                    kn.storyText = "\"Mensaje de auxilio interceptado: Hay un punto de abastecimiento cruzando los atrios del sector cercano.\"";
                    kn.missionText = "Explora los atrios cercanos y busca suministros.";
                }
                else
                {
                    kn.eventType = KeynoteEventType.RegistroNarrativo;
                    kn.missionText = "";
                    if (spawned % 2 == 0)
                    {
                        kn.storyTitle = "Registro · Bitácora de Campo";
                        kn.storyText = "\"Día 3. Los corredores mutan al parpadear. Alguien dejó marcas en las columnas tratando de cartografiar este laberinto infinito.\"";
                    }
                    else
                    {
                        kn.storyTitle = "Registro · Nota del Desconocido";
                        kn.storyText = "\"Una frase grabada en el marco: 'El camino de regreso no está hacia adelante; recuerda siempre la sala por donde entraste'.\"";
                    }
                }
                kn.completionText = $"Panel {spawned + 1} descifrado.";

                spawned++;
            }
        }

        if (MissionManager.Instance != null && spawned > 0)
        {
            // La misión exige solo los paneles requeridos (requiredKeynotes), aunque haya muchos más repartidos por el mapa
            MissionManager.Instance.InitKeynoteCount(Mathf.Min(requiredKeynotes, spawned));
        }
    }

    public bool IsCellInSafeRoom(int x, int z, int layer)
    {
        if (leafNodes == null) return false;
        Vector2Int p = new Vector2Int(x, z);
        for (int i = 0; i < leafNodes.Count; i++)
        {
            BSPNode n = leafNodes[i];
            if (n != null && n.archetype == RoomArchetype.SafeRoom && n.layerIndex == layer && n.room.Contains(p))
            {
                return true;
            }
        }
        return false;
    }

    private Material safePerimeterMaterial;

    void DelimitarPerimetroCuartoSeguro(BSPNode node)
    {
        if (node == null) return;
        if (safePerimeterMaterial == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            safePerimeterMaterial = new Material(s);
            Color c = new Color(0.16f, 0.96f, 0.68f, 1f);
            if (safePerimeterMaterial.HasProperty("_BaseColor")) safePerimeterMaterial.SetColor("_BaseColor", c);
            if (safePerimeterMaterial.HasProperty("_Color")) safePerimeterMaterial.color = c;
        }

        RectInt r = node.room;
        Transform parent = node.dynamicContainer != null ? node.dynamicContainer.transform : levelParent.transform;
        float minX = (r.x - 0.44f) * cellSize;
        float maxX = (r.x + r.width - 0.56f) * cellSize;
        float minZ = (r.y - 0.44f) * cellSize;
        float maxZ = (r.y + r.height - 0.56f) * cellSize;
        float spanX = Mathf.Max(0.5f, maxX - minX);
        float spanZ = Mathf.Max(0.5f, maxZ - minZ);
        float spanY = Mathf.Max(1.0f, node.roomHeight - 0.24f);
        Vector3 roomCenter = new Vector3((minX + maxX) * 0.5f, node.floorElevation + node.roomHeight * 0.5f, (minZ + maxZ) * 0.5f);

        // Orientar el perímetro y las 4 balizas sobre el SUELO REAL según node.roomOrientation
        Vector3 grav = GravityEventManager.GetGravityVector(node.roomOrientation).normalized;
        Vector3 roomUp = -grav;
        float localH = Mathf.Abs(roomUp.y) > 0.5f ? node.roomHeight : (Mathf.Abs(roomUp.x) > 0.5f ? spanX : spanZ);
        float widthX = Mathf.Abs(roomUp.x) > 0.5f ? spanY : spanX;
        float depthZ = Mathf.Abs(roomUp.z) > 0.5f ? spanY : spanZ;

        GameObject borderRoot = new GameObject("SafeRoom_Perimeter");
        borderRoot.transform.SetParent(parent, false);
        borderRoot.transform.position = roomCenter + grav * (localH * 0.5f);
        borderRoot.transform.rotation = Quaternion.FromToRotation(Vector3.up, roomUp);

        float halfW = widthX * 0.5f;
        float halfD = depthZ * 0.5f;
        float yLine = 0.03f;
        float stripW = 0.22f;
        float stripH = 0.04f;

        CreateSafeStrip(borderRoot.transform, "SafeBorder_South", new Vector3(0f, yLine, -halfD), new Vector3(widthX + stripW, stripH, stripW));
        CreateSafeStrip(borderRoot.transform, "SafeBorder_North", new Vector3(0f, yLine, halfD), new Vector3(widthX + stripW, stripH, stripW));
        CreateSafeStrip(borderRoot.transform, "SafeBorder_West", new Vector3(-halfW, yLine, 0f), new Vector3(stripW, stripH, depthZ));
        CreateSafeStrip(borderRoot.transform, "SafeBorder_East", new Vector3(halfW, yLine, 0f), new Vector3(stripW, stripH, depthZ));

        // Balizas sutiles en las 4 esquinas del suelo real
        float postH = 0.9f;
        float postY = postH * 0.5f;
        Vector3 postScale = new Vector3(0.16f, postH, 0.16f);
        CreateSafeStrip(borderRoot.transform, "SafeCorner_SW", new Vector3(-halfW, postY, -halfD), postScale);
        CreateSafeStrip(borderRoot.transform, "SafeCorner_SE", new Vector3(halfW, postY, -halfD), postScale);
        CreateSafeStrip(borderRoot.transform, "SafeCorner_NW", new Vector3(-halfW, postY, halfD), postScale);
        CreateSafeStrip(borderRoot.transform, "SafeCorner_NE", new Vector3(halfW, postY, halfD), postScale);
    }

    void CreateSafeStrip(Transform parent, string name, Vector3 localPos, Vector3 scale)
    {
        GameObject strip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        strip.name = name;
        Destroy(strip.GetComponent<Collider>());
        strip.transform.SetParent(parent, false);
        strip.transform.localPosition = localPos;
        strip.transform.localScale = scale;
        strip.GetComponent<Renderer>().sharedMaterial = safePerimeterMaterial;
    }

    void MarkRoomSpecial(BSPNode node, string label, Color col)
    {
        if (node == null) return;
        RectInt r = node.room;
        Vector3 roomMid = new Vector3(
            (r.x + (r.width - 1) / 2f) * cellSize,
            node.floorElevation + node.roomHeight * 0.5f,
            (r.y + (r.height - 1) / 2f) * cellSize
        );
        // Colocar la plataforma cuadrada sólida exactamente sobre el SUELO REAL de la orientación de la sala
        Vector3 grav = GravityEventManager.GetGravityVector(node.roomOrientation).normalized;
        Vector3 roomUp = -grav;
        float halfSpan = Mathf.Abs(grav.y) > 0.5f
            ? node.roomHeight * 0.5f
            : (Mathf.Abs(grav.x) > 0.5f ? r.width * cellSize * 0.5f : r.height * cellSize * 0.5f);
        Vector3 floorMarkerPos = roomMid + grav * (halfSpan - 0.07f);
        
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.transform.position = floorMarkerPos;
        marker.transform.rotation = Quaternion.FromToRotation(Vector3.up, roomUp);
        marker.transform.localScale = new Vector3(2.5f, 0.14f, 2.5f);
        marker.GetComponent<Renderer>().material.color = col;
        marker.name = label;
        marker.layer = 6; // Collider sólido en capa 'Room'
        marker.isStatic = true;
        
        Transform chunkParent = node.dynamicContainer != null ? node.dynamicContainer.transform : levelParent.transform;
        marker.transform.SetParent(chunkParent);
        
        if (label == "START ZONE")
        {
            // Trigger de retorno y escape al inicio cubriendo todo el dominio de la sala segura
            GameObject triggerObj = new GameObject("StartZoneEscapeVolume");
            triggerObj.transform.SetParent(chunkParent, false);
            triggerObj.transform.position = roomMid;
            BoxCollider trigger = triggerObj.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(r.width * cellSize, node.roomHeight + 2f, r.height * cellSize);
            StartZoneEscapeTrigger escapeCtrl = triggerObj.AddComponent<StartZoneEscapeTrigger>();
            escapeCtrl.visualMarker = marker.transform;
        }
    }

    void InstanciarBarrera(int x, int z, Transform parent)
    {
        Vector3 pos = new Vector3(x * cellSize, minWallHeight / 2f, z * cellSize);
        GameObject barrera = GameObject.CreatePrimitive(PrimitiveType.Cube);
        barrera.transform.position = pos;
        barrera.transform.localScale = new Vector3(cellSize, minWallHeight, cellSize);
        barrera.transform.SetParent(parent);
        barrera.GetComponent<Renderer>().material.color = Color.red; // Barrera roja para que se note bloqueada
        barrera.layer = 7; // Asignar capa 'Wall'
        
        if (ControladorNivel.Instancia != null)
        {
            ControladorNivel.Instancia.barrerasSalida.Add(barrera);
        }
    }

    void CreatePlaceholder(string name, Vector3 pos, Color color, Vector3 scale, Transform parent)
    {
        GameObject placeholder = GameObject.CreatePrimitive(PrimitiveType.Cube);
        placeholder.name = "Placeholder_" + name;
        placeholder.transform.position = pos;
        placeholder.transform.localScale = scale;
        placeholder.GetComponent<Renderer>().material.color = color;
        placeholder.transform.SetParent(parent);
    }

    /// <summary>
    /// Construye una grilla 3D segregada por capas verticales (layers).
    /// Permite que el mapa/minimapa renderice de forma limpia y exclusiva las habitaciones y paredes del piso actual.
    /// </summary>
    public void BuildGridPorLayer()
    {
        if (usarGeneracion3DIsotropica && voxelGrid != null) return;
        if (usarGeneracion3DVolumetrica && gridPorLayer != null) return;
        int numLayers = Mathf.Max(1, maxLayers);
        gridPorLayer = new CellType[numLayers, mapWidth, mapDepth];

        for (int l = 0; l < numLayers; l++)
        {
            for (int x = 0; x < mapWidth; x++)
            {
                for (int z = 0; z < mapDepth; z++)
                {
                    gridPorLayer[l, x, z] = CellType.Empty;
                }
            }
        }

        if (leafNodes != null)
        {
            foreach (var node in leafNodes)
            {
                if (node == null) continue;
                int l = Mathf.Clamp(node.layerIndex, 0, numLayers - 1);

                List<RectInt> cuartos = new List<RectInt>();
                if (node.subRooms != null && node.subRooms.Count > 0)
                {
                    foreach (var sub in node.subRooms) cuartos.Add(sub.room);
                }
                else
                {
                    cuartos.Add(node.room);
                }

                foreach (var r in cuartos)
                {
                    // 1. Marcar suelo del cuarto en este layer
                    for (int x = r.x; x < r.xMax; x++)
                    {
                        for (int z = r.y; z < r.yMax; z++)
                        {
                            if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                            {
                                CellType globalCell = grid[x, z];
                                gridPorLayer[l, x, z] = (globalCell == CellType.Empty) ? CellType.Floor : globalCell;
                            }
                        }
                    }

                    // 2. Marcar paredes perimetrales de la habitación en este layer respetando puertas y puentes
                    for (int x = r.x - 1; x <= r.xMax; x++)
                    {
                        if (x < 0 || x >= mapWidth) continue;
                        if (r.y - 1 >= 0 && gridPorLayer[l, x, r.y - 1] == CellType.Empty)
                        {
                            CellType g = grid[x, r.y - 1];
                            gridPorLayer[l, x, r.y - 1] = (g == CellType.Door || g == CellType.Bridge) ? g : CellType.Wall;
                        }
                        if (r.yMax < mapDepth && gridPorLayer[l, x, r.yMax] == CellType.Empty)
                        {
                            CellType g = grid[x, r.yMax];
                            gridPorLayer[l, x, r.yMax] = (g == CellType.Door || g == CellType.Bridge) ? g : CellType.Wall;
                        }
                    }
                    for (int z = r.y - 1; z <= r.yMax; z++)
                    {
                        if (z < 0 || z >= mapDepth) continue;
                        if (r.x - 1 >= 0 && gridPorLayer[l, r.x - 1, z] == CellType.Empty)
                        {
                            CellType g = grid[r.x - 1, z];
                            gridPorLayer[l, r.x - 1, z] = (g == CellType.Door || g == CellType.Bridge) ? g : CellType.Wall;
                        }
                        if (r.xMax < mapWidth && gridPorLayer[l, r.xMax, z] == CellType.Empty)
                        {
                            CellType g = grid[r.xMax, z];
                            gridPorLayer[l, r.xMax, z] = (g == CellType.Door || g == CellType.Bridge) ? g : CellType.Wall;
                        }
                    }
                }
            }
        }

        // 3. Registrar conexiones verticales (rampas) como puente en ambas capas para que el mapa muestre la salida/llegada
        if (conexionesVerticales != null)
        {
            foreach (var cv in conexionesVerticales)
            {
                if (cv.cuartoInferior == null || cv.cuartoSuperior == null) continue;
                int lInf = Mathf.Clamp(cv.cuartoInferior.layerIndex, 0, numLayers - 1);
                int lSup = Mathf.Clamp(cv.cuartoSuperior.layerIndex, 0, numLayers - 1);

                for (int x = cv.zonaEntrada.x; x < cv.zonaEntrada.xMax; x++)
                {
                    for (int z = cv.zonaEntrada.y; z < cv.zonaEntrada.yMax; z++)
                    {
                        if (x >= 0 && x < mapWidth && z >= 0 && z < mapDepth)
                        {
                            gridPorLayer[lInf, x, z] = CellType.Bridge;
                            gridPorLayer[lSup, x, z] = CellType.Bridge;
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Devuelve el layer actual en el que se encuentra el jugador de forma 100% precisa.
    /// Utiliza posición espacial exacta (coordenadas X, Z y elevación Y), comprobación contra
    /// las habitaciones registradas y cálculo vertical robusto para rampas y transiciones.
    /// </summary>
    public int GetPlayerCurrentLayer(Vector3? optPlayerPos = null)
    {
        Vector3 playerPos = Vector3.zero;
        bool hasPos = false;

        if (optPlayerPos.HasValue)
        {
            playerPos = optPlayerPos.Value;
            hasPos = true;
        }
        else
        {
            AnxietyManager am = Object.FindAnyObjectByType<AnxietyManager>();
            if (am != null)
            {
                playerPos = am.transform.position;
                hasPos = true;
            }
            else
            {
                GameObject playerGo = GameObject.FindGameObjectWithTag("Player");
                if (playerGo != null)
                {
                    playerPos = playerGo.transform.position;
                    hasPos = true;
                }
            }
        }

        if (!hasPos) return 0;

        int numLayers = Mathf.Max(1, maxLayers);
        float hCapa = Mathf.Min(layerHeight, maxLevelHeight / numLayers);

        // 1. Detección espacial exacta en las habitaciones (LeafNodes y SubRooms)
        if (leafNodes != null && leafNodes.Count > 0)
        {
            float gridX = playerPos.x / cellSize;
            float gridZ = playerPos.z / cellSize;

            for (int i = 0; i < leafNodes.Count; i++)
            {
                var node = leafNodes[i];
                if (node == null) continue;

                // Comprobar elevación vertical del nodo (con holgura para techos y desniveles)
                float minElevation = node.floorElevation - 1.2f;
                float maxElevation = node.floorElevation + node.roomHeight + 1.8f;
                if (playerPos.y < minElevation || playerPos.y > maxElevation) continue;

                // Comprobar si el punto (X, Z) cae dentro de la habitación o sus sub-cuartos
                bool inside = false;
                if (node.subRooms != null && node.subRooms.Count > 0)
                {
                    foreach (var sub in node.subRooms)
                    {
                        if (gridX >= sub.room.x - 0.5f && gridX <= sub.room.xMax + 0.5f &&
                            gridZ >= sub.room.y - 0.5f && gridZ <= sub.room.yMax + 0.5f)
                        {
                            inside = true;
                            break;
                        }
                    }
                }
                else
                {
                    if (gridX >= node.room.x - 0.5f && gridX <= node.room.xMax + 0.5f &&
                        gridZ >= node.room.y - 0.5f && gridZ <= node.room.yMax + 0.5f)
                    {
                        inside = true;
                    }
                }

                if (inside)
                {
                    return Mathf.Clamp(node.layerIndex, 0, numLayers - 1);
                }
            }
        }

        // 2. Si está en una rampa o transición entre capas, calcular directamente por elevación Y
        int layerCalculado = Mathf.Clamp(Mathf.FloorToInt((playerPos.y + (hCapa * 0.45f)) / Mathf.Max(1f, hCapa)), 0, numLayers - 1);
        return layerCalculado;
    }

    public CellType GetCellTypeAt(int x, int z, int layer)
    {
        if (usarGeneracion3DIsotropica && voxelGrid != null)
        {
            int y = Mathf.Clamp(layer, 0, isoSizeY - 1);
            if (x < 0 || x >= isoSizeX || z < 0 || z >= isoSizeZ) return CellType.Empty;
            return voxelGrid[x, y, z];
        }
        if (gridPorLayer == null)
            return (grid != null && x >= 0 && x < mapWidth && z >= 0 && z < mapDepth) ? grid[x, z] : CellType.Empty;

        int l = Mathf.Clamp(layer, 0, gridPorLayer.GetLength(0) - 1);
        if (x < 0 || x >= mapWidth || z < 0 || z >= mapDepth) return CellType.Empty;
        return gridPorLayer[l, x, z];
    }

    public bool TryGetStartRoomData(out RoomData startRoomData)
    {
        startRoomData = null;
        if (startRoom == null || allRoomData == null) return false;
        for (int i = 0; i < allRoomData.Count; i++)
        {
            RoomData rd = allRoomData[i];
            if (rd != null && rd.geometryContainer == startRoom.geometryContainer)
            {
                startRoomData = rd;
                return true;
            }
        }
        return false;
    }

    public bool TryGetNextRoomTowardStart(RoomData fromRoom, out RoomData nextRoom)
    {
        nextRoom = null;
        if (fromRoom == null || startRoom == null || leafNodes == null || allRoomData == null) return false;

        BSPNode fromNode = null;
        for (int i = 0; i < leafNodes.Count; i++)
        {
            if (leafNodes[i] != null && leafNodes[i].geometryContainer == fromRoom.geometryContainer)
            {
                fromNode = leafNodes[i];
                break;
            }
        }
        if (fromNode == null || fromNode == startRoom) return false;

        // BFS desde startRoom hasta fromNode para encontrar el paso más corto de regreso
        Dictionary<BSPNode, BSPNode> cameFrom = new Dictionary<BSPNode, BSPNode>();
        Queue<BSPNode> q = new Queue<BSPNode>();
        cameFrom[startRoom] = null;
        q.Enqueue(startRoom);
        bool useIso = usarGeneracion3DIsotropica && voxelGrid != null;

        while (q.Count > 0)
        {
            BSPNode cur = q.Dequeue();
            if (cur == fromNode) break;

            for (int i = 0; i < leafNodes.Count; i++)
            {
                BSPNode other = leafNodes[i];
                if (other == null || cameFrom.ContainsKey(other)) continue;
                bool connected = useIso && cur.hasRoom3D && other.hasRoom3D
                    ? HasDoorBetween3D(cur, other)
                    : (cur.treeChildren.Contains(other) || other.treeChildren.Contains(cur));
                if (connected)
                {
                    cameFrom[other] = cur;
                    q.Enqueue(other);
                }
            }
        }

        if (!cameFrom.TryGetValue(fromNode, out BSPNode nextNode) || nextNode == null) return false;
        for (int i = 0; i < allRoomData.Count; i++)
        {
            RoomData rd = allRoomData[i];
            if (rd != null && rd.geometryContainer == nextNode.geometryContainer)
            {
                nextRoom = rd;
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Devuelve las entradas/salidas reales (puertas horizontales y conexiones verticales) de un RoomData
    /// expresadas en coordenadas normalizadas [-0.5, 0.5] sobre las 6 caras del cubo gemelo de la sala.
    /// </summary>
    public bool TryGetRoomCubeInfo(RoomData room, out Vector3 roomScale, List<Vector3> exitLocalPos, List<Vector3> exitFaceNormal, List<bool> exitIsVertical)
    {
        roomScale = Vector3.one;
        exitLocalPos.Clear();
        exitFaceNormal.Clear();
        exitIsVertical.Clear();
        if (room == null || leafNodes == null) return false;

        BSPNode matched = null;
        for (int i = 0; i < leafNodes.Count; i++)
        {
            if (leafNodes[i] != null && leafNodes[i].geometryContainer == room.geometryContainer)
            {
                matched = leafNodes[i];
                break;
            }
        }
        if (matched == null) return false;

        RectInt r = matched.room;
        float wWorld = Mathf.Max(cellSize, r.width * cellSize);
        float dWorld = Mathf.Max(cellSize, r.height * cellSize);
        float hWorld = Mathf.Max(2.5f, matched.roomHeight);
        float maxDim = Mathf.Max(wWorld, Mathf.Max(dWorld, hWorld));
        roomScale = new Vector3(
            Mathf.Clamp(wWorld / maxDim, 0.35f, 1f),
            Mathf.Clamp(hWorld / maxDim, 0.35f, 1f),
            Mathf.Clamp(dWorld / maxDim, 0.35f, 1f));

        // En modo 3D isotrópico, escanear las 6 caras del BoundsInt en voxelGrid
        if (usarGeneracion3DIsotropica && voxelGrid != null && matched.hasRoom3D)
        {
            ScanIsoFaceDoors(matched.room3D, Vector3Int.left, exitLocalPos, exitFaceNormal, exitIsVertical);
            ScanIsoFaceDoors(matched.room3D, Vector3Int.right, exitLocalPos, exitFaceNormal, exitIsVertical);
            ScanIsoFaceDoors(matched.room3D, Vector3Int.down, exitLocalPos, exitFaceNormal, exitIsVertical);
            ScanIsoFaceDoors(matched.room3D, Vector3Int.up, exitLocalPos, exitFaceNormal, exitIsVertical);
            ScanIsoFaceDoors(matched.room3D, Vector3Int.back, exitLocalPos, exitFaceNormal, exitIsVertical);
            ScanIsoFaceDoors(matched.room3D, Vector3Int.forward, exitLocalPos, exitFaceNormal, exitIsVertical);
            return true;
        }

        int l = matched.layerIndex;

        // 1. Escanear los 4 bordes horizontales buscando celdas Door (agrupando contiguas en un solo marcador)
        ScanEdgeDoors(r.x, r.xMax - 1, r.y - 1, true, l, r, Vector3.back, exitLocalPos, exitFaceNormal, exitIsVertical);
        ScanEdgeDoors(r.x, r.xMax - 1, r.yMax, true, l, r, Vector3.forward, exitLocalPos, exitFaceNormal, exitIsVertical);
        ScanEdgeDoors(r.y, r.yMax - 1, r.x - 1, false, l, r, Vector3.left, exitLocalPos, exitFaceNormal, exitIsVertical);
        ScanEdgeDoors(r.y, r.yMax - 1, r.xMax, false, l, r, Vector3.right, exitLocalPos, exitFaceNormal, exitIsVertical);

        // 2. Escanear conexiones verticales (cara superior +Y o inferior -Y)
        if (conexionesVerticales != null)
        {
            for (int i = 0; i < conexionesVerticales.Count; i++)
            {
                ConexionVertical cv = conexionesVerticales[i];
                if (cv.cuartoInferior == matched || cv.cuartoSuperior == matched)
                {
                    bool isTop = (cv.cuartoInferior == matched);
                    float nx = Mathf.Clamp(((cv.zonaEntrada.center.x - r.x) / Mathf.Max(1f, r.width)) - 0.5f, -0.35f, 0.35f);
                    float nz = Mathf.Clamp(((cv.zonaEntrada.center.y - r.y) / Mathf.Max(1f, r.height)) - 0.5f, -0.35f, 0.35f);
                    exitLocalPos.Add(new Vector3(nx, isTop ? 0.5f : -0.5f, nz));
                    exitFaceNormal.Add(isTop ? Vector3.up : Vector3.down);
                    exitIsVertical.Add(true);
                }
            }
        }

        return true;
    }

    void ScanIsoFaceDoors(
        BoundsInt b, Vector3Int dir,
        List<Vector3> posList, List<Vector3> normList, List<bool> vertList)
    {
        int axis, fixedCoord, uStart, uEnd, vStart, vEnd;
        if (dir.x != 0) { axis = 0; fixedCoord = dir.x > 0 ? b.xMax : (b.x - 1); uStart = b.y; uEnd = b.yMax; vStart = b.z; vEnd = b.zMax; }
        else if (dir.y != 0) { axis = 1; fixedCoord = dir.y > 0 ? b.yMax : (b.y - 1); uStart = b.x; uEnd = b.xMax; vStart = b.z; vEnd = b.zMax; }
        else { axis = 2; fixedCoord = dir.z > 0 ? b.zMax : (b.z - 1); uStart = b.x; uEnd = b.xMax; vStart = b.y; vEnd = b.yMax; }

        int uLen = uEnd - uStart;
        int vLen = vEnd - vStart;
        if (uLen <= 0 || vLen <= 0) return;
        bool[,] visited = new bool[uLen, vLen];

        for (int iu = 0; iu < uLen; iu++)
        {
            for (int iv = 0; iv < vLen; iv++)
            {
                if (visited[iu, iv]) continue;
                int gx = axis == 0 ? fixedCoord : uStart + iu;
                int gy = axis == 1 ? fixedCoord : (axis == 0 ? uStart + iu : vStart + iv);
                int gz = axis == 2 ? fixedCoord : vStart + iv;
                if (gx < 0 || gx >= isoSizeX || gy < 0 || gy >= isoSizeY || gz < 0 || gz >= isoSizeZ) continue;
                if (voxelGrid[gx, gy, gz] != CellType.Door) continue;

                float sumU = 0f, sumV = 0f;
                int count = 0;
                Queue<Vector2Int> q = new Queue<Vector2Int>();
                q.Enqueue(new Vector2Int(iu, iv));
                visited[iu, iv] = true;
                while (q.Count > 0)
                {
                    Vector2Int cur = q.Dequeue();
                    sumU += cur.x + 0.5f;
                    sumV += cur.y + 0.5f;
                    count++;
                    int[] du = { 1, -1, 0, 0 };
                    int[] dv = { 0, 0, 1, -1 };
                    for (int k = 0; k < 4; k++)
                    {
                        int nu = cur.x + du[k], nv = cur.y + dv[k];
                        if (nu < 0 || nu >= uLen || nv < 0 || nv >= vLen || visited[nu, nv]) continue;
                        int nx = axis == 0 ? fixedCoord : uStart + nu;
                        int ny = axis == 1 ? fixedCoord : (axis == 0 ? uStart + nu : vStart + nv);
                        int nz = axis == 2 ? fixedCoord : vStart + nv;
                        if (voxelGrid[nx, ny, nz] == CellType.Door)
                        {
                            visited[nu, nv] = true;
                            q.Enqueue(new Vector2Int(nu, nv));
                        }
                    }
                }

                float nuNorm = Mathf.Clamp((sumU / count) / uLen - 0.5f, -0.38f, 0.38f);
                float nvNorm = Mathf.Clamp((sumV / count) / vLen - 0.5f, -0.38f, 0.38f);
                Vector3 localPos;
                if (axis == 0) localPos = new Vector3(dir.x * 0.5f, nuNorm, nvNorm);
                else if (axis == 1) localPos = new Vector3(nuNorm, dir.y * 0.5f, nvNorm);
                else localPos = new Vector3(nuNorm, nvNorm, dir.z * 0.5f);

                posList.Add(localPos);
                normList.Add(new Vector3(dir.x, dir.y, dir.z));
                vertList.Add(dir.y != 0);
            }
        }
    }

    void ScanEdgeDoors(
        int start, int end, int fixedCoord, bool alongX, int layer, RectInt r, Vector3 faceNormal,
        List<Vector3> posList, List<Vector3> normList, List<bool> vertList)
    {
        int runStart = -1;
        for (int i = start; i <= end + 1; i++)
        {
            bool isDoor = false;
            if (i <= end)
            {
                int gx = alongX ? i : fixedCoord;
                int gz = alongX ? fixedCoord : i;
                CellType c = GetCellTypeAt(gx, gz, layer);
                isDoor = (c == CellType.Door);
            }

            if (isDoor && runStart < 0)
            {
                runStart = i;
            }
            else if (!isDoor && runStart >= 0)
            {
                float mid = (runStart + (i - 1)) * 0.5f + 0.5f;
                if (alongX)
                {
                    float nx = Mathf.Clamp(((mid - r.x) / Mathf.Max(1f, r.width)) - 0.5f, -0.38f, 0.38f);
                    posList.Add(new Vector3(nx, 0f, faceNormal.z * 0.5f));
                }
                else
                {
                    float nz = Mathf.Clamp(((mid - r.y) / Mathf.Max(1f, r.height)) - 0.5f, -0.38f, 0.38f);
                    posList.Add(new Vector3(faceNormal.x * 0.5f, 0f, nz));
                }
                normList.Add(faceNormal);
                vertList.Add(false);
                runStart = -1;
            }
        }
    }

#if UNITY_EDITOR
    void OnDrawGizmos()
    {
        if (!showDebugZones) return;

        RoomData[] rooms = FindObjectsOfType<RoomData>();
        foreach (RoomData rd in rooms)
        {
            BoxCollider box = rd.GetComponent<BoxCollider>();
            if (box != null)
            {
                Color gizmoColor = Color.gray;

                switch (rd.archetype)
                {
                    case RoomArchetype.Normal:
                        gizmoColor = rd.illuminationLevel > 0f ? Color.yellow : Color.gray;
                        break;
                    case RoomArchetype.Claustrophobic: gizmoColor = Color.red; break;
                    case RoomArchetype.Batophobic: gizmoColor = Color.magenta; break;
                    case RoomArchetype.SuperIlluminated: gizmoColor = Color.white; break;
                    case RoomArchetype.Dark: gizmoColor = Color.black; break;
                    case RoomArchetype.Empty: gizmoColor = Color.cyan; break;
                    case RoomArchetype.Cluttered: gizmoColor = new Color(1f, 0.5f, 0f); break; // Naranja
                    case RoomArchetype.SafeRoom: gizmoColor = Color.green; break;
                }
                
                // Dibujar volumen sólido semitransparente
                Gizmos.color = new Color(gizmoColor.r, gizmoColor.g, gizmoColor.b, 0.2f);
                Gizmos.DrawCube(box.bounds.center, box.bounds.size);
                
                // Dibujar contorno de alambre
                Gizmos.color = gizmoColor;
                Gizmos.DrawWireCube(box.bounds.center, box.bounds.size);
            }
        }
    }
#endif
}

public class EndZoneTrigger : MonoBehaviour
{
    void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player") || other.name.Contains("Player") || other.name.Contains("Jugador"))
        {
            if (ControladorNivel.Instancia != null)
            {
                ControladorNivel.Instancia.GanarJuego();
            }
        }
    }
}

public class StartZoneEscapeTrigger : MonoBehaviour
{
    public Transform visualMarker;
    public float requiredCalmSeconds = 3f;
    [Range(0.05f, 0.5f)] public float maxCalmAnxietyRatio = 0.25f;

    public static bool IsPlayerInside { get; private set; }
    public static bool IsPlayerCalm { get; private set; }
    public static float CalmTimer { get; private set; }
    public static float RequiredCalmSeconds { get; private set; } = 3f;

    private Renderer markerRenderer;
    private MaterialPropertyBlock propBlock;
    private int playerColliderCount;

    void Start()
    {
        if (visualMarker != null) markerRenderer = visualMarker.GetComponent<Renderer>();
        propBlock = new MaterialPropertyBlock();
        ResetStaticState();
    }

    void OnDestroy()
    {
        ResetStaticState();
    }

    void ResetStaticState()
    {
        IsPlayerInside = false;
        IsPlayerCalm = false;
        CalmTimer = 0f;
        RequiredCalmSeconds = requiredCalmSeconds;
    }

    void Update()
    {
        RequiredCalmSeconds = requiredCalmSeconds;
        bool canEscape = MissionManager.Instance != null && MissionManager.Instance.canEscapeToStart;

        if (canEscape && visualMarker != null && markerRenderer != null)
        {
            float pingPong = Mathf.PingPong(Time.time * 2.5f, 1f);
            Color pulseColor = Color.Lerp(Color.green, new Color(0.2f, 1f, 0.5f), pingPong);
            propBlock.SetColor("_BaseColor", pulseColor);
            propBlock.SetColor("_Color", pulseColor);
            markerRenderer.SetPropertyBlock(propBlock);
            visualMarker.localScale = Vector3.Lerp(new Vector3(2.5f, 0.05f, 2.5f), new Vector3(3.2f, 0.08f, 3.2f), pingPong);
        }

        // Verificar si el jugador está dentro del dominio seguro (por trigger o por AnxietyManager.currentRoom)
        bool inSafeRoom = playerColliderCount > 0
            || (AnxietyManager.Instance != null && AnxietyManager.Instance.currentRoom != null
                && AnxietyManager.Instance.currentRoom.archetype == RoomArchetype.SafeRoom);
        IsPlayerInside = inSafeRoom;

        if (!canEscape || !inSafeRoom)
        {
            IsPlayerCalm = false;
            CalmTimer = 0f;
            return;
        }

        float anxietyRatio = 0f;
        if (AnxietyManager.Instance != null && AnxietyManager.Instance.maxAnxiety > 0f)
        {
            anxietyRatio = AnxietyManager.Instance.currentAnxiety / AnxietyManager.Instance.maxAnxiety;
        }

        IsPlayerCalm = anxietyRatio < maxCalmAnxietyRatio;
        if (IsPlayerCalm)
        {
            CalmTimer += Time.deltaTime;
            if (CalmTimer >= requiredCalmSeconds)
            {
                CalmTimer = requiredCalmSeconds;
                MissionManager.Instance.CompletarEscapeInicio();
            }
        }
        else
        {
            CalmTimer = 0f;
        }
    }

    bool IsPlayer(Collider other)
    {
        return !other.isTrigger && (other.CompareTag("Player") || other.name.Contains("Player") || other.name.Contains("Jugador"));
    }

    private void OnTriggerEnter(Collider other)
    {
        if (IsPlayer(other)) playerColliderCount++;
    }

    private void OnTriggerExit(Collider other)
    {
        if (IsPlayer(other)) playerColliderCount = Mathf.Max(0, playerColliderCount - 1);
    }
}
