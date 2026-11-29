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

    const string CreditsText =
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
        "Licencia completa en LICENSE · Atribuciones de terceros en Assets/THIRD_PARTY_CREDITS.md.";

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

        RectTransform card = OptionsMenuUI.CreateRect("Panel de créditos", backdrop, Vector2.zero, new Vector2(820f, 540f));
        card.gameObject.AddComponent<Image>().color = new Color(0.045f, 0.075f, 0.095f, 1f);
        Outline outline = card.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.22f, 0.65f, 0.61f, 0.62f);
        outline.effectDistance = new Vector2(2f, -2f);

        Text title = OptionsMenuUI.CreateText(card, "Título", "CRÉDITOS", new Vector2(0f, 232f),
            new Vector2(740f, 42f), 28, TextAnchor.MiddleCenter);
        title.fontStyle = FontStyle.Bold;
        title.color = new Color(0.62f, 0.94f, 0.85f);
        Text credits = OptionsMenuUI.CreateText(card, "Fuentes", CreditsText, new Vector2(0f, -2f),
            new Vector2(740f, 395f), 14, TextAnchor.UpperLeft);
        credits.horizontalOverflow = HorizontalWrapMode.Wrap;
        credits.verticalOverflow = VerticalWrapMode.Truncate;
        credits.lineSpacing = 1.12f;
        credits.color = new Color(0.88f, 0.92f, 0.93f);

        OptionsMenuUI.CreateButton(card, "Cerrar créditos", "Volver", new Vector2(0f, -234f),
            new Vector2(220f, 40f), Close);
    }
}
