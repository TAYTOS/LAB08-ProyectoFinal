using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>HUD compacto con objetivo, progreso de paneles y entidades neutralizadas.</summary>
public class GameplayStatusHUD : MonoBehaviour
{
    public RectTransform KeynoteCounterRect => counter != null ? counter.rectTransform : null;
    public RectTransform CounterRect => KeynoteCounterRect;
    public RectTransform MissionRect => mission != null ? mission.rectTransform : null;
    public RectTransform KillCounterRect => killCount != null && killCount.transform.parent is RectTransform rect ? rect : null;
    public RectTransform StatusRect => status != null ? status.rectTransform : null;
    public Text KeynoteCounterText => counter;
    public Text CounterText => counter;

    GameObject canvasObject;
    RectTransform stack;
    Text counter, mission, status, killCount;
    Image nightVisionOverlay;
    GameObject actionPromptPanel;
    Text actionPromptText;
    Image flashlightIcon;
    Sprite panelIconSprite, flashlightOnSprite, flashlightOffSprite;
    bool flashlightStateInitialized, previousFlashlightState;
    MissionManager missions;
    PlayerPowerState power;
    AnxietyManager anxiety;
    AnxietyUI anxietyUI;
    bool anxietyLayoutBound;

    void Awake()
    {
        power = GetComponent<PlayerPowerState>();
        anxiety = GetComponent<AnxietyManager>();
        BuildHud();
        Refresh();
    }

    void BuildHud()
    {
        canvasObject = new GameObject("Gameplay HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 25;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;

        GameObject overlayObject = new GameObject("NightVisionOverlay", typeof(RectTransform), typeof(Image));
        overlayObject.transform.SetParent(canvas.transform, false);
        RectTransform overlayRect = overlayObject.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;
        nightVisionOverlay = overlayObject.GetComponent<Image>();
        nightVisionOverlay.color = new Color(0.16f, 0.95f, 0.42f, 0f);
        nightVisionOverlay.raycastTarget = false;
        overlayObject.SetActive(false);

        actionPromptPanel = new GameObject("ActionPromptPanel", typeof(RectTransform), typeof(Image));
        actionPromptPanel.transform.SetParent(canvas.transform, false);
        RectTransform promptRect = actionPromptPanel.GetComponent<RectTransform>();
        promptRect.anchorMin = promptRect.anchorMax = new Vector2(0.5f, 0.34f);
        promptRect.pivot = new Vector2(0.5f, 0.5f);
        promptRect.sizeDelta = new Vector2(460f, 38f);
        Image promptBackground = actionPromptPanel.GetComponent<Image>();
        promptBackground.color = new Color(0.03f, 0.05f, 0.06f, 0.86f);
        promptBackground.raycastTarget = false;
        actionPromptText = AddText("ActionPromptText", actionPromptPanel.transform, 16, FontStyle.Bold);
        actionPromptText.alignment = TextAnchor.MiddleCenter;
        actionPromptText.rectTransform.anchorMin = Vector2.zero;
        actionPromptText.rectTransform.anchorMax = Vector2.one;
        actionPromptText.rectTransform.offsetMin = new Vector2(10f, 4f);
        actionPromptText.rectTransform.offsetMax = new Vector2(-10f, -4f);
        actionPromptPanel.SetActive(false);

        stack = new GameObject("Objetivo y paneles", typeof(RectTransform)).GetComponent<RectTransform>();
        stack.SetParent(canvas.transform, false);
        stack.anchorMin = stack.anchorMax = stack.pivot = Vector2.zero;
        stack.anchoredPosition = new Vector2(20f, 20f);
        stack.sizeDelta = new Vector2(520f, 0f);
        AddLayout(stack.gameObject, 0, 5f);

        RectTransform counterRow = new GameObject("Progreso de paneles", typeof(RectTransform)).GetComponent<RectTransform>();
        counterRow.SetParent(stack, false);
        var counterLayout = counterRow.gameObject.AddComponent<HorizontalLayoutGroup>();
        counterLayout.spacing = 10f;
        counterLayout.childAlignment = TextAnchor.MiddleLeft;
        counterLayout.childControlWidth = counterLayout.childControlHeight = true;
        counterLayout.childForceExpandWidth = counterLayout.childForceExpandHeight = false;
        counterRow.gameObject.AddComponent<LayoutElement>().minHeight = 36f;
        BuildPanelIcon(counterRow);

        counter = AddText("Conteo de paneles", counterRow, 21, FontStyle.Bold);
        counter.color = new Color(0.72f, 1f, 0.83f);
        var counterElement = counter.gameObject.AddComponent<LayoutElement>();
        counterElement.flexibleWidth = 1f;
        counterElement.minHeight = 32f;

        mission = AddText("Misión del nivel", stack, 17, FontStyle.Bold);
        mission.color = Color.white;
        mission.gameObject.AddComponent<LayoutElement>().minHeight = 32f;

        BuildKillCounter(canvas.transform);
        BuildFlashlightIndicator(canvas.transform);

        status = AddText("Estado dinámico", canvas.transform, 16, FontStyle.Bold);
        status.alignment = TextAnchor.MiddleCenter;
        status.rectTransform.anchorMin = status.rectTransform.anchorMax = new Vector2(0.72f, 0f);
        status.rectTransform.pivot = new Vector2(0.5f, 0f);
        status.rectTransform.anchoredPosition = new Vector2(0f, 118f);
        status.rectTransform.sizeDelta = new Vector2(400f, 32f);
        status.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        status.gameObject.SetActive(false);
    }

    void BuildPanelIcon(Transform parent)
    {
        RectTransform icon = new GameObject("Icono de panel", typeof(RectTransform), typeof(Image), typeof(Outline)).GetComponent<RectTransform>();
        icon.SetParent(parent, false);
        icon.sizeDelta = new Vector2(34f, 30f);
        Image background = icon.GetComponent<Image>();
        background.color = new Color(0.035f, 0.11f, 0.14f, 0.92f);
        background.raycastTarget = false;
        LayoutElement iconElement = icon.gameObject.AddComponent<LayoutElement>();
        iconElement.minWidth = iconElement.preferredWidth = 34f;
        iconElement.minHeight = iconElement.preferredHeight = 30f;
        Outline outline = icon.GetComponent<Outline>();
        outline.effectColor = new Color(0.24f, 0.85f, 0.77f, 0.95f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);

        Texture2D panelTexture = Resources.Load<Texture2D>("Tutorial/PanelCloseup");
        if (panelTexture != null)
        {
            panelIconSprite = Sprite.Create(panelTexture, new Rect(0f, 0f, panelTexture.width, panelTexture.height),
                new Vector2(0.5f, 0.5f));
            GameObject imageObject = new GameObject("Imagen del panel", typeof(RectTransform), typeof(Image));
            imageObject.transform.SetParent(icon, false);
            RectTransform imageRect = imageObject.GetComponent<RectTransform>();
            imageRect.anchorMin = Vector2.zero;
            imageRect.anchorMax = Vector2.one;
            imageRect.offsetMin = new Vector2(3f, 2f);
            imageRect.offsetMax = new Vector2(-3f, -2f);
            Image image = imageObject.GetComponent<Image>();
            image.sprite = panelIconSprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
        }
        else
        {
            AddIconBar(icon, new Vector2(0f, 8f), new Vector2(20f, 2f), new Color(0.5f, 0.95f, 0.87f));
            AddIconBar(icon, new Vector2(-6f, 0f), new Vector2(2f, 10f), new Color(0.22f, 0.67f, 0.67f));
            AddIconBar(icon, new Vector2(0f, 0f), new Vector2(2f, 10f), new Color(0.22f, 0.67f, 0.67f));
            AddIconBar(icon, new Vector2(6f, 0f), new Vector2(2f, 10f), new Color(0.22f, 0.67f, 0.67f));
            AddIconBar(icon, new Vector2(0f, -9f), new Vector2(20f, 2f), new Color(0.5f, 0.95f, 0.87f));
        }
    }

    void BuildFlashlightIndicator(Transform parent)
    {
        flashlightOnSprite = CreateResourceSprite("Tutorial/FlashlightOn");
        flashlightOffSprite = CreateResourceSprite("Tutorial/FlashlightOff");
        RectTransform iconRect = new GameObject("Indicador de linterna", typeof(RectTransform), typeof(Image))
            .GetComponent<RectTransform>();
        iconRect.SetParent(parent, false);
        iconRect.anchorMin = iconRect.anchorMax = new Vector2(1f, 0f);
        iconRect.pivot = new Vector2(1f, 0f);
        iconRect.anchoredPosition = new Vector2(-150f, 16f);
        iconRect.sizeDelta = new Vector2(48f, 52f);
        flashlightIcon = iconRect.GetComponent<Image>();
        flashlightIcon.preserveAspect = true;
        flashlightIcon.raycastTarget = false;
        flashlightIcon.sprite = flashlightOffSprite;
    }

    static Sprite CreateResourceSprite(string resourcePath)
    {
        Texture2D texture = Resources.Load<Texture2D>(resourcePath);
        if (texture == null) return null;
        return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
    }

    void BuildKillCounter(Transform parent)
    {
        RectTransform badge = new GameObject("Entidades neutralizadas", typeof(RectTransform), typeof(Image), typeof(Outline)).GetComponent<RectTransform>();
        badge.SetParent(parent, false);
        badge.anchorMin = badge.anchorMax = new Vector2(1f, 0f);
        badge.pivot = new Vector2(1f, 0f);
        badge.anchoredPosition = new Vector2(-22f, 20f);
        badge.sizeDelta = new Vector2(118f, 50f);
        badge.GetComponent<Image>().color = new Color(0.08f, 0.025f, 0.035f, 0.78f);
        badge.GetComponent<Image>().raycastTarget = false;
        Outline outline = badge.GetComponent<Outline>();
        outline.effectColor = new Color(0.9f, 0.22f, 0.32f, 0.75f);
        outline.effectDistance = new Vector2(1f, -1f);

        Text skull = AddText("Calavera", badge, 36, FontStyle.Bold);
        skull.text = "☠";
        skull.color = new Color(1f, 0.36f, 0.43f);
        skull.alignment = TextAnchor.MiddleCenter;
        skull.rectTransform.anchorMin = skull.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        skull.rectTransform.pivot = new Vector2(0f, 0.5f);
        skull.rectTransform.anchoredPosition = new Vector2(8f, 0f);
        skull.rectTransform.sizeDelta = new Vector2(42f, 44f);

        killCount = AddText("Conteo de entidades", badge, 25, FontStyle.Bold);
        killCount.color = Color.white;
        killCount.alignment = TextAnchor.MiddleCenter;
        killCount.rectTransform.anchorMin = killCount.rectTransform.anchorMax = new Vector2(1f, 0.5f);
        killCount.rectTransform.pivot = new Vector2(1f, 0.5f);
        killCount.rectTransform.anchoredPosition = new Vector2(-9f, 0f);
        killCount.rectTransform.sizeDelta = new Vector2(55f, 40f);
    }

    static void AddIconBar(Transform parent, Vector2 position, Vector2 size, Color color)
    {
        RectTransform bar = OptionsMenuUI.CreateRect("Detalle de panel", parent, position, size);
        Image image = bar.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
    }

    static void AddLayout(GameObject target, int padding, float spacing)
    {
        var group = target.AddComponent<VerticalLayoutGroup>();
        group.padding = new RectOffset(padding, padding, padding, padding);
        group.spacing = spacing;
        group.childAlignment = TextAnchor.LowerLeft;
        group.childControlWidth = group.childControlHeight = true;
        group.childForceExpandWidth = true;
        group.childForceExpandHeight = false;
        target.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
    }

    static Text AddText(string name, Transform parent, int size, FontStyle style)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        Text text = go.GetComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = size;
        text.fontStyle = style;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.alignment = TextAnchor.UpperLeft;
        text.raycastTarget = false;
        return text;
    }

    void LateUpdate()
    {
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
        text.fontSize = fontSize;
        text.enableAutoSizing = false;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.margin = Vector4.zero;
        text.raycastTarget = false;
    }

    void PlaceTopLeft(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.SetParent(canvasObject.transform, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.localScale = Vector3.one;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    void Update() { Refresh(); }

    private RectTransform cachedCanvasRect;
    private float lastStackWidth = -1f;
    private string lastCounterText, lastMissionText, lastStatusText, lastKillText;

    void Refresh()
    {
        bool flashlightOn = SimplePlayerController.Instance != null && SimplePlayerController.Instance.IsFlashlightOn;
        if (flashlightIcon != null && (!flashlightStateInitialized || previousFlashlightState != flashlightOn))
        {
            flashlightStateInitialized = true;
            previousFlashlightState = flashlightOn;
            flashlightIcon.sprite = flashlightOn ? flashlightOnSprite : flashlightOffSprite;
        }

        if (missions == null) missions = MissionManager.Instance;

        if (nightVisionOverlay != null)
        {
            bool nightVisionOn = power != null && power.IsNightVisionActive;
            if (nightVisionOn)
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

        if (stack != null && canvasObject != null)
        {
            if (cachedCanvasRect == null) cachedCanvasRect = canvasObject.GetComponent<RectTransform>();
            float targetWidth = Mathf.Min(520f, Mathf.Max(200f, cachedCanvasRect.rect.width - 40f));
            if (Mathf.Abs(targetWidth - lastStackWidth) > 0.5f)
            {
                lastStackWidth = targetWidth;
                stack.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, targetWidth);
            }
        }

        string nextCounter = missions != null
            ? $"{missions.collectedKeynotes} / {missions.totalKeynotes}"
            : "0 / 0";
        if (nextCounter != lastCounterText)
        {
            lastCounterText = nextCounter;
            counter.text = nextCounter;
        }

        string nextMission = missions != null && !string.IsNullOrWhiteSpace(missions.currentMissionText)
            ? missions.currentMissionText
            : "MISIÓN: Busca y reúne los paneles.";
        if (nextMission != lastMissionText)
        {
            lastMissionText = nextMission;
            mission.text = nextMission;
            mission.color = missions != null ? missions.currentMissionColor : Color.white;
        }

        string nextKillText = power != null ? power.DefeatedEntities.ToString() : "0";
        if (nextKillText != lastKillText)
        {
            lastKillText = nextKillText;
            killCount.text = nextKillText;
        }

        string nextStatus = BuildStatus(out Color statusColor);
        bool showStatus = !string.IsNullOrEmpty(nextStatus);
        if (status.gameObject.activeSelf != showStatus) status.gameObject.SetActive(showStatus);
        if (nextStatus != lastStatusText)
        {
            lastStatusText = nextStatus;
            status.text = nextStatus;
            status.color = statusColor;
        }
    }

    string BuildStatus(out Color color)
    {
        color = Color.white;
        if (missions != null && missions.canEscapeToStart && StartZoneEscapeTrigger.IsPlayerInside)
        {
            if (StartZoneEscapeTrigger.IsPlayerCalm)
            {
                float remaining = Mathf.Max(0f, StartZoneEscapeTrigger.RequiredCalmSeconds - StartZoneEscapeTrigger.CalmTimer);
                color = new Color(0.25f, 1f, 0.55f);
                return $"ZONA SEGURA  ·  ESCAPANDO EN {remaining:0.0} s";
            }
            color = new Color(1f, 0.82f, 0.3f);
            return "ZONA SEGURA  ·  Mantén la ansiedad bajo 25% durante 3 s";
        }
        if (ProceduralLevelGenerator.IsGravityChangeEnabled && GravityEventManager.Instance != null && GravityEventManager.Instance.IsWarningActive)
        {
            color = new Color(0.6f, 0.82f, 1f);
            string type = GravityEventManager.GetEventTypeName(GravityEventManager.Instance.PendingEventType);
            return $"¡{type} EN {GravityEventManager.Instance.WarningCountdown:0.0} s!";
        }
        if (ProceduralLevelGenerator.IsGravityChangeEnabled && GravityEventManager.Instance != null && GravityEventManager.Instance.QueuedMultipleRotations > 0)
        {
            color = new Color(1f, 0.42f, 0.82f);
            return $"GRAVEDAD MÚLTIPLE  ·  Próximo cambio en {Mathf.CeilToInt(GravityEventManager.Instance.NextMultipleRotationIn)} s";
        }
        if (ProceduralLevelGenerator.IsGravityChangeEnabled && GravityEventManager.Instance != null && GravityEventManager.Instance.IsTemporalActive)
        {
            color = new Color(0.75f, 0.58f, 1f);
            return $"GRAVEDAD TEMPORAL  ·  {Mathf.CeilToInt(GravityEventManager.Instance.RemainingEventTime)} s";
        }
        if (ProceduralLevelGenerator.IsGravityChangeEnabled && GravityEventManager.Instance != null && GravityEventManager.Instance.IsGravityAltered)
        {
            color = new Color(1f, 0.4f, 0.72f);
            return $"GRAVEDAD ABSOLUTA  ·  {GravityEventManager.GetDisplayName(GravityEventManager.Instance.CurrentOrientation)}";
        }
        if (SafeRoomProtection.ProtectsPlayer)
        {
            color = new Color(0.35f, 0.95f, 0.78f);
            return power != null && power.IsEmpowered
                ? $"ZONA SEGURA  ·  Recuperando calma  ·  PODER {Mathf.CeilToInt(power.RemainingTime)} s"
                : "ZONA SEGURA  ·  Recuperando calma";
        }
        if (power != null && power.IsEmpowered)
        {
            color = power.CurrentModeColor;
            return $"PASTILLA DE PODER  ·  {Mathf.CeilToInt(power.RemainingTime)} s";
        }
        if (SimplePlayerController.Instance != null && SimplePlayerController.Instance.IsClimbing)
        {
            color = new Color(1f, 0.78f, 0.25f);
            return $"ESCALANDO  ·  {SimplePlayerController.Instance.ClimbTimeRemaining:0.0} s";
        }
        if (HadaMadrina.IsPlayerInvulnerableToAnxiety)
        {
            color = new Color(1f, 0.94f, 0.45f);
            return "BENDICIÓN DE HADAS  ·  INVULNERABLE A LA ANSIEDAD";
        }
        if (power != null && power.IsMeditationProtected)
        {
            color = new Color(0.25f, 0.9f, 1f);
            return $"MEDITACIÓN ACTIVA  ·  {Mathf.CeilToInt(power.MeditationRemainingTime)} s";
        }
        if (anxiety != null && anxiety.IsCritical)
        {
            color = new Color(1f, 0.4f, 0.4f);
            return "ANSIEDAD CRÍTICA  ·  Busca una pastilla o una zona segura";
        }
        return "";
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
        float cameraOffset = Vector3.Distance(cam.transform.position, transform.position);
        RaycastHit[] hits = Physics.SphereCastAll(cam.transform.position, 0.25f, cam.transform.forward,
            maxRange + cameraOffset, ~0, QueryTriggerInteraction.Collide);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        string message = null;
        Color promptColor = Color.white;
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (Vector3.Distance(transform.position, col.transform.position) > maxRange + 0.6f) continue;

            GatitoTetrico cat = col.GetComponentInParent<GatitoTetrico>();
            if (cat != null)
            {
                if (cat.IsHostile)
                {
                    message = power != null && power.IsEmpowered
                        ? "[E] Atacar Gatito Tétrico"
                        : "Gatito Tétrico agresivo por las pastillas";
                    promptColor = new Color(1f, 0.38f, 0.38f);
                }
                else
                {
                    string followTag = cat.IsFollowingPlayer ? " · Siguiéndote" : "";
                    message = $"[E] Acariciar Gatito Tétrico · Fav: {cat.playerFavoritism:0}%{followTag}";
                    promptColor = new Color(0.86f, 0.76f, 1f);
                }
                break;
            }

            Keynote panel = col.GetComponentInParent<Keynote>();
            if (panel != null)
            {
                message = "[E] Interactuar con el panel";
                promptColor = new Color(0.55f, 1f, 0.78f);
                break;
            }

            CalmingPill pill = col.GetComponentInParent<CalmingPill>();
            if (pill != null && !pill.IsConsumed)
            {
                message = $"[E] Consumir pastilla de {pill.pillType}";
                promptColor = new Color(0.75f, 1f, 0.88f);
                break;
            }

            if (col.gameObject.layer == 6 && !col.isTrigger) break;
        }

        if (message == null)
        {
            for (int i = 0; i < GatitoTetrico.ActiveGatitos.Count; i++)
            {
                GatitoTetrico cat = GatitoTetrico.ActiveGatitos[i];
                if (cat == null || (cat.transform.position - transform.position).sqrMagnitude > 7.5f) continue;
                if (cat.IsHostile)
                {
                    message = "Gatito Tétrico agresivo por las pastillas";
                    promptColor = new Color(1f, 0.38f, 0.38f);
                }
                else
                {
                    string followTag = cat.IsFollowingPlayer ? " · Siguiéndote" : "";
                    message = $"[E] Acariciar Gatito Tétrico · Fav: {cat.playerFavoritism:0}%{followTag}";
                    promptColor = new Color(0.86f, 0.76f, 1f);
                }
                break;
            }
        }

        if (message == null)
        {
            Collider[] nearby = Physics.OverlapSphere(transform.position, 2.8f, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < nearby.Length; i++)
            {
                if (nearby[i].GetComponentInParent<Keynote>() == null) continue;
                message = "[E] Interactuar con el panel";
                promptColor = new Color(0.55f, 1f, 0.78f);
                break;
            }
        }

        if (message == null)
        {
            if (actionPromptPanel.activeSelf) actionPromptPanel.SetActive(false);
            return;
        }

        if (!actionPromptPanel.activeSelf) actionPromptPanel.SetActive(true);
        actionPromptText.text = message;
        actionPromptText.color = promptColor;
    }

    void OnDestroy()
    {
        if (panelIconSprite != null) Destroy(panelIconSprite);
        if (flashlightOnSprite != null) Destroy(flashlightOnSprite);
        if (flashlightOffSprite != null) Destroy(flashlightOffSprite);
        if (canvasObject != null) Destroy(canvasObject);
    }
}
