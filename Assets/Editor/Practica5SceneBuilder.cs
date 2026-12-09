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
/// Constructor automático para la Escena 5 (Práctica 5: "Balatro Pop AR" con 3 Marcas, sin Ground Plane):
/// - Marca Central (joker): fija y actualiza el centro del mundo 3D (los globos no desaparecen al apartarla).
/// - Marca As de Corazones (ascorazones) + Botón Virtual: carga munición ROJA.
/// - Marca As de Picas (aspicas) + Botón Virtual: carga munición NEGRA.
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

        // Optimización móvil: sin sombras en Directional Light
        Light dirLight = Object.FindFirstObjectByType<Light>();
        if (dirLight != null)
            dirLight.shadows = LightShadows.None;

        // Eliminar Ground Plane Stage, Plane Finder y controladores antiguos de Práctica 3
        GameObject stageObj = GameObject.Find("Ground Plane Stage");
        if (stageObj != null) Object.DestroyImmediate(stageObj);

        GameObject planeFinderObj = GameObject.Find("Plane Finder");
        if (planeFinderObj != null) Object.DestroyImmediate(planeFinderObj);

        GroundPlaneController oldCtrl = Object.FindFirstObjectByType<GroundPlaneController>();
        if (oldCtrl != null) Object.DestroyImmediate(oldCtrl.gameObject);

        foreach (Canvas c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            Object.DestroyImmediate(c.gameObject);

        // 1. Crear BalatroPopZone en la raíz de la escena (su posición se fija/actualiza con la marca Joker)
        GameObject zoneObj = new GameObject("BalatroPopZone");
        zoneObj.transform.position = Vector3.zero;
        zoneObj.transform.rotation = Quaternion.identity;
        ShooterGameManager gameManager = zoneObj.AddComponent<ShooterGameManager>();

        // 2. Crear 3ª Marca: Centro del Mundo (joker) — SIN DefaultObserverEventHandler para que no oculte nada
        ImageTargetBehaviour centerMark = CreateWorldCenterMark("ImageTarget-CentroMundo", "joker", 1.426758f, Vector3.zero);

        // 3. Crear ShooterARSetup vinculado a la marca central y al GameManager
        GameObject setupObj = new GameObject("ShooterARSetup");
        ShooterARSetup arSetup = setupObj.AddComponent<ShooterARSetup>();
        arSetup.worldCenterTarget = centerMark;
        arSetup.gameManager = gameManager;

        // 4. Crear Marca 1 de Munición: As de Corazones (ascorazones) -> Munición ROJA
        CreateAmmoMark(
            objName: "ImageTarget-AsCorazones",
            targetName: "ascorazones",
            aspectRatio: 1.428173f,
            ammoColor: AmmoColor.Red,
            gameManager: gameManager,
            spriteAssetPath: "Assets/Resources/Cartas/Corazones/Corazones_01_A.png",
            buttonLabel: "CARGAR ROJAS",
            buttonColor: new Color(0.86f, 0.16f, 0.22f),
            worldOffset: new Vector3(-1.2f, 0f, 0f)
        );

        // 5. Crear Marca 2 de Munición: As de Picas (aspicas) -> Munición NEGRA (con Joker flotando)
        CreateAmmoMark(
            objName: "ImageTarget-AsPicas",
            targetName: "aspicas",
            aspectRatio: 1.428173f,
            ammoColor: AmmoColor.Black,
            gameManager: gameManager,
            spriteAssetPath: "Assets/Comodines 8bits/PC _ Computer - Balatro - Jokers and Consumables - Jokers_0.png",
            buttonLabel: "CARGAR NEGRAS",
            buttonColor: new Color(0.16f, 0.20f, 0.30f),
            worldOffset: new Vector3(1.2f, 0f, 0f)
        );

        // 6. Crear HUD Vertical
        GameObject hudObj = new GameObject("ShooterHUD");
        ShooterHUD hud = hudObj.AddComponent<ShooterHUD>();
        hud.gameManager = gameManager;
        hud.arSetup = arSetup;

        // 7. Asegurar EventSystem compatible con InputSystem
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
        Debug.Log($"[Práctica 5] Escena 5 (3 Marcas, sin Ground Plane) creada correctamente en: {ScenePath}");
        EditorUtility.DisplayDialog("Práctica 5 Lista",
            "Se ha reconstruido 'Assets/Scenes/Escena5_BalatroPopAR.unity' con la 3ª marca (Joker) como centro del mundo (sin Ground Plane).",
            "OK");
    }

    private static ImageTargetBehaviour CreateWorldCenterMark(string objName, string targetName, float aspectRatio, Vector3 worldOffset)
    {
        GameObject targetObj = new GameObject(objName);
        targetObj.transform.position = worldOffset;

        ImageTargetBehaviour itb = targetObj.AddComponent<ImageTargetBehaviour>();
        ConfigureImageTarget(itb, targetName, aspectRatio);
        return itb;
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
        ConfigureImageTarget(itb, targetName, aspectRatio);

        AmmoMarkController controller = targetObj.AddComponent<AmmoMarkController>();
        controller.ammoToEquip = ammoColor;
        controller.gameManager = gameManager;

        EnsureSpriteImport(spriteAssetPath);

        // Visual flotante grande encima de la marca
        GameObject visualObj = new GameObject("FloatingVisual");
        visualObj.transform.SetParent(targetObj.transform, false);
        visualObj.transform.localPosition = new Vector3(0f, 0.65f, 0f);
        visualObj.transform.localScale = Vector3.one * 0.90f;
        SpriteRenderer sr = visualObj.AddComponent<SpriteRenderer>();
        sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spriteAssetPath);
        controller.floatingVisual = visualObj.transform;

        // Botón virtual 3D grande debajo (sin sombras)
        GameObject btnObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        btnObj.name = "VirtualButton";
        btnObj.transform.SetParent(targetObj.transform, false);
        btnObj.transform.localPosition = new Vector3(0f, 0.08f, -0.68f);
        btnObj.transform.localScale = new Vector3(1.15f, 0.14f, 0.42f);

        MeshRenderer btnRend = btnObj.GetComponent<MeshRenderer>();
        if (btnRend != null)
        {
            btnRend.shadowCastingMode = ShadowCastingMode.Off;
            btnRend.receiveShadows = false;
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (s != null)
            {
                Material m = new Material(s);
                m.color = buttonColor;
                btnRend.sharedMaterial = m;
            }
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

    private static void ConfigureImageTarget(ImageTargetBehaviour itb, string targetName, float aspectRatio)
    {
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
