using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public class MinimapUI : MonoBehaviour
{
    [Header("Configuración del Minimapa 2D (Desactivado por defecto en modo Mapa 3D)")]
    public bool enable2DMinimap = false;
    public int minimapSize = 200; // Tamaño en píxeles del mapa en UI
    public UnityEngine.InputSystem.Key toggleKey = UnityEngine.InputSystem.Key.M; // Tecla para ocultar/mostrar
    
    private RawImage minimapImage;
    private RectTransform mapRect;
    private GameObject canvasObj;
    private Texture2D circleTex;
    private Sprite circleSprite;
    private GameObject playerDot;
    private Texture2D mapTexture;
    private Texture2D[] layerTextures;
    private int currentActiveLayer = 0;
    private int lastRevealX = int.MinValue;
    private int lastRevealZ = int.MinValue;
    private int lastRevealLayer = -1;
    private Text layerBadgeText;
    private ProceduralLevelGenerator generator;
    private bool mapGenerated = false;
    private GameObject minimapPanel;
    private Transform playerTransform;
    private Camera cachedPlayerCam;

    void Start()
    {
        if (!enable2DMinimap) { enabled = false; return; }
        TryInitializeMinimap();
    }

    void TryInitializeMinimap()
    {
        if (mapGenerated) return;
        generator = ProceduralLevelGenerator.Instance;
        if (generator == null || generator.grid == null) return;
        CrearMinimapa();
    }

    void CrearMinimapa()
    {
        generator = ProceduralLevelGenerator.Instance;
        if (generator == null || generator.grid == null)
        {
            return;
        }

        // 1. Crear Canvas
        canvasObj = new GameObject("Canvas_Minimap");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        // 2. Crear Textura Circular para la Máscara
        circleTex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
        for (int x = 0; x < 128; x++) {
            for (int y = 0; y < 128; y++) {
                float dx = x - 64f, dy = y - 64f;
                circleTex.SetPixel(x, y, (dx * dx + dy * dy) < 64f * 64f ? Color.white : Color.clear);
            }
        }
        circleTex.Apply();
        circleSprite = Sprite.Create(circleTex, new Rect(0, 0, 128, 128), new Vector2(0.5f, 0.5f));

        // 3. Crear Panel Contenedor con Máscara Circular
        minimapPanel = new GameObject("Panel_Minimap");
        minimapPanel.transform.SetParent(canvasObj.transform, false);
        
        RectTransform panelRect = minimapPanel.AddComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(1f, 1f); 
        panelRect.anchorMax = new Vector2(1f, 1f);
        panelRect.pivot = new Vector2(1f, 1f);
        panelRect.anchoredPosition = new Vector2(-20, -100); 
        panelRect.sizeDelta = new Vector2(minimapSize, minimapSize);

        Image bg = minimapPanel.AddComponent<Image>();
        bg.sprite = circleSprite;
        bg.color = new Color(0, 0, 0, 0.8f); 

        Mask mask = minimapPanel.AddComponent<Mask>();
        mask.showMaskGraphic = true;

        // 4. Generar Texturas del Mapa por cada Layer (Piso)
        int width = generator.mapWidth;
        int depth = generator.mapDepth;
        int numLayers = Mathf.Max(1, generator.maxLayers);
        layerTextures = new Texture2D[numLayers];

        for (int l = 0; l < numLayers; l++)
        {
            Texture2D tex = new Texture2D(width, depth, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            for (int x = 0; x < width; x++)
            {
                for (int z = 0; z < depth; z++)
                {
                    tex.SetPixel(x, z, Color.clear); // Inicialmente todo oculto por niebla de guerra
                }
            }
            tex.Apply();
            layerTextures[l] = tex;
        }

        currentActiveLayer = generator.GetPlayerCurrentLayer();
        mapTexture = layerTextures[currentActiveLayer];

        // 5. Asignar Textura a la UI (El mapa se moverá dentro de la máscara)
        GameObject rawImgObj = new GameObject("RawImage_Map");
        rawImgObj.transform.SetParent(minimapPanel.transform, false);
        minimapImage = rawImgObj.AddComponent<RawImage>();
        minimapImage.texture = mapTexture;
        
        RectTransform rawImgRect = rawImgObj.GetComponent<RectTransform>();
        
        // Cada celda será de 10x10 píxeles en la UI (puedes ajustar esto para más o menos zoom)
        float uiCellSize = 10f; 
        rawImgRect.sizeDelta = new Vector2(width * uiCellSize, depth * uiCellSize); 

        // 6. Crear Marcador del Jugador (Flecha/Triángulo)
        playerDot = new GameObject("PlayerDot");
        playerDot.transform.SetParent(minimapPanel.transform, false); 
        
        Text dotText = playerDot.AddComponent<Text>();
        dotText.text = "▲";
        dotText.color = Color.red;
        dotText.fontSize = 20;
        dotText.alignment = TextAnchor.MiddleCenter;
        dotText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (dotText.font == null) dotText.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        
        RectTransform dotRect = playerDot.GetComponent<RectTransform>();
        dotRect.sizeDelta = new Vector2(24, 24); 
        dotRect.anchorMin = new Vector2(0.5f, 0.5f);
        dotRect.anchorMax = new Vector2(0.5f, 0.5f);
        dotRect.anchoredPosition = new Vector2(0, 2); // Un poco arriba para centrar el triángulo visualmente

        // 7. Badge indicador del Layer actual en el Minimapa (fuera de la máscara circular para máxima legibilidad)
        GameObject badgeObj = new GameObject("LayerBadge");
        badgeObj.transform.SetParent(canvasObj.transform, false);
        Image badgeBg = badgeObj.AddComponent<Image>();
        badgeBg.color = new Color(0.08f, 0.08f, 0.12f, 0.88f);
        
        RectTransform badgeRect = badgeObj.GetComponent<RectTransform>();
        badgeRect.anchorMin = new Vector2(1f, 1f);
        badgeRect.anchorMax = new Vector2(1f, 1f);
        badgeRect.pivot = new Vector2(0.5f, 1f);
        badgeRect.anchoredPosition = new Vector2(-20 - (minimapSize / 2f), -100 - minimapSize - 6);
        badgeRect.sizeDelta = new Vector2(96, 24);

        GameObject textObj = new GameObject("Text");
        textObj.transform.SetParent(badgeObj.transform, false);
        layerBadgeText = textObj.AddComponent<Text>();
        layerBadgeText.text = $"CAPA {currentActiveLayer + 1}";
        layerBadgeText.fontSize = 12;
        layerBadgeText.fontStyle = FontStyle.Bold;
        layerBadgeText.alignment = TextAnchor.MiddleCenter;
        layerBadgeText.color = new Color(1f, 0.95f, 0.65f, 1f);
        layerBadgeText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        
        RectTransform textRect = textObj.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        mapGenerated = true;
    }

    void Update()
    {
        if (!mapGenerated)
        {
            TryInitializeMinimap();
            if (!mapGenerated) return;
        }

        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame) return;
        // Alternar visualización del mapa
        if (Keyboard.current != null && Keyboard.current[toggleKey].wasPressedThisFrame && minimapPanel != null)
        {
            minimapPanel.SetActive(!minimapPanel.activeSelf);
            if (layerBadgeText != null && layerBadgeText.transform.parent != null)
            {
                layerBadgeText.transform.parent.gameObject.SetActive(minimapPanel.activeSelf);
            }
        }

        if (playerDot == null || minimapImage == null) return;

        // Buscar al jugador fiablemente usando el singleton de AnxietyManager
        if (playerTransform == null)
        {
            if (AnxietyManager.Instance != null) playerTransform = AnxietyManager.Instance.transform;
            else return;
        }

        // Detectar si el jugador cambió de Layer/Piso vertical
        if (generator != null && layerTextures != null && layerTextures.Length > 0)
        {
            int currentLayer = generator.GetPlayerCurrentLayer(playerTransform.position);
            if (currentLayer != currentActiveLayer && currentLayer >= 0 && currentLayer < layerTextures.Length)
            {
                currentActiveLayer = currentLayer;
                mapTexture = layerTextures[currentActiveLayer];
                minimapImage.texture = mapTexture;
                if (layerBadgeText != null)
                {
                    layerBadgeText.text = $"CAPA {currentActiveLayer + 1}";
                }
            }
        }

        // Actualizar posición del punto rojo
        Vector3 playerPos = playerTransform.position;
        float gridX = playerPos.x / generator.cellSize;
        float gridZ = playerPos.z / generator.cellSize;
        float normalizedX = (gridX + 0.5f) / (float)generator.mapWidth;
        float normalizedY = (gridZ + 0.5f) / (float)generator.mapDepth;

        if (mapRect == null)
        {
            mapRect = minimapImage.GetComponent<RectTransform>();
            mapRect.anchorMin = new Vector2(0.5f, 0.5f);
            mapRect.anchorMax = new Vector2(0.5f, 0.5f);
            mapRect.anchoredPosition = Vector2.zero;
        }
        mapRect.pivot = new Vector2(normalizedX, normalizedY);

        if (cachedPlayerCam == null)
            cachedPlayerCam = playerTransform.GetComponentInChildren<Camera>();
        Transform camT = cachedPlayerCam != null ? cachedPlayerCam.transform
            : (Camera.main != null ? Camera.main.transform : playerTransform);

        // Proyectar forward sobre XZ para evitar saltos de 180° (gimbal lock) al estar de cabeza o en paredes
        Vector3 flatFwd = camT.forward;
        flatFwd.y = 0f;
        if (flatFwd.sqrMagnitude < 0.01f)
        {
            flatFwd = camT.up;
            flatFwd.y = 0f;
        }
        float yRotation = flatFwd.sqrMagnitude > 0.0001f
            ? Mathf.Atan2(flatFwd.x, flatFwd.z) * Mathf.Rad2Deg
            : camT.eulerAngles.y;
        mapRect.localEulerAngles = new Vector3(0f, 0f, yRotation);

        // Mostrar brújula hacia la Zona Segura cuando ya se pueden escapar
        if (layerBadgeText != null)
        {
            if (MissionManager.Instance != null && MissionManager.Instance.canEscapeToStart
                && generator.TryGetStartRoomGridCenter(out int sx, out int sz))
            {
                Vector3 startWorld = new Vector3(sx * generator.cellSize, 0f, sz * generator.cellSize);
                float distToStart = Vector3.Distance(playerPos, startWorld);
                layerBadgeText.text = $"CAPA {currentActiveLayer + 1} · INICIO {Mathf.RoundToInt(distToStart)}m";
            }
            else
            {
                string baseLabel = $"CAPA {currentActiveLayer + 1}";
                if (layerBadgeText.text != baseLabel) layerBadgeText.text = baseLabel;
            }
        }

        // Fog of War: Solo revelar cuando el jugador cambia de celda o de capa
        int cellX = Mathf.RoundToInt(gridX);
        int cellZ = Mathf.RoundToInt(gridZ);
        if (cellX != lastRevealX || cellZ != lastRevealZ || currentActiveLayer != lastRevealLayer)
        {
            lastRevealX = cellX;
            lastRevealZ = cellZ;
            lastRevealLayer = currentActiveLayer;
            RevelarAreaEnMinimapa(cellX, cellZ);
        }
    }

    void RevelarAreaEnMinimapa(int px, int pz)
    {
        if (layerTextures == null || currentActiveLayer < 0 || currentActiveLayer >= layerTextures.Length) return;

        Texture2D activeTex = layerTextures[currentActiveLayer];
        int visionRadius = 8;
        int radiusSq = visionRadius * visionRadius;
        bool mapModified = false;

        int minX = Mathf.Max(0, px - visionRadius);
        int maxX = Mathf.Min(generator.mapWidth - 1, px + visionRadius);
        int minZ = Mathf.Max(0, pz - visionRadius);
        int maxZ = Mathf.Min(generator.mapDepth - 1, pz + visionRadius);

        for (int x = minX; x <= maxX; x++)
        {
            int dx = x - px;
            for (int z = minZ; z <= maxZ; z++)
            {
                int dz = z - pz;
                if (dx * dx + dz * dz > radiusSq) continue;
                if (activeTex.GetPixel(x, z).a > 0f) continue;

                ProceduralLevelGenerator.CellType cType = generator.GetCellTypeAt(x, z, currentActiveLayer);
                Color pixelColor = Color.clear;

                if (cType == ProceduralLevelGenerator.CellType.Wall)
                    pixelColor = new Color(0.2f, 0.2f, 0.2f, 1f);
                else if (cType == ProceduralLevelGenerator.CellType.Floor)
                    pixelColor = generator.IsCellInSafeRoom(x, z, currentActiveLayer)
                        ? new Color(0.18f, 0.88f, 0.72f, 0.95f) // Dominio completo del cuarto seguro
                        : new Color(0.8f, 0.8f, 0.8f, 0.85f);
                else if (cType == ProceduralLevelGenerator.CellType.Door)
                    pixelColor = new Color(0.2f, 0.85f, 0.2f, 1f);
                else if (cType == ProceduralLevelGenerator.CellType.Bridge)
                    pixelColor = new Color(0.95f, 0.62f, 0.15f, 1f);
                else if (cType == ProceduralLevelGenerator.CellType.Chasm)
                    pixelColor = new Color(0.1f, 0.05f, 0.15f, 0.95f);

                if (pixelColor != Color.clear)
                {
                    activeTex.SetPixel(x, z, pixelColor);
                    mapModified = true;
                }
            }
        }

        // Resaltar la Zona de Inicio/Escape en la capa 0 para orientar el retorno
        if (currentActiveLayer == 0 && generator.TryGetStartRoomGridCenter(out int sx, out int sz))
        {
            Color startCol = new Color(0.15f, 0.95f, 1f, 1f);
            if (activeTex.GetPixel(sx, sz) != startCol)
            {
                activeTex.SetPixel(sx, sz, startCol);
                mapModified = true;
            }
        }

        if (mapModified)
        {
            activeTex.Apply();
        }
    }

    void OnDestroy()
    {
        if (circleSprite != null) Destroy(circleSprite);
        if (circleTex != null) Destroy(circleTex);
        if (layerTextures != null)
        {
            for (int i = 0; i < layerTextures.Length; i++)
            {
                if (layerTextures[i] != null) Destroy(layerTextures[i]);
            }
        }
        if (canvasObj != null) Destroy(canvasObj);
    }
}
