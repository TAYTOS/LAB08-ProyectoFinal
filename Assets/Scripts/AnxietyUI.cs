using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class AnxietyUI : MonoBehaviour
{
    public static AnxietyUI Instance;

    [Header("Referencias de Ansiedad")]
    public AnxietyManager anxietyManager;

    [Header("Elementos de UI")]
    [Tooltip("Slider o Barra visual que representa la ansiedad (0 a 1).")]
    public Slider barraAnsiedad;
    [Tooltip("Imagen del relleno de la barra (para cambiar color de verde a rojo).")]
    public Image imagenRellenoAnsiedad;
    [Tooltip("Texto para mostrar el porcentaje de ansiedad (ej. 'Ansiedad: 45%').")]
    public TextMeshProUGUI textoPorcentaje;
    [Tooltip("Texto para mostrar el estado mental (ej. 'Tranquilo', 'Ansioso', '¡PÁNICO!').")]
    public TextMeshProUGUI textoEstadoMental;
    
    [Header("Elementos Integrados (Generados Automáticamente si están vacíos)")]
    public TextMeshProUGUI textoFobias;
    public TextMeshProUGUI textoMision;
    public TextMeshProUGUI textoConteoKeynotes;

    [Header("Panel Narrativo / Relato de Cuento")]
    private GameObject panelRelato;
    private Image imgBordeRelato;
    private TextMeshProUGUI textoTituloRelato;
    private TextMeshProUGUI textoCuerpoRelato;
    private TextMeshProUGUI textoTraumaRelato;
    private TextMeshProUGUI textoPromptRelato;
    private float tiempoCierreRelato = 0f;

    [Header("Efecto de Pulso en Pantalla (Viñeta Roja)")]
    [Tooltip("Imagen de viñeta roja que cubre los bordes de la pantalla.")]
    public Image vinetaRojaPantalla;
    [Tooltip("Icono de corazón o pulso en la UI.")]
    public RectTransform iconoCorazon;

    [Header("Gradiente de Color de la Barra")]
    public Gradient gradienteColorAnsiedad;

    private float ansiedadVisualSuave = 0f;
    private Vector3 escalaOriginalCorazon = Vector3.one;
    private bool externalGameplayHUD;
    private int relatoOpenedFrame = -1;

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
        externalGameplayHUD = FindFirstObjectByType<GameplayStatusHUD>() != null;
        if (externalGameplayHUD)
        {
            if (textoMision != null) textoMision.enabled = false;
            if (textoConteoKeynotes != null) textoConteoKeynotes.enabled = false;
        }
        if (anxietyManager == null)
        {
            anxietyManager = FindObjectOfType<AnxietyManager>();
        }

        ConstruirPanelRelato();

        if (iconoCorazon != null)
        {
            escalaOriginalCorazon = iconoCorazon.localScale;
        }

        // Crear gradiente por defecto si no se configuró en el inspector
        if (gradienteColorAnsiedad == null || gradienteColorAnsiedad.colorKeys.Length == 0)
        {
            gradienteColorAnsiedad = new Gradient();
            GradientColorKey[] colorKeys = new GradientColorKey[3];
            colorKeys[0] = new GradientColorKey(new Color(0.2f, 0.8f, 0.3f), 0f);   // Verde (0% Ansiedad)
            colorKeys[1] = new GradientColorKey(new Color(0.9f, 0.7f, 0.1f), 0.5f);  // Amarillo (50% Ansiedad)
            colorKeys[2] = new GradientColorKey(new Color(0.9f, 0.1f, 0.1f), 1f);    // Rojo (100% Ansiedad)

            GradientAlphaKey[] alphaKeys = new GradientAlphaKey[2];
            alphaKeys[0] = new GradientAlphaKey(1f, 0f);
            alphaKeys[1] = new GradientAlphaKey(1f, 1f);

            gradienteColorAnsiedad.SetKeys(colorKeys, alphaKeys);
        }

        // Arreglar posiciones de los textos para que no se traslapen con el minimapa (Forzar anclaje abajo a la izquierda)
        if (textoEstadoMental != null && textoPorcentaje != null)
        {
            RectTransform rtEstado = textoEstadoMental.GetComponent<RectTransform>();
            RectTransform rtPorcentaje = textoPorcentaje.GetComponent<RectTransform>();
            
            // Forzar a la esquina inferior izquierda
            rtEstado.anchorMin = new Vector2(0, 0);
            rtEstado.anchorMax = new Vector2(0, 0);
            rtEstado.pivot = new Vector2(0, 0);
            
            // Colocar el Estado Mental justo encima del texto de porcentaje
            rtEstado.anchoredPosition = new Vector2(rtPorcentaje.anchoredPosition.x, rtPorcentaje.anchoredPosition.y + 30f);
        }

        // Generar Texto de Fobias automáticamente si no existe
        if (textoFobias == null && textoEstadoMental != null)
        {
            GameObject fobiasObj = new GameObject("TextoFobias");
            fobiasObj.transform.SetParent(textoEstadoMental.transform.parent, false);
            textoFobias = fobiasObj.AddComponent<TextMeshProUGUI>();
            textoFobias.font = textoEstadoMental.font;
            textoFobias.fontSize = textoEstadoMental.fontSize * 0.7f;
            textoFobias.alignment = TextAlignmentOptions.BottomLeft;
            textoFobias.color = new Color(0.8f, 0.6f, 0.8f); // Morado tenue
            
            RectTransform rt = textoFobias.GetComponent<RectTransform>();
            RectTransform rtEstado = textoEstadoMental.GetComponent<RectTransform>();
            rt.anchorMin = rtEstado.anchorMin;
            rt.anchorMax = rtEstado.anchorMax;
            rt.pivot = rtEstado.pivot;
            // Colocar encima del Estado Mental
            rt.anchoredPosition = new Vector2(rtEstado.anchoredPosition.x, rtEstado.anchoredPosition.y + 35f);
        }

        // Generar Texto de Misión automáticamente si no existe
        if (!externalGameplayHUD && textoMision == null && textoFobias != null)
        {
            GameObject misionObj = new GameObject("TextoMision");
            misionObj.transform.SetParent(textoFobias.transform.parent, false);
            textoMision = misionObj.AddComponent<TextMeshProUGUI>();
            textoMision.font = textoFobias.font;
            textoMision.fontSize = textoFobias.fontSize * 1.1f; // Un poquito más grande
            textoMision.alignment = TextAlignmentOptions.BottomLeft;
            
            RectTransform rt = textoMision.GetComponent<RectTransform>();
            RectTransform rtFobias = textoFobias.GetComponent<RectTransform>();
            rt.anchorMin = rtFobias.anchorMin;
            rt.anchorMax = rtFobias.anchorMax;
            rt.pivot = rtFobias.pivot;
            // Colocar encima del texto de Fobias
            rt.anchoredPosition = new Vector2(rtFobias.anchoredPosition.x, rtFobias.anchoredPosition.y + 30f);
        }

        // Generar Texto de Conteo de Keynotes automáticamente si no existe
        if (!externalGameplayHUD && textoConteoKeynotes == null && textoMision != null)
        {
            GameObject conteoObj = new GameObject("TextoConteoKeynotes");
            conteoObj.transform.SetParent(textoMision.transform.parent, false);
            textoConteoKeynotes = conteoObj.AddComponent<TextMeshProUGUI>();
            textoConteoKeynotes.font = textoMision.font;
            textoConteoKeynotes.fontSize = textoMision.fontSize;
            textoConteoKeynotes.alignment = TextAlignmentOptions.BottomLeft;
            textoConteoKeynotes.color = new Color(0.9f, 0.9f, 0.9f);
            
            RectTransform rt = textoConteoKeynotes.GetComponent<RectTransform>();
            RectTransform rtMision = textoMision.GetComponent<RectTransform>();
            rt.anchorMin = rtMision.anchorMin;
            rt.anchorMax = rtMision.anchorMax;
            rt.pivot = rtMision.pivot;
            // Colocar encima del texto de Mision
            rt.anchoredPosition = new Vector2(rtMision.anchoredPosition.x, rtMision.anchoredPosition.y + 30f);
        }
    }

    void Update()
    {
        if (panelRelato != null && panelRelato.activeSelf)
        {
            bool modalOrPaused = Time.timeScale <= 0f || PauseMenu.IsPaused || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen;
            if (!modalOrPaused && Time.frameCount > relatoOpenedFrame)
            {
                if (Time.time >= tiempoCierreRelato ||
                    (UnityEngine.InputSystem.Keyboard.current != null &&
                     (UnityEngine.InputSystem.Keyboard.current.spaceKey.wasPressedThisFrame ||
                      UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame)))
                {
                    panelRelato.SetActive(false);
                }
            }
        }

        if (anxietyManager == null)
        {
            anxietyManager = AnxietyManager.Instance;
            if (anxietyManager == null) return;
        }

        ActualizarUIAnsiedad();
    }

    private int lastDisplayedPercent = -1;
    private int lastMentalStateIndex = -1;
    private int lastTraumaHash = int.MinValue;
    private int lastKeynotesCollected = -1;
    private int lastKeynotesTotal = -1;
    private string lastMissionText;
    private readonly System.Text.StringBuilder traumaBuilder = new System.Text.StringBuilder(128);

    void ActualizarUIAnsiedad()
    {
        float ansiedadReal = anxietyManager.currentAnxiety;
        float ansiedadMax = anxietyManager.maxAnxiety > 0f ? anxietyManager.maxAnxiety : 100f;
        float porcentajeNormalizado = Mathf.Clamp01(ansiedadReal / ansiedadMax);

        // Interpolación suave para la barra visual
        float prevVisual = ansiedadVisualSuave;
        ansiedadVisualSuave = Mathf.Lerp(ansiedadVisualSuave, porcentajeNormalizado, Time.deltaTime * 5f);
        bool visualChanged = Mathf.Abs(ansiedadVisualSuave - prevVisual) > 0.0005f || lastDisplayedPercent < 0;

        // 1. Actualizar Barra de Ansiedad
        if (visualChanged && barraAnsiedad != null)
        {
            barraAnsiedad.value = ansiedadVisualSuave;
        }

        // 2. Actualizar Color de la Barra según la Ansiedad
        if (visualChanged && imagenRellenoAnsiedad != null)
        {
            imagenRellenoAnsiedad.color = gradienteColorAnsiedad.Evaluate(ansiedadVisualSuave);
        }

        // 3. Actualizar Texto del Porcentaje (solo si cambia el entero)
        int pctInt = Mathf.RoundToInt(ansiedadVisualSuave * 100f);
        if (textoPorcentaje != null && pctInt != lastDisplayedPercent)
        {
            lastDisplayedPercent = pctInt;
            textoPorcentaje.text = $"Ansiedad: {pctInt}%";
        }

        // 4. Actualizar Estado Mental (solo al cambiar de tramo)
        if (textoEstadoMental != null)
        {
            int stateIdx = ansiedadReal >= anxietyManager.criticalThreshold ? 3
                : (porcentajeNormalizado >= 0.5f ? 2 : (porcentajeNormalizado >= 0.25f ? 1 : 0));
            if (stateIdx != lastMentalStateIndex)
            {
                lastMentalStateIndex = stateIdx;
                switch (stateIdx)
                {
                    case 3:
                        textoEstadoMental.text = "¡PÁNICO CRÍTICO!";
                        textoEstadoMental.color = new Color(1f, 0.2f, 0.2f);
                        break;
                    case 2:
                        textoEstadoMental.text = "Ansiedad Severa";
                        textoEstadoMental.color = new Color(1f, 0.5f, 0.1f);
                        break;
                    case 1:
                        textoEstadoMental.text = "Inquieto";
                        textoEstadoMental.color = new Color(0.9f, 0.8f, 0.2f);
                        break;
                    default:
                        textoEstadoMental.text = "Tranquilo";
                        textoEstadoMental.color = new Color(0.3f, 0.9f, 0.4f);
                        break;
                }
            }
        }

        // 5. Actualizar Texto de Fobias / Traumas (dirty-check por hash para evitar GC/rebuild cada frame)
        if (textoFobias != null && anxietyManager != null)
        {
            int traumaHash = 17;
            var traumas = anxietyManager.activeTraumas;
            for (int i = 0; i < traumas.Count; i++)
            {
                traumaHash = traumaHash * 31 + ((int)traumas[i].phobia * 4 + (int)traumas[i].type);
            }
            if (traumaHash != lastTraumaHash)
            {
                lastTraumaHash = traumaHash;
                if (traumas.Count == 0)
                {
                    textoFobias.text = "Traumas: <color=#888888>Ninguno</color>";
                }
                else
                {
                    traumaBuilder.Clear();
                    traumaBuilder.Append("Traumas: ");
                    for (int i = 0; i < traumas.Count; i++)
                    {
                        var trauma = traumas[i];
                        if (i > 0) traumaBuilder.Append(", ");
                        if (trauma.type == TraumaType.Presuntivo)
                            traumaBuilder.Append("<color=#FFEE00><b>[P]</b> ").Append(trauma.phobia).Append(" (50%)</color>");
                        else
                            traumaBuilder.Append("<color=#FF3333><b>[E]</b> ").Append(trauma.phobia).Append(" (100%)</color>");
                    }
                    textoFobias.text = traumaBuilder.ToString();
                }
                textoFobias.color = Color.white;
            }
        }

        // 5.5 Actualizar Texto de Mision (solo si no hay HUD externo, usando MissionManager.Instance)
        if (!externalGameplayHUD && textoMision != null)
        {
            MissionManager missionManager = MissionManager.Instance;
            if (missionManager != null)
            {
                if (textoMision.enabled != missionManager.isMissionUIActive)
                    textoMision.enabled = missionManager.isMissionUIActive;
                if (missionManager.isMissionUIActive && lastMissionText != missionManager.currentMissionText)
                {
                    lastMissionText = missionManager.currentMissionText;
                    textoMision.text = missionManager.currentMissionText;
                    textoMision.color = missionManager.currentMissionColor;
                }

                if (textoConteoKeynotes != null &&
                    (lastKeynotesCollected != missionManager.collectedKeynotes || lastKeynotesTotal != missionManager.totalKeynotes))
                {
                    lastKeynotesCollected = missionManager.collectedKeynotes;
                    lastKeynotesTotal = missionManager.totalKeynotes;
                    textoConteoKeynotes.text = $"Paneles: {lastKeynotesCollected} / {lastKeynotesTotal}";
                }
            }
        }

        // 6. Efecto de Viñeta Roja en Pantalla
        if (vinetaRojaPantalla != null)
        {
            float alphaFinal = 0f;
            if (porcentajeNormalizado > 0.01f)
            {
                float curvaAnsiedad = Mathf.Pow(porcentajeNormalizado, 2.5f);
                float velocidadParpadeo = Mathf.Lerp(0.5f, 5f, curvaAnsiedad);
                float pulsoVal = Mathf.Abs(Mathf.Sin(Time.time * velocidadParpadeo));
                alphaFinal = Mathf.Lerp(curvaAnsiedad * 0.05f, curvaAnsiedad * 0.5f, pulsoVal);
            }

            Color col = vinetaRojaPantalla.color;
            if (Mathf.Abs(col.a - alphaFinal) > 0.002f)
            {
                col.a = alphaFinal;
                vinetaRojaPantalla.color = col;
            }
        }

        // 7. Efecto de Latido/Pulso en el Icono del Corazón
        if (iconoCorazon != null && porcentajeNormalizado > 0.01f)
        {
            float velocidadLatido = Mathf.Lerp(2f, 10f, porcentajeNormalizado);
            float latido = Mathf.Abs(Mathf.Sin(Time.time * velocidadLatido));
            float factorEscala = 1f + (latido * 0.3f * porcentajeNormalizado);
            iconoCorazon.localScale = escalaOriginalCorazon * factorEscala;
        }
    }

    private System.Collections.IEnumerator FadeOutVineta(float fadeDuration)
    {
        float elapsed = 0f;
        while (elapsed < fadeDuration)
        {
            float alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
            vinetaRojaPantalla.color = new Color(vinetaRojaPantalla.color.r, vinetaRojaPantalla.color.g, vinetaRojaPantalla.color.b, alpha);
            elapsed += Time.deltaTime;
            yield return null;
        }

        vinetaRojaPantalla.color = new Color(vinetaRojaPantalla.color.r, vinetaRojaPantalla.color.g, vinetaRojaPantalla.color.b, 0f);
    }

    public void MostrarPantallaVictoria()
    {
        // Reemplazado por el MissionManager
    }

    [Header("Banner de Notificaciones de Trauma")]
    private GameObject panelNotificacionTrauma;
    private TextMeshProUGUI textoNotificacionTrauma;
    private Coroutine corrutinaNotificacion;

    private void ConstruirPanelRelato()
    {
        if (panelRelato != null) return;

        Canvas canvas = GetComponentInParent<Canvas>();
        if (canvas == null) canvas = FindFirstObjectByType<Canvas>();
        if (canvas == null) return;

        // Fondo del panel modal compacto (diseño no denso, centrado y limpio)
        panelRelato = new GameObject("PanelRelatoCuento");
        panelRelato.transform.SetParent(canvas.transform, false);
        Image bgImage = panelRelato.AddComponent<Image>();
        bgImage.color = new Color(0.05f, 0.06f, 0.08f, 0.94f);

        RectTransform rtPanel = panelRelato.GetComponent<RectTransform>();
        rtPanel.anchorMin = new Vector2(0.5f, 0.5f);
        rtPanel.anchorMax = new Vector2(0.5f, 0.5f);
        rtPanel.pivot = new Vector2(0.5f, 0.5f);
        rtPanel.anchoredPosition = new Vector2(0f, 35f);
        rtPanel.sizeDelta = new Vector2(540f, 190f);

        // Borde superior acentuado con color según el tipo de evento
        GameObject borde = new GameObject("BordeDecorativo");
        borde.transform.SetParent(panelRelato.transform, false);
        imgBordeRelato = borde.AddComponent<Image>();
        imgBordeRelato.color = new Color(0.85f, 0.72f, 0.35f, 0.9f);
        RectTransform rtBorde = borde.GetComponent<RectTransform>();
        rtBorde.anchorMin = new Vector2(0f, 1f);
        rtBorde.anchorMax = new Vector2(1f, 1f);
        rtBorde.pivot = new Vector2(0.5f, 1f);
        rtBorde.anchoredPosition = Vector2.zero;
        rtBorde.sizeDelta = new Vector2(0f, 3f);

        TMP_FontAsset fuenteBase = textoPorcentaje != null ? textoPorcentaje.font : (textoEstadoMental != null ? textoEstadoMental.font : null);

        // Título del Relato / Registro
        GameObject objTitulo = new GameObject("TituloRelato");
        objTitulo.transform.SetParent(panelRelato.transform, false);
        textoTituloRelato = objTitulo.AddComponent<TextMeshProUGUI>();
        if (fuenteBase != null) textoTituloRelato.font = fuenteBase;
        textoTituloRelato.fontSize = 17f;
        textoTituloRelato.fontStyle = FontStyles.Bold;
        textoTituloRelato.alignment = TextAlignmentOptions.Center;
        textoTituloRelato.color = new Color(1f, 0.88f, 0.45f);
        RectTransform rtTitulo = textoTituloRelato.rectTransform;
        rtTitulo.anchorMin = new Vector2(0f, 1f);
        rtTitulo.anchorMax = new Vector2(1f, 1f);
        rtTitulo.pivot = new Vector2(0.5f, 1f);
        rtTitulo.anchoredPosition = new Vector2(0f, -12f);
        rtTitulo.sizeDelta = new Vector2(-32f, 26f);

        // Cuerpo / Fragmento de Registro o Cuento
        GameObject objCuerpo = new GameObject("CuerpoRelato");
        objCuerpo.transform.SetParent(panelRelato.transform, false);
        textoCuerpoRelato = objCuerpo.AddComponent<TextMeshProUGUI>();
        if (fuenteBase != null) textoCuerpoRelato.font = fuenteBase;
        textoCuerpoRelato.fontSize = 14.5f;
        textoCuerpoRelato.alignment = TextAlignmentOptions.Center;
        textoCuerpoRelato.color = new Color(0.9f, 0.92f, 0.94f);
        textoCuerpoRelato.enableWordWrapping = true;
        RectTransform rtCuerpo = textoCuerpoRelato.rectTransform;
        rtCuerpo.anchorMin = new Vector2(0f, 0f);
        rtCuerpo.anchorMax = new Vector2(1f, 1f);
        rtCuerpo.pivot = new Vector2(0.5f, 0.5f);
        rtCuerpo.anchoredPosition = new Vector2(0f, -2f);
        rtCuerpo.sizeDelta = new Vector2(-40f, -84f);

        // Notificación de Efecto (Trauma Presuntivo, Misión o Bitácora)
        GameObject objTrauma = new GameObject("TraumaRelato");
        objTrauma.transform.SetParent(panelRelato.transform, false);
        textoTraumaRelato = objTrauma.AddComponent<TextMeshProUGUI>();
        if (fuenteBase != null) textoTraumaRelato.font = fuenteBase;
        textoTraumaRelato.fontSize = 13f;
        textoTraumaRelato.fontStyle = FontStyles.Bold;
        textoTraumaRelato.alignment = TextAlignmentOptions.Center;
        RectTransform rtTrauma = textoTraumaRelato.rectTransform;
        rtTrauma.anchorMin = new Vector2(0f, 0f);
        rtTrauma.anchorMax = new Vector2(1f, 0f);
        rtTrauma.pivot = new Vector2(0.5f, 0f);
        rtTrauma.anchoredPosition = new Vector2(0f, 30f);
        rtTrauma.sizeDelta = new Vector2(-32f, 22f);

        // Prompt de Cierre
        GameObject objPrompt = new GameObject("PromptRelato");
        objPrompt.transform.SetParent(panelRelato.transform, false);
        textoPromptRelato = objPrompt.AddComponent<TextMeshProUGUI>();
        if (fuenteBase != null) textoPromptRelato.font = fuenteBase;
        textoPromptRelato.fontSize = 11.5f;
        textoPromptRelato.alignment = TextAlignmentOptions.Center;
        textoPromptRelato.color = new Color(0.65f, 0.65f, 0.7f);
        textoPromptRelato.text = "[Presiona Espacio o E para continuar]";
        RectTransform rtPrompt = textoPromptRelato.rectTransform;
        rtPrompt.anchorMin = new Vector2(0f, 0f);
        rtPrompt.anchorMax = new Vector2(1f, 0f);
        rtPrompt.pivot = new Vector2(0.5f, 0f);
        rtPrompt.anchoredPosition = new Vector2(0f, 8f);
        rtPrompt.sizeDelta = new Vector2(-32f, 18f);

        panelRelato.SetActive(false);
    }

    /// <summary>
    /// Muestra un modal narrativo compacto para los eventos de Keynotes (A: Registro, B: Fobia Presuntiva, C: Misión).
    /// </summary>
    public void MostrarDialogoKeynote(string titulo, string texto, string highlightInfo, Color colorAcento)
    {
        if (panelRelato == null) ConstruirPanelRelato();
        if (panelRelato == null) return;

        if (imgBordeRelato != null) imgBordeRelato.color = colorAcento;
        if (textoTituloRelato != null)
        {
            textoTituloRelato.text = titulo;
            textoTituloRelato.color = colorAcento;
        }
        if (textoCuerpoRelato != null)
        {
            textoCuerpoRelato.text = texto;
        }
        if (textoTraumaRelato != null)
        {
            if (string.IsNullOrEmpty(highlightInfo))
            {
                textoTraumaRelato.gameObject.SetActive(false);
            }
            else
            {
                textoTraumaRelato.gameObject.SetActive(true);
                textoTraumaRelato.text = highlightInfo;
            }
        }

        relatoOpenedFrame = Time.frameCount;
        tiempoCierreRelato = Time.time + 8f; // Cierre automático en 8s o inmediato con Espacio/E
        panelRelato.SetActive(true);
    }

    /// <summary>
    /// Muestra un modal narrativo con el fragmento del cuento/bitácora y la advertencia de trauma presuntivo o efectivo.
    /// </summary>
    public void MostrarRelatoCuento(string titulo, string cuento, PhobiaType fobia, TraumaType tipo)
    {
        Color acento = tipo == TraumaType.Presuntivo ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.3f, 0.3f);
        string highlight = tipo == TraumaType.Presuntivo
            ? $"<color=#FFEE00>Fobia Presuntiva: {fobia} (50% Efectividad - Temporal)</color>"
            : $"<color=#FF4444>¡Trauma Efectivo: {fobia}! (100% Efectividad)</color>";
        MostrarDialogoKeynote(titulo, cuento, highlight, acento);
    }

    /// <summary>
    /// Muestra un banner flotante en la parte superior para avisos de traumas adquiridos o superados.
    /// </summary>
    public void MostrarNotificacionTrauma(string mensaje, Color color)
    {
        if (panelNotificacionTrauma == null)
        {
            Canvas canvas = GetComponentInParent<Canvas>();
            if (canvas == null) canvas = FindFirstObjectByType<Canvas>();
            if (canvas == null) return;

            panelNotificacionTrauma = new GameObject("PanelNotificacionTrauma");
            panelNotificacionTrauma.transform.SetParent(canvas.transform, false);
            Image bg = panelNotificacionTrauma.AddComponent<Image>();
            bg.color = new Color(0.05f, 0.05f, 0.06f, 0.88f);

            RectTransform rt = panelNotificacionTrauma.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -65f);
            rt.sizeDelta = new Vector2(580f, 38f);

            GameObject txtObj = new GameObject("TextoNotificacion");
            txtObj.transform.SetParent(panelNotificacionTrauma.transform, false);
            textoNotificacionTrauma = txtObj.AddComponent<TextMeshProUGUI>();
            TMP_FontAsset fuente = textoPorcentaje != null ? textoPorcentaje.font : null;
            if (fuente != null) textoNotificacionTrauma.font = fuente;
            textoNotificacionTrauma.fontSize = 15f;
            textoNotificacionTrauma.fontStyle = FontStyles.Bold;
            textoNotificacionTrauma.alignment = TextAlignmentOptions.Center;
            textoNotificacionTrauma.rectTransform.anchorMin = Vector2.zero;
            textoNotificacionTrauma.rectTransform.anchorMax = Vector2.one;
            textoNotificacionTrauma.rectTransform.sizeDelta = Vector2.zero;

            panelNotificacionTrauma.SetActive(false);
        }

        if (corrutinaNotificacion != null) StopCoroutine(corrutinaNotificacion);
        corrutinaNotificacion = StartCoroutine(RutinaNotificacion(mensaje, color));
    }

    private System.Collections.IEnumerator RutinaNotificacion(string mensaje, Color color)
    {
        if (panelNotificacionTrauma == null || textoNotificacionTrauma == null) yield break;

        textoNotificacionTrauma.text = mensaje;
        textoNotificacionTrauma.color = color;
        panelNotificacionTrauma.SetActive(true);

        yield return new WaitForSeconds(4f);

        if (panelNotificacionTrauma != null)
            panelNotificacionTrauma.SetActive(false);
        corrutinaNotificacion = null;
    }
}
