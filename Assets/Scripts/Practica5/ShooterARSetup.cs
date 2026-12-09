using UnityEngine;
using UnityEngine.EventSystems;
using Vuforia;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Gestiona el posicionamiento del mundo en "Balatro Pop AR" (Práctica 5) mediante una 3ª marca física (Joker):
/// - Al enfocar la marca Joker (Status.TRACKED), fija y actualiza el centro del mundo (BalatroPopZone).
/// - Al dejar de apuntar al Joker, los globos NO desaparecen: se quedan fijos en el último punto 3D
///   y el Device Pose Tracker 6DOF de Vuforia mueve la ARCamera alrededor de ese punto.
/// - Si vuelves a apuntar al Joker (en el mismo sitio o en otro), el centro del mundo se actualiza.
/// </summary>
public class ShooterARSetup : MonoBehaviour
{
    [Header("Marca Central del Mundo (Joker)")]
    public ImageTargetBehaviour worldCenterTarget;

    [Header("Gestor del Juego")]
    public ShooterGameManager gameManager;

    [Header("Suavizado al actualizar centro")]
    public float centerFollowSmooth = 12f;

    [Header("Opciones de Editor")]
    public bool enableKeyboardShortcuts = true;

    public bool IsZonePlaced { get; private set; }
    public bool IsCenterMarkTracked { get; private set; }
    public bool IsTestMode { get; private set; }
    public string DevicePoseStatusText { get; private set; } = "Iniciando sensores...";

    public event System.Action<bool> OnZonePlacedChanged;
    public event System.Action<bool> OnCenterMarkTrackedChanged;
    public event System.Action<bool> OnTestModeChanged;
    public event System.Action<string> OnDevicePoseStatusChanged;

    private Camera arCamera;
    private AmmoMarkController[] markControllers;
    private DevicePoseBehaviour devicePoseBehaviour;
    private bool eventsBound = false;

    private void Awake()
    {
        arCamera = Camera.main;

        if (gameManager == null)
            gameManager = FindFirstObjectByType<ShooterGameManager>();

        if (worldCenterTarget == null)
        {
            GameObject centerObj = GameObject.Find("ImageTarget-CentroMundo");
            if (centerObj != null)
                worldCenterTarget = centerObj.GetComponent<ImageTargetBehaviour>();
        }

        markControllers = FindObjectsByType<AmmoMarkController>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        if (gameManager != null)
        {
            gameManager.EnsureInitialized();
            gameManager.gameObject.SetActive(false);
        }
    }

    private void Start()
    {
        BindVuforiaEvents();
    }

    private void BindVuforiaEvents()
    {
        if (eventsBound) return;
        eventsBound = true;

        if (worldCenterTarget != null)
            worldCenterTarget.OnTargetStatusChanged += HandleWorldCenterStatusChanged;

        if (VuforiaBehaviour.Instance != null && VuforiaBehaviour.Instance.DevicePoseBehaviour != null)
        {
            devicePoseBehaviour = VuforiaBehaviour.Instance.DevicePoseBehaviour;
            devicePoseBehaviour.OnTargetStatusChanged += HandleDevicePoseStatusChanged;
            UpdateDevicePoseStatus(devicePoseBehaviour.TargetStatus);
        }
    }

    private void OnDestroy()
    {
        if (!eventsBound) return;
        eventsBound = false;

        if (worldCenterTarget != null)
            worldCenterTarget.OnTargetStatusChanged -= HandleWorldCenterStatusChanged;

        if (devicePoseBehaviour != null)
            devicePoseBehaviour.OnTargetStatusChanged -= HandleDevicePoseStatusChanged;
    }

    private void Update()
    {
        // Si la marca central (Joker) está siendo vista (TRACKED), sincronizar la posición del mundo con ella
        if (!IsTestMode && IsCenterMarkTracked && worldCenterTarget != null && gameManager != null)
        {
            SyncWorldCenterToMark(instant: false);
        }

        HandlePointerInput();
        HandleKeyboardShortcuts();
    }

    private void HandleWorldCenterStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        if (IsTestMode) return;

        // TRACKED (en cámara) y EXTENDED_TRACKED (fuera de cámara, calculada por sensores 6DOF):
        // en ambos estados Vuforia calcula dónde está la marca real respecto al movimiento del móvil.
        bool trackedOrExtended = status.Status == Status.TRACKED || status.Status == Status.EXTENDED_TRACKED;
        if (trackedOrExtended != IsCenterMarkTracked)
        {
            IsCenterMarkTracked = trackedOrExtended;
            OnCenterMarkTrackedChanged?.Invoke(IsCenterMarkTracked);
        }

        if (trackedOrExtended && gameManager != null)
        {
            if (!IsZonePlaced)
            {
                SyncWorldCenterToMark(instant: true);
                IsZonePlaced = true;
                gameManager.gameObject.SetActive(true);
                ForceEnableZoneRenderers();
                gameManager.StartNewMatch();
                OnZonePlacedChanged?.Invoke(true);
            }
            else if (status.Status == Status.TRACKED)
            {
                // Solo si vuelve a estar visible en cámara actualizamos suavemente por si cambió de sitio
                SyncWorldCenterToMark(instant: false);
            }
        }
    }

    private void SyncWorldCenterToMark(bool instant)
    {
        if (worldCenterTarget == null || gameManager == null) return;

        Vector3 targetPos = worldCenterTarget.transform.position;

        // Mantener los globos siempre verticales (eje Y hacia arriba), tomando solo la orientación horizontal (yaw) de la carta
        Vector3 flatForward = Vector3.ProjectOnPlane(worldCenterTarget.transform.forward, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f)
            flatForward = Vector3.ProjectOnPlane(worldCenterTarget.transform.up, Vector3.up);
        if (flatForward.sqrMagnitude < 0.001f)
            flatForward = Vector3.forward;

        Quaternion targetRot = Quaternion.LookRotation(flatForward.normalized, Vector3.up);

        if (instant)
        {
            gameManager.transform.position = targetPos;
            gameManager.transform.rotation = targetRot;
        }
        else
        {
            float t = Mathf.Clamp01(Time.deltaTime * centerFollowSmooth);
            gameManager.transform.position = Vector3.Lerp(gameManager.transform.position, targetPos, t);
            gameManager.transform.rotation = Quaternion.Slerp(gameManager.transform.rotation, targetRot, t);
        }
    }

    private void HandleDevicePoseStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        UpdateDevicePoseStatus(status);
    }

    private void UpdateDevicePoseStatus(TargetStatus status)
    {
        string info = status.StatusInfo == StatusInfo.NORMAL ? "OK" : status.StatusInfo.ToString();
        DevicePoseStatusText = $"Sensores 6DOF: {status.Status} ({info})";
        OnDevicePoseStatusChanged?.Invoke(DevicePoseStatusText);
    }

    /// <summary>
    /// Reinicia la espera de la marca central (Joker) para volver a fijar el centro desde cero.
    /// </summary>
    public void ResetWorldCenter()
    {
        if (IsTestMode) SetTestMode(false);

        IsZonePlaced = false;
        if (gameManager != null)
        {
            gameManager.PauseAndClearMatch();
            gameManager.gameObject.SetActive(false);
        }

        OnZonePlacedChanged?.Invoke(false);
    }

    /// <summary>
    /// Modo Test opcional: coloca la zona delante de la cámara para probar sin marcas físicas.
    /// </summary>
    public void SetTestMode(bool active)
    {
        if (IsTestMode == active) return;
        IsTestMode = active;

        if (arCamera == null) arCamera = Camera.main;

        if (IsTestMode)
        {
            SetMarksEnabled(false);

            if (gameManager != null && arCamera != null)
            {
                Vector3 forwardFlat = Vector3.ProjectOnPlane(arCamera.transform.forward, Vector3.up);
                if (forwardFlat.sqrMagnitude < 0.001f) forwardFlat = Vector3.forward;
                forwardFlat.Normalize();

                gameManager.transform.position = arCamera.transform.position + forwardFlat * 1.55f + Vector3.down * 0.45f;
                gameManager.transform.rotation = Quaternion.LookRotation(forwardFlat, Vector3.up);
                gameManager.gameObject.SetActive(true);
                ForceEnableZoneRenderers();
                gameManager.StartNewMatch();
            }
            IsZonePlaced = true;
        }
        else
        {
            SetMarksEnabled(true);
            IsZonePlaced = false;
            if (gameManager != null)
            {
                gameManager.PauseAndClearMatch();
                gameManager.gameObject.SetActive(false);
            }
        }

        OnTestModeChanged?.Invoke(IsTestMode);
        OnZonePlacedChanged?.Invoke(IsZonePlaced);
    }

    private void SetMarksEnabled(bool enabled)
    {
        if (markControllers != null)
        {
            foreach (AmmoMarkController mc in markControllers)
            {
                if (mc == null) continue;
                ObserverBehaviour obs = mc.GetComponent<ObserverBehaviour>();
                if (obs != null) obs.enabled = enabled;
                mc.enabled = enabled;
            }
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

        // 1. Prioridad máxima: botones virtuales 3D de las marcas de munición (As Corazones / As Picas)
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

        // 2. Si el centro del mundo ya fue fijado -> disparar carta hacia el punto tocado
        if (IsZonePlaced && gameManager != null)
        {
            gameManager.FireFromCamera(arCamera, ray.direction);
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
