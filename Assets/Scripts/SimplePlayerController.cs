using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
public class SimplePlayerController : MonoBehaviour
{
    [Header("Movimiento")]
    public float walkSpeed = 5f;
    public float sprintSpeed = 8f;
    public float gravity = -30f;

    [Header("Salto y Físicas")]
    public float jumpHeight = 1.65f;
    public float fallGravityMultiplier = 1.65f;
    public float coyoteTime = 0.16f;
    public float jumpBufferTime = 0.16f;
    public LayerMask groundCheckLayers = ~0;

    [Header("Escalada en Pared")]
    public float maxClimbDuration = 3f;
    public float climbSpeed = 3.2f;
    public float climbStrafeSpeed = 2.2f;
    public float wallCheckDistance = 0.65f;
    public float climbAnxietyCostPerSecond = 14f;
    public LayerMask climbableLayers = ~0;

    private float coyoteCounter = 0f;
    private float jumpBufferCounter = 0f;
    private bool isJumping = false;
    private float climbTimeRemaining = 3f;
    private Vector3 currentWallNormal;
    private float spaceHoldTime = 0f;
    private float mantleTimer = 0f;
    private Vector3 mantleForwardDir;

    public bool IsClimbing { get; private set; }
    public float ClimbTimeRemaining => climbTimeRemaining;
    public float MaxClimbDuration => maxClimbDuration;

    [Header("Cámara (Mirar con el Mouse)")]
    public float mouseSensitivity = GameSettings.DefaultMouseSensitivity;
    public Transform playerCamera;
    
    [Header("Cámara 3ra Persona")]
    public bool isThirdPerson = false;
    public float cameraDistance = 3.5f;
    public float cameraHeight = 1.5f;
    public Vector3 cameraOffset = new Vector3(0.5f, 0f, 0f); // Offset lateral (ej. sobre el hombro)
    
    private Transform cameraPivot;
    private CharacterController controller;
    private float normalControllerHeight = 2f;
    private float verticalRotation = 0f;
    private float yawAngle = 0f;
    private Vector3 gravityDirection = Vector3.down;
    private Quaternion gravityBasis = Quaternion.identity;
    private Quaternion targetGravityBasis = Quaternion.identity;
    private Vector3 velocity;
    private Light flashlight;
    private Vector3 lastSafePosition;

    [Header("Esfuerzo Persistente e Hiperventilación")]
    public float sprintEffortThreshold = 6.5f;
    public float sprintAnxietyPerSecond = 3.5f;
    public float hyperventilationThreshold = 0.6f;

    private float continuousSprintTime = 0f;
    private bool wasGroundedLastFrame = true;
    private float airborneTime = 0f;
    private float shakeTimer = 0f;
    private float shakeIntensity = 0f;
    private float baseCameraFov = 60f;
    private Vector3 baseCameraLocalPos = Vector3.zero;
    private bool baseCameraCaptured = false;

    public void AddCameraShake(float intensity, float duration)
    {
        shakeIntensity = Mathf.Max(shakeIntensity, intensity);
        shakeTimer = Mathf.Max(shakeTimer, duration);
    }

    public void ApplyExternalPush(Vector3 pushVelocity)
    {
        if (SafeRoomProtection.ProtectsPlayer) return;
        velocity += pushVelocity;
        if (controller != null && controller.enabled)
        {
            controller.Move(pushVelocity * 0.14f);
        }
    }

    public Vector3 CurrentGravityDirection => gravityDirection;
    public Vector3 CurrentUpDirection => -gravityDirection;
    public bool IsSprintFatigued => continuousSprintTime >= sprintEffortThreshold;
    public bool IsFlashlightOn => flashlight != null && flashlight.enabled;
    public Transform FlashlightTransform => flashlight != null ? flashlight.transform : playerCamera;
    public static SimplePlayerController Instance { get; private set; }

    void Awake()
    {
        Instance = this;
        lastSafePosition = transform.position;
        mouseSensitivity = GameSettings.MouseSensitivity;
        isThirdPerson = false; // Forzar a primera persona por defecto
        
        // 1. Configuración Automática del Controlador y Físicas
        controller = GetComponent<CharacterController>();
        normalControllerHeight = controller.height;
        yawAngle = transform.eulerAngles.y;
        controller.slopeLimit = 55f;
        controller.stepOffset = 0.5f;
        controller.skinWidth = 0.08f;
        controller.minMoveDistance = 0f;

        // Evitar conflictos con Rigidbody dinámico si existe en el objeto
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
        
        // 2. Configuración Automática de la Cámara
        if (playerCamera == null)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null && mainCam.transform.parent == transform)
            {
                playerCamera = mainCam.transform;
            }
            else
            {
                // Creamos un pivote para la cámara para manejar la rotación vertical independientemente
                GameObject pivotObj = new GameObject("CameraPivot");
                pivotObj.transform.SetParent(transform);
                pivotObj.transform.localPosition = isThirdPerson ? new Vector3(0, cameraHeight, 0) : new Vector3(0, 0.6f, 0);
                cameraPivot = pivotObj.transform;

                // Si no tiene cámara hija, le creamos una automáticamente atada al pivote
                GameObject camObj = new GameObject("PlayerCamera");
                camObj.transform.SetParent(cameraPivot);
                
                if (isThirdPerson)
                {
                    // Posicionamos la cámara atrás y con el offset deseado
                    camObj.transform.localPosition = new Vector3(cameraOffset.x, cameraOffset.y, -cameraDistance);
                }
                else
                {
                    // Primera persona
                    camObj.transform.localPosition = Vector3.zero;
                }
                
                Camera cam = camObj.AddComponent<Camera>();
                cam.tag = "MainCamera";
                playerCamera = camObj.transform;
            }
        }

        // 3. Configuración Automática de Tags y Mecánicas de Ansiedad
        if (!gameObject.CompareTag("Player"))
        {
            gameObject.tag = "Player";
        }
        
        if (GetComponent<AnxietyManager>() == null)
        {
            gameObject.AddComponent<AnxietyManager>();
        }

        // 4. Configurar Linterna
        GameObject flashObj = new GameObject("Flashlight");
        flashObj.transform.SetParent(playerCamera);
        flashObj.transform.localPosition = Vector3.zero;
        flashObj.transform.localRotation = Quaternion.identity;
        
        flashlight = flashObj.AddComponent<Light>();
        flashlight.type = LightType.Spot;
        flashlight.range = 80f;
        flashlight.spotAngle = 75f;
        flashlight.intensity = 6f;
        flashlight.color = new Color(0.9f, 0.95f, 1f); // Luz blanca/fría
        flashlight.enabled = false; // Empieza apagada

        // Ocultar y bloquear el cursor
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        // Si el juego está en pausa, no procesar movimiento ni rotación de cámara
        if (Time.timeScale <= 0f || OptionsMenuUI.IsOpen || GameIntroductionUI.IsOpen
            || OptionsMenuUI.EscapeConsumedThisFrame) return;

        Look();
        Move();

        // 1. Red de seguridad contra caídas fuera del mapa (Void Fallback)
        if (transform.position.y < -15f)
        {
            RespawnAtSafePosition();
        }
        else if (controller != null && controller.isGrounded && transform.position.y >= -1.0f)
        {
            lastSafePosition = transform.position;
        }
        
        // Alternar linterna
        if (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
        {
            flashlight.enabled = !flashlight.enabled;
        }

        // Alternar perspectiva (1ra / 3ra persona)
        if (Keyboard.current != null && Keyboard.current.vKey.wasPressedThisFrame)
        {
            TogglePerspective();
        }
    }

    void OnEnable()
    {
        mouseSensitivity = GameSettings.MouseSensitivity;
        GameSettings.SensitivityChanged += ApplyMouseSensitivity;
    }

    void OnDisable() { GameSettings.SensitivityChanged -= ApplyMouseSensitivity; }
    void ApplyMouseSensitivity(float value) { mouseSensitivity = value; }

    void TogglePerspective()
    {
        isThirdPerson = !isThirdPerson;
        
        if (cameraPivot != null && playerCamera != null)
        {
            // Ajustar altura del pivote
            cameraPivot.localPosition = isThirdPerson ? new Vector3(0, cameraHeight, 0) : new Vector3(0, 0.6f, 0);
            
            // Ajustar posición de la cámara relativa al pivote
            if (isThirdPerson)
            {
                playerCamera.localPosition = new Vector3(cameraOffset.x, cameraOffset.y, -cameraDistance);
            }
            else
            {
                playerCamera.localPosition = Vector3.zero;
            }
        }
    }

    public void SetGravityOrientation(RoomGravityOrientation orientation, bool immediate = false)
    {
        gravityDirection = GravityEventManager.GetGravityVector(orientation);
        Vector3 targetUp = -gravityDirection;
        if (orientation == RoomGravityOrientation.DeCabeza)
        {
            targetGravityBasis = Quaternion.AngleAxis(180f, Vector3.forward);
        }
        else if (orientation == RoomGravityOrientation.Normal)
        {
            targetGravityBasis = Quaternion.identity;
        }
        else
        {
            targetGravityBasis = Quaternion.FromToRotation(Vector3.up, targetUp);
        }

        if (immediate)
        {
            gravityBasis = targetGravityBasis;
            verticalRotation = 0f;
            transform.rotation = gravityBasis * Quaternion.Euler(0f, yawAngle, 0f);
            if (cameraPivot != null) cameraPivot.localRotation = Quaternion.identity;
            velocity = Vector3.zero;
        }

        // En gravedad lateral, usar cápsula esférica (height = radius * 2) para evitar enganches en paredes/techos
        if (controller != null)
        {
            bool isSideways = Mathf.Abs(gravityDirection.y) < 0.5f;
            controller.height = isSideways ? Mathf.Max(0.8f, controller.radius * 2f) : normalControllerHeight;
        }

        IsClimbing = false;
        mantleTimer = 0f;
        isJumping = false;
        velocity = gravityDirection * 2f;
    }

    void Look()
    {
        // Interpolar suavemente la base de orientación hacia la gravedad activa
        gravityBasis = Quaternion.Slerp(gravityBasis, targetGravityBasis, Time.deltaTime * 6f);

        // Usar el Nuevo Sistema de Input para el Mouse
        if (Mouse.current != null)
        {
            float mouseX = Mouse.current.delta.x.ReadValue() * mouseSensitivity;
            float mouseY = Mouse.current.delta.y.ReadValue() * mouseSensitivity;
            yawAngle += mouseX;
            verticalRotation = Mathf.Clamp(verticalRotation - mouseY, -85f, 85f);
        }

        transform.rotation = gravityBasis * Quaternion.Euler(0f, yawAngle, 0f);

        if (cameraPivot != null)
        {
            cameraPivot.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
        }
        else if (playerCamera != null)
        {
            playerCamera.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
        }

        ApplyHyperventilationAndShake();
    }

    void ApplyHyperventilationAndShake()
    {
        if (playerCamera == null) return;
        Camera cam = playerCamera.GetComponent<Camera>();
        if (!baseCameraCaptured)
        {
            baseCameraLocalPos = playerCamera.localPosition;
            if (cam != null) baseCameraFov = cam.fieldOfView;
            baseCameraCaptured = true;
        }

        Vector3 offset = Vector3.zero;
        float targetFov = baseCameraFov;

        // 1. Hiperventilación por ansiedad alta (>= 60%)
        if (AnxietyManager.Instance != null && AnxietyManager.Instance.maxAnxiety > 0f && !AnxietyManager.Instance.isDead)
        {
            float ratio = AnxietyManager.Instance.currentAnxiety / AnxietyManager.Instance.maxAnxiety;
            if (ratio >= hyperventilationThreshold)
            {
                float t = Mathf.InverseLerp(hyperventilationThreshold, 1f, ratio);
                float breathFreq = Mathf.Lerp(4.5f, 9.5f, t);
                float breath = Mathf.Sin(Time.time * breathFreq);
                offset.y += breath * Mathf.Lerp(0.015f, 0.045f, t);
                offset.x += Mathf.Cos(Time.time * breathFreq * 0.5f) * Mathf.Lerp(0.008f, 0.025f, t);
                targetFov = baseCameraFov + breath * Mathf.Lerp(1.5f, 4.5f, t);
            }
        }

        // 2. Temblores / Terremotos (Camera Shake)
        if (shakeTimer > 0f)
        {
            shakeTimer -= Time.deltaTime;
            float mag = shakeIntensity * Mathf.Clamp01(shakeTimer + 0.25f);
            offset += Random.insideUnitSphere * mag;
            if (shakeTimer <= 0f) shakeIntensity = 0f;
        }

        playerCamera.localPosition = Vector3.Lerp(playerCamera.localPosition, baseCameraLocalPos + offset, Time.deltaTime * 18f);
        if (cam != null)
        {
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, Time.deltaTime * 8f);
        }
    }

    void Move()
    {
        // Obtener input del teclado manualmente (soporta nuevo Input System y clásico)
        float x = 0f;
        float z = 0f;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.dKey.isPressed) x += 1f;
            if (Keyboard.current.aKey.isPressed) x -= 1f;
            if (Keyboard.current.wKey.isPressed) z += 1f;
            if (Keyboard.current.sKey.isPressed) z -= 1f;
        }
        else
        {
            x = Input.GetAxisRaw("Horizontal");
            z = Input.GetAxisRaw("Vertical");
        }

        // Determinar velocidad
        bool isSprinting = (Keyboard.current != null && Keyboard.current.shiftKey.isPressed) || Input.GetKey(KeyCode.LeftShift);
        float currentSpeed = isSprinting ? sprintSpeed : walkSpeed;

        // Mover en la dirección a la que miramos
        Vector3 move = transform.right * x + transform.forward * z;
        if (move.sqrMagnitude > 1f) move.Normalize();

        // Esfuerzo persistente al correr continuamente aumenta la ansiedad
        if (isSprinting && move.sqrMagnitude > 0.1f)
        {
            continuousSprintTime += Time.deltaTime;
            if (continuousSprintTime >= sprintEffortThreshold && AnxietyManager.Instance != null && sprintAnxietyPerSecond > 0f)
            {
                AnxietyManager.Instance.AddAnxiety(sprintAnxietyPerSecond * Time.deltaTime);
            }
        }
        else
        {
            continuousSprintTime = Mathf.Max(0f, continuousSprintTime - Time.deltaTime * 1.5f);
        }

        Vector3 upDir = -gravityDirection;
        float gravMag = Mathf.Abs(gravity);
        float gravSpeed = Vector3.Dot(velocity, gravityDirection); // > 0 cayendo hacia gravityDirection

        // Comprobación de superficie de apoyo en la dirección de gravedad activa (soporta las 6 orientaciones)
        bool isGrounded = (gravityDirection == Vector3.down && controller.isGrounded);
        if (!isGrounded && gravSpeed >= -0.1f)
        {
            Vector3 sphereOrigin = transform.position + upDir * 0.15f;
            float checkDist = (controller.height * 0.5f) + 0.18f;
            float checkRadius = Mathf.Max(0.22f, controller.radius * 0.85f);
            if (Physics.SphereCast(sphereOrigin, checkRadius, gravityDirection, out RaycastHit hit, checkDist, groundCheckLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.transform != transform && !hit.transform.IsChildOf(transform)
                    && Vector3.Angle(hit.normal, upDir) <= controller.slopeLimit)
                {
                    isGrounded = true;
                }
            }
        }

        if (isGrounded)
        {
            coyoteCounter = coyoteTime;
            isJumping = false;
            climbTimeRemaining = maxClimbDuration;
            if (gravSpeed > 0f)
            {
                velocity = gravityDirection * 3.5f; // Mantener pegado a la superficie de apoyo actual
            }
        }
        else
        {
            coyoteCounter -= Time.deltaTime;
        }

        // Buffer de entrada de salto / escalada (Espacio)
        bool jumpPressed = (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame) || Input.GetKeyDown(KeyCode.Space);
        bool jumpHeld = (Keyboard.current != null && Keyboard.current.spaceKey.isPressed) || Input.GetKey(KeyCode.Space);
        if (jumpHeld) spaceHoldTime += Time.deltaTime;
        else spaceHoldTime = 0f;

        if (jumpPressed)
        {
            jumpBufferCounter = jumpBufferTime;
        }
        else if (jumpBufferCounter > 0f)
        {
            jumpBufferCounter -= Time.deltaTime;
        }

        // Si está completando una subida de borde (mantle) sobre una plataforma/esquina (respetando la gravedad actual)
        if (mantleTimer > 0f)
        {
            mantleTimer -= Time.deltaTime;
            Vector3 mantleVel = mantleTimer > 0.14f
                ? (upDir * (climbSpeed * 1.9f) + mantleForwardDir * 1.8f)
                : (mantleForwardDir * 4.5f + upDir * 0.8f);
            velocity = Vector3.zero;
            controller.Move(mantleVel * Time.deltaTime);
            return;
        }

        // Detección y lógica de escalada en pared relativa a la gravedad activa (upDir)
        RaycastHit wallHit = default;
        bool wallInFront = ProceduralLevelGenerator.IsClimbingEnabled && TryDetectClimbableWall(upDir, out wallHit);
        bool wantsClimb = ProceduralLevelGenerator.IsClimbingEnabled && jumpHeld && climbTimeRemaining > 0f && (!isGrounded || (z > 0.1f && spaceHoldTime >= 0.08f));

        if (wantsClimb && wallInFront)
        {
            IsClimbing = true;
            isJumping = false;
            currentWallNormal = Vector3.ProjectOnPlane(wallHit.normal, upDir);
            if (currentWallNormal.sqrMagnitude > 0.001f) currentWallNormal.Normalize();
            else currentWallNormal = -Vector3.ProjectOnPlane(transform.forward, upDir).normalized;

            climbTimeRemaining = Mathf.Max(0f, climbTimeRemaining - Time.deltaTime);

            // Costo de ansiedad mientras escala
            if (AnxietyManager.Instance != null && climbAnxietyCostPerSecond > 0f)
            {
                AnxietyManager.Instance.AddAnxiety(climbAnxietyCostPerSecond * Time.deltaTime);
            }

            // Movimiento relativo a upDir (W o solo Espacio sube hacia upDir; S baja) y deslizamiento en esquinas
            float verticalInput = z < -0.1f ? -0.8f : 1f;

            // Auto-mantle: si al subir ya no hay pared a la altura de la cabeza (en dirección upDir), elevarse sobre el borde
            if (verticalInput > 0f && IsLedgeTopClear(currentWallNormal, upDir))
            {
                mantleTimer = 0.28f;
                mantleForwardDir = -currentWallNormal;
                IsClimbing = false;
                velocity = Vector3.zero;
                return;
            }

            // En sistema izquierdo de Unity, Cross(normal, upDir) apunta a la derecha del jugador mirando el muro;
            // además alineamos con transform.right para que D siempre vaya a tu derecha visual y A a tu izquierda.
            Vector3 wallRight = Vector3.Cross(currentWallNormal, upDir).normalized;
            if (Vector3.Dot(wallRight, transform.right) < 0f) wallRight = -wallRight;
            float adherePush = wallHit.distance > (controller.radius + 0.15f) ? 0.35f : 0f;
            Vector3 climbMove = upDir * (verticalInput * climbSpeed)
                + wallRight * (x * climbStrafeSpeed)
                - currentWallNormal * adherePush;

            velocity = Vector3.zero;
            controller.Move(climbMove * Time.deltaTime);
            return;
        }
        else if (IsClimbing)
        {
            // Si perdió el contacto por subir sobre el borde superior mientras mantenía Espacio, activar mantle suave
            if (!wallInFront && jumpHeld && climbTimeRemaining > 0f)
            {
                mantleTimer = 0.24f;
                mantleForwardDir = Vector3.ProjectOnPlane(-currentWallNormal + transform.forward, upDir);
                if (mantleForwardDir.sqrMagnitude < 0.01f) mantleForwardDir = Vector3.ProjectOnPlane(transform.forward, upDir).normalized;
                else mantleForwardDir.Normalize();
            }
            IsClimbing = false;
        }

        // Ejecutar salto en la dirección opuesta a la gravedad activa (gravedad firme + caída pesada, sin efecto lunar)
        float effectiveGrav = Mathf.Max(28f, gravMag);
        float effectiveJumpH = Mathf.Clamp(jumpHeight, 1.1f, 1.85f);
        if (jumpBufferCounter > 0f && coyoteCounter > 0f && !isJumping)
        {
            velocity = upDir * Mathf.Sqrt(effectiveJumpH * 2f * effectiveGrav);
            jumpBufferCounter = 0f;
            coyoteCounter = 0f;
            isJumping = true;
        }

        // Salto variable: al soltar la tecla mientras sube rápido, se reduce manteniendo altura mínima segura
        bool jumpReleased = (Keyboard.current != null && Keyboard.current.spaceKey.wasReleasedThisFrame) || Input.GetKeyUp(KeyCode.Space);
        float minJumpVelocity = Mathf.Sqrt(0.85f * 2f * effectiveGrav);
        float currentUpSpeed = Vector3.Dot(velocity, upDir);
        if (jumpReleased && currentUpSpeed > minJumpVelocity && isJumping)
        {
            velocity = upDir * minJumpVelocity;
        }

        // Aplicar gravedad en la dirección activa (más pesada al caer para eliminar sensación de baja gravedad)
        bool isFalling = Vector3.Dot(velocity, gravityDirection) > 0f;
        float appliedGrav = isFalling ? effectiveGrav * fallGravityMultiplier : effectiveGrav;
        velocity += gravityDirection * (appliedGrav * Time.deltaTime);

        // Amortiguar componente lateral de empujes externos (evita flotar/patinar eternamente tras un golpe)
        Vector3 lateralVel = Vector3.ProjectOnPlane(velocity, gravityDirection);
        if (lateralVel.sqrMagnitude > 0.001f)
        {
            float drag = isGrounded ? 10f : 3.2f;
            Vector3 dampedLat = Vector3.Lerp(lateralVel, Vector3.zero, drag * Time.deltaTime);
            velocity = (velocity - lateralVel) + dampedLat;
        }
        float preMoveFallSpeed = Vector3.Dot(velocity, gravityDirection);

        // Unificar movimiento horizontal (en el plano de la gravedad actual) y vertical en una sola llamada
        Vector3 totalMovement = (move * currentSpeed + velocity) * Time.deltaTime;
        CollisionFlags flags = controller.Move(totalMovement);

        bool groundedNow = isGrounded || (flags & CollisionFlags.Below) != 0;

        // 1. Mantenerse mucho tiempo en el aire genera un poco de ansiedad progresiva
        if (!groundedNow && !IsClimbing && mantleTimer <= 0f)
        {
            airborneTime += Time.deltaTime;
            if (airborneTime > 1.2f && Time.timeSinceLevelLoad > 4f && AnxietyManager.Instance != null)
            {
                float airRate = Mathf.Lerp(3.5f, 9f, Mathf.Clamp01((airborneTime - 1.2f) / 3.5f));
                AnxietyManager.Instance.AddAnxiety(airRate * Time.deltaTime, AnxietySource.Environment);
            }
        }
        else
        {
            airborneTime = 0f;
        }

        // 2. Caer con velocidad genera bastante ansiedad (simulando daño de caída proporcional a la velocidad)
        if (!wasGroundedLastFrame && groundedNow && Time.timeSinceLevelLoad > 4f && preMoveFallSpeed >= 10.5f)
        {
            float shakeAmp = Mathf.Clamp((preMoveFallSpeed - 10f) * 0.048f, 0.18f, 0.58f);
            AddCameraShake(shakeAmp, 0.35f);
            if (AnxietyManager.Instance != null)
                AnxietyManager.Instance.NotifyHeavyFallImpact(preMoveFallSpeed);
        }
        wasGroundedLastFrame = groundedNow;

        // Si choca contra un techo (en sentido upDir) mientras salta, cancelar la inercia ascendente
        if (Vector3.Dot(velocity, upDir) > 0f)
        {
            bool hitRoof = (gravityDirection == Vector3.down && (flags & CollisionFlags.Above) != 0)
                || (gravityDirection != Vector3.down && Physics.SphereCast(transform.position, controller.radius * 0.8f, upDir, out RaycastHit _, controller.height * 0.5f + 0.1f, groundCheckLayers, QueryTriggerInteraction.Ignore));
            if (hitRoof)
            {
                velocity = gravityDirection * 0.5f;
            }
        }
    }

    private static readonly float[] climbCheckHeights = { 0.35f, -0.25f };
    private static readonly float[] climbCheckAngles = { 0f, -30f, 30f };

    bool TryDetectClimbableWall(Vector3 upDir, out RaycastHit bestHit)
    {
        bestHit = default;
        bool found = false;
        float bestDist = float.MaxValue;
        float castDist = (controller != null ? controller.radius : 0.4f) + wallCheckDistance;
        Vector3 flatForward = Vector3.ProjectOnPlane(transform.forward, upDir);
        if (flatForward.sqrMagnitude < 0.001f) flatForward = transform.forward;
        else flatForward.Normalize();

        // Comprobar 2 alturas relativas a upDir (pecho y rodillas) y 3 ángulos alrededor de upDir
        for (int h = 0; h < climbCheckHeights.Length; h++)
        {
            Vector3 origin = transform.position + upDir * climbCheckHeights[h];
            for (int a = 0; a < climbCheckAngles.Length; a++)
            {
                float angle = climbCheckAngles[a];
                Vector3 dir = angle == 0f ? flatForward : Quaternion.AngleAxis(angle, upDir) * flatForward;
                if (Physics.SphereCast(origin, 0.24f, dir, out RaycastHit hit, castDist, climbableLayers, QueryTriggerInteraction.Ignore))
                {
                    if (hit.transform != transform && !hit.transform.IsChildOf(transform)
                        && Mathf.Abs(Vector3.Dot(hit.normal, upDir)) < 0.4f)
                    {
                        if (hit.distance < bestDist)
                        {
                            bestDist = hit.distance;
                            bestHit = hit;
                            found = true;
                        }
                    }
                }
            }
        }
        return found;
    }

    bool IsLedgeTopClear(Vector3 wallNormal, Vector3 upDir)
    {
        float halfH = controller != null ? controller.height * 0.5f : 0.9f;
        Vector3 headOrigin = transform.position + upDir * (halfH + 0.15f);
        float checkDist = (controller != null ? controller.radius : 0.4f) + wallCheckDistance + 0.3f;
        // Si a la altura de la cabeza (relativa a upDir) no hay pared hacia la normal invertida, estamos en el borde
        return !Physics.SphereCast(headOrigin, 0.22f, -wallNormal, out RaycastHit _, checkDist, climbableLayers, QueryTriggerInteraction.Ignore);
    }

    /// <summary>
    /// Teletransporta al jugador de forma segura reseteando velocidades físicas, acumuladores de salto y CharacterController.
    /// </summary>
    public void TeleportTo(Vector3 targetPosition, Quaternion? targetRotation = null)
    {
        if (controller != null) controller.enabled = false;

        velocity = Vector3.zero;
        coyoteCounter = 0f;
        jumpBufferCounter = 0f;
        isJumping = false;
        IsClimbing = false;
        mantleTimer = 0f;
        climbTimeRemaining = maxClimbDuration;

        transform.position = targetPosition;
        lastSafePosition = targetPosition;

        if (targetRotation.HasValue)
        {
            transform.rotation = targetRotation.Value;
        }

        Physics.SyncTransforms();

        if (controller != null) controller.enabled = true;
    }

    /// <summary>
    /// Reubica al jugador en su última posición segura conocida si cae al abismo.
    /// </summary>
    public void RespawnAtSafePosition()
    {
        Debug.LogWarning("<b>[PlayerController]</b> El jugador cayó fuera del mapa. Reapareciendo en zona segura.");
        TeleportTo(lastSafePosition + Vector3.up * 0.5f);
    }
}
