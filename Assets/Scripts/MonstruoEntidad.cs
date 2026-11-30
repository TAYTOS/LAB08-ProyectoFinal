using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Playables;
using UnityEngine.Animations;

/// <summary>
/// ENTIDAD: Monstruo (usa modelo scary-monster / Horror_Tale_3_Tom.fbx).
/// - Aparece en zonas oscuras y gigantescas solo por Rugido/Infestación, o al morir un Maniquí.
/// - Drena la sanidad mental (sube ansiedad) del jugador al acercarse.
/// - Prefiere atacar a los Maniquíes cercanos (tanto de LUZ como de OSCURIDAD).
/// - Si el jugador lo provoca, lo ataca y lo empuja.
/// - 200 HP.
/// </summary>
public class MonstruoEntidad : MonoBehaviour
{
    public static readonly List<MonstruoEntidad> ActiveMonstruos = new List<MonstruoEntidad>();

    [Header("Comportamiento y Combate")]
    public float moveSpeed = 3.8f;
    public float chaseSpeed = 5.4f;
    public float sanityDrainRadius = 7.0f;
    public float maxSanityDrainPerSecond = 24f;
    public float attackRange = 2.2f;
    public float attackCooldown = 1.3f;
    public float damageToManiqui = 28f;
    public float playerPushForce = 28f;
    public float playerHitAnxiety = 26f;
    [Tooltip("Ajuste fino de orientación del modelo FBX si mira hacia atrás o hacia abajo.")]
    public Vector3 modelRotationOffsetEuler = Vector3.zero;
    public AnimationClip embeddedWalkClip;

    private EnemyHealth health;
    private PlayableGraph animGraph;
    private AnimationClipPlayable animPlayable;
    private float animClipLength;
    private Vector3 surfaceNormal = Vector3.up;
    private float footPivotOffset = 0.05f;
    private float provokedUntil = 0f;
    private float nextAttackTime = 0f;
    private float nextWanderTime = 0f;
    private Vector3 wanderDir = Vector3.forward;

    public static MonstruoEntidad Create(Vector3 spawnPos, GameObject modelPrefab, Vector3 upNormal, Transform parent = null)
    {
        Vector3 normal = upNormal.sqrMagnitude > 0.01f ? upNormal.normalized : Vector3.up;
        Quaternion initRot = Quaternion.FromToRotation(Vector3.up, normal);

        GameObject root;
        if (modelPrefab != null)
        {
            root = Instantiate(modelPrefab, spawnPos, initRot, parent);
            root.name = "Monstruo_Scary";
            foreach (Camera cam in root.GetComponentsInChildren<Camera>(true)) Destroy(cam.gameObject);
            foreach (AudioListener al in root.GetComponentsInChildren<AudioListener>(true)) Destroy(al);
            foreach (Rigidbody rb in root.GetComponentsInChildren<Rigidbody>(true)) Destroy(rb);
            foreach (UnityEngine.AI.NavMeshAgent nav in root.GetComponentsInChildren<UnityEngine.AI.NavMeshAgent>(true)) Destroy(nav);
            foreach (CharacterController cc in root.GetComponentsInChildren<CharacterController>(true)) Destroy(cc);
            foreach (Animator anim in root.GetComponentsInChildren<Animator>(true)) anim.applyRootMotion = false;

            Renderer[] rends = root.GetComponentsInChildren<Renderer>(true);
            if (rends != null && rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                float maxDim = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                if (maxDim > 0.001f) root.transform.localScale *= (2.4f / maxDim);
            }
        }
        else
        {
            root = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            root.name = "Monstruo_Scary";
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(spawnPos, initRot);
            root.transform.localScale = new Vector3(1.1f, 1.3f, 1.1f);
        }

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
                computedFootOffset = Mathf.Clamp(-minProj + 0.04f, 0.04f, 1.3f);
                root.transform.position = spawnPos + normal * computedFootOffset;
            }
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 8;
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true)) c.isTrigger = true;
        if (root.GetComponentInChildren<Collider>() == null)
        {
            CapsuleCollider cc = root.AddComponent<CapsuleCollider>();
            cc.isTrigger = true;
            cc.height = 2.3f;
            cc.radius = 0.65f;
            cc.center = Vector3.up * 1.15f;
        }

        MonstruoEntidad mon = root.AddComponent<MonstruoEntidad>();
        mon.surfaceNormal = normal;
        mon.footPivotOffset = computedFootOffset;
        mon.embeddedWalkClip = ProceduralLevelGenerator.Instance != null
            ? ProceduralLevelGenerator.Instance.monstruoWalkClip : null;
        mon.SetupEmbeddedAnimation();

        if (EntityManager.Instance != null)
            EntityManager.Instance.RegisterEntity(root, true);

        return mon;
    }

    void Awake()
    {
        health = GetComponent<EnemyHealth>();
        if (health == null) health = gameObject.AddComponent<EnemyHealth>();
        health.maxHealth = 200f;
    }

    void OnEnable()
    {
        if (!ActiveMonstruos.Contains(this)) ActiveMonstruos.Add(this);
    }

    void OnDisable()
    {
        ActiveMonstruos.Remove(this);
    }

    void OnDestroy()
    {
        ActiveMonstruos.Remove(this);
        if (animGraph.IsValid()) animGraph.Destroy();
    }

    void SetupEmbeddedAnimation()
    {
        AnimationClip clip = embeddedWalkClip;
        Avatar embeddedAvatar = null;
        if (ProceduralLevelGenerator.Instance != null)
        {
            if (clip == null) clip = ProceduralLevelGenerator.Instance.monstruoWalkClip;
            if (embeddedAvatar == null) embeddedAvatar = ProceduralLevelGenerator.Instance.monstruoAvatar;
        }
#if UNITY_EDITOR
        if (clip == null || embeddedAvatar == null)
        {
            Object[] subAssets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath("Assets/Models/scary-monster/source/Horror_Tale_3_Tom.fbx");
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
        animGraph = PlayableGraph.Create("MonstruoWalkGraph");
        animGraph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(animGraph, "MonstruoAnim", anim);
        animPlayable = AnimationClipPlayable.Create(animGraph, clip);
        output.SetSourcePlayable(animPlayable);
        animGraph.Play();
    }

    public void ReceiveProjectileImpact()
    {
        // El jugador lo provocó -> perseguirlo y empujarlo durante 15s
        provokedUntil = Time.time + 15f;
    }

    void Update()
    {
        if (Time.timeScale <= 0f) return;
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        if (animGraph.IsValid() && animPlayable.IsValid())
        {
            animPlayable.SetSpeed(Time.time < provokedUntil ? 1.4f : 1.0f);
            if (animPlayable.GetTime() >= animClipLength)
                animPlayable.SetTime(0.0);
        }
        Vector3 pos = transform.position;
        SimplePlayerController spc = SimplePlayerController.Instance;

        // 1. Drenar sanidad mental (subir ansiedad) del jugador al acercarse
        if (spc != null && AnxietyManager.Instance != null)
        {
            float pDist = Vector3.Distance(pos, spc.transform.position);
            if (pDist <= sanityDrainRadius)
            {
                float factor = Mathf.Clamp01(1f - pDist / sanityDrainRadius);
                AnxietyManager.Instance.AddAnxiety(Mathf.Lerp(6f, maxSanityDrainPerSecond, factor) * dt, AnxietySource.Entity);
            }
        }

        // 2. Priorizar atacar Maniquíes cercanos (luz y oscuridad), salvo que el jugador lo haya provocado
        ManiquiEntidad nearestManiqui = FindNearestManiqui(24f);
        Vector3 moveTarget = Vector3.zero;
        bool hasTarget = false;
        float currentSpeed = moveSpeed;

        if (SafeRoomProtection.TryGetRetreatTarget(pos, out Vector3 retreat))
        {
            moveTarget = retreat;
            hasTarget = true;
            currentSpeed = chaseSpeed;
        }
        else if (Time.time < provokedUntil && spc != null && !SafeRoomProtection.ProtectsPlayer)
        {
            // Provocado por el jugador: perseguir, atacar y empujar
            moveTarget = spc.transform.position;
            hasTarget = true;
            currentSpeed = chaseSpeed;

            if (Vector3.Distance(pos, spc.transform.position) <= attackRange && Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                Vector3 pushDir = (spc.transform.position - pos);
                pushDir = (pushDir.sqrMagnitude > 0.01f ? pushDir.normalized : transform.forward) + spc.CurrentUpDirection * 0.35f;
                spc.ApplyExternalPush(pushDir.normalized * playerPushForce);
                spc.AddCameraShake(0.32f, 0.35f);
                if (AnxietyManager.Instance != null) AnxietyManager.Instance.AddAnxiety(playerHitAnxiety, AnxietySource.Entity);
            }
        }
        else if (nearestManiqui != null)
        {
            // Prioridad: atacar Maniquíes (luz u oscuridad)
            moveTarget = nearestManiqui.transform.position;
            hasTarget = true;
            currentSpeed = chaseSpeed * 0.9f;

            if (Vector3.Distance(pos, nearestManiqui.transform.position) <= attackRange && Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                EnemyHealth mHp = nearestManiqui.GetComponent<EnemyHealth>();
                if (mHp != null) mHp.TakeDamage(damageToManiqui, nearestManiqui.transform.position);
            }
        }

        // 3. Movimiento suave con Flocking de manada (separación + alineación + cohesión) sin atravesar paredes
        Vector3 dir;
        if (hasTarget)
        {
            Vector3 toTarget = moveTarget - pos;
            Vector3 planar = Vector3.ProjectOnPlane(toTarget, surfaceNormal);
            dir = planar.sqrMagnitude > 0.04f ? planar.normalized : toTarget.normalized;
        }
        else
        {
            if (Time.time >= nextWanderTime)
            {
                nextWanderTime = Time.time + Random.Range(2.5f, 5f);
                wanderDir = Vector3.ProjectOnPlane(Random.onUnitSphere, surfaceNormal).normalized;
            }
            dir = wanderDir;
        }
        Vector3 packFlock = Vector3.ProjectOnPlane(ComputePackFlocking(), surfaceNormal);
        if (packFlock.sqrMagnitude > 0.001f)
            dir = (dir + packFlock * 0.55f).normalized;

        if (dir.sqrMagnitude > 0.01f)
        {
            Vector3 nextPos = pos + dir * (currentSpeed * dt);
            bool wallAhead = Physics.Raycast(pos + surfaceNormal * 0.9f, dir, 1.0f, 1 << 6, QueryTriggerInteraction.Ignore);
            bool floorAhead = Physics.Raycast(nextPos + surfaceNormal * 1.0f, -surfaceNormal, out RaycastHit floorHit, 10f, 1 << 6, QueryTriggerInteraction.Ignore);
            if (!wallAhead && floorAhead)
            {
                transform.position = Vector3.MoveTowards(nextPos, floorHit.point + surfaceNormal * footPivotOffset, 16f * dt);
            }
            else
            {
                wanderDir = Quaternion.AngleAxis(110f, surfaceNormal) * dir;
            }
            Vector3 forwardOnPlane = Vector3.ProjectOnPlane(dir, surfaceNormal);
            if (forwardOnPlane.sqrMagnitude > 0.001f)
            {
                Quaternion rot = Quaternion.LookRotation(forwardOnPlane.normalized, surfaceNormal) * Quaternion.Euler(modelRotationOffsetEuler);
                transform.rotation = Quaternion.Slerp(transform.rotation, rot, dt * 5f);
            }
        }
        else if (Physics.Raycast(pos + surfaceNormal * 1.1f, -surfaceNormal, out RaycastHit idleFloorHit, 12f, 1 << 6, QueryTriggerInteraction.Ignore))
        {
            transform.position = Vector3.MoveTowards(pos, idleFloorHit.point + surfaceNormal * footPivotOffset, 14f * dt);
        }
    }

    ManiquiEntidad FindNearestManiqui(float maxRadius)
    {
        ManiquiEntidad best = null;
        float bestSq = maxRadius * maxRadius;
        Vector3 pos = transform.position;
        for (int i = ManiquiEntidad.ActiveManiquies.Count - 1; i >= 0; i--)
        {
            ManiquiEntidad m = ManiquiEntidad.ActiveManiquies[i];
            if (m == null) { ManiquiEntidad.ActiveManiquies.RemoveAt(i); continue; }
            float dSq = (m.transform.position - pos).sqrMagnitude;
            if (dSq < bestSq) { bestSq = dSq; best = m; }
        }
        return best;
    }

    Vector3 ComputePackFlocking()
    {
        Vector3 pos = transform.position;
        Vector3 sep = Vector3.zero, align = Vector3.zero, coh = Vector3.zero;
        int neighbors = 0;
        const float neighSq = 18f * 18f;
        const float sepSq = 3.8f * 3.8f;

        for (int i = 0; i < ActiveMonstruos.Count; i++)
        {
            MonstruoEntidad other = ActiveMonstruos[i];
            if (other == null || other == this) continue;
            Vector3 diff = pos - other.transform.position;
            float dSq = diff.sqrMagnitude;
            if (dSq > neighSq || dSq < 0.0001f) continue;

            neighbors++;
            align += other.transform.forward;
            coh += other.transform.position;
            if (dSq < sepSq)
            {
                float d = Mathf.Sqrt(dSq);
                sep += (diff / d) * (1f - d / 3.8f) * 2.2f;
            }
        }
        if (neighbors == 0) return Vector3.zero;
        Vector3 cohDir = (coh / neighbors) - pos;
        Vector3 alignDir = align / neighbors;
        return sep + (alignDir.sqrMagnitude > 0.01f ? alignDir.normalized * 0.65f : Vector3.zero)
            + (cohDir.sqrMagnitude > 1f ? cohDir.normalized * 0.45f : Vector3.zero);
    }
}
