using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Mapa top-down del nivel con ubicación del jugador, paneles pendientes e inicio.</summary>
public sealed class LevelMapOverlay : MonoBehaviour
{
    public static bool IsOpen { get; private set; }
    public Key toggleKey = Key.M;

    sealed class PanelMarker
    {
        public RectTransform rect;
        public int layer;
        public int x;
        public int z;
    }

    ProceduralLevelGenerator generator;
    GameObject canvasObject;
    GameObject panelObject;
    RawImage mapImage;
    RectTransform mapRect;
    Text title;
    Text legend;
    RectTransform playerMarker;
    RectTransform startMarker;
    Texture2D mapTexture;
    readonly List<PanelMarker> panelMarkers = new List<PanelMarker>();
    int activeLayer = -1;
    bool projectFullVolume;
    int lastKeynoteCount = -1;
    int lastCollectedCount = -1;
    float markerRefreshTimer;

    void Update()
    {
        if (generator == null) generator = ProceduralLevelGenerator.Instance;
        if (generator == null || generator.grid == null && generator.voxelGrid == null) return;
        if (canvasObject == null) BuildMap();
        if (canvasObject == null) return;

        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame) return;

        if (Keyboard.current != null && Keyboard.current[toggleKey].wasPressedThisFrame)
        {
            IsOpen = !IsOpen;
            panelObject.SetActive(IsOpen);
        }
        if (!IsOpen) return;

        Transform player = AnxietyManager.Instance != null ? AnxietyManager.Instance.transform
            : (SimplePlayerController.Instance != null ? SimplePlayerController.Instance.transform : transform);
        int layer = GetMapLayerForPosition(player.position);
        if (layer != activeLayer) RefreshLayer(layer);

        float gridX = player.position.x / Mathf.Max(0.01f, generator.cellSize);
        float gridZ = player.position.z / Mathf.Max(0.01f, generator.cellSize);
        PositionMarker(playerMarker, gridX, gridZ);
        Transform cameraTransform = SimplePlayerController.Instance != null
            ? SimplePlayerController.Instance.playerCamera : null;
        Camera playerCamera = cameraTransform != null ? cameraTransform.GetComponent<Camera>() : Camera.main;
        if (playerCamera != null)
        {
            Vector3 flatForward = playerCamera.transform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude > 0.001f)
                playerMarker.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(flatForward.x, flatForward.z) * Mathf.Rad2Deg);
        }

        markerRefreshTimer -= Time.unscaledDeltaTime;
        if (markerRefreshTimer <= 0f)
        {
            markerRefreshTimer = 0.75f;
            RefreshPanelMarkers();
        }
        RefreshMarkerVisibility();
    }

    void BuildMap()
    {
        if (generator == null) return;
        canvasObject = new GameObject("Canvas_LevelMap");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        panelObject = new GameObject("Panel_LevelMap", typeof(RectTransform), typeof(Image));
        panelObject.transform.SetParent(canvasObject.transform, false);
        RectTransform panelRect = panelObject.GetComponent<RectTransform>();
        panelRect.anchorMin = panelRect.anchorMax = new Vector2(0.5f, 0.5f);
        panelRect.pivot = new Vector2(0.5f, 0.5f);
        panelRect.anchoredPosition = Vector2.zero;
        panelRect.sizeDelta = new Vector2(790f, 550f);
        panelObject.GetComponent<Image>().color = new Color(0.025f, 0.035f, 0.055f, 0.97f);

        int width = Mathf.Max(1, generator.mapWidth);
        int depth = Mathf.Max(1, generator.mapDepth);
        projectFullVolume = generator.usarGeneracion3DIsotropica && generator.voxelGrid != null;
        float cellPixels = Mathf.Min(700f / width, 445f / depth);
        float mapWidth = width * cellPixels;
        float mapDepth = depth * cellPixels;

        mapTexture = new Texture2D(width, depth, TextureFormat.RGBA32, false);
        mapTexture.filterMode = FilterMode.Point;
        Transform player = AnxietyManager.Instance != null ? AnxietyManager.Instance.transform
            : (SimplePlayerController.Instance != null ? SimplePlayerController.Instance.transform : transform);
        RefreshLayer(GetMapLayerForPosition(player.position));

        GameObject imageObject = new GameObject("MapTexture", typeof(RectTransform), typeof(RawImage));
        imageObject.transform.SetParent(panelObject.transform, false);
        mapImage = imageObject.GetComponent<RawImage>();
        mapImage.texture = mapTexture;
        mapRect = mapImage.rectTransform;
        mapRect.anchorMin = mapRect.anchorMax = new Vector2(0.5f, 0.5f);
        mapRect.pivot = new Vector2(0.5f, 0.5f);
        mapRect.anchoredPosition = new Vector2(0f, 4f);
        mapRect.sizeDelta = new Vector2(mapWidth, mapDepth);

        title = CreateText("MapTitle", panelObject.transform, 18, FontStyle.Bold, TextAnchor.MiddleCenter,
            new Color(0.82f, 0.94f, 1f));
        RectTransform titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0f, 1f);
        titleRect.anchorMax = new Vector2(1f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -8f);
        titleRect.sizeDelta = new Vector2(-24f, 26f);
        title.text = MapTitle();

        legend = CreateText("MapLegend", panelObject.transform, 12, FontStyle.Normal, TextAnchor.MiddleCenter,
            new Color(0.9f, 0.93f, 0.97f));
        legend.text = "ROJO ▲ TÚ   ·   CIAN ◆ INICIO   ·   FUCSIA ■ PANELES   ·   VERDE PUERTAS   ·   ÁMBAR ENLACES   ·   M CERRAR";
        RectTransform legendRect = legend.rectTransform;
        legendRect.anchorMin = new Vector2(0f, 0f);
        legendRect.anchorMax = new Vector2(1f, 0f);
        legendRect.pivot = new Vector2(0.5f, 0f);
        legendRect.anchoredPosition = new Vector2(0f, 9f);
        legendRect.sizeDelta = new Vector2(-24f, 28f);

        playerMarker = CreateMarker("PlayerMarker", "▲", new Color(1f, 0.22f, 0.22f), 24);
        startMarker = CreateMarker("StartMarker", "◆", new Color(0.2f, 0.95f, 1f), 22);
        if (generator.TryGetStartRoomGridCenter(out int sx, out int sz)) PositionMarker(startMarker, sx, sz);

        IsOpen = false;
        panelObject.SetActive(false);
        RefreshPanelMarkers();
    }

    Text CreateText(string objectName, Transform parent, int fontSize, FontStyle style, TextAnchor alignment, Color color)
    {
        GameObject obj = new GameObject(objectName, typeof(RectTransform), typeof(Text));
        obj.transform.SetParent(parent, false);
        Text text = obj.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = fontSize;
        text.fontStyle = style;
        text.alignment = alignment;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    RectTransform CreateMarker(string objectName, string glyph, Color color, int fontSize)
    {
        Text markerText = CreateText(objectName, panelObject.transform, fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, color);
        markerText.text = glyph;
        RectTransform rect = markerText.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(30f, 30f);
        return rect;
    }

    void RefreshLayer(int layer)
    {
        int layerCount = projectFullVolume ? 1 : Mathf.Max(1, generator.maxLayers);
        activeLayer = Mathf.Clamp(layer, 0, layerCount - 1);
        if (mapTexture == null) return;
        for (int x = 0; x < generator.mapWidth; x++)
            for (int z = 0; z < generator.mapDepth; z++)
            {
                var type = projectFullVolume ? ProjectedCellType(x, z) : generator.GetCellTypeAt(x, z, activeLayer);
                mapTexture.SetPixel(x, z, CellColor(type, x, z, activeLayer));
            }
        mapTexture.Apply();
        if (mapImage != null) mapImage.texture = mapTexture;
        if (title != null) title.text = MapTitle();
        if (startMarker != null) startMarker.gameObject.SetActive(projectFullVolume || activeLayer == 0);
    }

    string MapTitle() => projectFullVolume
        ? "MAPA DEL NIVEL   ·   VISTA SUPERIOR   ·   ARRIBA = NORTE"
        : $"MAPA DEL NIVEL   ·   CAPA {activeLayer + 1}   ·   ARRIBA = NORTE";

    int GetMapLayerForPosition(Vector3 position)
    {
        return projectFullVolume ? 0 : generator.GetPlayerCurrentLayer(position);
    }

    ProceduralLevelGenerator.CellType ProjectedCellType(int x, int z)
    {
        ProceduralLevelGenerator.CellType best = ProceduralLevelGenerator.CellType.Empty;
        int bestPriority = 0;
        int verticalCells = Mathf.Clamp(generator.isoGridSize, 18, 40);
        for (int y = 0; y < verticalCells; y++)
        {
            ProceduralLevelGenerator.CellType cell = generator.GetCellTypeAt(x, z, y);
            int priority = cell == ProceduralLevelGenerator.CellType.Door ? 6
                : cell == ProceduralLevelGenerator.CellType.Bridge ? 5
                : cell == ProceduralLevelGenerator.CellType.Floor ? 4
                : cell == ProceduralLevelGenerator.CellType.Chasm ? 3
                : cell == ProceduralLevelGenerator.CellType.Wall ? 2 : 0;
            if (priority > bestPriority)
            {
                best = cell;
                bestPriority = priority;
            }
        }
        return best;
    }

    Color CellColor(ProceduralLevelGenerator.CellType type, int x, int z, int layer)
    {
        switch (type)
        {
            case ProceduralLevelGenerator.CellType.Wall: return new Color(0.16f, 0.20f, 0.26f, 1f);
            case ProceduralLevelGenerator.CellType.Floor:
                return (projectFullVolume ? IsSafeRoomProjectionCell(x, z) : generator.IsCellInSafeRoom(x, z, layer))
                    ? new Color(0.12f, 0.48f, 0.42f, 1f)
                    : new Color(0.66f, 0.72f, 0.78f, 1f);
            case ProceduralLevelGenerator.CellType.Door: return new Color(0.2f, 0.92f, 0.32f, 1f);
            case ProceduralLevelGenerator.CellType.Bridge: return new Color(1f, 0.65f, 0.14f, 1f);
            case ProceduralLevelGenerator.CellType.Chasm: return new Color(0.20f, 0.10f, 0.24f, 1f);
            default: return new Color(0.035f, 0.045f, 0.07f, 1f);
        }
    }

    bool IsSafeRoomProjectionCell(int x, int z)
    {
        int verticalCells = Mathf.Clamp(generator.isoGridSize, 18, 40);
        for (int y = 0; y < verticalCells; y++)
            if (generator.IsCellInSafeRoom(x, z, y)) return true;
        return false;
    }

    void RefreshPanelMarkers()
    {
        if (panelObject == null) return;
        Keynote[] keynotes = FindObjectsByType<Keynote>(FindObjectsSortMode.None);
        int collected = MissionManager.Instance != null ? MissionManager.Instance.collectedKeynotes : 0;
        if (keynotes.Length == lastKeynoteCount && collected == lastCollectedCount) return;

        for (int i = 0; i < panelMarkers.Count; i++)
            if (panelMarkers[i].rect != null) Destroy(panelMarkers[i].rect.gameObject);
        panelMarkers.Clear();
        lastKeynoteCount = keynotes.Length;
        lastCollectedCount = collected;

        for (int i = 0; i < keynotes.Length; i++)
        {
            Keynote keynote = keynotes[i];
            if (keynote == null) continue;
            Vector3 pos = keynote.transform.position;
            PanelMarker marker = new PanelMarker
            {
                rect = CreateMarker("PendingPanelMarker", "■", new Color(1f, 0.22f, 0.78f), 19),
                layer = GetMapLayerForPosition(pos),
                x = Mathf.RoundToInt(pos.x / Mathf.Max(0.01f, generator.cellSize)),
                z = Mathf.RoundToInt(pos.z / Mathf.Max(0.01f, generator.cellSize))
            };
            panelMarkers.Add(marker);
            PositionMarker(marker.rect, marker.x, marker.z);
        }
    }

    void RefreshMarkerVisibility()
    {
        bool objectiveComplete = MissionManager.Instance != null && MissionManager.Instance.canEscapeToStart;
        if (startMarker != null) startMarker.gameObject.SetActive(projectFullVolume || activeLayer == 0);
        for (int i = 0; i < panelMarkers.Count; i++)
        {
            PanelMarker marker = panelMarkers[i];
            if (marker.rect != null) marker.rect.gameObject.SetActive(!objectiveComplete && marker.layer == activeLayer);
        }
    }

    void PositionMarker(RectTransform marker, float gridX, float gridZ)
    {
        if (marker == null || mapRect == null || generator == null) return;
        float nx = (gridX + 0.5f) / Mathf.Max(1, generator.mapWidth);
        float nz = (gridZ + 0.5f) / Mathf.Max(1, generator.mapDepth);
        marker.anchoredPosition = mapRect.anchoredPosition + new Vector2(
            (nx - 0.5f) * mapRect.sizeDelta.x,
            (nz - 0.5f) * mapRect.sizeDelta.y);
    }

    void OnDestroy()
    {
        IsOpen = false;
        if (mapTexture != null) Destroy(mapTexture);
        if (canvasObject != null) Destroy(canvasObject);
    }
}
