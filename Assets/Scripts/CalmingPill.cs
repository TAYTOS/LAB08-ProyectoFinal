using UnityEngine;

public class CalmingPill : MonoBehaviour
{
    public float duration = 0f;
    public PillType pillType = PillType.Poder;
    public PillPowerMode pillPowerType = PillPowerMode.Estandar;
    public bool setPlayerPowerModeOnPickup = true;
    public bool IsConsumed { get; private set; }
    private Vector3 restingPosition;

    void Start() { restingPosition = transform.position; }

    void Update()
    {
        transform.position = restingPosition + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.08f);
        transform.Rotate(Vector3.up, 35f * Time.deltaTime, Space.World);
    }

    public bool TryConsume(PlayerPowerState player)
    {
        if (IsConsumed || player == null) return false;
        IsConsumed = true;
        if (pillType == PillType.Poder && setPlayerPowerModeOnPickup)
        {
            player.SetPowerMode(pillPowerType);
        }
        float effectiveDuration = duration > 0f
            ? duration
            : (pillType == PillType.Luz ? player.duracionVisionNocturna : player.CurrentDuration);
        player.ActivatePill(pillType, effectiveDuration);
        gameObject.SetActive(false);
        Destroy(gameObject);
        return true;
    }

    public static CalmingPill Create(Vector3 position, Transform parent = null, PillPowerMode mode = PillPowerMode.Estandar, PillType type = PillType.Poder)
    {
        GameObject capsule = GameObject.CreatePrimitive(PrimitiveType.Capsule);
        capsule.name = $"Pastilla ({type})";
        capsule.layer = 10;
        capsule.transform.SetParent(parent);
        capsule.transform.position = position + Vector3.up * 0.7f;
        capsule.transform.localScale = new Vector3(0.38f, 0.26f, 0.38f);
        capsule.GetComponent<Collider>().isTrigger = true;

        Color mainColor;
        Color emitColor;
        switch (type)
        {
            case PillType.Meditacion:
                mainColor = new Color(0.2f, 0.88f, 1f); // Azul-cian
                emitColor = new Color(0.1f, 0.65f, 0.9f);
                break;
            case PillType.Relajacion:
                mainColor = new Color(1f, 0.85f, 0.28f); // Dorado cálido
                emitColor = new Color(0.85f, 0.65f, 0.1f);
                break;
            case PillType.Luz:
                mainColor = new Color(0.88f, 1f, 0.82f); // Blanco-verde luminoso
                emitColor = new Color(0.95f, 1.35f, 0.9f);
                break;
            case PillType.Poder:
            default:
                mainColor = new Color(0.18f, 1f, 0.52f); // Verde energético
                emitColor = new Color(0.08f, 0.8f, 0.3f);
                break;
        }

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material material = new Material(shader);
        material.color = mainColor;
        material.EnableKeyword("_EMISSION");
        material.SetColor("_EmissionColor", emitColor);
        capsule.GetComponent<Renderer>().sharedMaterial = material;

        CalmingPill pill = capsule.AddComponent<CalmingPill>();
        pill.pillType = type;
        pill.pillPowerType = mode;

        if (type == PillType.Luz)
        {
            Light glow = capsule.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.75f, 1f, 0.82f);
            glow.range = 3.6f;
            glow.intensity = 2.0f;
            glow.shadows = LightShadows.None;
        }
        return pill;
    }

    void OnDestroy()
    {
        Renderer renderer = GetComponent<Renderer>();
        if (renderer != null && renderer.sharedMaterial != null) Destroy(renderer.sharedMaterial);
    }
}
