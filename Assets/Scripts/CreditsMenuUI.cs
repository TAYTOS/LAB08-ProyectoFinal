using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>Créditos consultables desde el menú principal.</summary>
public class CreditsMenuUI : MonoBehaviour
{
    static CreditsMenuUI instance;
    bool open;
    GameObject previousSelection;

    const string ProjectLicenseText =
        "LICENCIA DEL JUEGO\n" +
        "Atribución · No comercial · Sin obras derivadas\n" +
        "Creative Commons BY-NC-ND 4.0 Internacional\n" +
        "creativecommons.org/licenses/by-nc-nd/4.0/";

    const string CreditsText =
        "Fobia: Ecos en la oscuridad\n" +
        "Desarrollado por el equipo de Proyecto Final.\n\n" +
        "MÚSICA\n" +
        "Tangled Game — Music by Universfield from Pixabay.\n" +
        "Perfil oficial: pixabay.com/users/universfield-28281460/\n" +
        "Pista y licencia: pixabay.com/music/ambient-tangled-game-167992/\n\n" +
        "RECURSOS Y HERRAMIENTAS\n" +
        "Cosmic Retro Station Free Demo — The PolynestLab, Unity Asset Store.\n" +
        "Starter Assets First Person — Unity Technologies, Unity Companion License.\n" +
        "TextMesh Pro — Unity Technologies · EmojiOne: atribución incluida en el proyecto.\n\n" +
        "MODELOS\n" +
        "Scary Halloween Ghost — Akshat, Sketchfab, CC BY.\n" +
        "Luigi Doll HD — Jared64, Sketchfab, CC BY.\n" +
        "Hairy Monster Centipede Coming Back — Thor5ten, Sketchfab.\n" +
        "Otros modelos: fuente y licencia pendientes en el proyecto.\n\n" +
        "LICENCIA DEL JUEGO Y CÓDIGO\n" +
        "© 2026 — Creative Commons CC BY-NC-ND 4.0 · Todos los derechos reservados.\n" +
        "Prohibida su distribución, modificación, adaptación y explotación comercial sin autorización.\n" +
        "La licencia del proyecto solo cubre el contenido original del equipo. Los recursos y herramientas de terceros conservan sus propias licencias.\n\n" +
        "Licencia completa en LICENSE · Lista de fuentes en Assets/THIRD_PARTY_CREDITS.md.";

    public static void Show()
    {
        if (instance == null)
        {
            Canvas canvas = OptionsMenuUI.CreateCanvas("Créditos", 3200);
            instance = canvas.gameObject.AddComponent<CreditsMenuUI>();
            instance.Build();
        }
        instance.previousSelection = EventSystem.current != null
            ? EventSystem.current.currentSelectedGameObject : null;
        instance.open = true;
        instance.gameObject.SetActive(true);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(instance.GetComponentInChildren<Button>(true).gameObject);
    }

    public static void Close()
    {
        if (instance == null || !instance.open) return;
        instance.open = false;
        instance.gameObject.SetActive(false);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(instance.previousSelection != null && instance.previousSelection.activeInHierarchy
                ? instance.previousSelection : null);
    }

    void Update()
    {
        if (open && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            Close();
    }

    void Build()
    {
        RectTransform backdrop = OptionsMenuUI.CreateRect("Fondo de créditos", transform, Vector2.zero, Vector2.zero);
        OptionsMenuUI.Stretch(backdrop);
        backdrop.gameObject.AddComponent<Image>().color = new Color(0.008f, 0.018f, 0.027f, 0.93f);

        RectTransform card = OptionsMenuUI.CreateRect("Panel de créditos", backdrop, Vector2.zero, new Vector2(860f, 510f));
        card.gameObject.AddComponent<Image>().color = new Color(0.045f, 0.075f, 0.095f, 1f);
        Outline outline = card.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.22f, 0.65f, 0.61f, 0.62f);
        outline.effectDistance = new Vector2(2f, -2f);

        Text title = OptionsMenuUI.CreateText(card, "Título", "CRÉDITOS", new Vector2(0f, 210f),
            new Vector2(780f, 40f), 28, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        title.color = new Color(0.62f, 0.94f, 0.85f);

        Text license = OptionsMenuUI.CreateText(card, "Licencia del proyecto", ProjectLicenseText,
            new Vector2(0f, 158f), new Vector2(810f, 58f), 14, TextAnchor.MiddleCenter);
        license.fontSize = 13;
        license.color = new Color(0.75f, 0.96f, 0.85f);
        license.lineSpacing = 1.02f;

        RectTransform viewport = OptionsMenuUI.CreateRect("Lista desplazable de créditos", card,
            new Vector2(0f, -22f), new Vector2(800f, 290f));
        Image viewportBackground = viewport.gameObject.AddComponent<Image>();
        viewportBackground.color = new Color(0.025f, 0.04f, 0.05f, 0.72f);
        viewport.gameObject.AddComponent<Mask>().showMaskGraphic = false;

        ScrollRect scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32f;

        Text credits = OptionsMenuUI.CreateText(viewport, "Fuentes", CreditsText, Vector2.zero,
            new Vector2(770f, 0f), 15, TextAnchor.UpperLeft);
        credits.rectTransform.anchorMin = new Vector2(0f, 1f);
        credits.rectTransform.anchorMax = new Vector2(1f, 1f);
        credits.rectTransform.pivot = new Vector2(0.5f, 1f);
        credits.rectTransform.anchoredPosition = new Vector2(0f, -12f);
        credits.rectTransform.sizeDelta = new Vector2(-24f, 0f);
        credits.horizontalOverflow = HorizontalWrapMode.Wrap;
        credits.verticalOverflow = VerticalWrapMode.Overflow;
        credits.lineSpacing = 1.12f;
        credits.color = new Color(0.88f, 0.92f, 0.93f);
        ContentSizeFitter contentFitter = credits.gameObject.AddComponent<ContentSizeFitter>();
        contentFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        contentFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        scroll.content = credits.rectTransform;

        Text scrollHint = OptionsMenuUI.CreateText(card, "Ayuda de desplazamiento",
            "Usa la rueda del mouse para leer todas las fuentes", new Vector2(0f, -185f),
            new Vector2(600f, 22f), 13, TextAnchor.MiddleCenter);
        scrollHint.color = new Color(0.65f, 0.75f, 0.77f);

        OptionsMenuUI.CreateButton(card, "Cerrar créditos", "Volver", new Vector2(0f, -220f),
            new Vector2(240f, 40f), Close);
    }
}
