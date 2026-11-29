using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum RoomGravityOrientation
{
    Normal,     // Abajo (-Y)
    DeCabeza,   // Arriba (+Y)
    Izquierda,  // Izquierda (-X)
    Derecha,    // Derecha (+X)
    Frente,     // Frente (+Z)
    Detras      // Detrás (-Z)
}

public enum GravityEventType
{
    AbsolutoEfectivo,       // 1 rotación inmediata y permanente
    AbsolutoCronometrado,   // Espera un tiempo y aplica 1 rotación permanente
    TemporalEfectivo,       // 1 rotación inmediata y cronometra la rotación inversa
    TemporalCronometrado,   // Espera un tiempo para aplicar la rotación y luego otro para la inversa
    AbsolutoMultiple        // Cronometra de 2 a 5 rotaciones separadas por 15-65 segundos
}

/// <summary>
/// Gestiona las 5 modalidades de eventos de cambio de orientación gravitatoria en las 6 direcciones cardinales.
/// </summary>
public class GravityEventManager : MonoBehaviour
{
    public static GravityEventManager Instance { get; private set; }
    public static event System.Action<RoomGravityOrientation, GravityEventType> OnGravityChanged;

    [Header("Configuración de Eventos de Gravedad")]
    [Tooltip("Si está desactivado, los eventos solo se programan al usar paneles (keynotes) o manualmente con K.")]
    public bool enableRandomGravityEvents = false;
    public float minEventInterval = 35f;
    public float maxEventInterval = 60f;
    public float warningDuration = 3.5f;
    public float temporalEventDuration = 16f;
    public float multipleMinSpacing = 15f;
    public float multipleMaxSpacing = 65f;
    public float worldGravityStrength = 9.81f;

    [Header("Control Manual (Pruebas)")]
    [Tooltip("K: evento aleatorio de los 5 modos | Shift+K: Absoluto Múltiple")]
    public Key manualTriggerKey = Key.K;

    public RoomGravityOrientation CurrentOrientation { get; private set; } = RoomGravityOrientation.Normal;
    public RoomGravityOrientation BaseOrientation { get; private set; } = RoomGravityOrientation.Normal;
    public GravityEventType ActiveEventType { get; private set; } = GravityEventType.AbsolutoEfectivo;
    public GravityEventType PendingEventType { get; private set; } = GravityEventType.TemporalCronometrado;

    public bool IsTemporalActive { get; private set; }
    public bool IsGravityAltered => CurrentOrientation != RoomGravityOrientation.Normal;
    public bool IsWarningActive { get; private set; }
    public float WarningCountdown { get; private set; }
    public float RemainingEventTime { get; private set; }
    public int QueuedMultipleRotations => multipleQueue.Count;
    public float NextMultipleRotationIn => multipleQueue.Count > 0 ? Mathf.Max(0f, nextMultipleTimer) : 0f;

    private float nextEventTimer;
    private RoomGravityOrientation pendingOrientation = RoomGravityOrientation.Normal;
    private readonly Queue<RoomGravityOrientation> multipleQueue = new Queue<RoomGravityOrientation>();
    private float nextMultipleTimer = 0f;

    public static Vector3 GetGravityVector(RoomGravityOrientation orientation)
    {
        switch (orientation)
        {
            case RoomGravityOrientation.DeCabeza: return Vector3.up;
            case RoomGravityOrientation.Izquierda: return Vector3.left;
            case RoomGravityOrientation.Derecha: return Vector3.right;
            case RoomGravityOrientation.Frente: return Vector3.forward;
            case RoomGravityOrientation.Detras: return Vector3.back;
            case RoomGravityOrientation.Normal:
            default: return Vector3.down;
        }
    }

    public static string GetDisplayName(RoomGravityOrientation orientation)
    {
        switch (orientation)
        {
            case RoomGravityOrientation.DeCabeza: return "DE CABEZA (TECHO)";
            case RoomGravityOrientation.Izquierda: return "PARED IZQUIERDA";
            case RoomGravityOrientation.Derecha: return "PARED DERECHA";
            case RoomGravityOrientation.Frente: return "PARED FRONTAL";
            case RoomGravityOrientation.Detras: return "PARED TRASERA";
            case RoomGravityOrientation.Normal:
            default: return "NORMAL";
        }
    }

    public static string GetEventTypeName(GravityEventType type)
    {
        switch (type)
        {
            case GravityEventType.AbsolutoEfectivo: return "ABSOLUTO EFECTIVO";
            case GravityEventType.AbsolutoCronometrado: return "ABSOLUTO CRONOMETRADO";
            case GravityEventType.TemporalEfectivo: return "TEMPORAL EFECTIVO";
            case GravityEventType.TemporalCronometrado: return "TEMPORAL CRONOMETRADO";
            case GravityEventType.AbsolutoMultiple: return "ABSOLUTO MÚLTIPLE";
            default: return "GRAVEDAD";
        }
    }

    public static RoomGravityOrientation GetRandomOrientation(RoomGravityOrientation exclude)
    {
        int pick = Random.Range(0, 5);
        int excludeIdx = (int)exclude;
        if (pick >= excludeIdx) pick++;
        return (RoomGravityOrientation)pick;
    }

    void Awake()
    {
        Instance = this;
        BaseOrientation = RoomGravityOrientation.Normal;
        CurrentOrientation = RoomGravityOrientation.Normal;
        IsTemporalActive = false;
        multipleQueue.Clear();
        ScheduleNextEvent();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Physics.gravity = new Vector3(0f, -worldGravityStrength, 0f);
    }

    void ScheduleNextEvent()
    {
        nextEventTimer = Random.Range(Mathf.Max(10f, minEventInterval), Mathf.Max(minEventInterval + 2f, maxEventInterval));
    }

    void Update()
    {
        if (!ProceduralLevelGenerator.IsGravityChangeEnabled) return;
        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame) return;

        // Activación manual con K (cualquiera de los 5 modos) o Shift+K (Absoluto Múltiple)
        if (Keyboard.current != null && Keyboard.current[manualTriggerKey].wasPressedThisFrame)
        {
            bool forceMultiple = Keyboard.current.leftShiftKey.isPressed || Keyboard.current.rightShiftKey.isPressed;
            GravityEventType chosen = forceMultiple
                ? GravityEventType.AbsolutoMultiple
                : (GravityEventType)Random.Range(0, 5);
            StartGravityEvent(chosen);
            return;
        }

        // 1. Procesar cola de Absoluto Múltiple (2 a 5 rotaciones separadas por 15-65s)
        if (multipleQueue.Count > 0)
        {
            nextMultipleTimer -= Time.deltaTime;
            if (nextMultipleTimer <= 0f)
            {
                RoomGravityOrientation nextDir = multipleQueue.Dequeue();
                ApplyAbsoluteRotation(nextDir, GravityEventType.AbsolutoMultiple, multipleQueue.Count);
                if (multipleQueue.Count > 0)
                {
                    nextMultipleTimer = Random.Range(multipleMinSpacing, multipleMaxSpacing);
                }
                else
                {
                    ScheduleNextEvent();
                }
            }
            return;
        }

        // 2. Procesar cuenta regresiva de eventos Cronometrados (Absoluto o Temporal)
        if (IsWarningActive)
        {
            WarningCountdown -= Time.deltaTime;
            if (WarningCountdown <= 0f)
            {
                IsWarningActive = false;
                if (PendingEventType == GravityEventType.AbsolutoCronometrado)
                {
                    ApplyAbsoluteRotation(pendingOrientation, GravityEventType.AbsolutoCronometrado, 0);
                    ScheduleNextEvent();
                }
                else
                {
                    ApplyTemporalRotation(pendingOrientation, GravityEventType.TemporalCronometrado);
                }
            }
            return;
        }

        // 3. Procesar cuenta regresiva de rotación inversa en eventos Temporales
        if (IsTemporalActive)
        {
            RemainingEventTime -= Time.deltaTime;
            if (RemainingEventTime <= 0f)
            {
                IsTemporalActive = false;
                RemainingEventTime = 0f;
                RestoreToBaseOrientation();
                ScheduleNextEvent();
            }
            return;
        }

        if (!enableRandomGravityEvents) return;

        // 4. Esperar siguiente evento aleatorio automático (solo si enableRandomGravityEvents está activo)
        nextEventTimer -= Time.deltaTime;
        if (nextEventTimer <= 0f)
        {
            GravityEventType nextType = (GravityEventType)Random.Range(0, 5);
            StartGravityEvent(nextType);
        }
    }

    public void StartGravityEvent(GravityEventType eventType)
    {
        if (!ProceduralLevelGenerator.IsGravityChangeEnabled) return;
        IsWarningActive = false;
        IsTemporalActive = false;
        multipleQueue.Clear();

        RoomGravityOrientation target = GetRandomOrientation(CurrentOrientation);

        switch (eventType)
        {
            case GravityEventType.AbsolutoEfectivo:
                ApplyAbsoluteRotation(target, GravityEventType.AbsolutoEfectivo, 0);
                ScheduleNextEvent();
                break;

            case GravityEventType.AbsolutoCronometrado:
                BeginTimedWarning(target, GravityEventType.AbsolutoCronometrado);
                break;

            case GravityEventType.TemporalEfectivo:
                ApplyTemporalRotation(target, GravityEventType.TemporalEfectivo);
                break;

            case GravityEventType.TemporalCronometrado:
                BeginTimedWarning(target, GravityEventType.TemporalCronometrado);
                break;

            case GravityEventType.AbsolutoMultiple:
                int count = Random.Range(2, 6); // 2 a 5 rotaciones
                RoomGravityOrientation prev = CurrentOrientation;
                for (int i = 0; i < count; i++)
                {
                    RoomGravityOrientation step = GetRandomOrientation(prev);
                    multipleQueue.Enqueue(step);
                    prev = step;
                }
                ActiveEventType = GravityEventType.AbsolutoMultiple;
                nextMultipleTimer = Random.Range(Mathf.Min(5f, warningDuration), warningDuration + 2f);
                if (AnxietyUI.Instance != null)
                {
                    AnxietyUI.Instance.MostrarNotificacionTrauma(
                        $"¡SECUENCIA GRAVITATORIA MÚLTIPLE DETECTADA ({count} rotaciones programadas)!",
                        new Color(1f, 0.35f, 0.85f));
                }
                break;
        }
    }

    void BeginTimedWarning(RoomGravityOrientation target, GravityEventType type)
    {
        pendingOrientation = target;
        PendingEventType = type;
        IsWarningActive = true;
        WarningCountdown = Mathf.Max(1f, warningDuration);

        if (AnxietyUI.Instance != null)
        {
            Color col = type == GravityEventType.AbsolutoCronometrado
                ? new Color(1f, 0.45f, 0.72f)
                : new Color(0.55f, 0.82f, 1f);
            AnxietyUI.Instance.MostrarNotificacionTrauma(
                $"¡{GetEventTypeName(type)} EN {WarningCountdown:0}s → {GetDisplayName(target)}!",
                col);
        }
    }

    void ApplyAbsoluteRotation(RoomGravityOrientation orientation, GravityEventType type, int remainingInQueue)
    {
        CurrentOrientation = orientation;
        BaseOrientation = orientation;
        ActiveEventType = type;
        IsTemporalActive = false;
        RemainingEventTime = 0f;
        ApplyPhysicsAndPlayer(orientation);

        if (AnxietyUI.Instance != null)
        {
            string extra = remainingInQueue > 0 ? $" · ({remainingInQueue} pendientes)" : " (PERMANENTE)";
            AnxietyUI.Instance.MostrarNotificacionTrauma(
                $"¡{GetEventTypeName(type)}: {GetDisplayName(orientation)}!{extra}",
                new Color(1f, 0.35f, 0.68f));
        }
    }

    void ApplyTemporalRotation(RoomGravityOrientation orientation, GravityEventType type)
    {
        CurrentOrientation = orientation;
        ActiveEventType = type;
        IsTemporalActive = true;
        RemainingEventTime = Mathf.Max(4f, temporalEventDuration);
        ApplyPhysicsAndPlayer(orientation);

        if (AnxietyUI.Instance != null)
        {
            AnxietyUI.Instance.MostrarNotificacionTrauma(
                $"¡{GetEventTypeName(type)}: {GetDisplayName(orientation)} ({RemainingEventTime:0}s)!",
                new Color(0.65f, 0.58f, 1f));
        }
    }

    void RestoreToBaseOrientation()
    {
        CurrentOrientation = BaseOrientation;
        ActiveEventType = GravityEventType.AbsolutoEfectivo;
        ApplyPhysicsAndPlayer(BaseOrientation);

        if (AnxietyUI.Instance != null)
        {
            string msg = BaseOrientation == RoomGravityOrientation.Normal
                ? "Rotación inversa aplicada · Gravedad restaurada a Normal."
                : $"Rotación inversa aplicada · Volviendo a {GetDisplayName(BaseOrientation)}.";
            AnxietyUI.Instance.MostrarNotificacionTrauma(msg, new Color(0.4f, 0.95f, 0.65f));
        }
    }

    public void TriggerAbsoluteGravityDirect(RoomGravityOrientation orientation)
    {
        IsWarningActive = false;
        IsTemporalActive = false;
        RemainingEventTime = 0f;
        multipleQueue.Clear();
        ApplyAbsoluteRotation(orientation, GravityEventType.AbsolutoEfectivo, 0);
    }

    public void SetBaseOrientationSilent(RoomGravityOrientation orientation)
    {
        IsWarningActive = false;
        IsTemporalActive = false;
        RemainingEventTime = 0f;
        multipleQueue.Clear();
        CurrentOrientation = orientation;
        BaseOrientation = orientation;
        ActiveEventType = GravityEventType.AbsolutoEfectivo;
        ApplyPhysicsAndPlayer(orientation, true);
    }

    void ApplyPhysicsAndPlayer(RoomGravityOrientation orientation, bool immediate = false)
    {
        Physics.gravity = GetGravityVector(orientation) * worldGravityStrength;
        if (SimplePlayerController.Instance != null)
        {
            SimplePlayerController.Instance.SetGravityOrientation(orientation, immediate);
        }
        OnGravityChanged?.Invoke(orientation, ActiveEventType);
    }
}
