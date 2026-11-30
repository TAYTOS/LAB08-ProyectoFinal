using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;

/// <summary>
/// ENTIDAD: Demonio (usa modelo mounstro_caminar.fbx).
/// - Solo se genera en eventos de Rugido e Infestación.
/// - Prioriza y da caza al jugador.
/// - Alterna entre correr y caminar.
/// - 500 HP.
/// - Empuja fuertemente al jugador.
/// - Se arrastra y mueve a través de paredes, piso y techo (agnóstico a gravedad).
/// </summary>
public class DemonioEntidad : MonoBehaviour
{
    public static readonly List<DemonioEntidad> ActiveDemonios = new List<DemonioEntidad>();

    [Header("Caza 6D (Piso, Paredes y Techo)")]
    public float walkSpeed = 2.8f;
    public float runSpeed = 6.8f;
    public float minPhaseDuration = 3.2f;
    public float maxPhaseDuration = 5.8f;
    public float attackRange = 2.4f;
    public float attackCooldown = 1.4f;
    public float strongPushForce = 40f;
    public float attackAnxiety = 32f;
    public float surfaceOffset = 0.25f;
    public AnimationClip embeddedWalkClip;

    private EnemyHealth health;
    private PlayableGraph animGraph;
    private AnimationClipPlayable animPlayable;
    private float animClipLength;
    private Vector3 surfaceNormal = Vector3.up;
    private Vector3 moveDir = Vector3.forward;
    private float footPivotOffset = 0.05f;
    private bool isRunning = true;
    private float phaseTimer;
    private float nextAttackTime;
    private float nextSurfaceChangeTime;

    private const int RoomLayerMask = 1 << 6;

    public static DemonioEntidad Create(Vector3 spawnPos, GameObject modelPrefab, Vector3 initialUpNormal, Transform parent = null)
    {
        Vector3 normal = initialUpNormal.sqrMagnitude > 0.01f ? initialUpNormal.normalized : Vector3.up;
        Quaternion initRot = Quaternion.FromToRotation(Vector3.up, normal);

        GameObject root;
        if (modelPrefab != null)
        {
            root = new GameObject("Demonio_Cazador");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(spawnPos, initRot);
            GameObject model = Instantiate(modelPrefab, root.transform, false);
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);
            foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (UnityEngine.AI.NavMeshAgent nav in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true))
                if (nav != null) nav.enabled = false;
            foreach (CharacterController cc in root.GetComponentsInChildren<CharacterController>(true)) Destroy(cc);
            foreach (Animator anim in root.GetComponentsInChildren<Animator>(true)) anim.applyRootMotion = false;

            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) model.transform.localScale *= (2.2f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "Demonio_Cazador";
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(spawnPos, initRot);
            root.transform.localScale = new Vector3(1.1f, 1.3f, 1.1f);
        }

        // Calcular offset real desde el pivote hasta los pies según normal
        float computedFootOffset = 0.05f;
        Renderer[] finalRends = root.GetComponentsInChildren<Renderer>(true);
        if (finalRends != null && finalRends.Length > 0)
        {
            Bounds fb = finalRends[0].bounds;
            for (int i = 1; i < finalRends.Length; i++) fb.Encapsulate(finalRends[i].bounds);
            float minProj = float.MaxValue;
            Vector3 c = fb.center;
            Vector3 e = fb.extents;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                    for (int sz = -1; sz <= 1; sz += 2)
                    {
                        Vector3 corner = c + new Vector3(sx * e.x, sy * e.y, sz * e.z);
                        float proj = Vector3.Dot(corner - root.transform.position, normal);
                        if (proj < minProj) minProj = proj;
                    }
            if (minProj < float.MaxValue * 0.5f)
            {
                computedFootOffset = Mathf.Clamp(-minProj + 0.04f, 0.04f, 1.25f);
                root.transform.position = spawnPos + normal * computedFootOffset;
            }
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) c.isTrigger = true;
        if (root.GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            cc.height = 2.2f;
            cc.radius = 0.65f;
            cc.center = Vector3.up * 1.1f;
        }

        DemonioEntidad d = root.AddComponent<DemonioEntidad>();
        d.surfaceNormal = normal;
        d.footPivotOffset = computedFootOffset;
        d.embeddedWalkClip = ProceduralLevelGenerator.Instance != null
            ? ProceduralLevelGenerator.Instance.demonioWalkClip : null;
        d.SetupEmbeddedAnimation();

        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, true);

        return d;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 500f;
        phaseTimer = Random.Range(minPhaseDuration, maxPhaseDuration);
    }

    void OnEnable()
    {
        if (!ActiveDemonios.Contains(this)) ActiveDemonios.Add(this);
    }

    void OnDisable()
    {
        ActiveDemonios.Remove(this);
    }

    void OnDestroy()
    {
        ActiveDemonios.Remove(this);
        if (animGraph.IsValid()) animGraph.Destroy();
    }

    void SetupEmbeddedAnimation()
    {
        AnimationClip clip = embeddedWalkClip;
        Avatar embeddedAvatar = null;
        if (ProceduralLevelGenerator.Instance != null)
        {
            if (clip == null) clip = ProceduralLevelGenerator.Instance.demonioWalkClip;
            if (embeddedAvatar == null) embeddedAvatar = ProceduralLevelGenerator.Instance.demonioAvatar;
        }
#if UNITY_EDITOR
        if (clip == null || embeddedAvatar == null)
        {
            Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/Models/mounstro_caminar.fbx");
            if (subAssets != null)
            {
                for (int i = 0; i < subAssets.Length; i++)
                {
                    if (clip == null && subAssets[i] is AnimationClip ac && !ac.name.StartsWith("__preview__"))
                        clip = ac;
                    else if (embeddedAvatar == null && subAssets[i] is Avatar av)
                        embeddedAvatar = av;
                }
            }
        }
#endif
        if (clip == null) return;

        if (clip.legacy)
        {
            Animation legacyAnim = GetComponentInChildren<Animation>(true);
            if (legacyAnim == null) legacyAnim = gameObject.AddComponent<Animation>();
            clip.wrapMode = WrapMode.Loop;
            legacyAnim.AddClip(clip, clip.name);
            legacyAnim.clip = clip;
            legacyAnim.Play(clip.name);
            return;
        }

        Animator anim = GetComponentInChildren<Animator>(true);
        if (anim == null) anim = gameObject.AddComponent<Animator>();
        if (anim.avatar == null && embeddedAvatar != null) anim.avatar = embeddedAvatar;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        anim.Rebind();

        animClipLength = Mathf.Max(0.1f, clip.length);
        animGraph = PlayableGraph.Create("DemonioWalkGraph");
        animGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(animGraph, "DemonioAnim", anim);
        animPlayable = AnimationClipPlayable.Create(animGraph, clip);
        output.SetSourcePlayable(animPlayable);
        animGraph.Play();
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        SimplePlayerController spc = SimplePlayerController.Instance;
        if (spc == null) return;

        // 1. Alternar entre correr y caminar + sincronizar velocidad de animación en bucle
        phaseTimer -= dt;
        if (phaseTimer <= 0f)
        {
            isRunning = !isRunning;
            phaseTimer = Random.Range(minPhaseDuration, maxPhaseDuration);
        }
        if (animGraph.IsValid() && animPlayable.IsValid())
        {
            animPlayable.SetSpeed(isRunning ? 1.6f : 0.85f);
            if (animPlayable.GetTime() >= animClipLength)
                animPlayable.SetTime(0.0);
        }

        // 2. Priorizar y dar caza al jugador con Flocking de manada (separación + alineación + cohesión)
        bool playerProtected = SafeRoomProtection.ProtectsPlayer;
        bool retreating = SafeRoomProtection.TryGetRetreatTarget(transform.position, out Vector3 retreat);
        if (playerProtected && !retreating)
        {
            if (animPlayable.IsValid()) animPlayable.SetSpeed(0);
            return;
        }
        Vector3 toPlayer = (retreating ? retreat : spc.transform.position) - transform.position;
        float dist = toPlayer.magnitude;

        Vector3 flockSteer = retreating ? Vector3.zero : ComputeHunterFlocking();
        Vector3 combinedDir = toPlayer.normalized + flockSteer * 0.65f;
        Vector3 tangentToPlayer = Vector3.ProjectOnPlane(combinedDir, surfaceNormal);
        if (tangentToPlayer.sqrMagnitude > 0.01f)
        {
            moveDir = Vector3.Slerp(moveDir, tangentToPlayer.normalized, dt * 4.5f).normalized;
        }
        else if (moveDir.sqrMagnitude < 0.01f)
        {
            moveDir = Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
        }

        // 3. Empuje fuerte al alcanzar al jugador
        if (!retreating && !playerProtected && dist <= attackRange && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + attackCooldown;
            Vector3 pushDir = (dist > 0.01f ? toPlayer / dist : moveDir) + spc.CurrentUpDirection * 0.4f;
            spc.ApplyExternalPush(pushDir.normalized * strongPushForce);
            spc.AddCameraShake(0.45f, 0.45f);
            if (AnxietyManager.Instance != null)
                AnxietyManager.Instance.AddAnxiety(attackAnxiety, AnxietySource.Entity);
        }

        // 4. Arrastrarse/moverse por piso, paredes y techo (agnóstico a gravedad)
        float speed = retreating || isRunning ? runSpeed : walkSpeed;
        Crawl6D(speed * dt, toPlayer);

        Vector3 forwardOnPlane = Vector3.ProjectOnPlane(moveDir, surfaceNormal);
        if (forwardOnPlane.sqrMagnitude > 0.001f)
        {
            Quaternion targetRot = Quaternion.LookRotation(forwardOnPlane.normalized, surfaceNormal);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, dt * 6f);
        }
    }

    void Crawl6D(float stepDist, Vector3 toPlayer)
    {
        Vector3 pos = transform.position;
        float bodyHeight = Mathf.Max(0.75f, footPivotOffset + 0.5f);

        // A) Pared o techo delante -> trepar a esa nueva superficie (con cooldown para no voltearse en esquinas)
        if (Time.time >= nextSurfaceChangeTime
            && Physics.Raycast(pos + surfaceNormal * bodyHeight, moveDir, out RaycastHit frontHit, stepDist + 0.75f, RoomLayerMask, QueryTriggerInteraction.Ignore)
            && Vector3.Dot(frontHit.normal, surfaceNormal) < 0.72f)
        {
            Vector3 prevNormal = surfaceNormal;
            surfaceNormal = frontHit.normal.normalized;
            transform.position = frontHit.point + surfaceNormal * footPivotOffset;
            Vector3 nextDir = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
            if (nextDir.sqrMagnitude < 0.01f) nextDir = Vector3.ProjectOnPlane(prevNormal, surfaceNormal);
            moveDir = nextDir.sqrMagnitude > 0.01f
                ? nextDir.normalized
                : Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            nextSurfaceChangeTime = Time.time + 0.30f;
            return;
        }

        Vector3 nextPos = pos + moveDir * stepDist;

        // B) Seguir pegado a la superficie actual (exigiendo normal compatible para nunca invertirse de cabeza en el piso)
        if (Physics.Raycast(nextPos + surfaceNormal * 1.0f, -surfaceNormal, out RaycastHit downHit, 2.2f, RoomLayerMask, QueryTriggerInteraction.Ignore)
            && Vector3.Dot(downHit.normal, surfaceNormal) > 0.65f)
        {
            surfaceNormal = Vector3.Slerp(surfaceNormal, downHit.normal.normalized, 0.35f).normalized;
            transform.position = downHit.point + surfaceNormal * footPivotOffset;
            return;
        }

        // C) Doblar esquina / borde exterior hacia la siguiente cara (con cooldown y sin normal invertida)
        if (Time.time >= nextSurfaceChangeTime)
        {
            Vector3 wrapOrigin = nextPos - surfaceNormal * 0.5f;
            if (Physics.Raycast(wrapOrigin, -moveDir, out RaycastHit edgeHit, 1.3f, RoomLayerMask, QueryTriggerInteraction.Ignore)
                && Vector3.Dot(edgeHit.normal, surfaceNormal) > -0.65f
                && Vector3.Dot(edgeHit.normal, surfaceNormal) < 0.75f)
            {
                Vector3 prevNormal = surfaceNormal;
                surfaceNormal = edgeHit.normal.normalized;
                transform.position = edgeHit.point + surfaceNormal * footPivotOffset;
                Vector3 nextDir = Vector3.ProjectOnPlane(toPlayer, surfaceNormal);
                if (nextDir.sqrMagnitude < 0.01f) nextDir = Vector3.ProjectOnPlane(-prevNormal, surfaceNormal);
                moveDir = nextDir.sqrMagnitude > 0.01f
                    ? nextDir.normalized
                    : Vector3.Cross(surfaceNormal, Mathf.Abs(surfaceNormal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                nextSurfaceChangeTime = Time.time + 0.30f;
                return;
            }
        }

        // D) Si cruza una puerta abierta, buscar suelo sólido debajo para aterrizar correctamente
        if (Physics.Raycast(nextPos + surfaceNormal * 1.2f, -surfaceNormal, out RaycastHit rescueHit, 8f, RoomLayerMask, QueryTriggerInteraction.Ignore)
            && Vector3.Dot(rescueHit.normal, surfaceNormal) > 0.65f)
        {
            transform.position = Vector3.MoveTowards(nextPos, rescueHit.point + surfaceNormal * footPivotOffset, 12f * Time.deltaTime);
        }
        else
        {
            transform.position = nextPos;
        }
    }

    Vector3 ComputeHunterFlocking()
    {
        Vector3 pos = transform.position;
        Vector3 sep = Vector3.zero, align = Vector3.zero, coh = Vector3.zero;
        int neighbors = 0;
        const float neighSq = 18f * 18f;
        const float sepSq = 3.6f * 3.6f;

        for (int i = 0; i < ActiveDemonios.Count; i++)
        {
            DemonioEntidad other = ActiveDemonios[i];
            if (other == null || other == this) continue;
            Vector3 diff = pos - other.transform.position;
            float dSq = diff.sqrMagnitude;
            if (dSq > neighSq || dSq < 0.0001f) continue;

            neighbors++;
            align += other.moveDir;
            coh += other.transform.position;
            if (dSq < sepSq)
            {
                float d = Mathf.Sqrt(dSq);
                sep += (diff / d) * (1f - d / 3.6f) * 2.4f;
            }
        }
        if (neighbors == 0) return Vector3.zero;
        Vector3 cohDir = ((coh / neighbors) - pos);
        Vector3 alignDir = align / neighbors;
        return sep + (alignDir.sqrMagnitude > 0.01f ? alignDir.normalized * 0.7f : Vector3.zero)
            + (cohDir.sqrMagnitude > 1f ? cohDir.normalized * 0.45f : Vector3.zero);
    }
}
