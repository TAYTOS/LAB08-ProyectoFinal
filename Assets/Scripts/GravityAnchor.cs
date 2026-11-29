using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Objeto interactuable del entorno (Ancla Gravitatoria):
/// Permite al jugador cambiar la gravedad de forma ABSOLUTA a una dirección dada (targetOrientation)
/// al acercarse y presionar la tecla E. Muestra una flecha luminosa 3D apuntando hacia esa gravedad.
/// </summary>
public class GravityAnchor : MonoBehaviour
{
    public RoomGravityOrientation targetOrientation = RoomGravityOrientation.Normal;
    public float interactDistance = 3.8f;
    public float cooldownSeconds = 1.5f;

    private float nextUseTime = 0f;
    private bool playerInRange = false;
    private Transform arrowVisual;
    private Transform ringVisual;
    private Material glowMat;
    private static GUIStyle promptStyle;

    public static GravityAnchor Create(Vector3 position, RoomGravityOrientation targetOrient, Transform parent = null)
    {
        GameObject root = new GameObject($"AnclaGravitatoria_{targetOrient}");
        root.transform.SetParent(parent, false);
        root.transform.position = position;

        SphereCollider trigger = root.AddComponent<SphereCollider>();
        trigger.isTrigger = true;
        trigger.radius = 0.7f;

        GravityAnchor anchor = root.AddComponent<GravityAnchor>();
        anchor.targetOrientation = targetOrient;
        anchor.BuildVisuals();
        return anchor;
    }

    void BuildVisuals()
    {
        Color accent = GetAxisColor(targetOrientation);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
        glowMat = new Material(shader);
        if (glowMat.HasProperty("_BaseColor")) glowMat.SetColor("_BaseColor", accent);
        if (glowMat.HasProperty("_Color")) glowMat.color = accent;

        // Núcleo/anillo flotante
        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cube);
        ring.name = "AnchorCore";
        Destroy(ring.GetComponent<Collider>());
        ring.transform.SetParent(transform, false);
        ring.transform.localScale = new Vector3(0.42f, 0.42f, 0.42f);
        ring.GetComponent<Renderer>().sharedMaterial = glowMat;
        ringVisual = ring.transform;

        // Flecha 3D apuntando exactamente hacia la dirección de gravedad objetivo
        Vector3 gravDir = GravityEventManager.GetGravityVector(targetOrientation).normalized;
        GameObject arrowRoot = new GameObject("DirectionArrow");
        arrowRoot.transform.SetParent(transform, false);
        arrowRoot.transform.rotation = Quaternion.FromToRotation(Vector3.down, gravDir);
        arrowVisual = arrowRoot.transform;

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        Destroy(shaft.GetComponent<Collider>());
        shaft.transform.SetParent(arrowRoot.transform, false);
        shaft.transform.localPosition = Vector3.down * 0.42f;
        shaft.transform.localScale = new Vector3(0.11f, 0.36f, 0.11f);
        shaft.GetComponent<Renderer>().sharedMaterial = glowMat;

        GameObject tip = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Destroy(tip.GetComponent<Collider>());
        tip.transform.SetParent(arrowRoot.transform, false);
        tip.transform.localPosition = Vector3.down * 0.82f;
        tip.transform.localRotation = Quaternion.Euler(45f, 45f, 45f);
        tip.transform.localScale = new Vector3(0.24f, 0.24f, 0.24f);
        tip.GetComponent<Renderer>().sharedMaterial = glowMat;

        // Luz puntual sutil para identificar el ancla incluso en zonas oscuras
        GameObject lObj = new GameObject("AnchorLight");
        lObj.transform.SetParent(transform, false);
        Light l = lObj.AddComponent<Light>();
        l.type = LightType.Point;
        l.shadows = LightShadows.None;
        l.color = accent;
        l.intensity = 2.6f;
        l.range = 5.5f;
    }

    static Color GetAxisColor(RoomGravityOrientation orient)
    {
        switch (orient)
        {
            case RoomGravityOrientation.Izquierda:
            case RoomGravityOrientation.Derecha:
                return new Color(0.95f, 0.35f, 0.85f, 1f); // Magenta (eje X)
            case RoomGravityOrientation.Frente:
            case RoomGravityOrientation.Detras:
                return new Color(1f, 0.72f, 0.22f, 1f); // Ámbar (eje Z)
            case RoomGravityOrientation.DeCabeza:
            case RoomGravityOrientation.Normal:
            default:
                return new Color(0.25f, 0.92f, 1f, 1f); // Cian (eje Y)
        }
    }

    void OnDestroy()
    {
        if (glowMat != null) Destroy(glowMat);
    }

    void Update()
    {
        if (!ProceduralLevelGenerator.IsGravityChangeEnabled)
        {
            playerInRange = false;
            return;
        }
        if (Time.timeScale <= 0f) return;

        // Rotación sutil del núcleo y pulso de la flecha
        if (ringVisual != null)
            ringVisual.Rotate(new Vector3(35f, 55f, 25f) * Time.deltaTime, Space.Self);
        if (arrowVisual != null)
        {
            float bob = Mathf.Sin(Time.time * 3.5f) * 0.08f;
            arrowVisual.localPosition = GravityEventManager.GetGravityVector(targetOrientation).normalized * bob;
        }

        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc == null) { playerInRange = false; return; }

        float distSq = (spc.transform.position - transform.position).sqrMagnitude;
        playerInRange = distSq <= interactDistance * interactDistance;

        if (playerInRange && Time.time >= nextUseTime && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            nextUseTime = Time.time + cooldownSeconds;
            if (GravityEventManager.Instance != null)
            {
                GravityEventManager.Instance.TriggerAbsoluteGravityDirect(targetOrientation);
            }
            else
            {
                spc.SetGravityOrientation(targetOrientation);
            }
        }
    }

    void OnGUI()
    {
        if (!playerInRange || Time.timeScale <= 0f) return;
        if (promptStyle == null)
        {
            promptStyle = new GUIStyle(GUI.skin.box)
            {
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            promptStyle.normal.textColor = Color.white;
        }
        string dirName = GravityEventManager.GetDisplayName(targetOrientation);
        string msg = $"[E] Cambiar Gravedad (Absoluta) → {dirName}";
        float w = 420f, h = 34f;
        GUI.Box(new Rect((Screen.width - w) * 0.5f, Screen.height * 0.62f, w, h), msg, promptStyle);
    }
}
