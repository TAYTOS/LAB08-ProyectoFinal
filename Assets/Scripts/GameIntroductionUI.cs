using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Guía visual por pasos y ayuda consultable desde pausa.</summary>
public class GameIntroductionUI : MonoBehaviour
{
    // Compatibilidad con herramientas del Editor; el tutorial ya no usa esta clave para ocultarse.
    public const string SeenKey = "Lab6.IntroductionSeen.v2";
    const string TutorialMusicResource = "Audio/TangledGame";
    static GameIntroductionUI instance;
    public static bool IsOpen => instance != null && instance.open;

    enum TutorialVisual { Keys, Panel, Map, Entity, Notices, Pills, Combat, Flashlight, Escape }

    sealed class TutorialStep
    {
        public string title, body, cue, icon, caption;
        public Color accent;
        public TutorialVisual visual;

        public TutorialStep(string title, string body, string cue, string icon, string caption, Color accent, TutorialVisual visual)
        {
            this.title = title; this.body = body; this.cue = cue;
            this.icon = icon; this.caption = caption; this.accent = accent;
            this.visual = visual;
        }
    }

    static readonly TutorialStep[] steps =
    {
        new TutorialStep("Muévete con WASD",
            "W avanza · S retrocede · A izquierda · D derecha. Mueve el mouse para mirar arriba y abajo.",
            "W ↑   ·   A ←   ·   S ↓   ·   D →",
            "", "", new Color(0.30f, 0.90f, 0.76f), TutorialVisual.Keys),
        new TutorialStep("Reconoce los paneles",
            "Busca este objeto. Acércate, míralo y pulsa E para recogerlo.",
            "E · EL ICONO INFERIOR CUENTA LOS PANELES",
            "", "BUSCA ESTE OBJETO EN EL NIVEL", new Color(0.26f, 0.85f, 0.76f), TutorialVisual.Panel),
        new TutorialStep("Consulta el mapa",
            "Pulsa M para ver el nivel. Tú eres el triángulo rojo; los paneles, fucsia; el inicio, cian.",
            "VERDE: PUERTAS   ·   ÁMBAR: CONEXIONES VERTICALES",
            "", "TU POSICIÓN Y LOS PANELES PENDIENTES", new Color(0.40f, 0.72f, 1f), TutorialVisual.Map),
        new TutorialStep("Cuidado con las entidades",
            "Si una entidad te alcanza, aumenta tu ansiedad y puede causar un trauma. Aléjate.",
            "ALÉJATE DE LAS ENTIDADES",
            "", "UNA ENTIDAD PUEDE ACTIVAR UN TRAUMA", new Color(1f, 0.38f, 0.42f), TutorialVisual.Entity),
        new TutorialStep("Lee los avisos",
            "El aviso explica qué evento empezó. “3 sacudidas” significa tres temblores.",
            "MIRA EL AVISO EN LA PARTE SUPERIOR",
            "3×", "TRES SACUDIDAS", new Color(1f, 0.66f, 0.28f), TutorialVisual.Notices),
        new TutorialStep("Toma una dosis",
            "Pulsa E junto a una pastilla. Poder reduce ansiedad y permite atacar; Q cambia su fuerza.",
            "1 LIGERA · 2 ESTÁNDAR · 3 SOBRECARGA",
            "", "Q CAMBIA LA FUERZA DEL ATAQUE", new Color(0.36f, 0.92f, 0.56f), TutorialVisual.Pills),
        new TutorialStep("Apunta y neutraliza",
            "Activa Poder. Mantén clic derecho y pulsa clic izquierdo para lanzar. G lanza rápido; E golpea cerca.",
            "PODER ACTIVO · RMB + LMB · G · E",
            "RMB", "APUNTA A UNA ENTIDAD", new Color(1f, 0.40f, 0.50f), TutorialVisual.Combat),
        new TutorialStep("Enciende la linterna",
            "Pulsa F para encenderla o apagarla. El icono inferior cambia de gris a amarillo.",
            "F · LINTERNA",
            "", "F · GRIS: APAGADA · AMARILLO: ENCENDIDA", new Color(1f, 0.78f, 0.30f), TutorialVisual.Flashlight),
        new TutorialStep("Regresa para escapar",
            "Reúne los paneles y vuelve a INICIO con M. Mantén la ansiedad bajo 25% durante 3 s. " + CampaignProgress.ProceduralTip,
            "M · INICIO CIAN · ANSIEDAD < 25%",
            "25%", "VUELVE A LA SALA DE INICIO", new Color(1f, 0.82f, 0.35f), TutorialVisual.Escape)
    };

    bool open, pausesGameplay, firstGame;
    float previousTimeScale;
    CursorLockMode previousCursorLock;
    bool previousCursorVisible;
    GameObject previousSelection;
    int pageIndex;
    Text pageTitle, pageBody, pageCue, iconMark, iconCaption, pageLabel, nextLabel, skipLabel;
    Text mapReturnTag;
    Image iconStripe;
    Image tutorialImage, panelCloseupImage;
    GameObject movementDiagram, lightMapDiagram, combatReticle;
    AudioSource tutorialMusicSource;
    Sprite panelWorldSprite, panelCloseupSprite, mapCubeSprite, entityTraumaSprite, pillSprite;
    Sprite flashlightOnSprite, flashlightOffSprite;
    Button previousButton;
    readonly List<Image> pageDots = new List<Image>();

    public static void Show(bool pauseGameplay)
    {
        if (IsOpen || OptionsMenuUI.IsOpen) return;
        if (instance == null)
        {
            Canvas canvas = OptionsMenuUI.CreateCanvas("Cómo jugar", 2900);
            instance = canvas.gameObject.AddComponent<GameIntroductionUI>();
            instance.Build();
        }

        instance.previousTimeScale = Time.timeScale;
        instance.previousCursorLock = Cursor.lockState;
        instance.previousCursorVisible = Cursor.visible;
        instance.previousSelection = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        instance.pausesGameplay = pauseGameplay;
        instance.firstGame = false;
        instance.pageIndex = 0;
        instance.open = true;
        instance.RefreshPage();
        OptionsMenuUI.ConsumeEscapeForCurrentFrame();
        instance.gameObject.SetActive(true);
        instance.StartTutorialMusic();
        if (pauseGameplay) Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
    }

    public static void ShowForFirstGame()
    {
        Show(true);
        if (IsOpen)
        {
            instance.firstGame = true;
            instance.skipLabel.text = "Omitir tutorial";
            instance.RefreshPage();
        }
    }

    public static void Close()
    {
        if (!IsOpen) return;
        instance.StopTutorialMusic();
        OptionsMenuUI.ConsumeEscapeForCurrentFrame();
        instance.Restore();
        instance.open = false;
        instance.gameObject.SetActive(false);
    }

    void Restore()
    {
        if (pausesGameplay) Time.timeScale = previousTimeScale;
        Cursor.lockState = previousCursorLock;
        Cursor.visible = previousCursorVisible;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(previousSelection);
    }

    void Update()
    {
        if (!open || Keyboard.current == null || OptionsMenuUI.EscapeConsumedThisFrame) return;
        if (Keyboard.current.escapeKey.wasPressedThisFrame) Close();
        else if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.rightArrowKey.wasPressedThisFrame)
            NextPage();
        else if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
            PreviousPage();
    }

    void OnDestroy()
    {
        if (instance != this) return;
        if (open) Restore();
        instance = null;
    }

    void Build()
    {
        AudioClip lobbyMusic = Resources.Load<AudioClip>(TutorialMusicResource);
        if (lobbyMusic != null)
        {
            tutorialMusicSource = gameObject.AddComponent<AudioSource>();
            tutorialMusicSource.clip = lobbyMusic;
            tutorialMusicSource.loop = true;
            tutorialMusicSource.playOnAwake = false;
            tutorialMusicSource.spatialBlend = 0f;
            tutorialMusicSource.volume = 0.7f;
            tutorialMusicSource.ignoreListenerPause = true;
        }

        RectTransform backdrop = OptionsMenuUI.CreateRect("Fondo", transform, Vector2.zero, Vector2.zero);
        OptionsMenuUI.Stretch(backdrop);
        backdrop.gameObject.AddComponent<Image>().color = new Color(0.008f, 0.018f, 0.027f, 0.94f);

        RectTransform card = OptionsMenuUI.CreateRect("Guía de juego", backdrop, Vector2.zero, new Vector2(900f, 510f));
        card.gameObject.AddComponent<Image>().color = new Color(0.045f, 0.075f, 0.095f, 1f);
        var cardOutline = card.gameObject.AddComponent<Outline>();
        cardOutline.effectColor = new Color(0.22f, 0.65f, 0.61f, 0.62f);
        cardOutline.effectDistance = new Vector2(2f, -2f);

        Text eyebrow = OptionsMenuUI.CreateText(card, "Etiqueta", "PROTOCOLO DE SUPERVIVENCIA",
            new Vector2(0f, 218f), new Vector2(780f, 24f), 14, TextAnchor.MiddleCenter);
        eyebrow.color = new Color(0.48f, 0.84f, 0.78f);
        eyebrow.fontStyle = FontStyle.Bold;
        pageTitle = OptionsMenuUI.CreateText(card, "Título del paso", "", new Vector2(0f, 179f), new Vector2(800f, 42f), 26, TextAnchor.MiddleCenter);
        pageTitle.fontStyle = FontStyle.Bold;

        RectTransform bodyPanel = OptionsMenuUI.CreateRect("Panel de contenido", card, new Vector2(0f, -3f), new Vector2(844f, 276f));
        bodyPanel.gameObject.AddComponent<Image>().color = new Color(0.025f, 0.045f, 0.06f, 1f);
        RectTransform iconPanel = OptionsMenuUI.CreateRect("Ilustración", bodyPanel, new Vector2(-230f, 0f), new Vector2(360f, 230f));
        iconPanel.gameObject.AddComponent<Image>().color = new Color(0.055f, 0.105f, 0.12f, 1f);
        iconStripe = OptionsMenuUI.CreateRect("Acento", iconPanel, new Vector2(-175f, 0f), new Vector2(5f, 230f)).gameObject.AddComponent<Image>();
        iconMark = OptionsMenuUI.CreateText(iconPanel, "Símbolo", "", new Vector2(0f, 35f), new Vector2(320f, 82f), 42, TextAnchor.MiddleCenter);
        iconMark.fontStyle = FontStyle.Bold;
        iconCaption = OptionsMenuUI.CreateText(iconPanel, "Leyenda", "", new Vector2(0f, -96f), new Vector2(328f, 30f), 13, TextAnchor.MiddleCenter);
        iconCaption.fontStyle = FontStyle.Bold;

        movementDiagram = OptionsMenuUI.CreateRect("Diagrama de movimiento", iconPanel, new Vector2(0f, 8f), new Vector2(310f, 196f)).gameObject;
        movementDiagram.SetActive(false);
        AddDirectionKey(movementDiagram.transform, "W", "↑", new Vector2(0f, 56f));
        AddDirectionKey(movementDiagram.transform, "A", "←", new Vector2(-66f, 0f));
        AddDirectionKey(movementDiagram.transform, "D", "→", new Vector2(66f, 0f));
        AddDirectionKey(movementDiagram.transform, "S", "↓", new Vector2(0f, -56f));
        Text playerDot = OptionsMenuUI.CreateText(movementDiagram.transform, "Jugador", "●", Vector2.zero,
            new Vector2(46f, 46f), 30, TextAnchor.MiddleCenter);
        playerDot.color = new Color(0.42f, 1f, 0.83f);

        tutorialImage = CreateIllustrationImage(iconPanel, "Captura del tutorial", new Vector2(0f, 16f), new Vector2(328f, 178f));
        panelCloseupImage = CreateIllustrationImage(iconPanel, "Detalle del panel", new Vector2(118f, -36f), new Vector2(76f, 104f));
        combatReticle = OptionsMenuUI.CreateRect("Mira sobre entidad", iconPanel, new Vector2(0f, 16f), new Vector2(34f, 34f)).gameObject;
        AddReticleBar(combatReticle.transform, new Vector2(-9f, 0f), new Vector2(9f, 2f));
        AddReticleBar(combatReticle.transform, new Vector2(9f, 0f), new Vector2(9f, 2f));
        AddReticleBar(combatReticle.transform, new Vector2(0f, -9f), new Vector2(2f, 9f));
        AddReticleBar(combatReticle.transform, new Vector2(0f, 9f), new Vector2(2f, 9f));
        combatReticle.SetActive(false);
        mapReturnTag = OptionsMenuUI.CreateText(iconPanel, "Flecha al inicio", "↗ INICIO",
            new Vector2(84f, -45f), new Vector2(136f, 28f), 14, TextAnchor.MiddleCenter);
        mapReturnTag.fontStyle = FontStyle.Bold;
        mapReturnTag.color = new Color(0.45f, 1f, 0.72f);
        mapReturnTag.gameObject.AddComponent<Outline>().effectDistance = new Vector2(1f, -1f);
        mapReturnTag.gameObject.SetActive(false);
        tutorialImage.gameObject.SetActive(false);
        panelCloseupImage.gameObject.SetActive(false);
        panelWorldSprite = CreateResourceSprite("Tutorial/PanelInWorld");
        panelCloseupSprite = CreateResourceSprite("Tutorial/PanelCloseup");
        entityTraumaSprite = CreateResourceSprite("Tutorial/EntityTrauma");
        mapCubeSprite = CreateResourceSprite("Tutorial/MapCube");
        pillSprite = CreateResourceSprite("Tutorial/PillInWorld");
        flashlightOnSprite = CreateResourceSprite("Tutorial/FlashlightOn");
        flashlightOffSprite = CreateResourceSprite("Tutorial/FlashlightOff");
        tutorialImage.sprite = panelWorldSprite;
        panelCloseupImage.sprite = panelCloseupSprite;

        lightMapDiagram = OptionsMenuUI.CreateRect("Linterna y mapa", iconPanel, new Vector2(0f, 8f), new Vector2(310f, 196f)).gameObject;
        lightMapDiagram.SetActive(false);
        Image flashlightOffImage = CreateIllustrationImage(lightMapDiagram.transform, "Linterna apagada",
            new Vector2(-70f, 32f), new Vector2(72f, 78f));
        flashlightOffImage.sprite = flashlightOffSprite;
        Image flashlightOnImage = CreateIllustrationImage(lightMapDiagram.transform, "Linterna encendida",
            new Vector2(70f, 32f), new Vector2(72f, 78f));
        flashlightOnImage.sprite = flashlightOnSprite;
        OptionsMenuUI.CreateText(lightMapDiagram.transform, "Estado apagado", "APAGADA · GRIS",
            new Vector2(-70f, -40f), new Vector2(126f, 28f), 11, TextAnchor.MiddleCenter).fontStyle = FontStyle.Bold;
        OptionsMenuUI.CreateText(lightMapDiagram.transform, "Estado encendido", "ENCENDIDA · AMARILLA",
            new Vector2(70f, -40f), new Vector2(140f, 28f), 10, TextAnchor.MiddleCenter).fontStyle = FontStyle.Bold;

        pageBody = OptionsMenuUI.CreateText(bodyPanel, "Explicación", "", new Vector2(198f, -2f), new Vector2(342f, 178f), 17, TextAnchor.UpperLeft);
        pageBody.color = new Color(0.89f, 0.93f, 0.94f);
        pageCue = OptionsMenuUI.CreateText(bodyPanel, "Controles clave", "", new Vector2(198f, -106f), new Vector2(342f, 38f), 14, TextAnchor.MiddleLeft);
        pageCue.fontStyle = FontStyle.Bold;

        pageLabel = OptionsMenuUI.CreateText(card, "Progreso", "", new Vector2(0f, -205f), new Vector2(200f, 25f), 13, TextAnchor.MiddleCenter);
        pageLabel.color = new Color(0.68f, 0.76f, 0.78f);
        for (int i = 0; i < steps.Length; i++)
        {
            RectTransform dot = OptionsMenuUI.CreateRect("Paso " + (i + 1), card, new Vector2((i - (steps.Length - 1) * 0.5f) * 18f, -180f), new Vector2(8f, 8f));
            pageDots.Add(dot.gameObject.AddComponent<Image>());
        }

        Button skipButton = OptionsMenuUI.CreateButton(card, "SkipIntroductionButton", "Omitir tutorial",
            new Vector2(-328f, -222f), new Vector2(182f, 38f), Close);
        skipLabel = skipButton.GetComponentInChildren<Text>();
        previousButton = OptionsMenuUI.CreateButton(card, "PreviousIntroductionButton", "‹  Anterior",
            new Vector2(190f, -222f), new Vector2(124f, 38f), PreviousPage);
        Button nextButton = OptionsMenuUI.CreateButton(card, "NextIntroductionButton", "Siguiente  ›",
            new Vector2(346f, -222f), new Vector2(172f, 38f), NextPage);
        nextLabel = nextButton.GetComponentInChildren<Text>();
    }

    static Image CreateIllustrationImage(Transform parent, string name, Vector2 position, Vector2 size)
    {
        Image image = OptionsMenuUI.CreateRect(name, parent, position, size).gameObject.AddComponent<Image>();
        image.color = Color.white;
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    static Sprite CreateResourceSprite(string resourcePath)
    {
        Texture2D texture = Resources.Load<Texture2D>(resourcePath);
        if (texture == null) return null;
        return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
    }

    static void AddReticleBar(Transform parent, Vector2 position, Vector2 size)
    {
        Image bar = OptionsMenuUI.CreateRect("Mira", parent, position, size).gameObject.AddComponent<Image>();
        bar.color = new Color(1f, 0.30f, 0.40f, 0.96f);
        bar.raycastTarget = false;
    }

    static void AddDirectionKey(Transform parent, string key, string arrow, Vector2 position)
    {
        RectTransform cap = OptionsMenuUI.CreateRect("Tecla " + key, parent, position, new Vector2(38f, 36f));
        cap.gameObject.AddComponent<Image>().color = new Color(0.055f, 0.13f, 0.14f, 1f);
        Text letter = OptionsMenuUI.CreateText(cap, "Letra", key, Vector2.zero, new Vector2(38f, 36f), 19, TextAnchor.MiddleCenter);
        letter.fontStyle = FontStyle.Bold;
        letter.color = new Color(0.48f, 0.96f, 0.82f);
        Text direction = OptionsMenuUI.CreateText(parent, "Flecha " + key, arrow,
            position + new Vector2(0f, 31f), new Vector2(30f, 26f), 20, TextAnchor.MiddleCenter);
        direction.fontStyle = FontStyle.Bold;
        direction.color = new Color(0.84f, 0.96f, 0.94f);
    }

    void StartTutorialMusic()
    {
        if (tutorialMusicSource != null && !tutorialMusicSource.isPlaying)
            tutorialMusicSource.Play();
    }

    void StopTutorialMusic()
    {
        if (tutorialMusicSource != null && tutorialMusicSource.isPlaying)
            tutorialMusicSource.Stop();
    }

    void RefreshPage()
    {
        if (pageTitle == null) return;
        TutorialStep step = steps[pageIndex];
        pageTitle.text = step.title;
        pageBody.text = step.body;
        pageCue.text = step.cue;
        pageCue.color = step.accent;
        bool useMovementDiagram = step.visual == TutorialVisual.Keys;
        bool usePanelImages = step.visual == TutorialVisual.Panel;
        bool useMapImage = step.visual == TutorialVisual.Map || step.visual == TutorialVisual.Escape;
        bool useEntityImage = step.visual == TutorialVisual.Entity;
        bool usePillImage = step.visual == TutorialVisual.Pills;
        bool useCombatImage = step.visual == TutorialVisual.Combat;
        bool useLightMapDiagram = step.visual == TutorialVisual.Flashlight;
        bool useCustomVisual = useMovementDiagram || usePanelImages || useMapImage || useEntityImage
            || usePillImage || useCombatImage || useLightMapDiagram;

        movementDiagram.SetActive(useMovementDiagram);
        lightMapDiagram.SetActive(useLightMapDiagram);
        combatReticle.SetActive(useCombatImage);
        tutorialImage.gameObject.SetActive(usePanelImages || useMapImage || useEntityImage || usePillImage || useCombatImage);
        panelCloseupImage.gameObject.SetActive(usePanelImages);
        mapReturnTag.gameObject.SetActive(step.visual == TutorialVisual.Escape);
        if (usePanelImages) tutorialImage.sprite = panelWorldSprite;
        else if (useMapImage) tutorialImage.sprite = mapCubeSprite;
        else if (useEntityImage || useCombatImage) tutorialImage.sprite = entityTraumaSprite;
        else if (usePillImage) tutorialImage.sprite = pillSprite;
        if (usePillImage) pageCue.text = "Q CAMBIA MODO · 1 LIGERA · 2 ESTÁNDAR · 3 SOBRECARGA";
        iconMark.gameObject.SetActive(!useCustomVisual);
        iconCaption.gameObject.SetActive(!useMovementDiagram);
        iconMark.text = step.icon;
        iconMark.color = step.accent;
        iconCaption.text = step.caption;
        iconCaption.color = new Color(0.85f, 0.91f, 0.91f);
        iconStripe.color = step.accent;
        pageLabel.text = $"PASO {pageIndex + 1}  /  {steps.Length}";
        for (int i = 0; i < pageDots.Count; i++)
            pageDots[i].color = i == pageIndex ? step.accent : new Color(0.28f, 0.39f, 0.42f, 1f);
        previousButton.interactable = pageIndex > 0;
        nextLabel.text = pageIndex == steps.Length - 1
            ? (firstGame ? "Empezar a jugar" : (pausesGameplay ? "Volver al juego" : "Cerrar tutorial"))
            : "Siguiente  ›";
        skipLabel.text = firstGame ? "Omitir tutorial" : "Cerrar tutorial";
    }

    void NextPage()
    {
        if (pageIndex >= steps.Length - 1) { Close(); return; }
        pageIndex++;
        RefreshPage();
    }

    void PreviousPage()
    {
        if (pageIndex <= 0) return;
        pageIndex--;
        RefreshPage();
    }
}

/// <summary>Espera a que la escena inicialice sus componentes antes de pausar la bienvenida.</summary>
public class FirstGameIntroduction : MonoBehaviour
{
    IEnumerator Start()
    {
        yield return null;
        if (CampaignProgress.CurrentNumber == 1 && !CampaignProgress.IsReplay)
            GameIntroductionUI.ShowForFirstGame();
        Destroy(this);
    }
}
