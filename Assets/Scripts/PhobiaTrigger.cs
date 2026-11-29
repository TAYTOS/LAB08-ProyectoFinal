using UnityEngine;

public enum PhobiaType
{
    Claustrophobia,  // Miedo a los cuartos PEQUEÑOS
    Agoraphobia,     // Miedo a las salas VACÍAS
    Nyctophobia,     // Miedo a los entornos oscuros
    Vertigo,         // Miedo a las alturas / precipicios
    Batophobia,      // Miedo a los cuartos GRANDES
    Ataxophobia,     // Miedo a los OBJETOS
    Phasmophobia     // Miedo a las entidades tipo FANTASMA
}

public class PhobiaTrigger : MonoBehaviour
{
    [Header("Configuración de Fobia")]
    public PhobiaType phobiaTag;
    
    [Tooltip("Radio de efecto en el cual la entidad/objeto afecta al jugador")]
    public float effectRadius = 10f;
    
    [Tooltip("Cantidad de ansiedad por segundo que genera estar cerca")]
    public float anxietyMultiplier = 15f;

    void OnDrawGizmosSelected()
    {
        // Dibuja una esfera roja en el editor para visualizar el radio de la fobia
        Gizmos.color = new Color(1, 0, 0, 0.3f);
        Gizmos.DrawSphere(transform.position, effectRadius);
    }
}
