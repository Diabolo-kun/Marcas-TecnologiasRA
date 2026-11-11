using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Controlador principal para la Práctica 3 Evaluable:
/// "VUFORIA: Incluir OBJETOS VIRTUALES, sin usar MARCAS (Ground Plane)".
///
/// Cumple todos los requisitos mínimos y extras:
/// 1. Utiliza Vuforia Engine (ARCamera + PlaneFinderBehaviour + AnchorBehaviour / Ground Plane Stage).
/// 2. Permite seleccionar el objeto virtual a colocar entre 3 opciones distintas:
///    - Opción 1: Carta Joker 3D en Pedestal (Balatro)
///    - Opción 2: Globo 3D Animado
///    - Opción 3: Trofeo / Torre de Fichas de Casino 3D
/// 3. Permite colocar los objetos sobre las superficies horizontales detectadas (soporta modo Múltiple y modo Único).
/// 4. Mantiene los objetos registrados sobre el ancla de superficie (Ground Plane Stage).
/// 5. Permite seleccionar cualquier objeto colocado (tocándolo en pantalla) e interactuar con él mediante
///    acciones observables: Girar/Voltear, Auto-rotar, Escalar +/-, Cambiar Color/Joker, Animar/Flotar,
///    Desplazar sobre el plano (botones o arrastrando) y Eliminar.
/// </summary>
public class GroundPlaneController : MonoBehaviour
{
    [Header("Componentes Vuforia Ground Plane")]
    public PlaneFinderBehaviour planeFinder;
    public ContentPositioningBehaviour contentPositioning;
    public AnchorInputListenerBehaviour anchorInputListener;
    public AnchorBehaviour groundPlaneStage;

    [Header("Plantillas de Objetos Virtuales (Hijos del Ground Plane Stage)")]
    public GroundPlaneObjectInteractable cardPedestalTemplate;
    public GroundPlaneObjectInteractable balloonTemplate;
    public GroundPlaneObjectInteractable trophyTemplate;

    [Header("Configuración de Colocación")]
    [Tooltip("Índice del objeto seleccionado para colocar (0=Carta Joker, 1=Globo 3D, 2=Trofeo Fichas)")]
    public int selectedObjectIndex = 0;

    [Tooltip("Si está activo, cada toque en el plano instancia un nuevo ancla independiente (Duplicate Stage).")]
    public bool allowMultipleObjects = true;

    [Tooltip("Si está activo, permite colocar objetos sobre un plano virtual de respaldo cuando se prueba en PC/Editor sin cámara AR.")]
    public bool enableSimulationFloorFallback = true;

    [Tooltip("Permite arrastrar el objeto seleccionado manteniendo pulsado sobre el plano.")]
    public bool allowDragToMove = true;

    // Lista de objetos colocados actualmente en la escena
    private readonly List<GroundPlaneObjectInteractable> placedObjects = new List<GroundPlaneObjectInteractable>();
    private readonly List<GameObject> spawnedStageClones = new List<GameObject>();
    private GroundPlaneObjectInteractable currentSelectedObject;

    // Estado de seguimiento de superficie
    private bool vuforiaPlaneDetectedThisFrame = false;
    private float lastAutomaticHitTime = -10f;
    private HitTestResult lastHitTestResult;
    private bool hasValidHitResult = false;
    private bool interactiveHitTriggeredThisTap = false;
    private Material cachedSceneLitMaterial;

    // Plano de respaldo para pruebas rápidas en PC / Editor
    private GameObject simulationFloorObject;
    private Plane fallbackHorizontalPlane = new Plane(Vector3.up, Vector3.zero);

    // Control de arrastre
    private bool isDraggingSelectedObject = false;
    private Vector2 pointerDownScreenPos;
    private float pointerDownTime;

    // Referencias de Interfaz de Usuario (UI)
    private Canvas uiCanvas;
    private Text statusBannerText;
    private Text selectedInfoText;
    private readonly Button[] objectTypeButtons = new Button[3];
    private Button modeToggleButton;
    private Text modeToggleText;
    private Button simFloorToggleButton;
    private Text simFloorToggleText;
    private GameObject interactionPanelRoot;

    private static readonly string[] ObjectNames = new string[]
    {
        "Carta Joker 3D",
        "Globo 3D Animado",
        "Trofeo Fichas 3D"
    };

    private void Awake()
    {
        if (!Application.isEditor)
        {
            // En Android desactivamos la malla guía de PC por defecto para no tapar la cámara AR
            enableSimulationFloorFallback = false;
        }

        AutoFindVuforiaComponents();
        EnsureVirtualObjectTemplates();
        EnsureSimulationFloor();
        BuildUserInterface();
    }

    private void Start()
    {
        ConfigureVuforiaGroundPlaneEvents();
        SelectObjectToPlace(selectedObjectIndex);
        UpdateModeUI();
        UpdateStatusBanner("Apunta a una superficie horizontal o toca el suelo para colocar un objeto.");
    }

    private void OnDestroy()
    {
        if (anchorInputListener != null)
            anchorInputListener.OnInputReceivedEvent.RemoveListener(OnScreenTapReceived);

        if (planeFinder != null)
        {
            planeFinder.OnAutomaticHitTest.RemoveListener(OnVuforiaAutomaticHitTest);
            planeFinder.OnInteractiveHitTest.RemoveListener(OnVuforiaInteractiveHitTest);
        }

        if (contentPositioning != null)
            contentPositioning.OnContentPlaced.RemoveListener(OnVuforiaContentPlaced);
    }

    private void Update()
    {
        HandlePointerAndTouchInteraction();
        HandleKeyboardShortcuts();
        UpdatePlaneDetectionIndicatorStatus();
    }

    // =========================================================================
    // 1. CONFIGURACIÓN E INICIALIZACIÓN DE VUFORIA GROUND PLANE
    // =========================================================================

    private void AutoFindVuforiaComponents()
    {
        if (planeFinder == null)
            planeFinder = FindFirstObjectByType<PlaneFinderBehaviour>();

        if (planeFinder != null)
        {
            if (contentPositioning == null)
                contentPositioning = planeFinder.GetComponent<ContentPositioningBehaviour>();
            if (anchorInputListener == null)
                anchorInputListener = planeFinder.GetComponent<AnchorInputListenerBehaviour>();
        }

        if (groundPlaneStage == null)
        {
            if (contentPositioning != null && contentPositioning.AnchorStage != null)
                groundPlaneStage = contentPositioning.AnchorStage;
            else
                groundPlaneStage = FindFirstObjectByType<AnchorBehaviour>();
        }

        if (contentPositioning != null && groundPlaneStage != null)
        {
            contentPositioning.AnchorStage = groundPlaneStage;
            contentPositioning.DuplicateStage = allowMultipleObjects;
        }
    }

    /// <summary>
    /// Conecta los eventos de Vuforia filtrando toques sobre la UI o sobre objetos 3D ya colocados.
    /// </summary>
    private void ConfigureVuforiaGroundPlaneEvents()
    {
        if (anchorInputListener != null && planeFinder != null)
        {
            // Evitamos que el toque en botones de la UI dispare directamente PerformHitTest sin filtrar
            anchorInputListener.OnInputReceivedEvent.RemoveListener(planeFinder.PerformHitTest);
            anchorInputListener.OnInputReceivedEvent.RemoveListener(OnScreenTapReceived);
            anchorInputListener.OnInputReceivedEvent.AddListener(OnScreenTapReceived);
        }

        if (planeFinder != null)
        {
            planeFinder.OnAutomaticHitTest.RemoveListener(OnVuforiaAutomaticHitTest);
            planeFinder.OnAutomaticHitTest.AddListener(OnVuforiaAutomaticHitTest);

            planeFinder.OnInteractiveHitTest.RemoveListener(OnVuforiaInteractiveHitTest);
            planeFinder.OnInteractiveHitTest.AddListener(OnVuforiaInteractiveHitTest);
        }

        if (contentPositioning != null)
        {
            contentPositioning.DuplicateStage = allowMultipleObjects;
            contentPositioning.OnContentPlaced.RemoveListener(OnVuforiaContentPlaced);
            contentPositioning.OnContentPlaced.AddListener(OnVuforiaContentPlaced);
        }
    }

    private void OnVuforiaAutomaticHitTest(HitTestResult result)
    {
        vuforiaPlaneDetectedThisFrame = true;
        lastAutomaticHitTime = Time.time;
        lastHitTestResult = result;
        hasValidHitResult = true;
    }

    private void OnVuforiaInteractiveHitTest(HitTestResult result)
    {
        interactiveHitTriggeredThisTap = true;
        lastHitTestResult = result;
        hasValidHitResult = true;

        // Preparamos la plantilla del Ground Plane Stage para que contenga activo el objeto elegido
        PrepareStageTemplateForPlacement(selectedObjectIndex);

        // Si ContentPositioningBehaviour no está conectado en el Inspector, lo invocamos de forma segura
        if (contentPositioning != null && !HasPersistentCallToContentPositioning())
        {
            contentPositioning.DuplicateStage = allowMultipleObjects;
            contentPositioning.PositionContentAtPlaneAnchor(result);
        }
    }

    private bool HasPersistentCallToContentPositioning()
    {
        if (planeFinder == null || planeFinder.OnInteractiveHitTest == null)
            return false;

        int count = planeFinder.OnInteractiveHitTest.GetPersistentEventCount();
        for (int i = 0; i < count; i++)
        {
            string method = planeFinder.OnInteractiveHitTest.GetPersistentMethodName(i);
            if (method == nameof(ContentPositioningBehaviour.PositionContentAtPlaneAnchor))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Callback de Vuforia cuando ContentPositioningBehaviour ancla el contenido en el plano.
    /// </summary>
    public void OnVuforiaContentPlaced(GameObject placedRoot)
    {
        if (placedRoot == null)
            return;

        placedRoot.SetActive(true);

        DefaultObserverEventHandler observerHandler = placedRoot.GetComponent<DefaultObserverEventHandler>();
        if (observerHandler != null)
        {
            observerHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        if (allowMultipleObjects && groundPlaneStage != null && placedRoot != groundPlaneStage.gameObject)
        {
            if (!spawnedStageClones.Contains(placedRoot))
                spawnedStageClones.Add(placedRoot);

            // Ocultar las plantillas del Ground Plane Stage base original tras haberlo clonado
            GroundPlaneObjectInteractable[] baseTemplates = groundPlaneStage.GetComponentsInChildren<GroundPlaneObjectInteractable>(true);
            foreach (GroundPlaneObjectInteractable tmpl in baseTemplates)
            {
                if (tmpl != null)
                {
                    tmpl.isPlacedInWorld = false;
                    tmpl.gameObject.SetActive(false);
                }
            }
        }

        ActivateSelectedTemplateInsideStageRoot(placedRoot, selectedObjectIndex, out GroundPlaneObjectInteractable activeInteractable);

        if (activeInteractable != null)
        {
            activeInteractable.isPlacedInWorld = true;
            activeInteractable.gameObject.SetActive(true);
            activeInteractable.EnsureRenderersAndCollidersEnabled();
            EnableAllRenderersAndCollidersInStage(activeInteractable.gameObject);

            if (activeInteractable.balloonAnimator != null)
            {
                activeInteractable.balloonAnimator.StartAnimation(new Vector3(0f, 0.21f, 0f));
            }

            activeInteractable.CaptureCurrentAsBasePose();
            RegisterAndSelectPlacedObject(activeInteractable);
            UpdateStatusBanner($"Colocado '{activeInteractable.displayName}' sobre la superficie detectada.");
        }
    }

    // =========================================================================
    // 2. GESTIÓN DE PLANTILLAS DE LOS 3 OBJETOS VIRTUALES
    // =========================================================================

    private void EnsureVirtualObjectTemplates()
    {
        if (groundPlaneStage == null)
            return;

        DefaultObserverEventHandler stageObserver = groundPlaneStage.GetComponent<DefaultObserverEventHandler>();
        if (stageObserver != null)
        {
            stageObserver.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        Transform stageTransform = groundPlaneStage.transform;

        // Cacheamos un material válido ya serializado en la escena (URP Lit) para que nunca se pierda el shader en Android
        Renderer[] existingRenderers = groundPlaneStage.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in existingRenderers)
        {
            if (r != null && !(r is SpriteRenderer) && r.sharedMaterial != null &&
                r.sharedMaterial.shader != null && !r.sharedMaterial.shader.name.Contains("InternalErrorShader"))
            {
                cachedSceneLitMaterial = r.sharedMaterial;
                break;
            }
        }

        if (cardPedestalTemplate == null)
        {
            Transform t = stageTransform.Find("Obj1_CartaJokerPedestal");
            if (t != null)
                cardPedestalTemplate = t.GetComponent<GroundPlaneObjectInteractable>();
        }
        if (cardPedestalTemplate == null)
            cardPedestalTemplate = CreateCardPedestalTemplate(stageTransform);
        else
            ApplyMaterialsToCardTemplate(cardPedestalTemplate.transform);

        if (balloonTemplate == null)
        {
            Transform t = stageTransform.Find("Obj2_Globo3D");
            if (t != null)
                balloonTemplate = t.GetComponent<GroundPlaneObjectInteractable>();
        }
        if (balloonTemplate == null)
            balloonTemplate = CreateBalloonTemplate(stageTransform);
        else
            ApplyMaterialsToBalloonTemplate(balloonTemplate.transform);

        if (trophyTemplate == null)
        {
            Transform t = stageTransform.Find("Obj3_TrofeoFichas3D");
            if (t != null)
                trophyTemplate = t.GetComponent<GroundPlaneObjectInteractable>();
        }
        if (trophyTemplate == null)
            trophyTemplate = CreateCasinoTrophyTemplate(stageTransform);
        else
            ApplyMaterialsToTrophyTemplate(trophyTemplate.transform);

        // Al iniciar, ocultamos las plantillas base hasta que el usuario coloque un objeto en el plano
        if (cardPedestalTemplate != null)
        {
            cardPedestalTemplate.isPlacedInWorld = false;
            cardPedestalTemplate.gameObject.SetActive(false);
        }
        if (balloonTemplate != null)
        {
            balloonTemplate.isPlacedInWorld = false;
            balloonTemplate.gameObject.SetActive(false);
        }
        if (trophyTemplate != null)
        {
            trophyTemplate.isPlacedInWorld = false;
            trophyTemplate.gameObject.SetActive(false);
        }
    }

    private void ApplyMaterialsToCardTemplate(Transform root)
    {
        if (root == null) return;
        Transform baseCyl = root.Find("PedestalBase");
        if (baseCyl != null)
            ApplyURPMaterial(baseCyl.GetComponent<Renderer>(), new Color(0.85f, 0.18f, 0.22f, 1f));

        Transform rimCyl = root.Find("PedestalGoldRim");
        if (rimCyl != null)
            ApplyURPMaterial(rimCyl.GetComponent<Renderer>(), new Color(0.95f, 0.78f, 0.20f, 1f));
    }

    private void ApplyMaterialsToBalloonTemplate(Transform root)
    {
        if (root == null) return;
        Transform baseWeight = root.Find("BasePesoGlobo");
        if (baseWeight != null)
            ApplyURPMaterial(baseWeight.GetComponent<Renderer>(), new Color(0.25f, 0.30f, 0.38f, 1f));

        Transform cordel = root.Find("Cordel");
        if (cordel != null)
            ApplyURPMaterial(cordel.GetComponent<Renderer>(), new Color(0.92f, 0.92f, 0.92f, 1f));

        Transform sphere = root.Find("GloboEsfera");
        if (sphere != null)
        {
            ApplyURPMaterial(sphere.GetComponent<Renderer>(), new Color(0.18f, 0.60f, 0.98f, 1f));
            Transform knot = sphere.Find("NudoGlobo");
            if (knot == null)
            {
                GameObject knotGO = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                knotGO.name = "NudoGlobo";
                knotGO.transform.SetParent(sphere, false);
                knotGO.transform.localPosition = new Vector3(0f, -0.52f, 0f);
                knotGO.transform.localScale = new Vector3(0.18f, 0.12f, 0.18f);
                Collider kc = knotGO.GetComponent<Collider>();
                if (kc != null) Destroy(kc);
                knot = knotGO.transform;
            }
            ApplyURPMaterial(knot.GetComponent<Renderer>(), new Color(0.15f, 0.50f, 0.88f, 1f));
        }

        GroundPlaneObjectInteractable inter = root.GetComponent<GroundPlaneObjectInteractable>();
        if (inter != null)
            inter.CacheColorableRenderers();
    }

    private void ApplyMaterialsToTrophyTemplate(Transform root)
    {
        if (root == null) return;
        Color[] chipColors = new Color[]
        {
            new Color(0.88f, 0.16f, 0.22f, 1f),
            new Color(0.16f, 0.45f, 0.88f, 1f),
            new Color(0.18f, 0.72f, 0.36f, 1f),
            new Color(0.22f, 0.22f, 0.26f, 1f),
            new Color(0.65f, 0.22f, 0.85f, 1f)
        };

        for (int i = 0; i < 5; i++)
        {
            Transform chip = root.Find($"FichaCasino_{i + 1}");
            if (chip != null)
                ApplyURPMaterial(chip.GetComponent<Renderer>(), chipColors[i % chipColors.Length]);
        }

        Transform pillar = root.Find("ColumnaTrofeo");
        if (pillar != null)
            ApplyURPMaterial(pillar.GetComponent<Renderer>(), new Color(0.98f, 0.80f, 0.18f, 1f));

        Transform starA = root.Find("EstrellaTrofeoA");
        if (starA != null)
            ApplyURPMaterial(starA.GetComponent<Renderer>(), new Color(1.0f, 0.82f, 0.15f, 1f));

        Transform starB = root.Find("EstrellaTrofeoB");
        if (starB == null)
        {
            GameObject crownCubeB = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crownCubeB.name = "EstrellaTrofeoB";
            crownCubeB.transform.SetParent(root, false);
            crownCubeB.transform.localPosition = new Vector3(0f, 0.195f, 0f);
            crownCubeB.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
            crownCubeB.transform.localScale = new Vector3(0.095f, 0.095f, 0.095f);
            Collider bc = crownCubeB.GetComponent<Collider>();
            if (bc != null) Destroy(bc);
            starB = crownCubeB.transform;
        }
        ApplyURPMaterial(starB.GetComponent<Renderer>(), new Color(0.95f, 0.30f, 0.20f, 1f));

        GroundPlaneObjectInteractable inter = root.GetComponent<GroundPlaneObjectInteractable>();
        if (inter != null)
            inter.CacheColorableRenderers();
    }

    private GroundPlaneObjectInteractable CreateCardPedestalTemplate(Transform parent)
    {
        GameObject root = new GameObject("Obj1_CartaJokerPedestal");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // Base / Pedestal cilíndrico de casino
        GameObject baseCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseCyl.name = "PedestalBase";
        baseCyl.transform.SetParent(root.transform, false);
        baseCyl.transform.localPosition = new Vector3(0f, 0.015f, 0f);
        baseCyl.transform.localScale = new Vector3(0.16f, 0.015f, 0.16f);
        ApplyURPMaterial(baseCyl.GetComponent<Renderer>(), new Color(0.85f, 0.18f, 0.22f, 1f));

        GameObject rimCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        rimCyl.name = "PedestalGoldRim";
        rimCyl.transform.SetParent(root.transform, false);
        rimCyl.transform.localPosition = new Vector3(0f, 0.032f, 0f);
        rimCyl.transform.localScale = new Vector3(0.12f, 0.005f, 0.12f);
        ApplyURPMaterial(rimCyl.GetComponent<Renderer>(), new Color(0.95f, 0.78f, 0.20f, 1f));

        // Instanciar CardPrefab de Resources
        CardView cv = null;
        GameObject cardPrefab = Resources.Load<GameObject>("CardPrefab");
        if (cardPrefab != null)
        {
            GameObject cardInst = Instantiate(cardPrefab, root.transform);
            cardInst.name = "BalatroCard3D";
            cardInst.transform.localPosition = new Vector3(0f, 0.15f, 0f);
            cardInst.transform.localRotation = Quaternion.identity;
            cardInst.transform.localScale = new Vector3(0.16f, 0.16f, 0.16f);
            cv = cardInst.GetComponentInChildren<CardView>(true);

            Sprite[] jokers = Resources.LoadAll<Sprite>("PC _ Computer - Balatro - Jokers and Consumables - Jokers");
            Sprite[] backs = Resources.LoadAll<Sprite>("PC _ Computer - Balatro - Playing Cards - Enhancers and Backs");
            if (cv != null && jokers != null && jokers.Length > 0)
            {
                CardData data = new CardData();
                data.cardName = "Jimbo Clásico";
                data.frontSprite = jokers[0];
                if (backs != null && backs.Length > 0)
                    data.backSprite = backs[0];
                cv.Initialize(data);
            }
        }
        else
        {
            GameObject fallbackCard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            fallbackCard.name = "CardBody";
            fallbackCard.transform.SetParent(root.transform, false);
            fallbackCard.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            fallbackCard.transform.localScale = new Vector3(0.12f, 0.18f, 0.01f);
            ApplyURPMaterial(fallbackCard.GetComponent<Renderer>(), new Color(0.95f, 0.85f, 0.25f, 1f));
        }

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.14f, 0f);
        box.size = new Vector3(0.20f, 0.28f, 0.16f);

        GroundPlaneObjectInteractable interactable = root.AddComponent<GroundPlaneObjectInteractable>();
        interactable.objectType = GroundPlaneObjectInteractable.VirtualObjectType.CardPedestal;
        interactable.displayName = "Carta Joker 3D";
        interactable.cardView = cv;
        interactable.CacheColorableRenderers();
        return interactable;
    }

    private GroundPlaneObjectInteractable CreateBalloonTemplate(Transform parent)
    {
        GameObject root = new GameObject("Obj2_Globo3D");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // Base de anclaje del globo
        GameObject baseWeight = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        baseWeight.name = "BasePesoGlobo";
        baseWeight.transform.SetParent(root.transform, false);
        baseWeight.transform.localPosition = new Vector3(0f, 0.012f, 0f);
        baseWeight.transform.localScale = new Vector3(0.11f, 0.012f, 0.11f);
        ApplyURPMaterial(baseWeight.GetComponent<Renderer>(), new Color(0.25f, 0.30f, 0.38f, 1f));

        // Cordel del globo
        GameObject stringCyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        stringCyl.name = "Cordel";
        stringCyl.transform.SetParent(root.transform, false);
        stringCyl.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        stringCyl.transform.localScale = new Vector3(0.008f, 0.07f, 0.008f);
        ApplyURPMaterial(stringCyl.GetComponent<Renderer>(), new Color(0.92f, 0.92f, 0.92f, 1f));

        // Cuerpo esférico del globo
        GameObject balloonSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        balloonSphere.name = "GloboEsfera";
        balloonSphere.transform.SetParent(root.transform, false);
        balloonSphere.transform.localPosition = new Vector3(0f, 0.21f, 0f);
        balloonSphere.transform.localScale = new Vector3(0.16f, 0.19f, 0.16f);
        ApplyURPMaterial(balloonSphere.GetComponent<Renderer>(), new Color(0.18f, 0.60f, 0.98f, 1f));

        // Nudo inferior del globo
        GameObject knot = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        knot.name = "NudoGlobo";
        knot.transform.SetParent(balloonSphere.transform, false);
        knot.transform.localPosition = new Vector3(0f, -0.52f, 0f);
        knot.transform.localScale = new Vector3(0.18f, 0.12f, 0.18f);
        ApplyURPMaterial(knot.GetComponent<Renderer>(), new Color(0.15f, 0.50f, 0.88f, 1f));

        BalloonAnimator anim = balloonSphere.AddComponent<BalloonAnimator>();
        anim.movementAxis = BalloonAnimator.MovementAxis.Local_Y_Normal;
        anim.minHeight = 0.05f;
        anim.maxHeight = 0.12f;
        anim.riseDuration = 0.8f;
        anim.bobbingAmplitude = 0.025f;
        anim.bobbingFrequency = 1.6f;

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.16f, 0f);
        box.size = new Vector3(0.20f, 0.32f, 0.20f);

        GroundPlaneObjectInteractable interactable = root.AddComponent<GroundPlaneObjectInteractable>();
        interactable.objectType = GroundPlaneObjectInteractable.VirtualObjectType.Balloon3D;
        interactable.displayName = "Globo 3D Animado";
        interactable.balloonAnimator = anim;
        interactable.CacheColorableRenderers();
        return interactable;
    }

    private GroundPlaneObjectInteractable CreateCasinoTrophyTemplate(Transform parent)
    {
        GameObject root = new GameObject("Obj3_TrofeoFichas3D");
        root.transform.SetParent(parent, false);
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        Color[] chipColors = new Color[]
        {
            new Color(0.88f, 0.16f, 0.22f, 1f),
            new Color(0.16f, 0.45f, 0.88f, 1f),
            new Color(0.18f, 0.72f, 0.36f, 1f),
            new Color(0.22f, 0.22f, 0.26f, 1f),
            new Color(0.65f, 0.22f, 0.85f, 1f)
        };

        // Torre escalonada de 5 fichas de casino 3D
        for (int i = 0; i < 5; i++)
        {
            GameObject chip = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            chip.name = $"FichaCasino_{i + 1}";
            chip.transform.SetParent(root.transform, false);
            float yPos = 0.012f + i * 0.024f;
            float offsetX = (i % 2 == 0) ? 0.006f : -0.006f;
            float scaleXZ = 0.17f - i * 0.012f;
            chip.transform.localPosition = new Vector3(offsetX, yPos, 0f);
            chip.transform.localScale = new Vector3(scaleXZ, 0.011f, scaleXZ);
            ApplyURPMaterial(chip.GetComponent<Renderer>(), chipColors[i % chipColors.Length]);
        }

        // Columna central dorada y diamante/estrella superior
        GameObject pillar = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        pillar.name = "ColumnaTrofeo";
        pillar.transform.SetParent(root.transform, false);
        pillar.transform.localPosition = new Vector3(0f, 0.145f, 0f);
        pillar.transform.localScale = new Vector3(0.05f, 0.03f, 0.05f);
        ApplyURPMaterial(pillar.GetComponent<Renderer>(), new Color(0.98f, 0.80f, 0.18f, 1f));

        GameObject crownCubeA = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crownCubeA.name = "EstrellaTrofeoA";
        crownCubeA.transform.SetParent(root.transform, false);
        crownCubeA.transform.localPosition = new Vector3(0f, 0.215f, 0f);
        crownCubeA.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
        crownCubeA.transform.localScale = new Vector3(0.09f, 0.09f, 0.09f);
        ApplyURPMaterial(crownCubeA.GetComponent<Renderer>(), new Color(1.0f, 0.82f, 0.15f, 1f));

        GameObject crownCubeB = GameObject.CreatePrimitive(PrimitiveType.Cube);
        crownCubeB.name = "EstrellaTrofeoB";
        crownCubeB.transform.SetParent(root.transform, false);
        crownCubeB.transform.localPosition = new Vector3(0f, 0.215f, 0f);
        crownCubeB.transform.localRotation = Quaternion.Euler(45f, 45f, 0f);
        crownCubeB.transform.localScale = new Vector3(0.09f, 0.09f, 0.09f);
        ApplyURPMaterial(crownCubeB.GetComponent<Renderer>(), new Color(0.95f, 0.30f, 0.20f, 1f));

        BoxCollider box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0.14f, 0f);
        box.size = new Vector3(0.20f, 0.28f, 0.20f);

        GroundPlaneObjectInteractable interactable = root.AddComponent<GroundPlaneObjectInteractable>();
        interactable.objectType = GroundPlaneObjectInteractable.VirtualObjectType.CasinoTrophy3D;
        interactable.displayName = "Trofeo Fichas 3D";
        interactable.autoRotate = true;
        interactable.CacheColorableRenderers();
        return interactable;
    }

    private void ApplyURPMaterial(Renderer rend, Color color)
    {
        if (rend == null)
            return;

        Material mat = null;

        if (cachedSceneLitMaterial != null)
        {
            mat = new Material(cachedSceneLitMaterial);
        }
        else if (rend.sharedMaterial != null && rend.sharedMaterial.shader != null &&
                 !rend.sharedMaterial.shader.name.Contains("InternalErrorShader"))
        {
            mat = new Material(rend.sharedMaterial);
            cachedSceneLitMaterial = rend.sharedMaterial;
        }
        else
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader != null)
                mat = new Material(shader);
        }

        if (mat != null)
        {
            mat.color = color;
            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", color);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", color);
            rend.material = mat;
        }
    }

    private void PrepareStageTemplateForPlacement(int objectIndex)
    {
        if (groundPlaneStage == null)
            return;

        ActivateSelectedTemplateInsideStageRoot(groundPlaneStage.gameObject, objectIndex, out _);
    }

    private void ActivateSelectedTemplateInsideStageRoot(
        GameObject stageRoot,
        int objectIndex,
        out GroundPlaneObjectInteractable activeInteractable)
    {
        activeInteractable = null;
        if (stageRoot == null)
            return;

        GroundPlaneObjectInteractable[] interactables = stageRoot.GetComponentsInChildren<GroundPlaneObjectInteractable>(true);
        foreach (GroundPlaneObjectInteractable item in interactables)
        {
            bool match = ((int)item.objectType == objectIndex);
            item.isPlacedInWorld = match && (groundPlaneStage == null || stageRoot != groundPlaneStage.gameObject || !allowMultipleObjects);
            item.gameObject.SetActive(match);
            if (match)
            {
                activeInteractable = item;
                item.EnsureRenderersAndCollidersEnabled();
            }
        }
    }

    // =========================================================================
    // 3. ENTRADA DE USUARIO: COLOCACIÓN EN PLANO, SELECCIÓN Y ARRASTRE 3D
    // =========================================================================

    /// <summary>
    /// Recibe el toque/clic filtrado desde AnchorInputListenerBehaviour.
    /// Ignora clics sobre la UI o sobre objetos 3D ya colocados.
    /// </summary>
    public void OnScreenTapReceived(Vector2 screenPosition)
    {
        if (IsPointerOverUI(screenPosition))
            return;

        // Si el usuario ha tocado un objeto virtual ya colocado, lo seleccionamos en lugar de colocar otro encima
        GroundPlaneObjectInteractable hitInteractable = RaycastInteractableAtScreenPos(screenPosition);
        if (hitInteractable != null)
        {
            SelectPlacedObject(hitInteractable);
            UpdateStatusBanner($"Objeto seleccionado: '{hitInteractable.displayName}'. Usa los botones inferiores para interactuar.");
            return;
        }

        // Preparamos la plantilla en el Ground Plane Stage antes del HitTest de Vuforia
        PrepareStageTemplateForPlacement(selectedObjectIndex);

        interactiveHitTriggeredThisTap = false;

        if (planeFinder != null)
        {
            planeFinder.PerformHitTest(screenPosition);
        }

        if (!interactiveHitTriggeredThisTap)
        {
            if (hasValidHitResult)
            {
                OnVuforiaInteractiveHitTest(lastHitTestResult);
            }
            else if (enableSimulationFloorFallback || Application.isEditor)
            {
                PlaceObjectOnSimulationFloor(screenPosition);
            }
            else
            {
                // En móvil, si el usuario toca la pantalla antes de que Vuforia bloquee el plano en ese punto exacto,
                // colocamos igualmente el objeto en el plano estimado frente a la cámara para que siempre sea visible
                PlaceObjectOnSimulationFloor(screenPosition);
            }
        }
    }

    private void HandlePointerAndTouchInteraction()
    {
        if (GetPointerDown(out Vector2 downPos))
        {
            pointerDownScreenPos = downPos;
            pointerDownTime = Time.time;
            isDraggingSelectedObject = false;

            if (!IsPointerOverUI(downPos))
            {
                GroundPlaneObjectInteractable hitObj = RaycastInteractableAtScreenPos(downPos);
                if (hitObj != null)
                {
                    SelectPlacedObject(hitObj);
                    if (allowDragToMove)
                        isDraggingSelectedObject = true;
                }
                else if (anchorInputListener == null || !anchorInputListener.enabled)
                {
                    // Si AnchorInputListener no está activo, gestionamos el toque directamente
                    OnScreenTapReceived(downPos);
                }
            }
        }

        if (allowDragToMove && isDraggingSelectedObject && currentSelectedObject != null && GetPointerHeld(out Vector2 heldPos))
        {
            if (!IsPointerOverUI(heldPos) && Vector2.Distance(heldPos, pointerDownScreenPos) > 14f && (Time.time - pointerDownTime) > 0.12f)
            {
                DragSelectedObjectToScreenPosition(heldPos);
            }
        }

        if (GetPointerUp())
        {
            isDraggingSelectedObject = false;
        }
    }

    private void DragSelectedObjectToScreenPosition(Vector2 screenPosition)
    {
        if (currentSelectedObject == null)
            return;

        Camera cam = Camera.main;
        if (cam == null)
            return;

        Transform stageParent = currentSelectedObject.transform.parent;
        Vector3 planeNormal = stageParent != null ? stageParent.up : Vector3.up;
        Vector3 planePoint = stageParent != null ? stageParent.position : Vector3.zero;
        Plane stagePlane = new Plane(planeNormal, planePoint);

        Ray ray = cam.ScreenPointToRay(screenPosition);
        if (stagePlane.Raycast(ray, out float enter) && enter > 0.05f && enter < 15f)
        {
            Vector3 worldHit = ray.GetPoint(enter);
            if (stageParent != null)
            {
                Vector3 localHit = stageParent.InverseTransformPoint(worldHit);
                currentSelectedObject.SetPlanarLocalPosition(localHit);
            }
            else
            {
                currentSelectedObject.transform.position = worldHit;
            }
        }
    }

    private GroundPlaneObjectInteractable RaycastInteractableAtScreenPos(Vector2 screenPos)
    {
        Camera cam = Camera.main;
        if (cam == null)
            return null;

        Ray ray = cam.ScreenPointToRay(screenPos);
        if (Physics.Raycast(ray, out RaycastHit hit, 25f))
        {
            GroundPlaneObjectInteractable interactable = hit.collider.GetComponentInParent<GroundPlaneObjectInteractable>();
            if (interactable != null && interactable.gameObject.activeInHierarchy)
                return interactable;
        }
        return null;
    }

    // =========================================================================
    // 4. MODO DE SIMULACIÓN DE SUELO (PARA PRUEBAS EN PC / SIN CÁMARA)
    // =========================================================================

    private void EnsureSimulationFloor()
    {
        if (simulationFloorObject != null)
            return;

        simulationFloorObject = GameObject.CreatePrimitive(PrimitiveType.Plane);
        simulationFloorObject.name = "SimulationGroundFloor_PC";
        simulationFloorObject.transform.position = new Vector3(0f, -0.25f, 1.15f);
        simulationFloorObject.transform.rotation = Quaternion.identity;
        simulationFloorObject.transform.localScale = new Vector3(0.25f, 1f, 0.25f);

        Collider col = simulationFloorObject.GetComponent<Collider>();
        if (col != null)
            Destroy(col);

        Renderer rend = simulationFloorObject.GetComponent<Renderer>();
        if (rend != null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                shader = Shader.Find("Standard");

            if (shader != null)
            {
                Material mat = new Material(shader);
                Color gridColor = new Color(0.14f, 0.28f, 0.36f, 1f);
                mat.color = gridColor;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", gridColor);
                rend.material = mat;
            }
        }

        fallbackHorizontalPlane = new Plane(Vector3.up, simulationFloorObject.transform.position);
        simulationFloorObject.SetActive(enableSimulationFloorFallback);
    }

    private void PlaceObjectOnSimulationFloor(Vector2 screenPos)
    {
        Camera cam = Camera.main;
        if (cam == null || groundPlaneStage == null)
            return;

        if (simulationFloorObject != null)
            fallbackHorizontalPlane = new Plane(Vector3.up, simulationFloorObject.transform.position);

        Ray ray = cam.ScreenPointToRay(screenPos);
        Vector3 spawnPoint;

        if (fallbackHorizontalPlane.Raycast(ray, out float enter) && enter > 0.1f && enter < 15f)
        {
            spawnPoint = ray.GetPoint(enter);
        }
        else
        {
            spawnPoint = cam.transform.position + cam.transform.forward * 1.1f;
            spawnPoint.y = simulationFloorObject != null ? simulationFloorObject.transform.position.y : -0.25f;
        }

        Vector3 lookDir = cam.transform.position - spawnPoint;
        lookDir.y = 0f;
        Quaternion spawnRot = lookDir.sqrMagnitude > 0.001f
            ? Quaternion.LookRotation(-lookDir.normalized, Vector3.up)
            : Quaternion.identity;

        if (allowMultipleObjects)
        {
            PrepareStageTemplateForPlacement(selectedObjectIndex);
            GameObject cloneStage = Instantiate(groundPlaneStage.gameObject, spawnPoint, spawnRot);
            cloneStage.name = $"GroundPlaneStage_Placed_{spawnedStageClones.Count + 1}";
            cloneStage.SetActive(true);
            EnableAllRenderersAndCollidersInStage(cloneStage);
            OnVuforiaContentPlaced(cloneStage);
        }
        else
        {
            groundPlaneStage.transform.SetPositionAndRotation(spawnPoint, spawnRot);
            groundPlaneStage.gameObject.SetActive(true);
            EnableAllRenderersAndCollidersInStage(groundPlaneStage.gameObject);
            OnVuforiaContentPlaced(groundPlaneStage.gameObject);
        }
    }

    private void EnableAllRenderersAndCollidersInStage(GameObject stageObj)
    {
        if (stageObj == null)
            return;

        foreach (Renderer r in stageObj.GetComponentsInChildren<Renderer>(true))
            r.enabled = true;
        foreach (Collider c in stageObj.GetComponentsInChildren<Collider>(true))
            c.enabled = true;
        foreach (Canvas cv in stageObj.GetComponentsInChildren<Canvas>(true))
            cv.enabled = true;
    }

    // =========================================================================
    // 5. ACCIONES PÚBLICAS PARA SELECCIÓN E INTERACCIÓN (UI Y TECLADO)
    // =========================================================================

    /// <summary>
    /// Selecciona cuál de los 3 objetos virtuales se colocará en el plano al tocar la superficie.
    /// </summary>
    public void SelectObjectToPlace(int index)
    {
        selectedObjectIndex = Mathf.Clamp(index, 0, 2);

        for (int i = 0; i < objectTypeButtons.Length; i++)
        {
            if (objectTypeButtons[i] == null)
                continue;

            UnityEngine.UI.Image img = objectTypeButtons[i].GetComponent<UnityEngine.UI.Image>();
            if (img != null)
            {
                img.color = (i == selectedObjectIndex)
                    ? new Color(0.16f, 0.72f, 0.42f, 0.96f)
                    : new Color(0.18f, 0.22f, 0.30f, 0.90f);
            }
        }

        // Si estamos en modo de un único Stage y ya hay un objeto colocado en el Ground Plane Stage,
        // actualizamos también el objeto visible en el Stage inmediatamente.
        if (!allowMultipleObjects && groundPlaneStage != null && placedObjects.Count > 0)
        {
            ActivateSelectedTemplateInsideStageRoot(groundPlaneStage.gameObject, selectedObjectIndex, out GroundPlaneObjectInteractable activeObj);
            if (activeObj != null)
            {
                activeObj.isPlacedInWorld = true;
                activeObj.gameObject.SetActive(true);
                activeObj.EnsureRenderersAndCollidersEnabled();
                EnableAllRenderersAndCollidersInStage(activeObj.gameObject);
                if (activeObj.balloonAnimator != null)
                {
                    activeObj.balloonAnimator.StartAnimation(new Vector3(0f, 0.21f, 0f));
                }
                placedObjects.RemoveAll(item => item == null || !item.gameObject.activeInHierarchy);
                RegisterAndSelectPlacedObject(activeObj);
            }
        }

        UpdateStatusBanner($"Objeto elegido para colocar: {ObjectNames[selectedObjectIndex]}. Toca una superficie horizontal.");
    }

    private void RegisterAndSelectPlacedObject(GroundPlaneObjectInteractable obj)
    {
        if (obj == null)
            return;

        placedObjects.RemoveAll(item => item == null);
        if (!placedObjects.Contains(obj))
            placedObjects.Add(obj);

        SelectPlacedObject(obj);
    }

    public void SelectPlacedObject(GroundPlaneObjectInteractable obj)
    {
        placedObjects.RemoveAll(item => item == null);

        foreach (GroundPlaneObjectInteractable item in placedObjects)
        {
            if (item != null)
                item.SetSelected(item == obj);
        }

        currentSelectedObject = obj;
        UpdateSelectedObjectUI();
    }

    public void CycleSelectedPlacedObject()
    {
        placedObjects.RemoveAll(item => item == null || !item.gameObject.activeInHierarchy);
        if (placedObjects.Count == 0)
        {
            UpdateStatusBanner("Aún no hay objetos colocados en la superficie.");
            return;
        }

        int currentIdx = placedObjects.IndexOf(currentSelectedObject);
        int nextIdx = (currentIdx + 1) % placedObjects.Count;
        SelectPlacedObject(placedObjects[nextIdx]);
        UpdateStatusBanner($"Seleccionado objeto #{nextIdx + 1}: {currentSelectedObject.displayName}");
    }

    public void ActionRotateSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.RotateStep(45f);
        UpdateStatusBanner(msg);
    }

    public void ActionToggleAutoRotateSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.ToggleAutoRotate();
        UpdateStatusBanner(msg);
    }

    public void ActionScaleUpSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.ModifyScale(+0.22f);
        UpdateStatusBanner(msg);
    }

    public void ActionScaleDownSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.ModifyScale(-0.22f);
        UpdateStatusBanner(msg);
    }

    public void ActionChangeColorOrJokerSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.CycleColorOrVariant();
        UpdateStatusBanner(msg);
    }

    public void ActionAnimateSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.TriggerActionAnimation();
        UpdateStatusBanner(msg);
    }

    public void ActionMoveSelected(Vector2 planarStep)
    {
        if (!EnsureObjectSelectedForAction()) return;
        string msg = currentSelectedObject.MoveOnPlane(planarStep);
        UpdateStatusBanner(msg);
    }

    public void ActionDeleteSelected()
    {
        if (!EnsureObjectSelectedForAction()) return;

        GroundPlaneObjectInteractable toRemove = currentSelectedObject;
        string removedName = toRemove.displayName;
        placedObjects.Remove(toRemove);

        Transform parentStage = toRemove.transform.parent;
        if (parentStage != null && groundPlaneStage != null && parentStage.gameObject != groundPlaneStage.gameObject)
        {
            spawnedStageClones.Remove(parentStage.gameObject);
            Destroy(parentStage.gameObject);
        }
        else
        {
            toRemove.ResetObjectState();
            toRemove.SetSelected(false);
            toRemove.gameObject.SetActive(false);
        }

        currentSelectedObject = placedObjects.Count > 0 ? placedObjects[placedObjects.Count - 1] : null;
        if (currentSelectedObject != null)
            currentSelectedObject.SetSelected(true);

        UpdateSelectedObjectUI();
        UpdateStatusBanner($"Objeto '{removedName}' eliminado de la superficie.");
    }

    public void ActionClearAllObjects()
    {
        for (int i = spawnedStageClones.Count - 1; i >= 0; i--)
        {
            if (spawnedStageClones[i] != null)
                Destroy(spawnedStageClones[i]);
        }
        spawnedStageClones.Clear();
        placedObjects.Clear();
        currentSelectedObject = null;

        if (cardPedestalTemplate != null)
        {
            cardPedestalTemplate.ResetObjectState();
            cardPedestalTemplate.SetSelected(false);
            cardPedestalTemplate.gameObject.SetActive(false);
        }
        if (balloonTemplate != null)
        {
            balloonTemplate.ResetObjectState();
            balloonTemplate.SetSelected(false);
            balloonTemplate.gameObject.SetActive(false);
        }
        if (trophyTemplate != null)
        {
            trophyTemplate.ResetObjectState();
            trophyTemplate.SetSelected(false);
            trophyTemplate.gameObject.SetActive(false);
        }

        UpdateSelectedObjectUI();
        UpdateStatusBanner("Todos los objetos virtuales han sido eliminados del plano.");
    }

    public void ToggleDuplicateStageMode()
    {
        allowMultipleObjects = !allowMultipleObjects;
        if (contentPositioning != null)
            contentPositioning.DuplicateStage = allowMultipleObjects;

        UpdateModeUI();
        UpdateStatusBanner(allowMultipleObjects
            ? "Modo Múltiple activado (Duplicate Stage ON): Cada toque coloca un nuevo objeto."
            : "Modo Único activado (Duplicate Stage OFF): El toque reposiciona el objeto en el Stage.");
    }

    public void ToggleSimulationFloor()
    {
        enableSimulationFloorFallback = !enableSimulationFloorFallback;
        if (simulationFloorObject != null)
            simulationFloorObject.SetActive(enableSimulationFloorFallback);

        UpdateModeUI();
        UpdateStatusBanner(enableSimulationFloorFallback
            ? "Suelo Guía PC activado: Puedes colocar objetos con clic aunque no uses webcam."
            : "Suelo Guía PC oculto: Usando exclusivamente detección de planos de Vuforia.");
    }

    private bool EnsureObjectSelectedForAction()
    {
        placedObjects.RemoveAll(item => item == null || !item.gameObject.activeInHierarchy);
        if (currentSelectedObject == null && placedObjects.Count > 0)
            SelectPlacedObject(placedObjects[placedObjects.Count - 1]);

        if (currentSelectedObject == null)
        {
            UpdateStatusBanner("Primero coloca un objeto tocando sobre la superficie horizontal.");
            return false;
        }
        return true;
    }

    private void HandleKeyboardShortcuts()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null)
        {
            if (Keyboard.current.digit1Key.wasPressedThisFrame) SelectObjectToPlace(0);
            if (Keyboard.current.digit2Key.wasPressedThisFrame) SelectObjectToPlace(1);
            if (Keyboard.current.digit3Key.wasPressedThisFrame) SelectObjectToPlace(2);
            if (Keyboard.current.rKey.wasPressedThisFrame) ActionRotateSelected();
            if (Keyboard.current.cKey.wasPressedThisFrame) ActionChangeColorOrJokerSelected();
            if (Keyboard.current.spaceKey.wasPressedThisFrame) ActionAnimateSelected();
            if (Keyboard.current.eKey.wasPressedThisFrame || Keyboard.current.equalsKey.wasPressedThisFrame) ActionScaleUpSelected();
            if (Keyboard.current.qKey.wasPressedThisFrame || Keyboard.current.minusKey.wasPressedThisFrame) ActionScaleDownSelected();
            if (Keyboard.current.deleteKey.wasPressedThisFrame || Keyboard.current.backspaceKey.wasPressedThisFrame) ActionDeleteSelected();
            if (Keyboard.current.tabKey.wasPressedThisFrame) CycleSelectedPlacedObject();

            if (Keyboard.current.leftArrowKey.wasPressedThisFrame || Keyboard.current.aKey.wasPressedThisFrame)
                ActionMoveSelected(new Vector2(-0.08f, 0f));
            if (Keyboard.current.rightArrowKey.wasPressedThisFrame || Keyboard.current.dKey.wasPressedThisFrame)
                ActionMoveSelected(new Vector2(0.08f, 0f));
            if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                ActionMoveSelected(new Vector2(0f, 0.08f));
            if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame)
                ActionMoveSelected(new Vector2(0f, -0.08f));
            return;
        }
#endif
        if (Input.GetKeyDown(KeyCode.Alpha1)) SelectObjectToPlace(0);
        if (Input.GetKeyDown(KeyCode.Alpha2)) SelectObjectToPlace(1);
        if (Input.GetKeyDown(KeyCode.Alpha3)) SelectObjectToPlace(2);
        if (Input.GetKeyDown(KeyCode.R)) ActionRotateSelected();
        if (Input.GetKeyDown(KeyCode.C)) ActionChangeColorOrJokerSelected();
        if (Input.GetKeyDown(KeyCode.Space)) ActionAnimateSelected();
        if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Plus)) ActionScaleUpSelected();
        if (Input.GetKeyDown(KeyCode.Q) || Input.GetKeyDown(KeyCode.Minus)) ActionScaleDownSelected();
        if (Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace)) ActionDeleteSelected();
        if (Input.GetKeyDown(KeyCode.Tab)) CycleSelectedPlacedObject();

        if (Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.A)) ActionMoveSelected(new Vector2(-0.08f, 0f));
        if (Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.D)) ActionMoveSelected(new Vector2(0.08f, 0f));
        if (Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.W)) ActionMoveSelected(new Vector2(0f, 0.08f));
        if (Input.GetKeyDown(KeyCode.DownArrow) || Input.GetKeyDown(KeyCode.S)) ActionMoveSelected(new Vector2(0f, -0.08f));
    }

    private void UpdatePlaneDetectionIndicatorStatus()
    {
        // Si Vuforia detecta plano real, ocultamos automáticamente la rejilla de simulación PC para no tapar la cámara AR
        if (vuforiaPlaneDetectedThisFrame && simulationFloorObject != null && simulationFloorObject.activeSelf && !Application.isEditor)
        {
            simulationFloorObject.SetActive(false);
        }
        vuforiaPlaneDetectedThisFrame = false;
    }

    // =========================================================================
    // 6. CONSTRUCCIÓN DE INTERFAZ DE USUARIO (CANVAS RESPONSIVO)
    // =========================================================================

    private void BuildUserInterface()
    {
        EnsureEventSystem();

        GameObject canvasObj = new GameObject("GroundPlaneUI_Canvas");
        canvasObj.transform.SetParent(transform, false);
        uiCanvas = canvasObj.AddComponent<Canvas>();
        uiCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        uiCanvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<GraphicRaycaster>();

        Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (defaultFont == null)
            defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

        // --- PANEL SUPERIOR: ESTADO Y SELECCIÓN DEL OBJETO VIRTUAL (Anclajes proporcionales 0..1) ---
        GameObject topBar = CreateUIPanelNormalized(canvasObj.transform, "TopSelectorBar",
            new Vector2(0.015f, 0.81f), new Vector2(0.985f, 0.99f),
            new Color(0.08f, 0.10f, 0.15f, 0.90f));

        // Fila 1 Superior (Estado + Botones de Modo y Guía PC)
        statusBannerText = CreateUITextNormalized(topBar.transform, "StatusBannerText", defaultFont,
            "Práctica 3 - Ground Plane Vuforia", 22, TextAnchor.MiddleLeft,
            new Vector2(0.02f, 0.67f), new Vector2(0.54f, 0.97f),
            new Color(0.95f, 0.96f, 1f, 1f));

        modeToggleButton = CreateUIButtonNormalized(topBar.transform, "BtnModeToggle", defaultFont,
            "Modo: Múltiple", 18,
            new Vector2(0.55f, 0.68f), new Vector2(0.775f, 0.96f),
            new Color(0.22f, 0.42f, 0.78f, 0.95f), ToggleDuplicateStageMode);
        modeToggleText = modeToggleButton.GetComponentInChildren<Text>();

        simFloorToggleButton = CreateUIButtonNormalized(topBar.transform, "BtnSimFloorToggle", defaultFont,
            "Guía PC: ON", 18,
            new Vector2(0.785f, 0.68f), new Vector2(0.98f, 0.96f),
            new Color(0.25f, 0.55f, 0.55f, 0.95f), ToggleSimulationFloor);
        simFloorToggleText = simFloorToggleButton.GetComponentInChildren<Text>();

        // Fila 2 Central: Los 3 botones de selección de Objeto Virtual (3 columnas proporcionales sin solapamiento)
        string[] btnTitles = new string[]
        {
            "[1] Carta Joker 3D",
            "[2] Globo 3D",
            "[3] Trofeo 3D"
        };

        for (int i = 0; i < 3; i++)
        {
            int idx = i;
            float xMin = 0.02f + i * 0.325f;
            float xMax = xMin + 0.31f;
            objectTypeButtons[i] = CreateUIButtonNormalized(topBar.transform, $"BtnSelectObj_{i}", defaultFont,
                btnTitles[i], 20,
                new Vector2(xMin, 0.34f), new Vector2(xMax, 0.64f),
                new Color(0.18f, 0.22f, 0.30f, 0.94f),
                () => SelectObjectToPlace(idx));
        }

        // Fila 3 Inferior del panel superior: Indicación + Botón Cambiar Selección
        CreateUITextNormalized(topBar.transform, "LabelChooseObj", defaultFont,
            "1. Elige objeto arriba y toca el suelo para colocarlo", 18, TextAnchor.MiddleLeft,
            new Vector2(0.02f, 0.04f), new Vector2(0.62f, 0.31f),
            new Color(0.98f, 0.82f, 0.25f, 1f));

        CreateUIButtonNormalized(topBar.transform, "BtnCycleObj", defaultFont,
            "Sig. Objeto Colocado", 18,
            new Vector2(0.64f, 0.04f), new Vector2(0.98f, 0.31f),
            new Color(0.35f, 0.30f, 0.55f, 0.94f), CycleSelectedPlacedObject);

        // --- PANEL INFERIOR: INTERACCIÓN CON EL OBJETO COLOCADO (Anclajes proporcionales 0..1) ---
        interactionPanelRoot = CreateUIPanelNormalized(canvasObj.transform, "BottomInteractionPanel",
            new Vector2(0.015f, 0.01f), new Vector2(0.985f, 0.25f),
            new Color(0.08f, 0.10f, 0.15f, 0.92f));

        // Fila 1 (Título / Estado del objeto seleccionado)
        selectedInfoText = CreateUITextNormalized(interactionPanelRoot.transform, "SelectedInfoText", defaultFont,
            "2. Interacción: Toca la superficie para colocar un objeto.", 19, TextAnchor.MiddleLeft,
            new Vector2(0.02f, 0.77f), new Vector2(0.98f, 0.97f),
            new Color(0.35f, 0.95f, 0.72f, 1f));

        // Fila 2 (3 Acciones Principales: Girar/Voltear, Cambiar Color/Joker, Animar/Saltar)
        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnRotate", defaultFont,
            "Girar / Voltear", 19,
            new Vector2(0.02f, 0.52f), new Vector2(0.33f, 0.75f),
            new Color(0.20f, 0.48f, 0.85f, 0.95f), ActionRotateSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnColorJoker", defaultFont,
            "Color / Joker", 19,
            new Vector2(0.345f, 0.52f), new Vector2(0.655f, 0.75f),
            new Color(0.68f, 0.28f, 0.82f, 0.95f), ActionChangeColorOrJokerSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnAnimate", defaultFont,
            "Animar / Saltar", 19,
            new Vector2(0.67f, 0.52f), new Vector2(0.98f, 0.75f),
            new Color(0.88f, 0.52f, 0.14f, 0.95f), ActionAnimateSelected);

        // Fila 3 (4 Botones: Escalar +, Escalar -, Auto-Giro, Reiniciar)
        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnScaleUp", defaultFont,
            "Escalar +", 18,
            new Vector2(0.02f, 0.27f), new Vector2(0.245f, 0.49f),
            new Color(0.18f, 0.65f, 0.42f, 0.95f), ActionScaleUpSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnScaleDown", defaultFont,
            "Escalar -", 18,
            new Vector2(0.26f, 0.27f), new Vector2(0.485f, 0.49f),
            new Color(0.18f, 0.55f, 0.48f, 0.95f), ActionScaleDownSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnAutoRotate", defaultFont,
            "Auto-Giro", 18,
            new Vector2(0.50f, 0.27f), new Vector2(0.73f, 0.49f),
            new Color(0.22f, 0.38f, 0.68f, 0.95f), ActionToggleAutoRotateSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnResetPose", defaultFont,
            "Reiniciar", 18,
            new Vector2(0.745f, 0.27f), new Vector2(0.98f, 0.49f),
            new Color(0.32f, 0.38f, 0.48f, 0.95f), () =>
            {
                if (EnsureObjectSelectedForAction())
                    UpdateStatusBanner(currentSelectedObject.ResetObjectState());
            });

        // Fila 4 (Desplazamiento en plano: ← ↑ ↓ → + Borrar objeto + Limpiar Todos)
        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnMoveLeft", defaultFont,
            "← Izq", 17,
            new Vector2(0.02f, 0.03f), new Vector2(0.14f, 0.24f),
            new Color(0.25f, 0.32f, 0.44f, 0.95f), () => ActionMoveSelected(new Vector2(-0.08f, 0f)));

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnMoveForward", defaultFont,
            "↑ Adel", 17,
            new Vector2(0.15f, 0.03f), new Vector2(0.27f, 0.24f),
            new Color(0.25f, 0.32f, 0.44f, 0.95f), () => ActionMoveSelected(new Vector2(0f, 0.08f)));

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnMoveBack", defaultFont,
            "↓ Atrás", 17,
            new Vector2(0.28f, 0.03f), new Vector2(0.40f, 0.24f),
            new Color(0.25f, 0.32f, 0.44f, 0.95f), () => ActionMoveSelected(new Vector2(0f, -0.08f)));

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnMoveRight", defaultFont,
            "→ Der", 17,
            new Vector2(0.41f, 0.03f), new Vector2(0.53f, 0.24f),
            new Color(0.25f, 0.32f, 0.44f, 0.95f), () => ActionMoveSelected(new Vector2(0.08f, 0f)));

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnDeleteOne", defaultFont,
            "Borrar", 18,
            new Vector2(0.545f, 0.03f), new Vector2(0.755f, 0.24f),
            new Color(0.82f, 0.22f, 0.25f, 0.95f), ActionDeleteSelected);

        CreateUIButtonNormalized(interactionPanelRoot.transform, "BtnClearAll", defaultFont,
            "Limpiar Todo", 18,
            new Vector2(0.77f, 0.03f), new Vector2(0.98f, 0.24f),
            new Color(0.58f, 0.18f, 0.22f, 0.95f), ActionClearAllObjects);

        UpdateSelectedObjectUI();
    }

    private void UpdateSelectedObjectUI()
    {
        if (selectedInfoText == null)
            return;

        placedObjects.RemoveAll(item => item == null || !item.gameObject.activeInHierarchy);

        if (currentSelectedObject != null && currentSelectedObject.gameObject.activeInHierarchy)
        {
            selectedInfoText.text =
                $"2. Seleccionado: [{currentSelectedObject.displayName}] (En escena: {placedObjects.Count})";
        }
        else
        {
            selectedInfoText.text =
                "2. Interacción: Toca la superficie para colocar el objeto elegido.";
        }
    }

    private void UpdateModeUI()
    {
        if (modeToggleText != null)
            modeToggleText.text = allowMultipleObjects ? "Modo: Múltiple" : "Modo: Único";

        if (simFloorToggleText != null)
            simFloorToggleText.text = enableSimulationFloorFallback ? "Guía PC: ON" : "Guía PC: OFF";
    }

    private void UpdateStatusBanner(string message)
    {
        if (statusBannerText != null)
            statusBannerText.text = message;
    }

    private void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null)
            return;

        GameObject esObj = new GameObject("EventSystem");
        esObj.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        System.Type inputSystemUIType = System.Type.GetType("UnityEngine.InputSystem.UI.InputSystemUIInputModule, Unity.InputSystem");
        if (inputSystemUIType != null)
            esObj.AddComponent(inputSystemUIType);
        else
            esObj.AddComponent<StandaloneInputModule>();
#else
        esObj.AddComponent<StandaloneInputModule>();
#endif
    }

    private GameObject CreateUIPanelNormalized(
        Transform parent, string name,
        Vector2 anchorMin, Vector2 anchorMax, Color bgColor)
    {
        GameObject panel = new GameObject(name);
        panel.transform.SetParent(parent, false);
        RectTransform rt = panel.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        UnityEngine.UI.Image img = panel.AddComponent<UnityEngine.UI.Image>();
        img.color = bgColor;
        return panel;
    }

    private Text CreateUITextNormalized(
        Transform parent, string name, Font font,
        string content, int fontSize, TextAnchor alignment,
        Vector2 anchorMin, Vector2 anchorMax, Color textColor)
    {
        GameObject txtObj = new GameObject(name);
        txtObj.transform.SetParent(parent, false);
        RectTransform rt = txtObj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = new Vector2(6f, 2f);
        rt.offsetMax = new Vector2(-6f, -2f);

        Text txt = txtObj.AddComponent<Text>();
        txt.font = font;
        txt.text = content;
        txt.fontSize = fontSize;
        txt.alignment = alignment;
        txt.color = textColor;
        txt.resizeTextForBestFit = true;
        txt.resizeTextMinSize = 10;
        txt.resizeTextMaxSize = fontSize;
        txt.horizontalOverflow = HorizontalWrapMode.Wrap;
        txt.verticalOverflow = VerticalWrapMode.Truncate;
        txt.raycastTarget = false;
        return txt;
    }

    private Button CreateUIButtonNormalized(
        Transform parent, string name, Font font,
        string label, int fontSize,
        Vector2 anchorMin, Vector2 anchorMax, Color btnColor,
        UnityEngine.Events.UnityAction onClickAction)
    {
        GameObject btnObj = new GameObject(name);
        btnObj.transform.SetParent(parent, false);
        RectTransform rt = btnObj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        UnityEngine.UI.Image img = btnObj.AddComponent<UnityEngine.UI.Image>();
        img.color = btnColor;

        Button btn = btnObj.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClickAction != null)
            btn.onClick.AddListener(onClickAction);

        CreateUITextNormalized(btnObj.transform, "Label", font,
            label, fontSize, TextAnchor.MiddleCenter,
            Vector2.zero, Vector2.one, Color.white);

        return btn;
    }

    // =========================================================================
    // 7. UTILIDADES DE ENTRADA (SOPORTE DUAL INPUT SYSTEM + LEGACY INPUT)
    // =========================================================================

    private bool IsPointerOverUI(Vector2 screenPosition)
    {
        if (EventSystem.current == null)
            return false;

        PointerEventData eventData = new PointerEventData(EventSystem.current)
        {
            position = screenPosition
        };

        List<RaycastResult> results = new List<RaycastResult>();
        EventSystem.current.RaycastAll(eventData, results);
        return results.Count > 0;
    }

    private bool GetPointerDown(out Vector2 screenPosition)
    {
#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPosition = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPosition = Mouse.current.position.ReadValue();
            return true;
        }
#endif
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == UnityEngine.TouchPhase.Began)
        {
            screenPosition = Input.GetTouch(0).position;
            return true;
        }
        if (Input.GetMouseButtonDown(0))
        {
            screenPosition = Input.mousePosition;
            return true;
        }

        screenPosition = Vector2.zero;
        return false;
    }

    private bool GetPointerHeld(out Vector2 screenPosition)
    {
#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
        {
            screenPosition = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }
        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
        {
            screenPosition = Mouse.current.position.ReadValue();
            return true;
        }
#endif
        if (Input.touchCount > 0)
        {
            screenPosition = Input.GetTouch(0).position;
            return true;
        }
        if (Input.GetMouseButton(0))
        {
            screenPosition = Input.mousePosition;
            return true;
        }

        screenPosition = Vector2.zero;
        return false;
    }

    private bool GetPointerUp()
    {
#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame)
            return true;
        if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame)
            return true;
#endif
        if (Input.touchCount > 0 && (Input.GetTouch(0).phase == UnityEngine.TouchPhase.Ended || Input.GetTouch(0).phase == UnityEngine.TouchPhase.Canceled))
            return true;
        if (Input.GetMouseButtonUp(0))
            return true;

        return false;
    }
}
