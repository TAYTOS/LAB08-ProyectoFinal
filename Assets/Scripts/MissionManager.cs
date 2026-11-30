using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using System.Collections;

public class MissionManager : MonoBehaviour
{
    public static MissionManager Instance;

    [Header("Configuración de Interacción")]
    public float interactionDistance = 3f;
    
    [HideInInspector] public string currentMissionText = "";
    [HideInInspector] public Color currentMissionColor = Color.white;
    [HideInInspector] public bool isMissionUIActive = false;
    
    [HideInInspector] public int collectedKeynotes = 0;
    [HideInInspector] public int totalKeynotes = 0;
    [HideInInspector] public bool canEscapeToStart = false;

    private SimplePlayerController player;

    void Awake()
    {
        Instance = this;
    }

    void Start()
    {
        player = FindObjectOfType<SimplePlayerController>();
        if (player == null) Debug.LogError("MissionManager: No se encontró al jugador.");
        
        // Esperamos 1 frame para asegurar que el LevelGenerator ya spawneó las keynotes
        StartCoroutine(InitKeynoteCount());
    }

    public void InitKeynoteCount(int spawnedCount)
    {
        if (spawnedCount > 0)
        {
            totalKeynotes = spawnedCount;
        }
    }

    IEnumerator InitKeynoteCount()
    {
        yield return new WaitForEndOfFrame();
        if (totalKeynotes <= 0)
        {
            ProceduralLevelGenerator generator = ProceduralLevelGenerator.Instance != null
                ? ProceduralLevelGenerator.Instance
                : FindFirstObjectByType<ProceduralLevelGenerator>();
            if (generator != null)
            {
                totalKeynotes = generator.numberOfKeynotes;
            }
        }
        canEscapeToStart = false;
        collectedKeynotes = 0;
        currentMissionText = $"NIVEL {CampaignProgress.CurrentNumber}/{CampaignProgress.LevelCount} · Reúne los paneles.";
        currentMissionColor = Color.white;
        isMissionUIActive = true;
    }

    void Update()
    {
        if (Keyboard.current == null || Time.timeScale <= 0f || OptionsMenuUI.IsOpen
            || GameIntroductionUI.IsOpen || OptionsMenuUI.EscapeConsumedThisFrame) return;

        // Usar la cámara del jugador explícitamente para evitar problemas con la cámara del minimapa
        if (player == null) player = FindObjectOfType<SimplePlayerController>();
        if (player == null || player.playerCamera == null) return;

        Transform camTransform = player.playerCamera;

        // Log cada cierto tiempo para asegurarnos de que el script sí está corriendo
        if (Time.frameCount % 120 == 0) Debug.Log("MissionManager está corriendo y apuntando desde: " + camTransform.name);

        RaycastHit hit;
        bool isLookingAtSomething = Physics.Raycast(camTransform.position, camTransform.forward, out hit, interactionDistance);

        // Dibujar el Raycast en la ventana de Escena (Scene View) para depuración
        if (isLookingAtSomething)
        {
            Debug.DrawRay(camTransform.position, camTransform.forward * hit.distance, Color.green);
        }
        else
        {
            Debug.DrawRay(camTransform.position, camTransform.forward * interactionDistance, Color.red);
        }

        // Recoger Keynote (E sobre Keynote)
        if (Keyboard.current.eKey.wasPressedThisFrame)
        {
            Debug.Log("Tecla E presionada.");
            
            if (isLookingAtSomething)
            {
                Debug.Log("Mirando al objeto: " + hit.transform.name);
                
                Keynote keynote = hit.transform.GetComponent<Keynote>();
                if (keynote == null) keynote = hit.transform.GetComponentInParent<Keynote>();
                if (keynote == null) keynote = hit.transform.GetComponentInChildren<Keynote>(); // Por si acaso está en un hijo

                if (keynote != null)
                {
                    RecogerKeynote(keynote);
                }
                else
                {
                    Debug.LogWarning("El objeto mirado no tiene el script Keynote adjunto.");
                }
            }
        }
    }

    void RecogerKeynote(Keynote keynote)
    {
        if (keynote == null) return;
        collectedKeynotes++;

        PhobiaType phobia = keynote.associatedPhobia;
        KeynoteEventType evType = keynote.eventType;

        bool completedPanelSet = false;

        // Procesar según el evento exclusivo de la keynote (A, B o C)
        switch (evType)
        {
            case KeynoteEventType.RegistroNarrativo:
                // Evento A: Lee parte de un registro (no genera trauma, no altera la misión)
                break;

            case KeynoteEventType.FobiaPresuntiva:
                // Evento B: La información provoca una Fobia Presuntiva (50% de efectividad)
                if (AnxietyManager.Instance != null)
                {
                    AnxietyManager.Instance.AddTrauma(phobia, TraumaType.Presuntivo);
                }
                break;

            case KeynoteEventType.MisionExploracion:
                // Evento C: Se le otorga una nueva directiva de misión
                string missionDesc = !string.IsNullOrEmpty(keynote.missionText)
                    ? keynote.missionText
                    : "Investiga los sectores inexplorados.";
                currentMissionText = $"MISIÓN: {missionDesc} ({collectedKeynotes}/{totalKeynotes})";
                currentMissionColor = new Color(1f, 0.85f, 0.3f);
                isMissionUIActive = true;
                StopAllCoroutines();
                break;
        }

        // Si es la última keynote, SIEMPRE se asigna la misión final de escape hacia la Zona de Inicio
        if (collectedKeynotes >= totalKeynotes && totalKeynotes > 0)
        {
            completedPanelSet = true;
            canEscapeToStart = true;
            currentMissionText = "MISIÓN: Vuelve al inicio · ansiedad < 25% · 3 s.";
            currentMissionColor = new Color(0.2f, 1f, 0.2f); // Verde brillante
            isMissionUIActive = true;
            StopAllCoroutines();
        }

        // Programar un evento del mundo (Gravedad, Terremoto o Aparición de Entidades) al utilizar el panel
        if (WorldEventsManager.Instance != null)
        {
            WorldEventsManager.Instance.TriggerRandomPanelEvent();
        }
        else if (GravityEventManager.Instance != null)
        {
            GravityEventManager.Instance.StartGravityEvent((GravityEventType)Random.Range(0, 5));
        }

        // El contador inferior confirma cada panel; el aviso de regreso solo aparece al completar la colección.
        if (completedPanelSet && AnxietyUI.Instance != null)
        {
            AnxietyUI.Instance.MostrarNotificacionTrauma(
                "¡PANELES COMPLETOS! Abre M, sigue el inicio cian y mantén la ansiedad bajo 25% durante 3 s.",
                new Color(0.25f, 1f, 0.6f));
        }

        Destroy(keynote.gameObject);
    }

    /// <summary>
    /// Llamado cuando el jugador regresa a la Zona de Inicio tras recolectar todas las keynotes.
    /// </summary>
    public void CompletarEscapeInicio()
    {
        if (!canEscapeToStart) return;
        canEscapeToStart = false; // Evitar ejecuciones múltiples

        // Los traumas presuntivos se eliminan automáticamente al terminar el nivel
        if (AnxietyManager.Instance != null)
        {
            AnxietyManager.Instance.ClearPresumptiveTraumas();
        }

        CampaignProgress.CompleteCurrentLevel();
        if (CampaignProgress.IsReplay || CampaignProgress.CurrentNumber == CampaignProgress.LevelCount)
        {
            // JUEGO COMPLETADO AL 100%
            currentMissionText = "¡HAS ESCAPADO CON ÉXITO!";
            currentMissionColor = new Color(1f, 0.85f, 0.2f); // Dorado
            isMissionUIActive = true;
            
            if (player != null) player.enabled = false;
            
            StopAllCoroutines();
            StartCoroutine(MostrarPantallaFinal());
        }
        else
        {
            // Nivel Superado al regresar a la Zona de Inicio
            currentMissionText = "¡ZONA DE INICIO ALCANZADA! ESCAPANDO AL SIGUIENTE NIVEL...";
            currentMissionColor = new Color(0.1f, 1f, 0.1f); // Verde brillante
            isMissionUIActive = true;
            
            // 1. Desactivar movimiento del jugador
            if (player != null) player.enabled = false;

            // Iniciar la rutina para cargar el siguiente nivel
            StopAllCoroutines();
            StartCoroutine(CargarSiguienteNivel());
        }
    }

    IEnumerator OcultarPanel()
    {
        yield return new WaitForSeconds(4f);
        isMissionUIActive = false;
    }

    IEnumerator CargarSiguienteNivel()
    {
        // Esperar unos segundos para que el jugador lea el mensaje
        yield return new WaitForSeconds(3f);

        // Avanzar de nivel y recargar escena
        ProceduralLevelGenerator.currentLevel++;
        string currentSceneName = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
        UnityEngine.SceneManagement.SceneManager.LoadScene(currentSceneName);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    IEnumerator MostrarPantallaFinal()
    {
        // Esperar unos segundos de suspense
        yield return new WaitForSeconds(2f);

        // Crear Canvas Dinámico con escalado y raycaster
        GameObject winCanvasObj = new GameObject("VictoryCanvas");
        Canvas winCanvas = winCanvasObj.AddComponent<Canvas>();
        winCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        winCanvas.sortingOrder = 1000;

        UnityEngine.UI.CanvasScaler scaler = winCanvasObj.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;
        winCanvasObj.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        // Fondo Oscuro
        GameObject bgObj = new GameObject("VictoryBackground");
        bgObj.transform.SetParent(winCanvasObj.transform, false);
        UnityEngine.UI.Image bgImage = bgObj.AddComponent<UnityEngine.UI.Image>();
        bgImage.color = new Color(0f, 0f, 0f, 0.95f);
        RectTransform bgRT = bgImage.GetComponent<RectTransform>();
        bgRT.anchorMin = Vector2.zero; bgRT.anchorMax = Vector2.one;
        bgRT.offsetMin = Vector2.zero; bgRT.offsetMax = Vector2.zero;

        // Texto de Felicitaciones
        GameObject textObj = new GameObject("VictoryText");
        textObj.transform.SetParent(winCanvasObj.transform, false);
        TMPro.TextMeshProUGUI vicText = textObj.AddComponent<TMPro.TextMeshProUGUI>();
        vicText.text = CampaignProgress.IsReplay
            ? $"NIVEL {CampaignProgress.CurrentNumber} SUPERADO\n\nPuedes elegir otro nivel desde el menú."
            : "CAMPAÑA COMPLETADA\n\nSuperaste los 6 niveles.\nYa puedes repetir cualquiera desde el menú.";
        vicText.alignment = TMPro.TextAlignmentOptions.Center;
        vicText.color = new Color(1f, 0.85f, 0.3f, 1f);
        vicText.fontSize = 40;
        RectTransform textRT = vicText.GetComponent<RectTransform>();
        textRT.anchorMin = new Vector2(0.1f, 0.35f); textRT.anchorMax = new Vector2(0.9f, 0.85f);
        textRT.offsetMin = Vector2.zero; textRT.offsetMax = Vector2.zero;

        // Botón para volver al menú principal
        GameObject btnObj = new GameObject("MenuButton");
        btnObj.transform.SetParent(winCanvasObj.transform, false);
        UnityEngine.UI.Image btnImg = btnObj.AddComponent<UnityEngine.UI.Image>();
        btnImg.color = Color.white;
        UnityEngine.UI.Button btn = btnObj.AddComponent<UnityEngine.UI.Button>();
        UnityEngine.UI.ColorBlock cb = btn.colors;
        cb.normalColor = new Color(0.18f, 0.24f, 0.22f, 0.95f);
        cb.highlightedColor = new Color(0.28f, 0.42f, 0.38f, 1f);
        cb.pressedColor = new Color(0.12f, 0.18f, 0.16f, 1f);
        btn.colors = cb;
        RectTransform btnRT = btnObj.GetComponent<RectTransform>();
        btnRT.anchorMin = new Vector2(0.5f, 0.18f); btnRT.anchorMax = new Vector2(0.5f, 0.18f);
        btnRT.pivot = new Vector2(0.5f, 0.5f);
        btnRT.sizeDelta = new Vector2(280f, 52f);
        btn.onClick.AddListener(() =>
        {
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene("mainmenu");
        });

        GameObject btnTextObj = new GameObject("Label");
        btnTextObj.transform.SetParent(btnObj.transform, false);
        TMPro.TextMeshProUGUI btnText = btnTextObj.AddComponent<TMPro.TextMeshProUGUI>();
        btnText.text = "VOLVER AL MENÚ";
        btnText.alignment = TMPro.TextAlignmentOptions.Center;
        btnText.color = Color.white;
        btnText.fontSize = 22;
        RectTransform btnTextRT = btnText.GetComponent<RectTransform>();
        btnTextRT.anchorMin = Vector2.zero; btnTextRT.anchorMax = Vector2.one;
        btnTextRT.offsetMin = Vector2.zero; btnTextRT.offsetMax = Vector2.zero;

        // Desbloquear cursor y detener el tiempo para finalizar el juego
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        Time.timeScale = 0f;
    }
}
