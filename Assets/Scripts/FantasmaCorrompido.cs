using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD NEGATIVA: Fantasma Corrompido (usa modelo boo-but-scary).
/// - No es afectado por la gravedad y atraviesa paredes a su antojo.
/// - Se genera en zonas estrechas que no permiten luminosidad (o nace al morir un FantasmitaProtector).
/// - Acecha al jugador en zonas oscuras a una distancia segura; si el jugador NO tiene ansiedad, lo persigue.
/// - Castigo fuerte de ansiedad cuanto más cerca esté (y pulso de terror si se pega al jugador).
/// - Opacidad espectral dinámica entre 0.2 y 1.0 (nunca invisible).
/// - Sensible a la luz de la linterna: al alumbrarle, escapa rápidamente.
/// </summary>
public class FantasmaCorrompido : MonoBehaviour
{
    public const string TipoEntidad = "NEGATIVO";

    [Header("Comportamiento de Acecho / Caza")]
    public float stalkSpeed = 3.4f;
    public float chaseSpeed = 5.6f;
    public float fleeSpeed = 8.0f;
    public float stalkDistance = 6.5f;
    public float sanityDrainRadius = 6.5f;
    public float minSanityDrainPerSecond = 14f;
    public float maxSanityDrainPerSecond = 48f;
    public float closeTerrorRadius = 2.4f;
    public float closeTerrorBurst = 14f;

    [Header("Opacidad Espectral (0.2 - 1.0)")]
    [Range(0.2f, 1f)] public float minOpacity = 0.2f;
    [Range(0.2f, 1f)] public float maxOpacity = 1.0f;

    [Header("Sensibilidad a la Linterna")]
    public float flashlightDetectRange = 22f;
    public float flashlightConeAngle = 32f;

    private float fleeUntil = 0f;
    private float nextCloseTerrorTime = 0f;
    private Vector3 fleeDirection = Vector3.back;
    private EnemyHealth health;
    private readonly List<Material> ghostMaterials = new List<Material>();
    private float currentOpacity = 0.85f;

    public static FantasmaCorrompido Create(Vector3 spawnPos, GameObject modelPrefab, Transform parent)
    {
        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, Quaternion.identity, parent);
            root.name = "FantasmaCorrompido_Negativo";
            // Normalizar escala del FBX a ~1.35m para que siempre sea claramente visible independientemente de la escala de importación
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f)
                    root.transform.localScale *= (1.35f / maxDim);
            }
            else
            {
                root.transform.localScale = Vector3.one * 0.75f;
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            root.name = "FantasmaCorrompido_Negativo";
            root.transform.SetParent(parent, false);
            root.transform.position = spawnPos;
            root.transform.localScale = Vector3.one * 0.9f;
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider col in root.GetComponentsInChildren<Collider>(true))
        {
            col.isTrigger = true;
        }
        if (root.GetComponentInChildren<Collider>() == null)
        {
            SphereCollider sc = root.AddComponent<SphereCollider>();
            sc.radius = 0.75f;
            sc.isTrigger = true;
        }

        FantasmaCorrompido ghost = root.AddComponent<FantasmaCorrompido>();
        if (EntityManager.Instance != null)
        {
            EntityManager.Instance.RegisterEntity(root, true);
        }
        return ghost;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null)
        {
            health = gameObject.AddComponent<EnemyHealth>();
            health.maxHealth = 100f;
            health.alturaBarra = 1.6f;
        }
        PrepareTransparentMaterials();
    }

    void PrepareTransparentMaterials()
    {
        ghostMaterials.Clear();
        Renderer[] rends = GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < rends.Length; i++)
        {
            Renderer r = rends[i];
            if (r == null || r.GetComponentInParent<Canvas>() != null) continue;
            r.enabled = true;
            Material[] mats = r.materials;
            for (int m = 0; m < mats.Length; m++)
            {
                Material mat = mats[m];
                if (mat == null) continue;
                FantasmitaProtector.ConfigureMaterialTransparent(mat);
                ghostMaterials.Add(mat);
            }
        }
    }

    void ApplyOpacity(float alpha)
    {
        for (int i = 0; i < ghostMaterials.Count; i++)
        {
            Material mat = ghostMaterials[i];
            if (mat == null) continue;
            if (mat.HasProperty("_BaseColor"))
            {
                Color c = mat.GetColor("_BaseColor");
                c.a = alpha;
                mat.SetColor("_BaseColor", c);
            }
            if (mat.HasProperty("_Color"))
            {
                Color c = mat.color;
                c.a = alpha;
                mat.color = c;
            }
        }
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc == null) return;

        Transform playerT = spc.transform;
        Vector3 toPlayer = playerT.position - transform.position;
        float dist = toPlayer.magnitude;

        // 1. Comprobar si la linterna del jugador lo está alumbrando -> escapa
        if (IsIlluminatedByFlashlight(spc))
        {
            fleeUntil = Time.time + 3.0f;
            fleeDirection = dist > 0.01f ? (-toPlayer / dist) : -playerT.forward;
        }

        // 2. Castigo severo de ansiedad cuanto más cerca esté (y pulso de terror si se pega al jugador)
        if (dist <= sanityDrainRadius && AnxietyManager.Instance != null)
        {
            float proximityFactor = Mathf.Clamp01(1f - (dist / sanityDrainRadius));
            float drain = Mathf.Lerp(minSanityDrainPerSecond, maxSanityDrainPerSecond, proximityFactor);
            AnxietyManager.Instance.AddAnxiety(drain * Time.deltaTime);

            if (dist <= closeTerrorRadius && Time.time >= nextCloseTerrorTime)
            {
                nextCloseTerrorTime = Time.time + 2.5f;
                AnxietyManager.Instance.AddAnxiety(closeTerrorBurst);
                spc.AddCameraShake(0.28f, 0.35f);
            }
        }

        // 2.5 Opacidad espectral dinámica entre 0.2 y 1.0 (más sólido al acercarse o huir de la linterna)
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 1.4f + GetInstanceID() * 0.21f);
        float targetAlpha = (dist <= sanityDrainRadius || Time.time < fleeUntil)
            ? Mathf.Lerp(0.65f, maxOpacity, Mathf.Clamp01(1f - dist / (sanityDrainRadius + 2f)))
            : Mathf.Lerp(minOpacity, 0.85f, pulse);
        currentOpacity = Mathf.MoveTowards(currentOpacity, Mathf.Clamp(targetAlpha, minOpacity, maxOpacity), Time.deltaTime * 1.4f);
        ApplyOpacity(currentOpacity);

        // 3. Movimiento libre 3D (sin gravedad, atraviesa paredes)
        Vector3 desiredDir = Vector3.zero;
        float speed = stalkSpeed;

        if (Time.time < fleeUntil)
        {
            // Escapa de la luz de la linterna
            desiredDir = (fleeDirection + Vector3.up * 0.25f).normalized;
            speed = fleeSpeed;
        }
        else
        {
            bool playerHasNoAnxiety = AnxietyManager.Instance != null && AnxietyManager.Instance.currentAnxiety <= 5f;
            if (playerHasNoAnxiety)
            {
                // Si el jugador no tiene ansiedad, lo persigue directamente
                desiredDir = dist > 0.01f ? toPlayer / dist : Vector3.zero;
                speed = chaseSpeed;
            }
            else
            {
                // Lo acecha a una distancia segura, orbitando suavemente en la oscuridad
                if (dist > stalkDistance + 1.0f)
                {
                    desiredDir = toPlayer / dist;
                }
                else if (dist < stalkDistance - 1.2f)
                {
                    desiredDir = -toPlayer / Mathf.Max(0.01f, dist);
                }
                else
                {
                    // Orbitar lateralmente acechando
                    Vector3 tangent = Vector3.Cross(Vector3.up, toPlayer.normalized).normalized;
                    desiredDir = tangent;
                }
                speed = stalkSpeed;
            }
        }

        // Flotación espectral
        Vector3 bob = Vector3.up * (Mathf.Sin(Time.time * 2.6f + GetInstanceID() * 0.17f) * 0.35f);
        transform.position += (desiredDir * speed + bob) * Time.deltaTime;

        if (toPlayer.sqrMagnitude > 0.01f)
        {
            Vector3 lookDir = Time.time < fleeUntil ? desiredDir : toPlayer.normalized;
            if (lookDir.sqrMagnitude > 0.001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 6f);
        }
    }

    bool IsIlluminatedByFlashlight(SimplePlayerController spc)
    {
        if (!spc.IsFlashlightOn || spc.FlashlightTransform == null) return false;
        Transform f = spc.FlashlightTransform;
        Vector3 toGhost = transform.position - f.position;
        float dist = toGhost.magnitude;
        if (dist > flashlightDetectRange || dist < 0.01f) return false;
        float angle = Vector3.Angle(f.forward, toGhost / dist);
        return angle <= flashlightConeAngle;
    }
}
