using UnityEngine;
using UnityEngine.EventSystems;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Gestiona el Ground Plane fijo en el punto X (centro del mundo de Balatro Pop AR),
/// el disparo táctil/ratón, la interacción con los botones virtuales de las 2 marcas
/// y el Modo Test opcional.
/// </summary>
#if UNITY_EDITOR
[DefaultExecutionOrder(-500)]
#endif
public class ShooterARSetup : MonoBehaviour
{
    [Header("Referencias Vuforia Ground Plane")]
    public PlaneFinderBehaviour planeFinder;
    public ContentPositioningBehaviour contentPositioning;
    public AnchorInputListenerBehaviour anchorInputListener;
    public AnchorBehaviour groundPlaneStage;

    [Header("Gestor del Juego")]
    public ShooterGameManager gameManager;

    [Header("Opciones de Editor")]
    public bool enableKeyboardShortcuts = true;

    public bool IsZonePlaced { get; private set; }
    public bool IsSurfaceDetected { get; private set; }
    public bool IsTestMode { get; private set; }
    public float WaitingForPlaneSeconds { get; private set; }

    public event System.Action<bool> OnZonePlacedChanged;
    public event System.Action<bool> OnSurfaceDetectedChanged;
    public event System.Action<bool> OnTestModeChanged;

    private Camera arCamera;
    private float lastSurfaceHitTime = -10f;
    private HitTestResult lastHitTestResult;
    private bool hasValidHitResult = false;
    private bool interactiveHitThisTap = false;
    private bool isEditorWebcamMode = false;
    private AmmoMarkController[] markControllers;

    private void Awake()
    {
        arCamera = Camera.main;

        if (planeFinder == null) planeFinder = FindFirstObjectByType<PlaneFinderBehaviour>();
        if (planeFinder != null)
        {
            if (contentPositioning == null) contentPositioning = planeFinder.GetComponent<ContentPositioningBehaviour>();
            if (anchorInputListener == null) anchorInputListener = planeFinder.GetComponent<AnchorInputListenerBehaviour>();
        }
        if (groundPlaneStage == null) groundPlaneStage = FindFirstObjectByType<AnchorBehaviour>();
        if (gameManager == null) gameManager = FindFirstObjectByType<ShooterGameManager>();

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

        markControllers = FindObjectsByType<AmmoMarkController>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (gameManager != null)
        {
            gameManager.EnsureInitialized();
            gameManager.gameObject.SetActive(false);
        }

#if UNITY_EDITOR
        // En Unity Editor con Play Mode = WEBCAM, desactivar PlaneFinder para evitar NotImplementedException
        // (en Android APK este bloque no se compila y Ground Plane funciona 100% normal).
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

    private bool vuforiaEventsBound = false;

    private void Start()
    {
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

        BindVuforiaEvents();
    }

    private void BindVuforiaEvents()
    {
        if (vuforiaEventsBound) return;
        vuforiaEventsBound = true;

        if (anchorInputListener != null && anchorInputListener.OnInputReceivedEvent != null)
            anchorInputListener.OnInputReceivedEvent.AddListener(HandleAnchorInputReceived);

        if (planeFinder != null)
        {
            if (planeFinder.OnAutomaticHitTest != null)
                planeFinder.OnAutomaticHitTest.AddListener(HandleAutomaticHitTest);
            if (planeFinder.OnInteractiveHitTest != null)
                planeFinder.OnInteractiveHitTest.AddListener(HandleInteractiveHitTest);
        }

        if (contentPositioning != null && contentPositioning.OnContentPlaced != null)
            contentPositioning.OnContentPlaced.AddListener(HandleContentPlaced);
    }

    private void OnDestroy()
    {
        if (!vuforiaEventsBound) return;
        vuforiaEventsBound = false;

        if (anchorInputListener != null && anchorInputListener.OnInputReceivedEvent != null)
            anchorInputListener.OnInputReceivedEvent.RemoveListener(HandleAnchorInputReceived);

        if (planeFinder != null)
        {
            if (planeFinder.OnAutomaticHitTest != null)
                planeFinder.OnAutomaticHitTest.RemoveListener(HandleAutomaticHitTest);
            if (planeFinder.OnInteractiveHitTest != null)
                planeFinder.OnInteractiveHitTest.RemoveListener(HandleInteractiveHitTest);
        }

        if (contentPositioning != null && contentPositioning.OnContentPlaced != null)
            contentPositioning.OnContentPlaced.RemoveListener(HandleContentPlaced);
    }

    private void Update()
    {
        UpdateSurfaceTracking();
        HandlePointerInput();
        HandleKeyboardShortcuts();
    }

    private void UpdateSurfaceTracking()
    {
        if (IsZonePlaced || IsTestMode)
        {
            WaitingForPlaneSeconds = 0f;
            return;
        }

        WaitingForPlaneSeconds += Time.deltaTime;
        bool detectedNow = (Time.time - lastSurfaceHitTime) < 1.5f;
        if (detectedNow != IsSurfaceDetected)
        {
            IsSurfaceDetected = detectedNow;
            OnSurfaceDetectedChanged?.Invoke(IsSurfaceDetected);
        }
    }

    private void HandleAutomaticHitTest(HitTestResult result)
    {
        if (IsZonePlaced || IsTestMode) return;
        lastSurfaceHitTime = Time.time;
        if (result != null)
        {
            lastHitTestResult = result;
            hasValidHitResult = true;
        }
    }

    private void HandleAnchorInputReceived(Vector2 screenPos)
    {
        if (IsZonePlaced || IsTestMode) return;
        if (IsPointerOverUI(screenPos)) return;
        if (AmmoMarkController.AnyMarkTracked) return;

        TryPlaceAtScreenPosition(screenPos);
    }

    private void TryPlaceAtScreenPosition(Vector2 screenPos)
    {
        interactiveHitThisTap = false;

        if (planeFinder != null && planeFinder.enabled)
            planeFinder.PerformHitTest(screenPos);

        if (!interactiveHitThisTap && hasValidHitResult && lastHitTestResult != null)
            HandleInteractiveHitTest(lastHitTestResult);
    }

    private void HandleInteractiveHitTest(HitTestResult result)
    {
        if (IsZonePlaced || IsTestMode) return;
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

    /// <summary>
    /// Una vez anclado el centro X, bloquea PlaneFinder y AnchorInputListener para que NINGÚN toque
    /// vuelva a desplazar el centro del mundo hasta que el usuario pulse "Mover Zona".
    /// </summary>
    private void HandleContentPlaced(GameObject placedObj)
    {
        if (IsZonePlaced) return;

        if (placedObj != null)
        {
            placedObj.SetActive(true);
            DefaultObserverEventHandler stageHandler = placedObj.GetComponent<DefaultObserverEventHandler>();
            if (stageHandler != null)
                stageHandler.StatusFilter = DefaultObserverEventHandler.TrackingStatusFilter.Tracked_ExtendedTracked_Limited;
        }

        IsZonePlaced = true;
        WaitingForPlaneSeconds = 0f;

        if (anchorInputListener != null) anchorInputListener.enabled = false;
        if (planeFinder != null) planeFinder.enabled = false;

        if (gameManager != null)
        {
            gameManager.gameObject.SetActive(true);
            ForceEnableZoneRenderers();
            gameManager.StartNewMatch();
        }

        OnZonePlacedChanged?.Invoke(true);
    }

    /// <summary>
    /// Única forma de recolocar el punto X (invocada desde el botón "Mover Zona" del HUD).
    /// </summary>
    public void RepositionZone()
    {
        if (IsTestMode) SetTestMode(false);

        IsZonePlaced = false;
        IsSurfaceDetected = false;
        hasValidHitResult = false;
        lastHitTestResult = null;
        lastSurfaceHitTime = -10f;
        WaitingForPlaneSeconds = 0f;

        if (gameManager != null)
        {
            gameManager.PauseAndClearMatch();
            gameManager.gameObject.SetActive(false);
        }

        if (!isEditorWebcamMode)
        {
            if (planeFinder != null) planeFinder.enabled = true;
            if (anchorInputListener != null) anchorInputListener.enabled = true;
        }

        OnZonePlacedChanged?.Invoke(false);
    }

    /// <summary>
    /// Respaldo para mesas lisas sin textura: fija el centro X a 1.1m delante de la cámara en el mundo real.
    /// </summary>
    public void ForcePlaceZoneInFrontOfCamera()
    {
        if (arCamera == null) arCamera = Camera.main;
        if (groundPlaneStage == null || arCamera == null) return;

        Vector3 forwardFlat = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
        if (forwardFlat.sqrMagnitude < 0.001f) forwardFlat = Vector3.forward;
        forwardFlat.Normalize();

        Vector3 anchorPos = arCamera.transform.position + forwardFlat * 1.1f + Vector3.down * 0.45f;
        groundPlaneStage.transform.position = anchorPos;
        groundPlaneStage.transform.rotation = Quaternion.LookRotation(forwardFlat, Vector3.up);

        IsZonePlaced = false;
        HandleContentPlaced(groundPlaneStage.gameObject);
    }

    /// <summary>
    /// Modo Test opcional: coloca la zona delante de la cámara para probar sin buscar superficie ni marcas.
    /// </summary>
    public void SetTestMode(bool active)
    {
        if (IsTestMode == active) return;
        IsTestMode = active;

        if (arCamera == null) arCamera = Camera.main;

        if (IsTestMode)
        {
            if (planeFinder != null) planeFinder.enabled = false;
            if (anchorInputListener != null) anchorInputListener.enabled = false;
            SetMarksEnabled(false);

            if (groundPlaneStage != null && arCamera != null)
            {
                Vector3 forwardFlat = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
                if (forwardFlat.sqrMagnitude < 0.001f) forwardFlat = Vector3.forward;
                forwardFlat.Normalize();

                groundPlaneStage.transform.position = arCamera.transform.position + forwardFlat * 1.15f + Vector3.down * 0.45f;
                groundPlaneStage.transform.rotation = Quaternion.LookRotation(forwardFlat, Vector3.up);
            }

            IsZonePlaced = true;
            if (gameManager != null)
            {
                gameManager.gameObject.SetActive(true);
                ForceEnableZoneRenderers();
                gameManager.StartNewMatch();
            }
        }
        else
        {
            SetMarksEnabled(true);
            RepositionZone();
        }

        OnTestModeChanged?.Invoke(IsTestMode);
        OnZonePlacedChanged?.Invoke(IsZonePlaced);
    }

    private void SetMarksEnabled(bool enabled)
    {
        if (markControllers == null) return;
        foreach (AmmoMarkController mc in markControllers)
        {
            if (mc == null) continue;
            ObserverBehaviour obs = mc.GetComponent<ObserverBehaviour>();
            if (obs != null) obs.enabled = enabled;
            mc.enabled = enabled;
        }
    }

    private void ForceEnableZoneRenderers()
    {
        if (gameManager == null) return;
        foreach (Renderer r in gameManager.GetComponentsInChildren<Renderer>(true))
            r.enabled = true;
        foreach (Collider c in gameManager.GetComponentsInChildren<Collider>(true))
            c.enabled = true;
    }

    private void HandlePointerInput()
    {
        if (!TryGetPointerDown(out Vector2 screenPos)) return;
        if (IsPointerOverUI(screenPos)) return;
        if (arCamera == null) arCamera = Camera.main;
        if (arCamera == null) return;

        Ray ray = arCamera.ScreenPointToRay(screenPos);

        // 1. Prioridad máxima: botones virtuales 3D de las marcas físicas
        RaycastHit[] hits = Physics.RaycastAll(ray, 25f);
        if (hits != null && hits.Length > 0)
        {
            for (int i = 0; i < hits.Length; i++)
            {
                AmmoVirtualButtonHitbox vb = hits[i].collider.GetComponent<AmmoVirtualButtonHitbox>();
                if (vb != null && vb.controller != null)
                {
                    vb.controller.OnVirtualButtonPressed();
                    return;
                }
            }
        }

        // 2. Si la zona ya está fijada en X -> disparar carta hacia donde se toca/apunta
        if (IsZonePlaced && gameManager != null)
        {
            gameManager.FireFromCamera(arCamera, ray.direction);
            return;
        }

        // 3. Si la zona aún no está colocada y no hay marca delante -> intentar colocar en Ground Plane
        if (!IsZonePlaced && !IsTestMode && !AmmoMarkController.AnyMarkTracked)
        {
            if (hasValidHitResult)
            {
                TryPlaceAtScreenPosition(screenPos);
                if (IsZonePlaced) return;
            }

#if UNITY_EDITOR
            if (isEditorWebcamMode)
            {
                ForcePlaceZoneInFrontOfCamera();
            }
#endif
        }
    }

    private void HandleKeyboardShortcuts()
    {
        if (!enableKeyboardShortcuts || gameManager == null) return;

#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        if (kb.tKey.wasPressedThisFrame) SetTestMode(!IsTestMode);
        if (kb.digit1Key.wasPressedThisFrame) gameManager.SetAmmoColor(AmmoColor.Red);
        if (kb.digit2Key.wasPressedThisFrame) gameManager.SetAmmoColor(AmmoColor.Black);
        if (kb.rKey.wasPressedThisFrame && IsZonePlaced) gameManager.StartNewMatch();
#endif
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
