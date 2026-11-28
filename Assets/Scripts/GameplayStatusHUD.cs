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
        controls.text = "E: interactuar / atacar | Q / 1-3: pastillas | F: linterna | M: mapa | Espacio en pared: escalar\n" +
            "Clic derecho: apuntar | Clic izquierdo / G: lanzar | K / Shift+K: gravedad (Temp/Abs)\n" +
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

    void OnDestroy() { if (canvasObject != null) Destroy(canvasObject); }
}
