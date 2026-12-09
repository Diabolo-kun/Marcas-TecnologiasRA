#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Constructor automático para la Escena 5 (Práctica 5: "Balatro Pop AR").
/// Menú: Tools -> Practica 5 -> Crear o Reconstruir Escena 5 (Balatro Pop AR)
/// </summary>
public static class Practica5SceneBuilder
{
    private const string ScenePath = "Assets/Scenes/Escena5_BalatroPopAR.unity";
    private const string BaseScene3Path = "Assets/Scenes/Escena3.unity";
    private const string DatabasePath = "Vuforia/Base.xml";

    [MenuItem("Tools/Practica 5/Crear o Reconstruir Escena 5 (Balatro Pop AR)")]
    public static void BuildPractice5Scene()
    {
        Scene baseScene = EditorSceneManager.OpenScene(BaseScene3Path, OpenSceneMode.Single);

        // Optimización móvil: desactivar sombras en la Directional Light para máximo FPS en Android
        Light dirLight = Object.FindFirstObjectByType<Light>();
        if (dirLight != null)
            dirLight.shadows = LightShadows.None;

        // Limpiar objetos de Práctica 3 dentro de Ground Plane Stage
        GameObject stageObj = GameObject.Find("Ground Plane Stage");
        if (stageObj != null)
        {
            for (int i = stageObj.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(stageObj.transform.GetChild(i).gameObject);

            DefaultObserverEventHandler stageHandler = stageObj.GetComponent<DefaultObserverEventHandler>();
            if (stageHandler != null)
                stageHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        GroundPlaneController oldCtrl = Object.FindFirstObjectByType<GroundPlaneController>();
        if (oldCtrl != null) Object.DestroyImmediate(oldCtrl.gameObject);

        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            Object.DestroyImmediate(c.gameObject);

        // 1. Crear ShooterGameManager como hijo del Ground Plane Stage (su origen 0,0,0 es el centro fijo X)
        GameObject zoneObj = new GameObject("BalatroPopZone");
        if (stageObj != null)
            zoneObj.transform.SetParent(stageObj.transform, false);
        zoneObj.transform.localPosition = Vector3.zero;
        zoneObj.transform.localRotation = Quaternion.identity;

        ShooterGameManager gameManager = zoneObj.AddComponent<ShooterGameManager>();

        // 2. Configurar Plane Finder (Height = 0.6 para mesas, DuplicateStage = false, DefaultPlaneIndicator_URP)
        GameObject setupObj = new GameObject("ShooterARSetup");
        ShooterARSetup arSetup = setupObj.AddComponent<ShooterARSetup>();
        arSetup.gameManager = gameManager;
        arSetup.planeFinder = Object.FindFirstObjectByType<PlaneFinderBehaviour>();

        if (arSetup.planeFinder != null)
        {
            SerializedObject pfSo = new SerializedObject(arSetup.planeFinder);
            SerializedProperty heightProp = pfSo.FindProperty("Height");
            if (heightProp != null) heightProp.floatValue = 0.6f;
            pfSo.ApplyModifiedPropertiesWithoutUndo();

            if (arSetup.planeFinder.PlaneIndicator == null)
            {
                GameObject indicator = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Packages/com.ptc.vuforia.engine/Vuforia/Prefabs/Variants/DefaultPlaneIndicator_URP.prefab");
                if (indicator != null)
                    arSetup.planeFinder.PlaneIndicator = indicator;
            }

            arSetup.contentPositioning = arSetup.planeFinder.GetComponent<ContentPositioningBehaviour>();
            arSetup.anchorInputListener = arSetup.planeFinder.GetComponent<AnchorInputListenerBehaviour>();

            if (arSetup.contentPositioning != null)
                arSetup.contentPositioning.DuplicateStage = false;
        }

        if (stageObj != null)
            arSetup.groundPlaneStage = stageObj.GetComponent<AnchorBehaviour>();

        // 3. Crear Marca 1: As de Corazones (ascorazones) -> Munición Roja ♥
        CreateAmmoMark(
            objName: "ImageTarget-AsCorazones",
            targetName: "ascorazones",
            aspectRatio: 1.428173f,
            ammoColor: AmmoColor.Red,
            gameManager: gameManager,
            spriteAssetPath: "Assets/Resources/Cartas/Corazones/Corazones_01_A.png",
            buttonLabel: "CARGAR ROJAS ♥",
            buttonColor: new Color(0.86f, 0.16f, 0.22f),
            worldOffset: new Vector3(-1.2f, 0f, 0f)
        );

        // 4. Crear Marca 2: As de Picas (aspicas) -> Munición Negra ♠ (con Joker flotando)
        CreateAmmoMark(
            objName: "ImageTarget-AsPicas",
            targetName: "aspicas",
            aspectRatio: 1.428173f,
            ammoColor: AmmoColor.Black,
            gameManager: gameManager,
            spriteAssetPath: "Assets/Comodines 8bits/PC _ Computer - Balatro - Jokers and Consumables - Jokers_0.png",
            buttonLabel: "CARGAR NEGRAS ♠",
            buttonColor: new Color(0.16f, 0.20f, 0.30f),
            worldOffset: new Vector3(1.2f, 0f, 0f)
        );

        // 5. Crear HUD Horizontal
        GameObject hudObj = new GameObject("ShooterHUD");
        ShooterHUD hud = hudObj.AddComponent<ShooterHUD>();
        hud.gameManager = gameManager;
        hud.arSetup = arSetup;

        // 6. Asegurar EventSystem compatible con InputSystem
        if (Object.FindFirstObjectByType<EventSystem>() == null)
        {
            GameObject esObj = new GameObject("EventSystem");
            esObj.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            esObj.AddComponent<InputSystemUIInputModule>();
#else
            esObj.AddComponent<StandaloneInputModule>();
#endif
        }

        EditorSceneManager.SaveScene(baseScene, ScenePath);
        AddSceneToBuildSettings(ScenePath);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Práctica 5] Escena 5 creada correctamente en: {ScenePath}");
        EditorUtility.DisplayDialog("Práctica 5 Lista",
            "Se ha creado 'Assets/Scenes/Escena5_BalatroPopAR.unity' y se ha activado en Build Settings para compilar el APK.",
            "OK");
    }

    private static void CreateAmmoMark(
        string objName,
        string targetName,
        float aspectRatio,
        AmmoColor ammoColor,
        ShooterGameManager gameManager,
        string spriteAssetPath,
        string buttonLabel,
        Color buttonColor,
        Vector3 worldOffset)
    {
        GameObject targetObj = new GameObject(objName);
        targetObj.transform.position = worldOffset;

        ImageTargetBehaviour itb = targetObj.AddComponent<ImageTargetBehaviour>();
        SerializedObject so = new SerializedObject(itb);
        SerializedProperty typeProp = so.FindProperty("mImageTargetType");
        SerializedProperty dbProp = so.FindProperty("mDataSetPath");
        SerializedProperty nameProp = so.FindProperty("mTrackableName");
        SerializedProperty initProp = so.FindProperty("mInitializedInEditor");
        SerializedProperty aspectProp = so.FindProperty("mAspectRatio");
        SerializedProperty widthProp = so.FindProperty("mWidth");
        SerializedProperty heightProp = so.FindProperty("mHeight");
        SerializedProperty upgradeProp = so.FindProperty("mTrackingOptimizationNeedsUpgrade");

        if (typeProp != null) typeProp.intValue = 0; // PREDEFINED
        if (dbProp != null) dbProp.stringValue = DatabasePath;
        if (nameProp != null) nameProp.stringValue = targetName;
        if (initProp != null) initProp.boolValue = true;
        if (aspectProp != null) aspectProp.floatValue = aspectRatio;
        if (widthProp != null) widthProp.floatValue = 1f;
        if (heightProp != null) heightProp.floatValue = aspectRatio;
        if (upgradeProp != null) upgradeProp.boolValue = false;
        so.ApplyModifiedPropertiesWithoutUndo();

        AmmoMarkController controller = targetObj.AddComponent<AmmoMarkController>();
        controller.ammoToEquip = ammoColor;
        controller.gameManager = gameManager;

        EnsureSpriteImport(spriteAssetPath);

        // Visual flotante encima de la marca
        GameObject visualObj = new GameObject("FloatingVisual");
        visualObj.transform.SetParent(targetObj.transform, false);
        visualObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        visualObj.transform.localScale = Vector3.one * 0.45f;
        SpriteRenderer sr = visualObj.AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spriteAssetPath);
        controller.floatingVisual = visualObj.transform;

        // Botón virtual 3D debajo (sin sombras para máximo rendimiento)
        GameObject btnObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        btnObj.name = "VirtualButton";
        btnObj.transform.SetParent(targetObj.transform, false);
        btnObj.transform.localPosition = new Vector3(0f, 0.05f, -0.48f);
        btnObj.transform.localScale = new Vector3(0.68f, 0.08f, 0.24f);

        MeshRenderer btnRend = btnObj.GetComponent<MeshRenderer>();
        if (btnRend != null)
        {
            btnRend.shadowCastingMode = ShadowCastingMode.Off;
            btnRend.receiveShadows = false;
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = buttonColor;
            btnRend.sharedMaterial = m;
        }

        AmmoVirtualButtonHitbox hitbox = btnObj.AddComponent<AmmoVirtualButtonHitbox>();
        hitbox.controller = controller;
        controller.virtualButtonTransform = btnObj.transform;

        // Etiqueta sobre el botón
        GameObject labelObj = new GameObject("ButtonLabel");
        labelObj.transform.SetParent(btnObj.transform, false);
        labelObj.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        labelObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        labelObj.transform.localScale = new Vector3(0.055f, 0.15f, 1f);
        TextMesh tm = labelObj.AddComponent<TextMesh>();
        tm.text = buttonLabel;
        tm.alignment = TextAlignment.Center;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.fontSize = 36;
        tm.fontStyle = FontStyle.Bold;
        tm.color = Color.white;
    }

    private static void EnsureSpriteImport(string assetPath)
    {
        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null && importer.textureType != TextureImporterType.Sprite)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }
    }

    private static void AddSceneToBuildSettings(string scenePath)
    {
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        bool found = false;
        for (int i = 0; i < scenes.Count; i++)
        {
            bool isTarget = scenes[i].path == scenePath;
            scenes[i].enabled = isTarget;
            if (isTarget) found = true;
        }
        if (!found)
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));

        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
#endif
