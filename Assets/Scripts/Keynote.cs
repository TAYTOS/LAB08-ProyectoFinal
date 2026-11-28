using UnityEngine;

public enum KeynoteEventType
{
    RegistroNarrativo,  // A) Lee parte de un registro (bitácora breve de los Backrooms)
    FobiaPresuntiva,    // B) La información hace que adquiera una Fobia presuntiva (50% efectividad)
    MisionExploracion   // C) Se le otorga una misión de exploración
}

public class Keynote : MonoBehaviour
{
    [Header("Tipo de Evento")]
    [Tooltip("El evento único que ocurrirá al recoger esta keynote (A, B o C).")]
    public KeynoteEventType eventType = KeynoteEventType.RegistroNarrativo;

    [Header("Configuración de Misión (Evento C)")]
    [Tooltip("El Tag del objeto que el jugador debe encontrar si aplica")]
    public string requiredObjectTag = "Prop";

    [Tooltip("Mensaje de misión que aparecerá en pantalla")]
    public string missionText = "Misión: Explora el sector señalado.";

    [Tooltip("Mensaje al completar")]
    public string completionText = "¡Misión completada!";

    [Header("Relato Narrativo / Registro")]
    public string storyTitle = "Registro de Campo";
    [TextArea(2, 4)]
    public string storyText = "Un fragmento de memoria resuena entre las paredes...";

    [Header("Fobia Asociada (Evento B)")]
    public PhobiaType associatedPhobia = PhobiaType.Claustrophobia;
}
