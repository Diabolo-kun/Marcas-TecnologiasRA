using UnityEngine;
using UnityEngine.EventSystems;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Gestiona la colocación del Tapete de Solitario sobre Ground Plane (Android / Editor),
/// el Raycast táctil/ratón sobre cartas/slots/botones virtuales y el Modo Test acoplado a la cámara.
/// </summary>
[DefaultExecutionOrder(-500)]
public class SolitaireGroundPlaneSetup : MonoBehaviour
{
    [Header("Referencias Vuforia Ground Plane")]
    public PlaneFinderBehaviour planeFinder;
    public ContentPositioningBehaviour contentPositioning;
    public AnchorInputListenerBehaviour anchorInputListener;
    public AnchorBehaviour groundPlaneStage;

    [Header("Tapete de Solitario")]
    public SolitaireBoardManager boardManager;

    [Header("Simulación en Editor PC")]
    public bool enableEditorFloorFallback = true;
    public bool enableKeyboardShortcuts = true;

    public bool IsBoardPlaced { get; private set; }
    public bool IsTestMode { get; private set; }
    public bool IsSurfaceDetected { get; private set; }

    public event System.Action<bool> OnPlacementChanged;
    public event System.Action<bool> OnSurfaceDetectedChanged;
    public event System.Action<bool> OnTestModeChanged;

    private Camera arCamera;
    private GameObject editorFloor;
    private Plane fallbackPlane = new Plane(Vector3.up, Vector3.zero);
    private bool simulatedJokerActive = false;
    private float lastSurfaceHitTime = -10f;
    private HitTestResult lastHitTestResult;
    private bool hasValidHitResult = false;
    private bool interactiveHitThisTap = false;
    private SolitaireMarkController[] markControllers;
    private float testZoomMultiplier = 1f;
    private Vector3 testBaseScale = Vector3.one;
    private bool isEditorWebcamMode = false;

    private void Awake()
    {
        arCamera = Camera.main;

        if (!Application.isEditor)
            enableEditorFloorFallback = false;

        if (planeFinder == null) planeFinder = FindFirstObjectByType<PlaneFinderBehaviour>();
        if (planeFinder != null)
        {
            if (contentPositioning == null) contentPositioning = planeFinder.GetComponent<ContentPositioningBehaviour>();
            if (anchorInputListener == null) anchorInputListener = planeFinder.GetComponent<AnchorInputListenerBehaviour>();
            if (planeFinder.PlaneIndicator == null)
                planeFinder.PlaneIndicator = CreateFallbackPlaneIndicator();
        }
        if (groundPlaneStage == null) groundPlaneStage = FindFirstObjectByType<AnchorBehaviour>();
        if (boardManager == null) boardManager = FindFirstObjectByType<SolitaireBoardManager>();

        if (contentPositioning != null && groundPlaneStage != null)
        {
            contentPositioning.AnchorStage = groundPlaneStage;
            contentPositioning.DuplicateStage = false;
        }

        if (groundPlaneStage != null)
        {
            DefaultObserverEventHandler stageHandler = groundPlaneStage.GetComponent<DefaultObserverEventHandler>();
            if (stageHandler != null)
                stageHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        markControllers = FindObjectsByType<SolitaireMarkController>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (enableEditorFloorFallback)
            CreateEditorFloor();

        if (boardManager != null)
        {
            boardManager.EnsureInitialized();
            boardManager.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        // En Unity Editor con Play Mode = WEBCAM, Ground Plane no está implementado en Vuforia 11 y lanza
        // NotImplementedException al arrancar. Lo desactivamos solo en Editor Webcam (en Android APK sigue activo).
        VuforiaConfiguration vConfig = VuforiaConfiguration.Instance;
        if (vConfig != null)
        {
            UnityEditor.SerializedObject so = new UnityEditor.SerializedObject(vConfig);
            UnityEditor.SerializedProperty playModeProp = so.FindProperty("playmode.playModeType");
            if (playModeProp != null && playModeProp.intValue == 0)
            {
                isEditorWebcamMode = true;
                if (planeFinder != null)
                {
                    planeFinder.enabled = false;
                    planeFinder.gameObject.SetActive(false);
                }
                if (anchorInputListener != null) anchorInputListener.enabled = false;
                if (groundPlaneStage != null) groundPlaneStage.enabled = false;
            }
        }
#endif
    }

    private void OnEnable()
    {
        if (anchorInputListener != null)
            anchorInputListener.OnInputReceivedEvent.AddListener(HandleAnchorInputReceived);

        if (planeFinder != null)
        {
            planeFinder.OnAutomaticHitTest.AddListener(HandleAutomaticHitTest);
            planeFinder.OnInteractiveHitTest.AddListener(HandleInteractiveHitTest);
        }

        if (contentPositioning != null)
            contentPositioning.OnContentPlaced.AddListener(HandleContentPlaced);
    }

    private void OnDisable()
    {
        if (anchorInputListener != null)
            anchorInputListener.OnInputReceivedEvent.RemoveListener(HandleAnchorInputReceived);

        if (planeFinder != null)
        {
            planeFinder.OnAutomaticHitTest.RemoveListener(HandleAutomaticHitTest);
            planeFinder.OnInteractiveHitTest.RemoveListener(HandleInteractiveHitTest);
        }

        if (contentPositioning != null)
            contentPositioning.OnContentPlaced.RemoveListener(HandleContentPlaced);
    }

    private void Update()
    {
        UpdateSurfaceDetectionState();
        HandlePointerInput();
        HandleDebugShortcuts();
    }

    private void UpdateSurfaceDetectionState()
    {
        if (IsTestMode || IsBoardPlaced) return;

        bool detectedNow = (Time.time - lastSurfaceHitTime) < 1.5f;
        if (detectedNow != IsSurfaceDetected)
        {
            IsSurfaceDetected = detectedNow;
            OnSurfaceDetectedChanged?.Invoke(IsSurfaceDetected);
        }
    }

    private void HandleAutomaticHitTest(HitTestResult result)
    {
        if (IsTestMode || IsBoardPlaced) return;
        lastSurfaceHitTime = Time.time;
        if (result != null)
        {
            lastHitTestResult = result;
            hasValidHitResult = true;
        }
    }

    private void HandleAnchorInputReceived(Vector2 screenPos)
    {
        if (IsTestMode || IsBoardPlaced) return;
        if (IsPointerOverUI(screenPos)) return;

        TryPlaceAtScreenPosition(screenPos);
    }

    private void TryPlaceAtScreenPosition(Vector2 screenPos)
    {
        interactiveHitThisTap = false;

        if (planeFinder != null)
        {
            planeFinder.PerformHitTest(screenPos);
        }

        // Respaldo igual que en Escena 3: si PerformHitTest no disparó OnInteractiveHitTest pero ya teníamos superficie detectada
        if (!interactiveHitThisTap && hasValidHitResult && lastHitTestResult != null)
        {
            HandleInteractiveHitTest(lastHitTestResult);
        }
    }

    private void HandleInteractiveHitTest(HitTestResult result)
    {
        if (IsTestMode || IsBoardPlaced) return;
        interactiveHitThisTap = true;
        if (result != null)
        {
            lastHitTestResult = result;
            hasValidHitResult = true;
        }

        if (contentPositioning != null && result != null)
        {
            contentPositioning.DuplicateStage = false;
            contentPositioning.PositionContentAtPlaneAnchor(result);
        }
    }

    private void HandleContentPlaced(GameObject placedObj)
    {
        if (IsBoardPlaced) return;

        if (placedObj != null)
        {
            placedObj.SetActive(true);
            DefaultObserverEventHandler stageHandler = placedObj.GetComponent<DefaultObserverEventHandler>();
            if (stageHandler != null)
                stageHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        IsBoardPlaced = true;
        if (boardManager != null)
        {
            boardManager.gameObject.SetActive(true);
            ForceEnableBoardRenderers();
        }

        if (anchorInputListener != null)
            anchorInputListener.enabled = false;
        if (planeFinder != null)
            planeFinder.enabled = false;

        OnPlacementChanged?.Invoke(true);
    }

    public void RepositionBoard()
    {
        if (IsTestMode) SetTestMode(false);

        IsBoardPlaced = false;
        IsSurfaceDetected = false;
        hasValidHitResult = false;
        lastHitTestResult = null;
        lastSurfaceHitTime = -10f;
        if (boardManager != null)
            boardManager.gameObject.SetActive(false);

        if (!isEditorWebcamMode)
        {
            if (planeFinder != null) planeFinder.enabled = true;
            if (anchorInputListener != null) anchorInputListener.enabled = true;
        }

        OnPlacementChanged?.Invoke(false);
    }

    /// <summary>
    /// Activa/desactiva el Modo Test:
    /// - ON: acopla el tapete delante de la cámara independientemente de lo que enfoque y pausa Ground Plane / Targets.
    /// - OFF: devuelve el tapete al Ground Plane Stage y reactiva la búsqueda de plano liso y marcas.
    /// </summary>
    public void SetTestMode(bool active)
    {
        if (IsTestMode == active) return;
        IsTestMode = active;

        if (arCamera == null) arCamera = Camera.main;

        if (IsTestMode)
        {
            // Pausar Ground Plane y targets físicos
            if (planeFinder != null) planeFinder.enabled = false;
            if (anchorInputListener != null) anchorInputListener.enabled = false;
            SetMarksEnabled(false);

            // Acoplar tapete delante de la cámara ocupando bien la pantalla según orientación
            if (boardManager != null && arCamera != null)
            {
                boardManager.transform.SetParent(arCamera.transform, false);
                bool isPortrait = arCamera.aspect < 1f;
                boardManager.transform.localPosition = isPortrait
                    ? new Vector3(0f, -0.02f, 0.94f)
                    : new Vector3(0f, -0.02f, 0.74f);
                boardManager.transform.localRotation = Quaternion.Euler(-76f, 0f, 0f);
                testBaseScale = isPortrait
                    ? Vector3.one * 0.78f
                    : Vector3.one * 0.98f;
                boardManager.transform.localScale = testBaseScale * testZoomMultiplier;
                boardManager.gameObject.SetActive(true);
                ForceEnableBoardRenderers();
            }
            IsBoardPlaced = true;
        }
        else
        {
            // Apagar simulación de Joker
            simulatedJokerActive = false;
            if (boardManager != null)
            {
                boardManager.SetJokerDetected(false);
                if (groundPlaneStage != null)
                    boardManager.transform.SetParent(groundPlaneStage.transform, false);
                boardManager.transform.localPosition = Vector3.zero;
                boardManager.transform.localRotation = Quaternion.identity;
                boardManager.transform.localScale = Vector3.one;
                boardManager.gameObject.SetActive(false);
            }

            IsBoardPlaced = false;
            IsSurfaceDetected = false;
            lastSurfaceHitTime = -10f;

            // Reactivar Ground Plane (salvo en Editor Webcam) y marcas físicas
            if (!isEditorWebcamMode)
            {
                if (planeFinder != null) planeFinder.enabled = true;
                if (anchorInputListener != null) anchorInputListener.enabled = true;
            }
            SetMarksEnabled(true);
        }

        OnTestModeChanged?.Invoke(IsTestMode);
        OnPlacementChanged?.Invoke(IsBoardPlaced);
    }

    private void ForceEnableBoardRenderers()
    {
        if (boardManager == null) return;
        foreach (Renderer r in boardManager.GetComponentsInChildren<Renderer>(true))
        {
            // No activar los bordes de selección/brillo ni forzar Front/Back de las cartas
            if (r.gameObject.name == "SelectionBorder" ||
                r.gameObject.name == "JokerGlowBorder" ||
                r.gameObject.name == "Front" ||
                r.gameObject.name == "Back")
                continue;
            r.enabled = true;
        }
        foreach (SolitaireCard card in boardManager.GetComponentsInChildren<SolitaireCard>(true))
        {
            card.RefreshVisibility();
        }
        foreach (Collider c in boardManager.GetComponentsInChildren<Collider>(true))
        {
            c.enabled = true;
        }
    }

    private GameObject CreateFallbackPlaneIndicator()
    {
        GameObject ind = GameObject.CreatePrimitive(PrimitiveType.Quad);
        ind.name = "RuntimePlaneIndicator";
        ind.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        ind.transform.localScale = new Vector3(0.25f, 0.25f, 1f);
        Destroy(ind.GetComponent<Collider>());
        Renderer r = ind.GetComponent<Renderer>();
        if (r != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = new Color(0.2f, 0.9f, 0.4f, 0.5f);
            r.sharedMaterial = m;
        }
        ind.SetActive(false);
        return ind;
    }

    public void SetTestZoom(float multiplier)
    {
        testZoomMultiplier = Mathf.Clamp(multiplier, 0.5f, 1.5f);
        if (IsTestMode && boardManager != null)
        {
            boardManager.transform.localScale = testBaseScale * testZoomMultiplier;
        }
    }

    public float GetTestZoom() => testZoomMultiplier;

    private void SetMarksEnabled(bool enabled)
    {
        if (markControllers == null) return;
        foreach (SolitaireMarkController mc in markControllers)
        {
            if (mc == null) continue;
            ObserverBehaviour obs = mc.GetComponent<ObserverBehaviour>();
            if (obs != null) obs.enabled = enabled;
            mc.enabled = enabled;
        }
    }

    private void HandleDebugShortcuts()
    {
        if (!enableKeyboardShortcuts || boardManager == null) return;

#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.tKey.wasPressedThisFrame) SetTestMode(!IsTestMode);
        if (kb.jKey.wasPressedThisFrame)
        {
            simulatedJokerActive = !simulatedJokerActive;
            boardManager.SetJokerDetected(simulatedJokerActive);
        }
        if (kb.kKey.wasPressedThisFrame) boardManager.ActivateJokerReveal();
        if (kb.zKey.wasPressedThisFrame) boardManager.UndoLastMove();
        if (kb.dKey.wasPressedThisFrame) boardManager.DrawFromStock();

        if (IsTestMode && Mouse.current != null)
        {
            float scroll = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scroll) > 0.01f)
            {
                SetTestZoom(testZoomMultiplier + Mathf.Sign(scroll) * 0.08f);
            }
        }
#endif
    }

    private void HandlePointerInput()
    {
        if (!TryGetPointerDown(out Vector2 screenPos)) return;
        if (IsPointerOverUI(screenPos)) return;
        if (arCamera == null) arCamera = Camera.main;
        if (arCamera == null) return;

        Ray ray = arCamera.ScreenPointToRay(screenPos);

        // 1. Prioridad: botones virtuales de marcas, luego carta superior (mayor SortingOrder) y finalmente slots
        RaycastHit[] hits = Physics.RaycastAll(ray, 25f);
        if (hits != null && hits.Length > 0)
        {
            // Primero comprobar botones virtuales 3D de las marcas
            for (int i = 0; i < hits.Length; i++)
            {
                SolitaireVirtualButtonHitbox vb = hits[i].collider.GetComponent<SolitaireVirtualButtonHitbox>();
                if (vb != null && vb.controller != null)
                {
                    vb.controller.OnVirtualButtonPressed();
                    return;
                }
            }

            if (IsBoardPlaced && boardManager != null)
            {
                // Elegir siempre la carta visible más alta (mayor CurrentSortingOrder)
                SolitaireCard topCard = null;
                int bestOrder = int.MinValue;

                for (int i = 0; i < hits.Length; i++)
                {
                    SolitaireCard card = hits[i].collider.GetComponent<SolitaireCard>();
                    if (card != null && card.CurrentSortingOrder > bestOrder)
                    {
                        bestOrder = card.CurrentSortingOrder;
                        topCard = card;
                    }
                }

                if (topCard != null)
                {
                    boardManager.HandleCardClicked(topCard);
                    return;
                }

                // Si no se tocó ninguna carta, comprobar slots (mazo, columna vacía, fundación vacía)
                for (int i = 0; i < hits.Length; i++)
                {
                    SolitaireSlotTarget slot = hits[i].collider.GetComponent<SolitaireSlotTarget>();
                    if (slot != null)
                    {
                        boardManager.HandleSlotClicked(slot);
                        return;
                    }
                }

                // Si se tocó el tapete vacío sin carta ni slot, limpiar selección
                boardManager.ClearSelection();
            }
        }

        // 2. Si aún no está colocado el tapete: intentar colocarlo en Ground Plane (o suelo virtual en Editor)
        if (!IsTestMode && !IsBoardPlaced)
        {
            if (hasValidHitResult)
            {
                TryPlaceAtScreenPosition(screenPos);
                if (IsBoardPlaced) return;
            }

            if (enableEditorFloorFallback && groundPlaneStage != null && !SolitaireMarkController.AnyMarkTracked)
            {
                Vector3 targetPos;
                if (fallbackPlane.Raycast(ray, out float enter) && enter > 0.1f && enter < 8f)
                    targetPos = ray.GetPoint(enter);
                else
                    targetPos = arCamera.transform.position + arCamera.transform.forward * 0.85f;

                Vector3 forwardFlat = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
                if (forwardFlat.sqrMagnitude < 0.001f) forwardFlat = Vector3.forward;
                forwardFlat.Normalize();

                groundPlaneStage.transform.position = targetPos;
                // Inclinar ~80° hacia la cámara en Unity Editor para que quede casi perpendicular a la pantalla
                groundPlaneStage.transform.rotation = Quaternion.LookRotation(forwardFlat, Vector3.up) * Quaternion.Euler(-80f, 0f, 0f);
                HandleContentPlaced(groundPlaneStage.gameObject);
            }
        }
    }

    private void CreateEditorFloor()
    {
        editorFloor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        editorFloor.name = "EditorSimulationFloor";
        editorFloor.transform.position = Vector3.zero;
        editorFloor.transform.localScale = new Vector3(0.4f, 1f, 0.4f);
        Renderer r = editorFloor.GetComponent<Renderer>();
        if (r != null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material m = new Material(s);
            m.color = new Color(0.25f, 0.28f, 0.32f, 0.4f);
            r.sharedMaterial = m;
        }
        Destroy(editorFloor.GetComponent<Collider>());
    }

    private static bool TryGetPointerDown(out Vector2 screenPos)
    {
#if ENABLE_INPUT_SYSTEM
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPos = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPos = Mouse.current.position.ReadValue();
            return true;
        }
        screenPos = Vector2.zero;
        return false;
#else
        if (Input.touchCount > 0 && Input.GetTouch(0).phase == TouchPhase.Began)
        {
            screenPos = Input.GetTouch(0).position;
            return true;
        }
        if (Input.GetMouseButtonDown(0))
        {
            screenPos = Input.mousePosition;
            return true;
        }
        screenPos = Vector2.zero;
        return false;
#endif
    }

    private static bool IsPointerOverUI(Vector2 screenPos)
    {
        if (EventSystem.current == null) return false;
#if ENABLE_INPUT_SYSTEM
        PointerEventData ped = new PointerEventData(EventSystem.current) { position = screenPos };
        var results = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(ped, results);
        return results.Count > 0;
#else
        return EventSystem.current.IsPointerOverGameObject();
#endif
    }
}
