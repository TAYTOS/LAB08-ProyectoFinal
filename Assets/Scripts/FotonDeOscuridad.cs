using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ENTIDAD ESENCIAL: Fotón de Oscuridad.
/// - Se genera en espacios que no permiten luminosidad.
/// - Emite una luz roja radiante.
/// - Si el jugador le apunta con la linterna, se apaga y escapa.
/// - Se aleja de cualquier fuente de luz y de TODO tipo de entidades (incluso de sus iguales).
/// - Solo genera ansiedad al jugador si está muy cerca (< 2.2m).
/// - Colisiona con las paredes, pero flota por toda la habitación sin ser afectado por la gravedad.
/// </summary>
public class FotonDeOscuridad : MonoBehaviour
{
    public const string TipoEntidad = "ESENCIAL";
    public static readonly List<FotonDeOscuridad> ActiveFotones = new List<FotonDeOscuridad>();

    [Header("Luz Roja Radiante")]
    public Color radiantRedColor = new Color(1f, 0.08f, 0.12f, 1f);
    public float lightIntensity = 5.5f;
    public float lightRange = 10f;

    [Header("Movimiento y Evasión")]
    public float moveSpeed = 3.6f;
    public float fleeSpeed = 6.8f;
    public float entityAvoidRadius = 7.5f;
    public float lightAvoidRadius = 9f;
    public float closeAnxietyRadius = 2.2f;
    public float closeAnxietyPerSecond = 14f;

    [Header("Reacción a Linterna")]
    public float flashlightRange = 20f;
    public float flashlightConeAngle = 24f;

    private Light redLight;
    private Material coreMaterial;
    private Vector3 velocity;
    private float extinguishedUntil = 0f;
    private Vector3 fleeDir = Vector3.back;

    public static FotonDeOscuridad Create(Vector3 spawnPos, Transform parent)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "FotonDeOscuridad_Esencial";
        sphere.layer = 8;
        SphereCollider sc = sphere.GetComponent<SphereCollider>();
        if (sc != null)
        {
            sc.isTrigger = true;
            sc.radius = 1.0f;
        }
        sphere.transform.SetParent(parent, false);
        sphere.transform.position = spawnPos;
        sphere.transform.localScale = Vector3.one * 0.34f;

        EnemyHealth eh = sphere.AddComponent<EnemyHealth>();
        eh.maxHealth = 35f;
        eh.alturaBarra = 0.65f;

        FotonDeOscuridad foton = sphere.AddComponent<FotonDeOscuridad>();
        foton.InitializeVisuals();
        return foton;
    }

    public void ReceiveProjectileImpact()
    {
        extinguishedUntil = Time.time + 4.5f;
        fleeDir = Random.onUnitSphere;
    }

    void InitializeVisuals()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        coreMaterial = new Material(shader);
        if (coreMaterial.HasProperty("_BaseColor")) coreMaterial.SetColor("_BaseColor", radiantRedColor);
        if (coreMaterial.HasProperty("_Color")) coreMaterial.color = radiantRedColor;
        Renderer r = GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = coreMaterial;

        redLight = gameObject.AddComponent<Light>();
        redLight.type = LightType.Point;
        redLight.shadows = LightShadows.None;
        redLight.color = radiantRedColor;
        redLight.intensity = lightIntensity;
        redLight.range = lightRange;

        velocity = Random.onUnitSphere * (moveSpeed * 0.5f);
    }

    void OnEnable()
    {
        if (!ActiveFotones.Contains(this)) ActiveFotones.Add(this);
    }

    void OnDisable()
    {
        ActiveFotones.Remove(this);
    }

    void OnDestroy()
    {
        ActiveFotones.Remove(this);
        if (coreMaterial != null) Destroy(coreMaterial);
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;

        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        Vector3 pos = transform.position;
        SimplePlayerController spc = SimplePlayerController.Instance;

        // 1. Si el jugador le apunta con la linterna -> se apaga y se va
        if (spc != null && IsAimedByFlashlight(spc))
        {
            extinguishedUntil = Time.time + 4.5f;
            Vector3 away = pos - spc.transform.position;
            fleeDir = away.sqrMagnitude > 0.01f ? away.normalized : Random.onUnitSphere;
        }

        bool isExtinguished = Time.time < extinguishedUntil;
        UpdateRedLightVisual(!isExtinguished);

        // 2. Solo genera ansiedad al jugador si está muy cerca
        if (spc != null && AnxietyManager.Instance != null)
        {
            float pDistSq = (spc.transform.position - pos).sqrMagnitude;
            if (pDistSq <= closeAnxietyRadius * closeAnxietyRadius)
            {
                AnxietyManager.Instance.AddAnxiety(closeAnxietyPerSecond * dt, AnxietySource.Entity);
            }
        }

        // 3. Calcular evasión de TODAS las entidades (incluyendo otros Fotones) y de fuentes de luz
        Vector3 steer = Vector3.zero;
        if (SafeRoomProtection.TryGetRetreatTarget(pos, out Vector3 retreat))
        {
            steer = (retreat - pos).normalized * fleeSpeed;
        }
        else if (isExtinguished)
        {
            steer += fleeDir * fleeSpeed * 2.2f;
        }
        else
        {
            steer += ComputeEntityAvoidance(pos);
            steer += ComputeLightAvoidance(pos);
            // Flotación suave errática sin gravedad
            steer += new Vector3(
                Mathf.Sin(Time.time * 1.4f + GetInstanceID() * 0.11f),
                Mathf.Cos(Time.time * 1.8f + GetInstanceID() * 0.23f),
                Mathf.Sin(Time.time * 1.2f + GetInstanceID() * 0.37f)) * 1.1f;
        }

        float maxSpd = isExtinguished ? fleeSpeed : moveSpeed;
        velocity = Vector3.ClampMagnitude(Vector3.Lerp(velocity, steer, dt * 4f), maxSpd);
        if (velocity.sqrMagnitude < 0.05f) velocity = Random.onUnitSphere * 0.8f;

        // 4. Colisión con paredes/techos/suelos (flota libremente por la habitación sin atravesar muros)
        Vector3 step = velocity * dt;
        float stepDist = step.magnitude;
        if (stepDist > 0.0001f && Physics.SphereCast(pos, 0.24f, step / stepDist, out RaycastHit hit, stepDist + 0.18f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (!hit.transform.CompareTag("Player"))
            {
                velocity = Vector3.Reflect(velocity, hit.normal) * 0.85f;
                transform.position = pos + hit.normal * 0.08f;
                return;
            }
        }
        transform.position = pos + step;
    }

    Vector3 ComputeEntityAvoidance(Vector3 pos)
    {
        Vector3 away = Vector3.zero;
        float rSq = entityAvoidRadius * entityAvoidRadius;

        // Evitar otros Fotones de Oscuridad (sus iguales)
        for (int i = 0; i < ActiveFotones.Count; i++)
        {
            FotonDeOscuridad other = ActiveFotones[i];
            if (other == null || other == this) continue;
            away += RepelFrom(pos, other.transform.position, rSq, 2.2f);
        }

        // Evitar Hadas Madrinas (entidades + luz)
        for (int i = 0; i < HadaMadrina.ActiveHadas.Count; i++)
        {
            HadaMadrina hada = HadaMadrina.ActiveHadas[i];
            if (hada == null) continue;
            away += RepelFrom(pos, hada.transform.position, lightAvoidRadius * lightAvoidRadius, 2.8f);
        }

        // Evitar Fantasmitas Protectores
        for (int i = 0; i < FantasmitaProtector.ActiveProtectors.Count; i++)
        {
            FantasmitaProtector p = FantasmitaProtector.ActiveProtectors[i];
            if (p == null) continue;
            away += RepelFrom(pos, p.transform.position, rSq, 2.0f);
        }

        // Evitar entidades registradas en EntityManager (hostiles y neutrales)
        if (EntityManager.Instance != null)
        {
            var list = EntityManager.Instance.activeEntities;
            for (int i = 0; i < list.Count; i++)
            {
                GameObject e = list[i];
                if (e == null || !e.activeInHierarchy) continue;
                away += RepelFrom(pos, e.transform.position, rSq, 2.0f);
            }
        }

        // Evitar al jugador
        if (SimplePlayerController.Instance != null)
        {
            away += RepelFrom(pos, SimplePlayerController.Instance.transform.position, rSq, 2.0f);
        }

        return away;
    }

    Vector3 ComputeLightAvoidance(Vector3 pos)
    {
        Vector3 away = Vector3.zero;
        if (SimplePlayerController.Instance != null && SimplePlayerController.Instance.IsFlashlightOn)
        {
            away += RepelFrom(pos, SimplePlayerController.Instance.transform.position, lightAvoidRadius * lightAvoidRadius, 3.0f);
        }
        return away;
    }

    Vector3 RepelFrom(Vector3 myPos, Vector3 targetPos, float radiusSq, float weight)
    {
        Vector3 diff = myPos - targetPos;
        float dSq = diff.sqrMagnitude;
        if (dSq > 0.0001f && dSq < radiusSq)
        {
            float d = Mathf.Sqrt(dSq);
            float rad = Mathf.Sqrt(radiusSq);
            return (diff / d) * ((1f - d / rad) * moveSpeed * weight);
        }
        return Vector3.zero;
    }

    bool IsAimedByFlashlight(SimplePlayerController spc)
    {
        if (!spc.IsFlashlightOn || spc.FlashlightTransform == null) return false;
        Transform f = spc.FlashlightTransform;
        Vector3 toMe = transform.position - f.position;
        float dist = toMe.magnitude;
        if (dist > flashlightRange || dist < 0.01f) return false;
        return Vector3.Angle(f.forward, toMe / dist) <= flashlightConeAngle;
    }

    void UpdateRedLightVisual(bool lit)
    {
        if (redLight != null)
        {
            redLight.enabled = lit;
            if (lit)
            {
                redLight.intensity = lightIntensity * (0.85f + 0.25f * Mathf.Sin(Time.time * 4.5f));
            }
        }
        if (coreMaterial != null)
        {
            Color col = lit ? radiantRedColor : new Color(0.12f, 0.02f, 0.03f, 1f);
            if (coreMaterial.HasProperty("_BaseColor")) coreMaterial.SetColor("_BaseColor", col);
            if (coreMaterial.HasProperty("_Color")) coreMaterial.color = col;
        }
    }
}
