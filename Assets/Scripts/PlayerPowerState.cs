using UnityEngine;
using UnityEngine.InputSystem;
using System;

public enum PillType
{
    Meditacion,   // Reduce ansiedad 75% y protege subida de ansiedad en 95% durante su duración
    Poder,        // Reduce ansiedad 50% y habilita los disparos / modo empoderado
    Relajacion,   // Reduce ansiedad 50% y elimina todas las fobias presuntivas
    Luz           // Reduce ansiedad 50% y otorga visión nocturna temporal
}

public enum PillPowerMode
{
    Ligero,       // 25 de daño por impacto, mayor duración (25s) y velocidad
    Estandar,     // 50 de daño por impacto, duración equilibrada (15s)
    Sobrecarga    // 100 de daño por impacto (letal), duración corta (8s) y mayor rango
}

/// <summary>Efecto temporal de la pastilla, opciones de poder de daño y eliminación de entidades.</summary>
[RequireComponent(typeof(AnxietyManager))]
public class PlayerPowerState : MonoBehaviour
{
    public static PlayerPowerState Instance { get; private set; }

    [Header("Opciones de Poder de Pastillas")]
    public PillPowerMode currentPowerMode = PillPowerMode.Estandar;

    [Header("Configuración de Daño por Modo")]
    public float danioLigero = 25f;
    public float danioEstandar = 50f;
    public float danioSobrecarga = 100f;

    [Header("Configuración de Duración por Modo")]
    public float duracionLigero = 25f;
    public float duracionEstandar = 15f;
    public float duracionSobrecarga = 8f;

    [Header("Interacción")]
    public float defaultDuration = 15f;
    public float duracionVisionNocturna = 25f;
    public float interactionDistance = 3f;

    public int DefeatedEntities { get; private set; }
    public float RemainingTime => Mathf.Max(0f, powerEndsAt - Time.time);
    public float MeditationRemainingTime => Mathf.Max(0f, meditationEndsAt - Time.time);
    public float NightVisionRemainingTime => Mathf.Max(0f, nightVisionEndsAt - Time.time);
    public bool IsEmpowered => isActiveAndEnabled && RemainingTime > 0f && anxiety != null && !anxiety.isDead;
    public bool CanShoot => IsEmpowered;
    public bool IsMeditationProtected => isActiveAndEnabled && MeditationRemainingTime > 0f && anxiety != null && !anxiety.isDead;
    public bool IsNightVisionActive => isActiveAndEnabled && NightVisionRemainingTime > 0f && anxiety != null && !anxiety.isDead;
    public bool IsAnyPillActive => isActiveAndEnabled && anxiety != null && !anxiety.isDead
        && (IsEmpowered || IsMeditationProtected || IsNightVisionActive || Time.time < relaxationEffectEndsAt);
    public string LastMessage { get; private set; }

    public float CurrentDamage
    {
        get
        {
            switch (currentPowerMode)
            {
                case PillPowerMode.Ligero: return danioLigero;
                case PillPowerMode.Sobrecarga: return danioSobrecarga;
                case PillPowerMode.Estandar:
                default: return danioEstandar;
            }
        }
    }

    public float CurrentDuration
    {
        get
        {
            switch (currentPowerMode)
            {
                case PillPowerMode.Ligero: return duracionLigero;
                case PillPowerMode.Sobrecarga: return duracionSobrecarga;
                case PillPowerMode.Estandar:
                default: return duracionEstandar;
            }
        }
    }

    public Color CurrentModeColor
    {
        get
        {
            switch (currentPowerMode)
            {
                case PillPowerMode.Ligero: return new Color(0.2f, 0.9f, 1f); // Cian
                case PillPowerMode.Sobrecarga: return new Color(0.95f, 0.3f, 1f); // Magenta/Púrpura
                case PillPowerMode.Estandar:
                default: return new Color(0.15f, 1f, 0.55f); // Verde
            }
        }
    }

    public string CurrentModeName
    {
        get
        {
            switch (currentPowerMode)
            {
                case PillPowerMode.Ligero: return $"Dosis Ligera ({danioLigero} Daño · {duracionLigero}s)";
                case PillPowerMode.Sobrecarga: return $"Sobredosis ({danioSobrecarga} Daño · {duracionSobrecarga}s)";
                case PillPowerMode.Estandar:
                default: return $"Dosis Estándar ({danioEstandar} Daño · {duracionEstandar}s)";
            }
        }
    }

    private float powerEndsAt;
    private float meditationEndsAt;
    private float nightVisionEndsAt;
    private float relaxationEffectEndsAt;
    private float nightVisionBlend;
    private bool nightVisionAmbientSaved;
    private Color savedAmbientLight;
    private float savedAmbientIntensity;
    private Light nightVisionLight;
    private AnxietyManager anxiety;

    void Awake() { anxiety = GetComponent<AnxietyManager>(); }
    void OnEnable() { Instance = this; }
    void OnDisable()
    {
        RestoreNightVisionVisuals();
        if (Instance == this) Instance = null;
    }
    void OnDestroy() { RestoreNightVisionVisuals(); }

    public void CyclePowerMode()
    {
        int next = ((int)currentPowerMode + 1) % 3;
        SetPowerMode((PillPowerMode)next);
    }

    public void SetPowerMode(PillPowerMode mode)
    {
        currentPowerMode = mode;
        LastMessage = $"Modo de poder cambiado a: {CurrentModeName}";
        Debug.Log($"<b>[PlayerPowerState]</b> {LastMessage}");
    }

    public void Activate(float customDuration = -1f)
    {
        ActivatePill(PillType.Poder, customDuration);
    }

    public void ActivatePill(PillType pillType, float customDuration = -1f)
    {
        if (anxiety == null) anxiety = GetComponent<AnxietyManager>();
        if (anxiety == null || anxiety.isDead) return;

        float duracionEfectiva = customDuration > 0f ? customDuration : CurrentDuration;

        switch (pillType)
        {
            case PillType.Meditacion:
                anxiety.Calm(anxiety.maxAnxiety * 0.75f);
                meditationEndsAt = Time.time + Mathf.Max(5f, duracionEfectiva);
                LastMessage = $"Pastilla de Meditación: -75% ansiedad y 95% protección ({duracionEfectiva:0}s).";
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma("PASTILLA DE MEDITACIÓN: -75% Ansiedad · 95% Protección", new Color(0.25f, 0.9f, 1f));
                break;

            case PillType.Relajacion:
                anxiety.Calm(anxiety.maxAnxiety * 0.50f);
                anxiety.ClearPresumptiveTraumas();
                relaxationEffectEndsAt = Time.time + 12f;
                LastMessage = "Pastilla de Relajación: -50% ansiedad y fobias presuntivas eliminadas.";
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma("PASTILLA DE RELAJACIÓN: -50% Ansiedad · Fobias presuntivas curadas", new Color(0.95f, 0.85f, 0.35f));
                break;

            case PillType.Luz:
                anxiety.Calm(anxiety.maxAnxiety * 0.50f);
                float nvDuration = customDuration > 0f ? customDuration : duracionVisionNocturna;
                nightVisionEndsAt = Time.time + Mathf.Max(8f, nvDuration);
                LastMessage = $"Pastilla de Luz: -50% ansiedad y visión nocturna ({nvDuration:0}s).";
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma($"PASTILLA DE LUZ: -50% Ansiedad · Visión Nocturna ({nvDuration:0}s)", new Color(0.65f, 1f, 0.78f));
                break;

            case PillType.Poder:
            default:
                anxiety.Calm(anxiety.maxAnxiety * 0.50f);
                powerEndsAt = Time.time + Mathf.Max(0.1f, duracionEfectiva);
                LastMessage = $"¡Pastilla de Poder ({currentPowerMode})! -50% ansiedad y disparos habilitados ({duracionEfectiva:0}s).";
                if (AnxietyUI.Instance != null)
                    AnxietyUI.Instance.MostrarNotificacionTrauma($"PASTILLA DE PODER: -50% Ansiedad · Disparos habilitados ({duracionEfectiva:0}s)", new Color(0.25f, 1f, 0.55f));
                break;
        }
    }

    public void RegisterDefeat()
    {
        DefeatedEntities++;
        LastMessage = "Entidad neutralizada";
    }

    void Update()
    {
        UpdateNightVisionVisuals();

        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame || anxiety == null || anxiety.isDead) return;

        // --- CONTROLES DE CAMBIO DE MODO DE PODER ---
        if (Keyboard.current != null)
        {
            if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                CyclePowerMode();
            }
            else if (Keyboard.current.digit1Key.wasPressedThisFrame)
            {
                SetPowerMode(PillPowerMode.Ligero);
            }
            else if (Keyboard.current.digit2Key.wasPressedThisFrame)
            {
                SetPowerMode(PillPowerMode.Estandar);
            }
            else if (Keyboard.current.digit3Key.wasPressedThisFrame)
            {
                SetPowerMode(PillPowerMode.Sobrecarga);
            }
        }

        // --- INTERACCIÓN CON EL ENTORNO (TECLA E) ---
        if (Keyboard.current == null || !Keyboard.current.eKey.wasPressedThisFrame) return;

        Camera camera = Camera.main;
        if (camera == null) return;
        float cameraOffset = Vector3.Distance(camera.transform.position, transform.position);
        RaycastHit[] hits = Physics.SphereCastAll(camera.transform.position, 0.18f,
            camera.transform.forward, interactionDistance + cameraOffset, ~0, QueryTriggerInteraction.Collide);
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (hit.collider.transform.IsChildOf(transform)) continue;

            // 1. Recoger Pastilla
            CalmingPill pill = hit.collider.GetComponentInParent<CalmingPill>();
            if (pill != null)
            {
                if (Vector3.Distance(transform.position, pill.transform.position) <= interactionDistance + 0.5f)
                    pill.TryConsume(this);
                break;
            }

            // 1b. Acariciar (PET) a un Gatito Tétrico si no está hostil
            GatitoTetrico cat = hit.collider.GetComponentInParent<GatitoTetrico>();
            if (cat != null && !cat.IsHostile)
            {
                if (Vector3.Distance(transform.position, cat.transform.position) <= interactionDistance + 0.6f)
                    cat.TryPet(transform);
                break;
            }

            // 2. Atacar / Neutralizar Enemigo si tiene vida
            if (IsEmpowered)
            {
                EnemyHealth health = hit.collider.GetComponentInParent<EnemyHealth>();
                if (health != null && !health.IsDead)
                {
                    if (Vector3.Distance(transform.position, health.transform.position) <= interactionDistance + 0.8f)
                    {
                        health.TakeDamage(CurrentDamage, hit.point);
                        LastMessage = $"¡Impacto de poder! Infligiste {CurrentDamage} de daño.";
                        break;
                    }
                }

                // Fallbacks tradicionales si no tuviera EnemyHealth
                EnemyAIController enemy = hit.collider.GetComponentInParent<EnemyAIController>();
                if (enemy != null)
                {
                    TryDefeat(enemy);
                    break;
                }

                if (hit.collider != null && Vector3.Distance(transform.position, hit.collider.transform.position) <= interactionDistance + 0.8f)
                {
                    hit.collider.SendMessageUpwards("Defeat", SendMessageOptions.DontRequireReceiver);
                }
            }

            // Los volúmenes de habitaciones no bloquean la interacción; los muros sí.
            if (!hit.collider.isTrigger) break;
        }
    }

    public bool TryDefeat(EnemyAIController enemy)
    {
        if (!IsEmpowered || enemy == null || !enemy.IsVulnerable || !enemy.gameObject.activeInHierarchy) return false;
        if (Vector3.Distance(transform.position, enemy.transform.position) > interactionDistance + 0.8f) return false;

        EnemyHealth health = enemy.GetComponent<EnemyHealth>();
        if (health != null && !health.IsDead)
        {
            health.TakeDamage(CurrentDamage, enemy.transform.position);
            return health.IsDead;
        }

        enemy.Defeat();
        return true;
    }

    private float nextContactDamageTime;

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        if (!IsEmpowered || Time.time < nextContactDamageTime) return;

        EnemyHealth health = hit.collider.GetComponentInParent<EnemyHealth>();
        if (health != null && !health.IsDead)
        {
            nextContactDamageTime = Time.time + 0.35f;
            health.TakeDamage(CurrentDamage, hit.point);
            return;
        }

        EnemyAIController enemy = hit.collider.GetComponentInParent<EnemyAIController>();
        if (enemy != null)
        {
            nextContactDamageTime = Time.time + 0.35f;
            TryDefeat(enemy);
        }
    }

    private void UpdateNightVisionVisuals()
    {
        bool active = IsNightVisionActive;
        float target = active ? 1f : 0f;

        if (active && NightVisionRemainingTime < 3f)
        {
            // Parpadeo sutil en los últimos 3 segundos como aviso
            float flicker = 0.72f + 0.28f * Mathf.Sin(Time.time * 18f);
            target *= flicker;
        }

        float speed = active ? 5.5f : 3.5f;
        nightVisionBlend = Mathf.MoveTowards(nightVisionBlend, target, Time.deltaTime * speed);

        if (nightVisionBlend > 0.001f)
        {
            if (!nightVisionAmbientSaved)
            {
                savedAmbientLight = RenderSettings.ambientLight;
                savedAmbientIntensity = RenderSettings.ambientIntensity;
                nightVisionAmbientSaved = true;
            }

            Color nvAmbient = new Color(0.32f, 0.56f, 0.38f);
            RenderSettings.ambientLight = Color.Lerp(savedAmbientLight, nvAmbient, nightVisionBlend);
            RenderSettings.ambientIntensity = Mathf.Lerp(savedAmbientIntensity, Mathf.Max(savedAmbientIntensity, 1.35f), nightVisionBlend);

            if (nightVisionLight == null)
            {
                Camera cam = Camera.main;
                GameObject lightObj = new GameObject("NightVisionLight");
                lightObj.transform.SetParent(cam != null ? cam.transform : transform, false);
                lightObj.transform.localPosition = Vector3.zero;
                nightVisionLight = lightObj.AddComponent<Light>();
                nightVisionLight.type = LightType.Point;
                nightVisionLight.color = new Color(0.62f, 1f, 0.74f);
                nightVisionLight.range = 30f;
                nightVisionLight.shadows = LightShadows.None;
            }
            nightVisionLight.enabled = true;
            nightVisionLight.intensity = 4.6f * nightVisionBlend;
        }
        else if (nightVisionAmbientSaved || (nightVisionLight != null && nightVisionLight.enabled))
        {
            RestoreNightVisionVisuals();
        }
    }

    private void RestoreNightVisionVisuals()
    {
        if (nightVisionAmbientSaved)
        {
            RenderSettings.ambientLight = savedAmbientLight;
            RenderSettings.ambientIntensity = savedAmbientIntensity;
            nightVisionAmbientSaved = false;
        }
        if (nightVisionLight != null)
        {
            nightVisionLight.intensity = 0f;
            nightVisionLight.enabled = false;
        }
        nightVisionBlend = 0f;
    }
}
