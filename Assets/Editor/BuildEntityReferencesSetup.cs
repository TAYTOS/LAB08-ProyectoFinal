#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Garantiza que todos los modelos 3D, clips de animación, Avatars y shaders URP
/// queden referenciados directamente en ProceduralLevelGenerator dentro de GameScene.unity
/// antes de cada Build, evitando fallbacks de cápsulas rosadas en el ejecutable compilado.
/// </summary>
[InitializeOnLoad]
public class BuildEntityReferencesSetup : IPreprocessBuildWithReport
{
    public int callbackOrder => 0;

    static BuildEntityReferencesSetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                AssignReferencesInActiveScene(false);
        };
    }

    public void OnPreprocessBuild(BuildReport report)
    {
        AssignReferencesInGameSceneAndSave();
    }

    [MenuItem("Herramientas/Preparar Modelos y Animaciones para Build")]
    public static void MenuPrepareForBuild()
    {
        AssignReferencesInGameSceneAndSave();
        Debug.Log("[BuildSetup] Referencias de modelos 3D y animaciones asignadas y guardadas en GameScene.unity.");
    }

    static void AssignReferencesInActiveScene(bool saveScene)
    {
        ProceduralLevelGenerator gen = Object.FindFirstObjectByType<ProceduralLevelGenerator>();
        if (gen == null) return;
        if (PopulateGeneratorReferences(gen))
        {
            EditorUtility.SetDirty(gen);
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(active);
                if (saveScene && !string.IsNullOrEmpty(active.path))
                    EditorSceneManager.SaveScene(active);
            }
        }
    }

    static void AssignReferencesInGameSceneAndSave()
    {
        const string gameScenePath = "Assets/Scenes/GameScene.unity";
        Scene current = SceneManager.GetActiveScene();
        bool alreadyOpen = current.IsValid() && current.path == gameScenePath;

        Scene targetScene = alreadyOpen
            ? current
            : EditorSceneManager.OpenScene(gameScenePath, OpenSceneMode.Additive);

        if (!targetScene.IsValid()) return;

        bool changed = false;
        GameObject[] roots = targetScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            ProceduralLevelGenerator gen = roots[i].GetComponentInChildren<ProceduralLevelGenerator>(true);
            if (gen != null)
            {
                if (PopulateGeneratorReferences(gen))
                {
                    EditorUtility.SetDirty(gen);
                    changed = true;
                }
            }
        }

        if (changed)
        {
            EditorSceneManager.MarkSceneDirty(targetScene);
            EditorSceneManager.SaveScene(targetScene);
            AssetDatabase.SaveAssets();
        }

        if (!alreadyOpen)
            EditorSceneManager.CloseScene(targetScene, true);
    }

    static bool PopulateGeneratorReferences(ProceduralLevelGenerator gen)
    {
        bool changed = false;

        changed |= AssignIfChanged(ref gen.fantasmitaProtectorPrefab,
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/scary-halloween-ghost/source/Ghost2.fbx"));
        changed |= AssignIfChanged(ref gen.fantasmaCorrompidoPrefab,
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/boo-but-scary/source/Sketchfab_Boo.fbx"));
        changed |= AssignIfChanged(ref gen.maniquiGoalkeeperPrefab,
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Goalkeeper Idle.fbx"));
        changed |= AssignIfChanged(ref gen.monstruoScaryPrefab,
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/scary-monster/source/Horror_Tale_3_Tom.fbx"));
        changed |= AssignIfChanged(ref gen.demonioCaminarPrefab,
            AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/mounstro_caminar.fbx"));

        GameObject catPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gato tetrico/Zombie Walk.prefab")
            ?? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Gato tetrico/Zombie Walk.fbx");
        changed |= AssignIfChanged(ref gen.gatitoTetricoPrefab, catPrefab);

        ExtractClipAndAvatar("Assets/Models/mounstro_caminar.fbx", out AnimationClip demClip, out Avatar demAv);
        if (gen.demonioWalkClip == null) changed |= AssignIfChanged(ref gen.demonioWalkClip, demClip);
        changed |= AssignIfChanged(ref gen.demonioAvatar, demAv);

        ExtractClipAndAvatar("Assets/Models/scary-monster/source/Horror_Tale_3_Tom.fbx", out AnimationClip monClip, out Avatar monAv);
        if (gen.monstruoWalkClip == null) changed |= AssignIfChanged(ref gen.monstruoWalkClip, monClip);
        changed |= AssignIfChanged(ref gen.monstruoAvatar, monAv);

        changed |= AssignIfChanged(ref gen.urpLitShaderRef, Shader.Find("Universal Render Pipeline/Lit"));
        changed |= AssignIfChanged(ref gen.urpUnlitShaderRef, Shader.Find("Universal Render Pipeline/Unlit"));

        return changed;
    }

    static void ExtractClipAndAvatar(string fbxPath, out AnimationClip clip, out Avatar avatar)
    {
        clip = null;
        avatar = null;
        Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        if (subAssets == null) return;
        for (int i = 0; i < subAssets.Length; i++)
        {
            if (clip == null && subAssets[i] is AnimationClip ac && !ac.name.StartsWith("__preview__"))
                clip = ac;
            else if (avatar == null && subAssets[i] is Avatar av)
                avatar = av;
        }
    }

    static bool AssignIfChanged<T>(ref T field, T value) where T : Object
    {
        if (value == null || field == value) return false;
        field = value;
        return true;
    }
}
#endif
