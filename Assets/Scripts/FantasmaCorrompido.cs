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
    public static readonly List<FantasmaCorrompido> ActiveCorrupted = new List<FantasmaCorrompido>();

    [Header("Comportamiento de Acecho / Caza")]
    public float wanderSpeed = 1.35f;
    public float playerDetectRadius = 15f;
    public float stalkSpeed = 2.6f;
    public float chaseSpeed = 4.1f;
    public float fleeSpeed = 6.4f;
    public float stalkDistance = 6.5f;
    public float sanityDrainRadius = 6.5f;
    public float minSanityDrainPerSecond = 14f;
    public float maxSanityDrainPerSecond = 48f;
    public float closeTerrorRadius = 2.4f;
    public float closeTerrorBurst = 14f;
    public float protectorAvoidRadius = 9.5f;

    [Header("Visual y Movimiento Suave")]
    public float targetModelSize = 3.8f;
    public float modelForwardYawOffset = 180f;
    public float velocitySmoothness = 3.2f;
    public float rotationSmoothness = 4.5f;

    [Header("Opacidad Espectral (0.2 - 1.0)")]
    [Range(0.2f, 1f)] public float minOpacity = 0.2f;
    [Range(0.2f, 1f)] public float maxOpacity = 1.0f;

    [Header("Sensibilidad a la Linterna")]
    public float flashlightDetectRange = 22f;
    public float flashlightConeAngle = 32f;

    private float fleeUntil = 0f;
    private float nextCloseTerrorTime = 0f;
    private Vector3 fleeDirection = Vector3.back;
    private Vector3 currentVelocity = Vector3.zero;
    private Vector3 homeAnchor;
    private float noiseSeed;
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
            // Normalizar escala del FBX a ~3.8m para que el Boo sea más grande e imponente
            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f)
                    root.transform.localScale *= (3.8f / maxDim);
            }
            else
            {
                root.transform.localScale = Vector3.one * 2.3f;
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
        noiseSeed = Random.Range(0f, 500f);
        homeAnchor = transform.position;
        health = GetComponent<EnemyHealth>();
        if (health == null)
        {
            health = gameObject.AddComponent<EnemyHealth>();
            health.maxHealth = 20f;
            health.alturaBarra = 1.6f;
        }
        else
        {
            health.maxHealth = 20f;
        }
        PrepareTransparentMaterials();
    }

    void OnEnable()
    {
        if (!ActiveCorrupted.Contains(this)) ActiveCorrupted.Add(this);
    }

    void OnDisable()
    {
        ActiveCorrupted.Remove(this);
    }

    void OnDestroy()
    {
        ActiveCorrupted.Remove(this);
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
            AnxietyManager.Instance.AddAnxiety(drain * Time.deltaTime, AnxietySource.Entity);

            if (dist <= closeTerrorRadius && Time.time >= nextCloseTerrorTime)
            {
                nextCloseTerrorTime = Time.time + 2.5f;
                AnxietyManager.Instance.AddAnxiety(closeTerrorBurst, AnxietySource.Entity);
                Vector3 awayFromGhost = dist > 0.01f ? (toPlayer / dist) : playerT.forward;
                Vector3 push = (awayFromGhost + spc.CurrentUpDirection * 0.25f).normalized * 18f;
                spc.ApplyExternalPush(push);
                spc.AddCameraShake(0.32f, 0.35f);
            }
        }

        // 2.5 Opacidad espectral dinámica entre 0.2 y 1.0 (más sólido al acercarse o huir de la linterna)
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 1.4f + GetInstanceID() * 0.21f);
        float targetAlpha = (dist <= sanityDrainRadius || Time.time < fleeUntil)
            ? Mathf.Lerp(0.65f, maxOpacity, Mathf.Clamp01(1f - dist / (sanityDrainRadius + 2f)))
            : Mathf.Lerp(minOpacity, 0.85f, pulse);
        currentOpacity = Mathf.MoveTowards(currentOpacity, Mathf.Clamp(targetAlpha, minOpacity, maxOpacity), Time.deltaTime * 1.4f);
        ApplyOpacity(currentOpacity);

        // 3. Movimiento libre 3D suave con inercia (sin gravedad, atraviesa paredes, escapa de linterna y FantasmitaProtector)
        Vector3 upRef = spc.CurrentUpDirection;
        Vector3 desiredDir = Vector3.zero;
        float speed = stalkSpeed;

        // Comprobar si hay un FantasmitaProtector cerca -> escapar de él
        Vector3 awayFromProtector = Vector3.zero;
        float protSq = protectorAvoidRadius * protectorAvoidRadius;
        for (int i = 0; i < FantasmitaProtector.ActiveProtectors.Count; i++)
        {
            FantasmitaProtector p = FantasmitaProtector.ActiveProtectors[i];
            if (p == null) continue;
            Vector3 diff = transform.position - p.transform.position;
            if (diff.sqrMagnitude < protSq && diff.sqrMagnitude > 0.001f)
            {
                awayFromProtector += diff.normalized;
            }
        }

        if (awayFromProtector.sqrMagnitude > 0.01f)
        {
            desiredDir = awayFromProtector.normalized;
            speed = fleeSpeed * 0.9f;
        }
        else if (Time.time < fleeUntil)
        {
            // Escapa de la luz de la linterna
            desiredDir = (fleeDirection + upRef * 0.25f).normalized;
            speed = fleeSpeed;
        }
        else if (dist > playerDetectRadius)
        {
            // Jugador lejos: deambular suavemente como un pez a velocidad reducida alrededor de su zona
            float tt = Time.time * 0.28f;
            Vector3 swimDir = new Vector3(
                Mathf.PerlinNoise(noiseSeed + tt, 2.1f) - 0.5f,
                (Mathf.PerlinNoise(noiseSeed + tt * 0.8f, 5.7f) - 0.5f) * 0.65f,
                Mathf.PerlinNoise(noiseSeed + tt, 9.3f) - 0.5f);
            Vector3 toHome = homeAnchor - transform.position;
            if (toHome.sqrMagnitude > 144f) // > 12m de su zona: curvar suavemente de regreso
                swimDir += toHome.normalized * 0.55f;
            desiredDir = swimDir.sqrMagnitude > 0.001f ? swimDir.normalized : Vector3.forward;
            speed = wanderSpeed;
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
                Vector3 toPlayerNorm = dist > 0.01f ? toPlayer / dist : Vector3.forward;
                Vector3 tangent = Vector3.Cross(upRef, toPlayerNorm);
                if (tangent.sqrMagnitude < 0.01f) tangent = Vector3.Cross(Vector3.right, toPlayerNorm);
                tangent.Normalize();

                if (dist > stalkDistance + 1.0f)
                {
                    desiredDir = (toPlayerNorm * 0.85f + tangent * 0.35f).normalized;
                }
                else if (dist < stalkDistance - 1.2f)
                {
                    desiredDir = (-toPlayerNorm * 0.8f + tangent * 0.45f).normalized;
                }
                else
                {
                    desiredDir = tangent;
                }
                speed = stalkSpeed;
            }
        }

        // Deriva orgánica suave con Perlin Noise + velocidad interpolada con inercia
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        float t = Time.time;
        Vector3 organicDrift = new Vector3(
            Mathf.PerlinNoise(noiseSeed + t * 0.45f, 1.3f) - 0.5f,
            Mathf.PerlinNoise(noiseSeed + t * 0.55f, 4.7f) - 0.5f,
            Mathf.PerlinNoise(noiseSeed + t * 0.40f, 8.9f) - 0.5f) * 1.15f;

        Vector3 targetVelocity = desiredDir * speed + organicDrift;
        currentVelocity = Vector3.Lerp(currentVelocity, targetVelocity, dt * velocitySmoothness);
        transform.position += currentVelocity * dt;

        // Mirar suavemente en la dirección real de movimiento (corrigiendo el frente del FBX con modelForwardYawOffset)
        Vector3 lookDir = currentVelocity.sqrMagnitude > 0.08f ? currentVelocity.normalized : toPlayer.normalized;
        if (lookDir.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir, upRef) * Quaternion.Euler(0f, modelForwardYawOffset, 0f);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * rotationSmoothness);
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
