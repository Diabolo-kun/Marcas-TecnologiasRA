#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

/// <summary>
/// Constructor automático para la escena de la Práctica 4:
/// "Assets/Scenes/Escena4_SolitarioAR.unity".
/// Ejecútalo desde el menú: Tools -> Practica 4 -> Crear o Reconstruir Escena Solitario AR.
/// </summary>
public static class Practica4SceneBuilder
{
    private const string ScenePath = "Assets/Scenes/Escena4_SolitarioAR.unity";
    private const string BaseScene3Path = "Assets/Scenes/Escena3.unity";
    private const string DatabasePath = "Vuforia/Base.xml";

    [MenuItem("Tools/Practica 4/Crear o Reconstruir Escena Solitario AR")]
    public static void BuildPractice4Scene()
    {
        // Abrimos Escena3 como base para heredar ARCamera, Directional Light, Global Volume, Plane Finder y Ground Plane Stage ya configurados
        Scene baseScene = EditorSceneManager.OpenScene(BaseScene3Path, OpenSceneMode.Single);

        // Limpiar los objetos de ejemplo de la Práctica 3 dentro de Ground Plane Stage y controladores antiguos
        GameObject stageObj = GameObject.Find("Ground Plane Stage");
        if (stageObj != null)
        {
            for (int i = stageObj.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(stageObj.transform.GetChild(i).gameObject);
            }
        }

        GroundPlaneController oldGpCtrl = Object.FindFirstObjectByType<GroundPlaneController>();
        if (oldGpCtrl != null) Object.DestroyImmediate(oldGpCtrl.gameObject);

        // Eliminar Canvas/EventSystem previos si existieran
        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            Object.DestroyImmediate(c.gameObject);

        // 1. Crear el Tablero de Solitario como hijo de Ground Plane Stage
        GameObject boardObj = new GameObject("SolitaireBoard");
        if (stageObj != null)
            boardObj.transform.SetParent(stageObj.transform, false);
        boardObj.transform.localPosition = Vector3.zero;
        boardObj.transform.localRotation = Quaternion.identity;

        SolitaireBoardManager boardManager = boardObj.AddComponent<SolitaireBoardManager>();
        GameObject balloonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Pruebas/GloboPrefab.prefab");
        boardManager.victoryBalloonPrefab = balloonPrefab;

        // 2. Crear controlador de Ground Plane + Raycast
        GameObject setupObj = new GameObject("SolitaireGroundPlaneSetup");
        SolitaireGroundPlaneSetup gpSetup = setupObj.AddComponent<SolitaireGroundPlaneSetup>();
        gpSetup.boardManager = boardManager;
        gpSetup.planeFinder = Object.FindFirstObjectByType<PlaneFinderBehaviour>();
        if (gpSetup.planeFinder != null)
        {
            gpSetup.contentPositioning = gpSetup.planeFinder.GetComponent<ContentPositioningBehaviour>();
            gpSetup.anchorInputListener = gpSetup.planeFinder.GetComponent<AnchorInputListenerBehaviour>();
            if (gpSetup.planeFinder.PlaneIndicator == null)
            {
                GameObject indicator = AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Packages/com.ptc.vuforia.engine/Vuforia/Prefabs/Variants/DefaultPlaneIndicator_URP.prefab");
                if (indicator != null)
                    gpSetup.planeFinder.PlaneIndicator = indicator;
            }
        }
        if (stageObj != null)
            gpSetup.groundPlaneStage = stageObj.GetComponent<AnchorBehaviour>();

        // 3. Crear Marca 1: As de Picas (aspicas) con Joker flotante (trampa) y botón debajo para dar vuelta a la carta oculta
        CreateVuforiaMark(
            objName: "ImageTarget-AsPicas",
            targetName: "aspicas",
            aspectRatio: 1.428173f,
            role: MarkRole.JokerReveal,
            boardManager: boardManager,
            spriteAssetPath: "Assets/Comodines 8bits/PC _ Computer - Balatro - Jokers and Consumables - Jokers_0.png",
            buttonLabel: "VOLTEAR CARTA",
            buttonColor: new Color(0.95f, 0.72f, 0.12f),
            worldOffset: new Vector3(-1.2f, 0f, 0f)
        );

        // 4. Crear Marca 2: As de Corazones (ascorazones) con botón debajo para Deshacer
        CreateVuforiaMark(
            objName: "ImageTarget-AsCorazones",
            targetName: "ascorazones",
            aspectRatio: 1.428173f,
            role: MarkRole.AsCorazonesUndo,
            boardManager: boardManager,
            spriteAssetPath: "Assets/Resources/Cartas/Corazones/Corazones_01_A.png",
            buttonLabel: "DESHACER",
            buttonColor: new Color(0.88f, 0.20f, 0.25f),
            worldOffset: new Vector3(1.2f, 0f, 0f)
        );

        // 5. Crear HUD
        GameObject hudObj = new GameObject("SolitaireHUD");
        SolitaireHUD hud = hudObj.AddComponent<SolitaireHUD>();
        hud.boardManager = boardManager;
        hud.groundPlaneSetup = gpSetup;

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

        // Guardar como nueva escena Escena4_SolitarioAR.unity
        EditorSceneManager.SaveScene(baseScene, ScenePath);
        AddSceneToBuildSettings(ScenePath);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Práctica 4] Escena creada y configurada correctamente en: {ScenePath}");
        EditorUtility.DisplayDialog("Práctica 4 Lista",
            "Se ha creado la escena 'Assets/Scenes/Escena4_SolitarioAR.unity' y se ha activado en Build Settings para compilar el APK.",
            "OK");
    }

    private static void CreateVuforiaMark(
        string objName,
        string targetName,
        float aspectRatio,
        MarkRole role,
        SolitaireBoardManager boardManager,
        string spriteAssetPath,
        string buttonLabel,
        Color buttonColor,
        Vector3 worldOffset)
    {
        GameObject targetObj = new GameObject(objName);
        targetObj.transform.position = worldOffset;

        ImageTargetBehaviour itb = targetObj.AddComponent<ImageTargetBehaviour>();
        // Configurar ImageTargetType = 0 (PREDEFINED), databasePath, targetName y dimensiones mediante SerializedObject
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

        SolitaireMarkController controller = targetObj.AddComponent<SolitaireMarkController>();
        controller.role = role;
        controller.boardManager = boardManager;

        // Asegurar que el sprite esté importado como Sprite 2D
        EnsureSpriteImport(spriteAssetPath);

        // Visual flotante sobre la marca
        GameObject visualObj = new GameObject("FloatingVisual");
        visualObj.transform.SetParent(targetObj.transform, false);
        visualObj.transform.localPosition = new Vector3(0f, 0.35f, 0f);
        visualObj.transform.localScale = Vector3.one * 0.45f;
        SpriteRenderer sr = visualObj.AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spriteAssetPath);
        controller.floatingVisual = visualObj.transform;

        // Botón virtual 3D debajo del visual (sobre la parte inferior de la marca)
        GameObject btnObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        btnObj.name = "VirtualButton";
        btnObj.transform.SetParent(targetObj.transform, false);
        btnObj.transform.localPosition = new Vector3(0f, 0.05f, -0.48f);
        btnObj.transform.localScale = new Vector3(0.62f, 0.08f, 0.22f);

        Renderer btnRend = btnObj.GetComponent<Renderer>();
        if (btnRend != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = buttonColor;
            btnRend.sharedMaterial = m;
        }

        SolitaireVirtualButtonHitbox hitbox = btnObj.AddComponent<SolitaireVirtualButtonHitbox>();
        hitbox.controller = controller;
        controller.virtualButtonTransform = btnObj.transform;

        // Etiqueta de texto sobre el botón
        GameObject labelObj = new GameObject("ButtonLabel");
        labelObj.transform.SetParent(btnObj.transform, false);
        labelObj.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        labelObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        labelObj.transform.localScale = new Vector3(0.06f, 0.16f, 1f);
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
