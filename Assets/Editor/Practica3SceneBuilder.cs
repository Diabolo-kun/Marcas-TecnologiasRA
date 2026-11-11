#if UNITY_EDITOR
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Vuforia;

/// <summary>
/// Herramienta de Editor para verificar o reconstruir automáticamente la Escena3 (Ground Plane - Práctica 3)
/// y reparar automáticamente cualquier AnchorPreview sin referencia inicializada en el Editor.
/// </summary>
[InitializeOnLoad]
public static class Practica3SceneBuilder
{
    private const string ScenePath = "Assets/Scenes/Escena3.unity";

    static Practica3SceneBuilder()
    {
        EditorApplication.delayCall += RepairAnchorPreviewsInOpenScene;
        EditorSceneManager.sceneOpened += (scene, mode) => RepairAnchorPreviewsInOpenScene();
    }

    private static void RepairAnchorPreviewsInOpenScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        AnchorBehaviour[] anchors = Object.FindObjectsByType<AnchorBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        bool anyRepaired = false;

        foreach (AnchorBehaviour anchor in anchors)
        {
            if (anchor == null)
                continue;

            Component previewComp = anchor.GetComponent("AnchorPreview");
            if (previewComp != null)
            {
                SerializedObject so = new SerializedObject(previewComp);
                SerializedProperty castedProp = so.FindProperty("mCastedBehaviour");
                SerializedProperty obsProp = so.FindProperty("mObserverBehaviour");

                bool modified = false;
                if (castedProp != null && castedProp.objectReferenceValue == null)
                {
                    castedProp.objectReferenceValue = anchor;
                    modified = true;
                }
                if (obsProp != null && obsProp.objectReferenceValue == null)
                {
                    obsProp.objectReferenceValue = anchor;
                    modified = true;
                }

                if (modified)
                {
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(previewComp);
                    anyRepaired = true;
                }
            }

            SerializedObject anchorSO = new SerializedObject(anchor);
            SerializedProperty previewRefProp = anchorSO.FindProperty("mPreview");
            if (previewRefProp != null && previewRefProp.objectReferenceValue == null && previewComp != null)
            {
                previewRefProp.objectReferenceValue = previewComp;
                anchorSO.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(anchor);
                anyRepaired = true;
            }
        }

        if (anyRepaired && !Application.isPlaying)
        {
            EditorSceneManager.MarkAllScenesDirty();
            EditorSceneManager.SaveOpenScenes();
            Debug.Log("[Práctica 3] Referencia interna de Vuforia.AnchorPreview reparada y guardada automáticamente.");
        }
    }

    [MenuItem("Tools/Práctica 3/Verificar o Reconstruir Escena3 (Ground Plane)")]
    public static void BuildOrVerifyEscena3()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // 1. Luz Direccional
        GameObject lightGO = new GameObject("Directional Light");
        Light light = lightGO.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = Color.white;
        light.intensity = 1.5f;
        light.shadows = LightShadows.Soft;
        lightGO.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

        // 2. ARCamera (Vuforia Engine)
        GameObject arCameraGO = new GameObject("ARCamera");
        arCameraGO.tag = "MainCamera";
        Camera cam = arCameraGO.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 2000f;
        cam.fieldOfView = 60f;
        arCameraGO.AddComponent<AudioListener>();
        arCameraGO.AddComponent<VuforiaBehaviour>();
        arCameraGO.AddComponent<DefaultInitializationErrorHandler>();
        arCameraGO.transform.position = new Vector3(0f, 0.35f, -0.25f);
        arCameraGO.transform.rotation = Quaternion.Euler(15f, 0f, 0f);

        // 3. Ground Plane Stage (AnchorBehaviour + DefaultObserverEventHandler)
        GameObject stageGO = new GameObject("Ground Plane Stage");
        AnchorBehaviour anchorBehaviour = stageGO.AddComponent<AnchorBehaviour>();
        DefaultObserverEventHandler observerHandler = stageGO.AddComponent<DefaultObserverEventHandler>();
        observerHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;

        // 4. Plane Finder (AnchorInputListenerBehaviour + PlaneFinderBehaviour + ContentPositioningBehaviour)
        GameObject planeFinderGO = new GameObject("Plane Finder");
        AnchorInputListenerBehaviour inputListener = planeFinderGO.AddComponent<AnchorInputListenerBehaviour>();
        PlaneFinderBehaviour planeFinder = planeFinderGO.AddComponent<PlaneFinderBehaviour>();
        ContentPositioningBehaviour contentPositioning = planeFinderGO.AddComponent<ContentPositioningBehaviour>();

        planeFinder.Height = 1.4f;
        planeFinder.HitTestMode = HitTestMode.INTERACTIVE;

        GameObject indicatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Packages/com.ptc.vuforia.engine/Vuforia/Prefabs/DefaultPlaneIndicator_URP.prefab");
        if (indicatorPrefab == null)
        {
            indicatorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Packages/com.ptc.vuforia.engine/Vuforia/Prefabs/DefaultPlaneIndicator.prefab");
        }
        if (indicatorPrefab != null)
            planeFinder.PlaneIndicator = indicatorPrefab;

        contentPositioning.AnchorStage = anchorBehaviour;
        contentPositioning.DuplicateStage = true;

        // 5. Controlador de Ground Plane y Objetos Interactivos (Práctica 3)
        GameObject managerGO = new GameObject("GroundPlaneManager");
        GroundPlaneController controller = managerGO.AddComponent<GroundPlaneController>();
        controller.planeFinder = planeFinder;
        controller.contentPositioning = contentPositioning;
        controller.anchorInputListener = inputListener;
        controller.groundPlaneStage = anchorBehaviour;
        controller.allowMultipleObjects = true;
        controller.enableSimulationFloorFallback = true;

        RepairAnchorPreviewsInOpenScene();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log($"[Práctica 3] Escena guardada correctamente en: {ScenePath}");
    }
}
#endif
