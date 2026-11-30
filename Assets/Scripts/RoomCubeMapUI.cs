using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Muestra un cubo 3D holográfico gemelo de la habitación actual en el HUD:
/// - Dibuja el contorno 3D de la sala con sus proporciones reales.
/// - Marca todas las entradas/salidas reales en sus 6 caras (puertas en verde, conexiones verticales en naranja).
/// - Resalta la cara de suelo según la orientación de la sala; el mapa no gira al mover la cámara.
/// </summary>
public class RoomCubeMapUI : MonoBehaviour
{
    public Key toggleKey = Key.M;
    public int uiSize = 196;

    private GameObject rigRoot;
    private Transform cubePivot;
    private Transform cubeBody;
    private Transform playerDot3D;
    private Transform floorFaceIndicator;
    private Camera cubeCamera;
    private RenderTexture renderTex;

    private GameObject canvasObj;
    private GameObject panelObj;
    private Text badgeText, returnHintText;

    private Material shellMat;
    private Material edgeMat;
    private Material doorMat;
    private Material verticalMat;
    private Material floorOrientMat;
    private Material playerMat;

    private readonly List<GameObject> activeExitMarkers = new List<GameObject>();
    private readonly List<Vector3> exitPosBuf = new List<Vector3>(8);
    private readonly List<Vector3> exitNormBuf = new List<Vector3>(8);
    private readonly List<bool> exitVertBuf = new List<bool>(8);

    private RoomData lastRoom;
    private RoomData returnRouteFrom, returnRouteNext;
    private Vector3 currentRoomScale = Vector3.one;
    private bool initialized;

    void Start()
    {
        BuildRigAndUI();
    }

    void BuildRigAndUI()
    {
        if (initialized) return;
        initialized = true;

        // 1. Materiales livianos Unlit
        Shader unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        shellMat = CreateColorMaterial(unlit, new Color(0.28f, 0.65f, 0.96f, 0.35f), true);
        edgeMat = CreateColorMaterial(unlit, new Color(0.18f, 0.58f, 0.98f, 1f), false);
        doorMat = CreateColorMaterial(unlit, new Color(0.18f, 0.95f, 0.42f, 1f), false);
        verticalMat = CreateColorMaterial(unlit, new Color(1f, 0.68f, 0.16f, 1f), false);
        floorOrientMat = CreateColorMaterial(unlit, new Color(0.75f, 0.92f, 1f, 0.7f), true);
        playerMat = CreateColorMaterial(unlit, new Color(1f, 0.22f, 0.22f, 1f), false);

        // 2. Rig 3D aislado fuera del mapa (sin interferencia con la escena)
        rigRoot = new GameObject("RoomCubeMap_Rig");
        rigRoot.transform.position = new Vector3(0f, -5000f, 0f);

        GameObject camObj = new GameObject("RoomCubeMap_Camera");
        camObj.transform.SetParent(rigRoot.transform, false);
        camObj.transform.localPosition = new Vector3(0f, 0.85f, -2.55f);
        camObj.transform.LookAt(rigRoot.transform.position);

        renderTex = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
        renderTex.antiAliasing = 2;

        cubeCamera = camObj.AddComponent<Camera>();
        cubeCamera.clearFlags = CameraClearFlags.SolidColor;
        cubeCamera.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cubeCamera.fieldOfView = 36f;
        cubeCamera.nearClipPlane = 0.1f;
        cubeCamera.farClipPlane = 10f;
        cubeCamera.targetTexture = renderTex;

        // 3. Pivote del cubo gemelo (rota según la cámara y gravedad del jugador)
        GameObject pivotObj = new GameObject("CubePivot");
        pivotObj.transform.SetParent(rigRoot.transform, false);
        cubePivot = pivotObj.transform;

        GameObject bodyObj = new GameObject("CubeBody");
        bodyObj.transform.SetParent(cubePivot, false);
        cubeBody = bodyObj.transform;

        // Carcasa translúcida del cubo
        GameObject shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(shell.GetComponent<Collider>());
        shell.transform.SetParent(cubeBody, false);
        shell.GetComponent<Renderer>().sharedMaterial = shellMat;

        // 12 aristas wireframe nítidas (estilo cubo holográfico)
        BuildWireframeEdges(cubeBody);

        // Indicador de la cara que actúa como suelo de la sala (según roomOrientation)
        GameObject floorInd = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(floorInd.GetComponent<Collider>());
        floorInd.name = "RoomFloorFace";
        floorInd.transform.SetParent(cubeBody, false);
        floorInd.GetComponent<Renderer>().sharedMaterial = floorOrientMat;
        floorFaceIndicator = floorInd.transform;
        UpdateFloorFaceIndicator(RoomGravityOrientation.Normal);

        // Punto 3D del jugador dentro de la sala
        GameObject dot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Destroy(dot.GetComponent<Collider>());
        dot.name = "PlayerDot3D";
        dot.transform.SetParent(cubeBody, false);
        dot.transform.localScale = Vector3.one * 0.16f;
        dot.GetComponent<Renderer>().sharedMaterial = playerMat;
        playerDot3D = dot.transform;

        // 4. Canvas UI en esquina superior derecha, justo debajo del minimapa circular
        canvasObj = new GameObject("Canvas_RoomCubeMap");
        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 6;
        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        panelObj = new GameObject("Panel_RoomCubeMap");
        panelObj.transform.SetParent(canvasObj.transform, false);
        RectTransform panelRT = panelObj.AddComponent<RectTransform>();
        panelRT.anchorMin = new Vector2(1f, 1f);
        panelRT.anchorMax = new Vector2(1f, 1f);
        panelRT.pivot = new Vector2(1f, 1f);
        panelRT.anchoredPosition = new Vector2(-20f, -20f);
        panelRT.sizeDelta = new Vector2(uiSize, uiSize + 48f);

        Image panelBg = panelObj.AddComponent<Image>();
        panelBg.color = new Color(0.03f, 0.06f, 0.1f, 0.72f);
        panelBg.raycastTarget = false;

        GameObject rawObj = new GameObject("CubeRenderView");
        rawObj.transform.SetParent(panelObj.transform, false);
        RawImage raw = rawObj.AddComponent<RawImage>();
        raw.texture = renderTex;
        raw.raycastTarget = false;
        RectTransform rawRT = raw.rectTransform;
        rawRT.anchorMin = new Vector2(0f, 0f);
        rawRT.anchorMax = new Vector2(1f, 1f);
        rawRT.offsetMin = new Vector2(4f, 44f);
        rawRT.offsetMax = new Vector2(-4f, -4f);

        GameObject labelObj = new GameObject("RoomCubeLabel");
        labelObj.transform.SetParent(panelObj.transform, false);
        badgeText = labelObj.AddComponent<Text>();
        badgeText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf") ?? Resources.GetBuiltinResource<Font>("Arial.ttf");
        badgeText.fontSize = 12;
        badgeText.fontStyle = FontStyle.Bold;
        badgeText.alignment = TextAnchor.MiddleCenter;
        badgeText.color = new Color(0.75f, 0.92f, 1f, 1f);
        badgeText.raycastTarget = false;
        badgeText.text = "SALA 3D";
        RectTransform lblRT = badgeText.rectTransform;
        lblRT.anchorMin = new Vector2(0f, 0f);
        lblRT.anchorMax = new Vector2(1f, 0f);
        lblRT.pivot = new Vector2(0.5f, 0f);
        lblRT.anchoredPosition = new Vector2(0f, 24f);
        lblRT.sizeDelta = new Vector2(0f, 20f);

        GameObject hintObj = new GameObject("Indicador de regreso", typeof(RectTransform), typeof(Text));
        hintObj.transform.SetParent(panelObj.transform, false);
        returnHintText = hintObj.GetComponent<Text>();
        returnHintText.font = badgeText.font;
        returnHintText.fontSize = 11;
        returnHintText.fontStyle = FontStyle.Bold;
        returnHintText.alignment = TextAnchor.MiddleCenter;
        returnHintText.color = new Color(0.55f, 1f, 0.76f);
        returnHintText.raycastTarget = false;
        RectTransform hintRT = returnHintText.rectTransform;
        hintRT.anchorMin = new Vector2(0f, 0f);
        hintRT.anchorMax = new Vector2(1f, 0f);
        hintRT.pivot = new Vector2(0.5f, 0f);
        hintRT.anchoredPosition = new Vector2(0f, 2f);
        hintRT.sizeDelta = new Vector2(-8f, 20f);
        returnHintText.gameObject.SetActive(false);
    }

    Material CreateColorMaterial(Shader shader, Color col, bool transparent)
    {
        Material mat = new Material(shader);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
        if (mat.HasProperty("_Color")) mat.color = col;
        if (transparent)
        {
            if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = 3000;
        }
        return mat;
    }

    void BuildWireframeEdges(Transform parent)
    {
        float t = 0.032f;
        float h = 0.5f;
        // 4 aristas en X
        AddEdge(parent, new Vector3(0, -h, -h), new Vector3(1f + t, t, t));
        AddEdge(parent, new Vector3(0, -h, h), new Vector3(1f + t, t, t));
        AddEdge(parent, new Vector3(0, h, -h), new Vector3(1f + t, t, t));
        AddEdge(parent, new Vector3(0, h, h), new Vector3(1f + t, t, t));
        // 4 aristas en Y
        AddEdge(parent, new Vector3(-h, 0, -h), new Vector3(t, 1f + t, t));
        AddEdge(parent, new Vector3(h, 0, -h), new Vector3(t, 1f + t, t));
        AddEdge(parent, new Vector3(-h, 0, h), new Vector3(t, 1f + t, t));
        AddEdge(parent, new Vector3(h, 0, h), new Vector3(t, 1f + t, t));
        // 4 aristas en Z
        AddEdge(parent, new Vector3(-h, -h, 0), new Vector3(t, t, 1f + t));
        AddEdge(parent, new Vector3(h, -h, 0), new Vector3(t, t, 1f + t));
        AddEdge(parent, new Vector3(-h, h, 0), new Vector3(t, t, 1f + t));
        AddEdge(parent, new Vector3(h, h, 0), new Vector3(t, t, 1f + t));
    }

    void AddEdge(Transform parent, Vector3 localPos, Vector3 scale)
    {
        GameObject e = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(e.GetComponent<Collider>());
        e.transform.SetParent(parent, false);
        e.transform.localPosition = localPos;
        e.transform.localScale = scale;
        e.GetComponent<Renderer>().sharedMaterial = edgeMat;
    }

    void Update()
    {
        if (!initialized) return;
        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame) return;

        if (panelObj != null)
        {
            bool shouldShow = !LevelMapOverlay.IsOpen;
            if (panelObj.activeSelf != shouldShow) panelObj.SetActive(shouldShow);
            if (cubeCamera != null) cubeCamera.enabled = shouldShow;
        }

        if (LevelMapOverlay.IsOpen || panelObj == null || !panelObj.activeSelf) return;

        // El cubo permanece fijo para que la cámara pueda moverse sin hacer girar el mapa.
        SimplePlayerController spc = SimplePlayerController.Instance;
        Transform camT = (spc != null && spc.playerCamera != null)
            ? spc.playerCamera
            : (Camera.main != null ? Camera.main.transform : null);
        if (cubePivot != null) cubePivot.localRotation = Quaternion.identity;

        // 2. Detectar habitación actual y reconstruir salidas del cubo cuando cambia de sala
        RoomData curRoom = AnxietyManager.Instance != null ? AnxietyManager.Instance.currentRoom : null;
        if (curRoom != null && curRoom != lastRoom)
        {
            lastRoom = curRoom;
            RefreshRoomCube(curRoom);
        }

        // 3. Actualizar posición relativa del jugador dentro del cubo 3D
        if (curRoom != null && spc != null && playerDot3D != null)
        {
            Bounds mb = curRoom.MovementBounds;
            Vector3 rel = spc.transform.position - mb.center;
            Vector3 norm = new Vector3(
                Mathf.Clamp(rel.x / Mathf.Max(1f, mb.size.x), -0.42f, 0.42f),
                Mathf.Clamp(rel.y / Mathf.Max(1f, mb.size.y), -0.42f, 0.42f),
                Mathf.Clamp(rel.z / Mathf.Max(1f, mb.size.z), -0.42f, 0.42f));
            playerDot3D.localPosition = norm;
        }

        RefreshReturnHint(curRoom, spc, camT);
    }

    void RefreshReturnHint(RoomData currentRoom, SimplePlayerController player, Transform cameraTransform)
    {
        bool returning = MissionManager.Instance != null && MissionManager.Instance.canEscapeToStart;
        if (returnHintText == null) return;
        returnHintText.gameObject.SetActive(returning);
        if (!returning) return;

        ProceduralLevelGenerator gen = ProceduralLevelGenerator.Instance;
        RoomData startRoom = null;
        if (gen == null || !gen.TryGetStartRoomData(out startRoom))
        {
            returnHintText.text = "REGRESA AL INICIO";
            return;
        }
        if (currentRoom == startRoom)
        {
            returnHintText.text = "✓ ESTÁS EN INICIO";
            return;
        }

        Vector3 target = startRoom.FloorCenter;
        if (currentRoom != null)
        {
            if (currentRoom != returnRouteFrom)
            {
                returnRouteFrom = currentRoom;
                returnRouteNext = null;
                gen.TryGetNextRoomTowardStart(currentRoom, out returnRouteNext);
            }
            if (returnRouteNext != null) target = returnRouteNext.MovementBounds.center;
        }
        Vector3 playerPosition = player != null ? player.transform.position : transform.position;
        Vector3 up = player != null ? player.CurrentUpDirection : Vector3.up;
        Vector3 direction = Vector3.ProjectOnPlane(target - playerPosition, up).normalized;
        Vector3 forward = cameraTransform != null
            ? Vector3.ProjectOnPlane(cameraTransform.forward, up).normalized
            : Vector3.forward;
        float angle = direction.sqrMagnitude > 0.001f && forward.sqrMagnitude > 0.001f
            ? Vector3.SignedAngle(forward, direction, up)
            : 0f;
        int sector = ((Mathf.RoundToInt(angle / 45f) % 8) + 8) % 8;
        string[] arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
        returnHintText.text = arrows[sector] + "  REGRESA AL INICIO";
    }

    void RefreshRoomCube(RoomData room)
    {
        for (int i = 0; i < activeExitMarkers.Count; i++)
        {
            if (activeExitMarkers[i] != null) Destroy(activeExitMarkers[i]);
        }
        activeExitMarkers.Clear();

        ProceduralLevelGenerator gen = ProceduralLevelGenerator.Instance;
        if (gen == null) return;

        if (!gen.TryGetRoomCubeInfo(room, out currentRoomScale, exitPosBuf, exitNormBuf, exitVertBuf))
            return;

        cubeBody.localScale = currentRoomScale * 1.15f;

        // Teñir de verde-agua si es Zona Segura, o azul holográfico si es sala normal
        Color shellCol = room.archetype == RoomArchetype.SafeRoom
            ? new Color(0.16f, 0.92f, 0.68f, 0.42f)
            : new Color(0.28f, 0.65f, 0.96f, 0.35f);
        if (shellMat.HasProperty("_BaseColor")) shellMat.SetColor("_BaseColor", shellCol);
        if (shellMat.HasProperty("_Color")) shellMat.color = shellCol;

        UpdateFloorFaceIndicator(room.roomOrientation);

        // Instanciar los portales de entrada/salida sobre las caras correspondientes del cubo
        for (int i = 0; i < exitPosBuf.Count; i++)
        {
            Vector3 localPos = exitPosBuf[i];
            Vector3 normal = exitNormBuf[i];
            bool isVertical = exitVertBuf[i];

            GameObject portal = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(portal.GetComponent<Collider>());
            portal.name = isVertical ? "VerticalExitMarker" : "DoorExitMarker";
            portal.transform.SetParent(cubeBody, false);
            portal.transform.localPosition = localPos + normal * 0.025f;
            portal.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, normal);
            portal.transform.localScale = isVertical
                ? new Vector3(0.26f, 0.26f, 0.05f)
                : new Vector3(0.22f, 0.34f, 0.05f);
            portal.GetComponent<Renderer>().sharedMaterial = isVertical ? verticalMat : doorMat;
            activeExitMarkers.Add(portal);
        }

        if (badgeText != null)
        {
            string catLabel = GetRoomCategoryLabel(room);
            badgeText.text = $"{catLabel} · {exitPosBuf.Count} SALIDAS";
        }
    }

    string GetRoomCategoryLabel(RoomData room)
    {
        if (room == null) return "SALA 3D";
        switch (room.roomCategory)
        {
            case RoomCategory.HabitacionSegura: return "ZONA SEGURA";
            case RoomCategory.CorredorSimple: return "CORREDOR";
            case RoomCategory.Almacen: return "ALMACÉN";
            case RoomCategory.Galeria: return "GALERÍA";
            case RoomCategory.ColumnasUniformes: return "COL. UNIFORMES";
            case RoomCategory.ColumnasIrregulares: return "COL. IRREGULARES";
            case RoomCategory.HabitacionComun:
            default: return "SALA COMÚN";
        }
    }

    void UpdateFloorFaceIndicator(RoomGravityOrientation orient)
    {
        if (floorFaceIndicator == null) return;
        Vector3 down = GravityEventManager.GetGravityVector(orient);
        floorFaceIndicator.localPosition = down * 0.485f;
        floorFaceIndicator.localRotation = Quaternion.FromToRotation(Vector3.down, down);
        floorFaceIndicator.localScale = new Vector3(0.86f, 0.02f, 0.86f);
    }

    void OnDestroy()
    {
        if (cubeCamera != null) cubeCamera.targetTexture = null;
        if (renderTex != null) { renderTex.Release(); Destroy(renderTex); }
        if (rigRoot != null) Destroy(rigRoot);
        if (canvasObj != null) Destroy(canvasObj);
        if (shellMat != null) Destroy(shellMat);
        if (edgeMat != null) Destroy(edgeMat);
        if (doorMat != null) Destroy(doorMat);
        if (verticalMat != null) Destroy(verticalMat);
        if (floorOrientMat != null) Destroy(floorOrientMat);
        if (playerMat != null) Destroy(playerMat);
    }
}
