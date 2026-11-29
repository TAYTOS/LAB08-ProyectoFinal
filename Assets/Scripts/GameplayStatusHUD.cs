using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Objetivo y controles en un único layout que crece con el texto.</summary>
public class GameplayStatusHUD : MonoBehaviour
{
    public RectTransform KeynoteCounterRect => counter != null ? counter.rectTransform : null;
    public RectTransform CounterRect => KeynoteCounterRect;
    public RectTransform ControlsPanelRect { get; private set; }
    public Text KeynoteCounterText => counter;
    public Text CounterText => counter;

    GameObject canvasObject;
    RectTransform stack;
    Image nightVisionOverlay;
    GameObject actionPromptPanel;
    Text actionPromptText;
    Text counter, mission, status, feedback;
    MissionManager missions;
    PlayerPowerState power;
    AnxietyManager anxiety;
    PredictiveThrower thrower;
    AnxietyUI anxietyUI;
    bool anxietyLayoutBound;

    void Awake()
    {
        power = GetComponent<PlayerPowerState>(); anxiety = GetComponent<AnxietyManager>();
        thrower = GetComponent<PredictiveThrower>();
        canvasObject = new GameObject("Gameplay HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 25;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = 0.5f;

        GameObject nvObj = new GameObject("NightVisionOverlay", typeof(RectTransform), typeof(Image));
        nvObj.transform.SetParent(canvas.transform, false);
        RectTransform nvRt = nvObj.GetComponent<RectTransform>();
        nvRt.anchorMin = Vector2.zero; nvRt.anchorMax = Vector2.one;
        nvRt.offsetMin = Vector2.zero; nvRt.offsetMax = Vector2.zero;
        nightVisionOverlay = nvObj.GetComponent<Image>();
        nightVisionOverlay.color = new Color(0.16f, 0.95f, 0.42f, 0f);
        nightVisionOverlay.raycastTarget = false;
        nvObj.SetActive(false);

        // Panel indicador de acción contextual (Gato PET, Pads/Paneles y Pastillas)
        actionPromptPanel = new GameObject("ActionPromptPanel", typeof(RectTransform), typeof(Image));
        actionPromptPanel.transform.SetParent(canvas.transform, false);
        RectTransform apRt = actionPromptPanel.GetComponent<RectTransform>();
        apRt.anchorMin = new Vector2(0.5f, 0.34f);
        apRt.anchorMax = new Vector2(0.5f, 0.34f);
        apRt.pivot = new Vector2(0.5f, 0.5f);
        apRt.sizeDelta = new Vector2(460f, 38f);
        Image apBg = actionPromptPanel.GetComponent<Image>();
        apBg.color = new Color(0.03f, 0.05f, 0.06f, 0.86f);
        apBg.raycastTarget = false;
        actionPromptText = AddText("ActionPromptText", actionPromptPanel.transform, 16, FontStyle.Bold);
        actionPromptText.alignment = TextAnchor.MiddleCenter;
        RectTransform aptRt = actionPromptText.rectTransform;
        aptRt.anchorMin = Vector2.zero; aptRt.anchorMax = Vector2.one;
        aptRt.offsetMin = new Vector2(10f, 4f); aptRt.offsetMax = new Vector2(-10f, -4f);
        actionPromptPanel.SetActive(false);

        stack = new GameObject("Objective and controls", typeof(RectTransform)).GetComponent<RectTransform>();
        stack.SetParent(canvas.transform, false);
        stack.anchorMin = stack.anchorMax = stack.pivot = Vector2.zero;
        stack.anchoredPosition = new Vector2(18, 18); stack.sizeDelta = new Vector2(540, 0);
        AddLayout(stack.gameObject, 0, 8);
        counter = AddText("Keynote counter", stack, 21, FontStyle.Bold);
        counter.gameObject.AddComponent<LayoutElement>().minHeight = 28;
        counter.color = new Color(0.72f, 1f, 0.83f);
        mission = AddText("Mission notification", stack, 17, FontStyle.Bold);
        mission.gameObject.SetActive(false);
        ControlsPanelRect = new GameObject("Controls panel", typeof(RectTransform), typeof(Image)).GetComponent<RectTransform>();
        ControlsPanelRect.SetParent(stack, false);
        ControlsPanelRect.GetComponent<Image>().color = new Color(0.025f, 0.055f, 0.045f, 0.88f);
        ControlsPanelRect.GetComponent<Image>().raycastTarget = false;
        AddLayout(ControlsPanelRect.gameObject, 13, 7);
        status = AddText("Current state", ControlsPanelRect, 18, FontStyle.Bold);
        Text controls = AddText("Controls", ControlsPanelRect, 15, FontStyle.Normal);
        string climbHint = ProceduralLevelGenerator.IsClimbingEnabled ? " | Espacio en pared: escalar" : "";
        string gravHint = ProceduralLevelGenerator.IsGravityChangeEnabled ? " | K / Shift+K: gravedad (Temp/Abs)" : "";
        controls.text = $"E: interactuar / atacar / pet | Q / 1-3: pastillas | F: linterna | M: mapa{climbHint}\n" +
            $"Clic derecho: apuntar | Clic izquierdo / G: lanzar{gravHint}\n" +
            "T: anticipar blanco | Esc: pausa, ayuda y opciones";
        feedback = AddText("Gameplay feedback", ControlsPanelRect, 15, FontStyle.Normal);
        feedback.color = new Color(0.8f, 0.9f, 0.86f);
        Refresh();
    }

    static void AddLayout(GameObject target, int padding, float spacing)
    {
        var group = target.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(padding, padding, padding, padding); group.spacing = spacing;
        group.childAlignment = TextAnchor.LowerLeft;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = true; group.childForceExpandHeight = false;
        target.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    static Text AddText(string name, Transform parent, int size, FontStyle style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text)); go.transform.SetParent(parent, false);
        var text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size; text.fontStyle = style; text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap; text.verticalOverflow = VerticalWrapMode.Overflow;
        text.alignment = TextAnchor.UpperLeft; text.raycastTarget = false;
        return text;
    }

    void Update() { Refresh(); }

    void LateUpdate()
    {
        // Start del HUD anterior configura sus anclajes; después se reserva una zona
        // superior que nunca invade el objetivo y los controles de abajo.
        if (anxietyLayoutBound) return;
        if (anxietyUI == null) anxietyUI = FindFirstObjectByType<AnxietyUI>();
        if (anxietyUI == null) return;
        PlaceAnxietyText(anxietyUI.textoPorcentaje, new Vector2(18, -18), new Vector2(300, 28), 20);
        PlaceAnxietyText(anxietyUI.textoEstadoMental, new Vector2(18, -72), new Vector2(400, 26), 16);
        PlaceAnxietyText(anxietyUI.textoFobias, new Vector2(18, -104), new Vector2(600, 58), 16);
        if (anxietyUI.barraAnsiedad != null)
        {
            RectTransform bar = anxietyUI.barraAnsiedad.GetComponent<RectTransform>();
            PlaceTopLeft(bar, new Vector2(18, -54), new Vector2(280, 12));
            anxietyUI.barraAnsiedad.interactable = false;
            foreach (Graphic graphic in bar.GetComponentsInChildren<Graphic>()) graphic.raycastTarget = false;
        }
        anxietyLayoutBound = true;
    }

    void PlaceAnxietyText(TMP_Text text, Vector2 position, Vector2 size, float fontSize)
    {
        if (text == null) return;
        PlaceTopLeft(text.rectTransform, position, size);
        text.fontSize = fontSize; text.enableAutoSizing = false;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.margin = Vector4.zero; text.raycastTarget = false;
    }

    void PlaceTopLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.SetParent(canvasObject.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.localScale = Vector3.one;
        rect.anchoredPosition = position; rect.sizeDelta = size;
    }

    private RectTransform cachedCanvasRect;
    private float lastStackWidth = -1f;
    private string lastCounterText, lastMissionText, lastStatusText, lastFeedbackText;

    void Refresh()
    {
        if (missions == null) missions = MissionManager.Instance;
        if (stack != null && canvasObject != null)
        {
            if (cachedCanvasRect == null) cachedCanvasRect = canvasObject.GetComponent<RectTransform>();
            float targetWidth = Mathf.Min(540f, Mathf.Max(200f, cachedCanvasRect.rect.width - 36f));
            if (Mathf.Abs(targetWidth - lastStackWidth) > 0.5f)
            {
                lastStackWidth = targetWidth;
                stack.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            }
        }

        string nextCounter = missions != null ? $"Paneles: {missions.collectedKeynotes} / {missions.totalKeynotes}" : "Paneles: 0 / 0";
        if (nextCounter != lastCounterText)
        {
            lastCounterText = nextCounter;
            counter.text = nextCounter;
        }

        bool showMission = missions != null && missions.isMissionUIActive;
        if (mission.gameObject.activeSelf != showMission) mission.gameObject.SetActive(showMission);
        if (showMission && lastMissionText != missions.currentMissionText)
        {
            lastMissionText = missions.currentMissionText;
            mission.text = missions.currentMissionText;
            mission.color = missions.currentMissionColor;
        }

        if (nightVisionOverlay != null)
        {
            bool nvOn = power != null && power.IsNightVisionActive;
            if (nvOn)
            {
                if (!nightVisionOverlay.gameObject.activeSelf) nightVisionOverlay.gameObject.SetActive(true);
                float alpha = 0.11f;
                if (power.NightVisionRemainingTime < 3f)
                    alpha *= 0.6f + 0.4f * Mathf.Sin(Time.time * 18f);
                nightVisionOverlay.color = new Color(0.16f, 0.95f, 0.42f, alpha);
            }
            else if (nightVisionOverlay.gameObject.activeSelf)
            {
                nightVisionOverlay.gameObject.SetActive(false);
            }
        }

        UpdateContextActionPrompt();

        bool empowered = power != null && power.IsEmpowered;
        string powerModeInfo = power != null ? $"[Poder: {power.currentPowerMode} ({power.CurrentDamage} Daño)]" : "";
        string nextStatus;
        Color nextStatusColor;
        if (missions != null && missions.canEscapeToStart && StartZoneEscapeTrigger.IsPlayerInside)
        {
            if (StartZoneEscapeTrigger.IsPlayerCalm)
            {
                float rem = Mathf.Max(0f, StartZoneEscapeTrigger.RequiredCalmSeconds - StartZoneEscapeTrigger.CalmTimer);
                nextStatus = $"ZONA SEGURA · ESCAPANDO EN {rem:0.0} s (Mantente tranquilo)";
                nextStatusColor = new Color(0.25f, 1f, 0.55f);
            }
            else
            {
                nextStatus = "ZONA SEGURA · Cálmate (< 25% ansiedad) 3 s para avanzar de nivel";
                nextStatusColor = new Color(1f, 0.82f, 0.3f);
            }
        }
        else if (GravityEventManager.Instance != null && GravityEventManager.Instance.IsWarningActive)
        {
            string tipo = GravityEventManager.GetEventTypeName(GravityEventManager.Instance.PendingEventType);
            nextStatus = $"¡{tipo} EN {GravityEventManager.Instance.WarningCountdown:0.0} s!";
            nextStatusColor = new Color(0.6f, 0.82f, 1f);
        }
        else if (GravityEventManager.Instance != null && GravityEventManager.Instance.QueuedMultipleRotations > 0)
        {
            nextStatus = $"GRAVEDAD MÚLTIPLE: {GravityEventManager.GetDisplayName(GravityEventManager.Instance.CurrentOrientation)} · Próx. en {Mathf.CeilToInt(GravityEventManager.Instance.NextMultipleRotationIn)} s ({GravityEventManager.Instance.QueuedMultipleRotations} rest.)";
            nextStatusColor = new Color(1f, 0.42f, 0.82f);
        }
        else if (GravityEventManager.Instance != null && GravityEventManager.Instance.IsTemporalActive)
        {
            nextStatus = $"GRAVEDAD TEMPORAL: {GravityEventManager.GetDisplayName(GravityEventManager.Instance.CurrentOrientation)} ({Mathf.CeilToInt(GravityEventManager.Instance.RemainingEventTime)} s)";
            nextStatusColor = new Color(0.75f, 0.58f, 1f);
        }
        else if (GravityEventManager.Instance != null && GravityEventManager.Instance.IsGravityAltered)
        {
            nextStatus = $"GRAVEDAD ABSOLUTA: {GravityEventManager.GetDisplayName(GravityEventManager.Instance.CurrentOrientation)} (PERMANENTE)";
            nextStatusColor = new Color(1f, 0.4f, 0.72f);
        }
        else if (HadaMadrina.IsPlayerInvulnerableToAnxiety)
        {
            nextStatus = $"BENDICIÓN DE HADAS ({HadaMadrina.PlayerNearbyFairyCount}): INVULNERABLE A LA ANSIEDAD";
            nextStatusColor = new Color(1f, 0.94f, 0.45f);
        }
        else if (power != null && power.IsMeditationProtected)
        {
            nextStatus = $"MEDITACIÓN ACTIVA: {Mathf.CeilToInt(power.MeditationRemainingTime)} s · Protección 95% ansiedad";
            nextStatusColor = new Color(0.25f, 0.9f, 1f);
        }
        else if (power != null && power.IsNightVisionActive)
        {
            nextStatus = $"VISIÓN NOCTURNA ACTIVA: {Mathf.CeilToInt(power.NightVisionRemainingTime)} s · Oscuridad revelada";
            nextStatusColor = new Color(0.55f, 1f, 0.72f);
        }
        else if (SimplePlayerController.Instance != null && SimplePlayerController.Instance.IsClimbing)
        {
            nextStatus = $"ESCALANDO PARED: {SimplePlayerController.Instance.ClimbTimeRemaining:0.0} s · (+Ansiedad)";
            nextStatusColor = new Color(1f, 0.78f, 0.25f);
        }
        else if (empowered)
        {
            nextStatus = $"PASTILLA ACTIVA: {Mathf.CeilToInt(power.RemainingTime)} s · Daño: {power.CurrentDamage} HP ({power.currentPowerMode})";
            nextStatusColor = power.CurrentModeColor;
        }
        else if (anxiety != null && anxiety.IsCritical)
        {
            nextStatus = $"ANSIEDAD CRÍTICA · Busca una pastilla {powerModeInfo}";
            nextStatusColor = new Color(1f, 0.4f, 0.4f);
        }
        else if (anxiety != null && anxiety.currentRoom != null && anxiety.currentRoom.archetype == RoomArchetype.SafeRoom)
        {
            nextStatus = $"ZONA SEGURA · Recuperando calma · {powerModeInfo}";
            nextStatusColor = new Color(0.35f, 0.95f, 0.78f);
        }
        else if (HadaMadrina.PlayerNearbyFairyCount > 0)
        {
            nextStatus = $"HADAS CERCANAS ({HadaMadrina.PlayerNearbyFairyCount}) · Recuperación +{HadaMadrina.PlayerRecoveryBonusPerSecond:0.0}/s";
            nextStatusColor = new Color(0.72f, 0.96f, 1f);
        }
        else
        {
            nextStatus = $"Explora con cuidado · {powerModeInfo}";
            nextStatusColor = Color.white;
        }
        if (nextStatus != lastStatusText)
        {
            lastStatusText = nextStatus;
            status.text = nextStatus;
            status.color = nextStatusColor;
        }

        string nextFeedback = "Entidades neutralizadas: " + (power != null ? power.DefeatedEntities : 0);
        if (power != null)
            nextFeedback += $"\nModo activo: {power.CurrentModeName} (Q o 1-3)";
        if (thrower != null && thrower.HasImpactComparison)
            nextFeedback += $"\nDiferencia del impacto previsto: {thrower.LastPredictionError:0.00} m";
        if (thrower != null && thrower.leadTargeting)
            nextFeedback += thrower.LeadSolutionValid ? "\nAnticipación: blanco en movimiento calculado" : "\nAnticipación activa · Apunta a una entidad";
        if (nextFeedback != lastFeedbackText)
        {
            lastFeedbackText = nextFeedback;
            feedback.text = nextFeedback;
        }
    }

    void UpdateContextActionPrompt()
    {
        if (actionPromptPanel == null || actionPromptText == null) return;
        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen || (anxiety != null && anxiety.isDead))
        {
            if (actionPromptPanel.activeSelf) actionPromptPanel.SetActive(false);
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
        {
            if (actionPromptPanel.activeSelf) actionPromptPanel.SetActive(false);
            return;
        }

        float maxRange = (power != null ? power.interactionDistance : 3f) + 0.8f;
        float camOffset = Vector3.Distance(cam.transform.position, transform.position);
        RaycastHit[] hits = Physics.SphereCastAll(cam.transform.position, 0.25f, cam.transform.forward, maxRange + camOffset, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        string promptMsg = null;
        Color promptColor = Color.white;

        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            float distToPlayer = Vector3.Distance(transform.position, col.transform.position);
            if (distToPlayer > maxRange + 0.6f) continue;

            GatitoTetrico cat = col.GetComponentInParent<GatitoTetrico>();
            if (cat != null)
            {
                if (cat.IsHostile)
                {
                    bool canHit = power != null && power.IsEmpowered;
                    promptMsg = canHit
                        ? "[E] Atacar Gatito Tétrico (Hostil por pastillas)"
                        : "¡Gatito Tétrico agresivo por las pastillas!";
                    promptColor = new Color(1f, 0.38f, 0.38f);
                }
                else
                {
                    string followTag = cat.IsFollowingPlayer ? " · Siguiéndote" : "";
                    promptMsg = $"[E] Acariciar Gatito Tétrico (PET) · Fav: {cat.playerFavoritism:0}%{followTag}";
                    promptColor = new Color(0.86f, 0.76f, 1f);
                }
                break;
            }

            Keynote pad = col.GetComponentInParent<Keynote>();
            if (pad != null)
            {
                promptMsg = "[E] Interactuar con Pad / Panel";
                promptColor = new Color(0.55f, 1f, 0.78f);
                break;
            }

            CalmingPill pill = col.GetComponentInParent<CalmingPill>();
            if (pill != null && !pill.IsConsumed)
            {
                promptMsg = $"[E] Consumir Pastilla de {pill.pillType}";
                promptColor = new Color(0.75f, 1f, 0.88f);
                break;
            }

            // Si un muro sólido bloquea la vista antes de llegar a un interactuable, detener búsqueda
            if (col.gameObject.layer == 6 && !col.isTrigger) break;
        }

        // Respaldo por proximidad inmediata para Pads/Paneles y Gatitos aunque no estén justo en el centro exacto
        if (promptMsg == null)
        {
            for (int i = 0; i < GatitoTetrico.ActiveGatitos.Count; i++)
            {
                GatitoTetrico cat = GatitoTetrico.ActiveGatitos[i];
                if (cat == null) continue;
                if ((cat.transform.position - transform.position).sqrMagnitude <= 7.5f)
                {
                    if (cat.IsHostile)
                    {
                        promptMsg = "¡Gatito Tétrico agresivo por las pastillas!";
                        promptColor = new Color(1f, 0.38f, 0.38f);
                    }
                    else
                    {
                        string followTag = cat.IsFollowingPlayer ? " · Siguiéndote" : "";
                        promptMsg = $"[E] Acariciar Gatito Tétrico (PET) · Fav: {cat.playerFavoritism:0}%{followTag}";
                        promptColor = new Color(0.86f, 0.76f, 1f);
                    }
                    break;
                }
            }
        }

        if (promptMsg == null)
        {
            Collider[] nearCols = Physics.OverlapSphere(transform.position, 2.8f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < nearCols.Length; i++)
            {
                Keynote pad = nearCols[i].GetComponentInParent<Keynote>();
                if (pad != null)
                {
                    promptMsg = "[E] Interactuar con Pad / Panel";
                    promptColor = new Color(0.55f, 1f, 0.78f);
                    break;
                }
            }
        }

        if (promptMsg != null)
        {
            if (!actionPromptPanel.activeSelf) actionPromptPanel.SetActive(true);
            actionPromptText.text = promptMsg;
            actionPromptText.color = promptColor;
        }
        else if (actionPromptPanel.activeSelf)
        {
            actionPromptPanel.SetActive(false);
        }
    }

    void OnDestroy() { if (canvasObject != null) Destroy(canvasObject); }
}
