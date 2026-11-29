using UnityEngine;

public class AudioManager : MonoBehaviour
{
    public static AudioManager Instancia;

    [Header("Música de Fondo (Dinámica por Ansiedad)")]
    [Tooltip("Clip de audio para la música ambiental de fondo.")]
    public AudioClip musicaFondoClip;
    [Range(0f, 0.7f)]
    [Tooltip("Volumen de la música ambiental cuando el jugador está tranquilo.")]
    public float volumenMinMusicaFondo = 0.4f;
    [Range(0f, 1f)]
    [Tooltip("Volumen máximo de la música cuando la ansiedad llega al límite.")]
    public float volumenMusicaFondo = 0.95f;

    [Header("Efecto de Latidos por Ansiedad")]
    [Tooltip("Clip de audio con los latidos del corazón del jugador.")]
    public AudioClip latidosClip;
    [Tooltip("Nivel de ansiedad (0-100) en el que comienzan a escucharse los latidos.")]
    public float umbralLatidos = 30f;
    [Range(0f, 1f)]
    public float volumenMaxLatidos = 0.95f;
    [Range(0.8f, 2.0f)]
    public float pitchMinLatidos = 0.9f;
    [Range(0.8f, 2.5f)]
    public float pitchMaxLatidos = 1.6f;

    [Header("Referencias")]
    public AnxietyManager anxietyManager;

    private AudioSource bgmSource;
    private AudioSource latidosSource;

    void Awake()
    {
        if (Instancia == null)
        {
            Instancia = this;
        }
        else if (Instancia != this)
        {
            Destroy(gameObject);
            return;
        }
    }

    void Start()
    {
        // Si no se asignó AnxietyManager, buscarlo en la escena
        if (anxietyManager == null)
        {
            anxietyManager = FindObjectOfType<AnxietyManager>();
        }

        SetupAudioSources();
    }

    void SetupAudioSources()
    {
        // 1. Configurar AudioSource para la música ambiental
        bgmSource = gameObject.AddComponent<AudioSource>();
        bgmSource.clip = musicaFondoClip;
        bgmSource.loop = true;
        bgmSource.playOnAwake = false;
        bgmSource.volume = volumenMinMusicaFondo;

        if (musicaFondoClip != null)
        {
            bgmSource.Play();
        }

        // 2. Configurar AudioSource para los Latidos
        latidosSource = gameObject.AddComponent<AudioSource>();
        latidosSource.clip = latidosClip;
        latidosSource.loop = true;
        latidosSource.playOnAwake = false;
        latidosSource.volume = 0f;
        latidosSource.pitch = pitchMinLatidos;

        if (PlayerPrefs.HasKey(GameSettings.VolumeKey))
        {
            AudioListener.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(GameSettings.VolumeKey, 1f));
        }
    }

    void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    void Update()
    {
        if (Time.timeScale <= 0f || GameIntroductionUI.IsOpen)
        {
            if (bgmSource != null && bgmSource.isPlaying) bgmSource.Pause();
            if (latidosSource != null && latidosSource.isPlaying) latidosSource.Pause();
            return;
        }
        if (bgmSource != null && !bgmSource.isPlaying) bgmSource.UnPause();
        if (latidosSource != null && latidosSource.time > 0f && !latidosSource.isPlaying && anxietyManager != null && anxietyManager.currentAnxiety >= umbralLatidos)
        {
            latidosSource.UnPause();
        }

        // Si no se encontró AnxietyManager durante el Start, usar singleton sin buscar en escena
        if (anxietyManager == null)
        {
            anxietyManager = AnxietyManager.Instance;
            if (anxietyManager == null)
            {
                if (bgmSource != null)
                    bgmSource.volume = Mathf.Lerp(bgmSource.volume, volumenMinMusicaFondo, Time.deltaTime * 2f);
                return;
            }
        }

        ActualizarMusicaPorAnsiedad();
        ActualizarLatidosPorAnsiedad();
    }

    void ActualizarMusicaPorAnsiedad()
    {
        if (bgmSource == null) return;
        float maxAnx = anxietyManager.maxAnxiety > 0f ? anxietyManager.maxAnxiety : 100f;
        float ratio = Mathf.Clamp01(anxietyManager.currentAnxiety / maxAnx);
        float curva = Mathf.Pow(ratio, 1.35f); // Muy bajita en calma, sube progresivamente con la ansiedad
        float targetVol = Mathf.Lerp(volumenMinMusicaFondo, Mathf.Max(volumenMinMusicaFondo, volumenMusicaFondo), curva);
        bgmSource.volume = Mathf.Lerp(bgmSource.volume, targetVol, Time.deltaTime * 2.5f);
    }

    void ActualizarLatidosPorAnsiedad()
    {
        float anxiety = anxietyManager.currentAnxiety;
        float maxAnxiety = anxietyManager.maxAnxiety;

        if (anxiety >= umbralLatidos)
        {
            // Iniciar reproducción si no está sonando
            if (!latidosSource.isPlaying && latidosClip != null)
            {
                latidosSource.Play();
            }

            // Normalizar intensidad entre umbral (0.0) y ansiedad máxima (1.0)
            float t = Mathf.InverseLerp(umbralLatidos, maxAnxiety, anxiety);

            // Calcular volumen y pitch objetivo
            float targetVolume = Mathf.Lerp(0.1f, volumenMaxLatidos, t);
            float targetPitch = Mathf.Lerp(pitchMinLatidos, pitchMaxLatidos, t);

            // Suavizar la transición del audio
            latidosSource.volume = Mathf.Lerp(latidosSource.volume, targetVolume, Time.deltaTime * 3f);
            latidosSource.pitch = Mathf.Lerp(latidosSource.pitch, targetPitch, Time.deltaTime * 3f);
        }
        else
        {
            // Reducir suavemente el volumen si la ansiedad cae por debajo del umbral
            if (latidosSource.isPlaying)
            {
                latidosSource.volume = Mathf.Lerp(latidosSource.volume, 0f, Time.deltaTime * 3f);
                if (latidosSource.volume <= 0.01f)
                {
                    latidosSource.Stop();
                }
            }
        }
    }

    // Métodos públicos auxiliares
    public void CambiarMusicaFondo(AudioClip nuevaMusica)
    {
        musicaFondoClip = nuevaMusica;
        if (bgmSource != null)
        {
            bgmSource.Stop();
            bgmSource.clip = nuevaMusica;
            if (nuevaMusica != null)
            {
                bgmSource.Play();
            }
        }
    }
}
