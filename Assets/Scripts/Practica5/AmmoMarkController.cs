using System.Collections;
using UnityEngine;
using Vuforia;

/// <summary>
/// Controla cada marca física (ascorazones -> Munición Roja ♥, aspicas -> Munición Negra ♠)
/// con su visual flotante y botón virtual 3D debajo.
/// </summary>
public class AmmoMarkController : MonoBehaviour
{
    [Header("Configuración de Munición")]
    public AmmoColor ammoToEquip = AmmoColor.Red;
    public ShooterGameManager gameManager;

    [Header("Elementos Visuales sobre la Marca")]
    public Transform floatingVisual;
    public Transform virtualButtonTransform;
    public float floatAmplitude = 0.04f;
    public float floatSpeed = 2.2f;

    private ObserverBehaviour observer;
    private bool isTracked = false;
    private Vector3 initialVisualLocalPos;
    private Vector3 initialButtonLocalPos;
    private Coroutine pressCoroutine;

    private static int trackedCount = 0;
    public static bool AnyMarkTracked => trackedCount > 0;

    private void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();
        if (gameManager == null)
            gameManager = FindFirstObjectByType<ShooterGameManager>();

        if (floatingVisual != null)
            initialVisualLocalPos = floatingVisual.localPosition;

        if (virtualButtonTransform != null)
        {
            initialButtonLocalPos = virtualButtonTransform.localPosition;
            BoxCollider bc = virtualButtonTransform.GetComponent<BoxCollider>();
            if (bc != null)
                bc.size = new Vector3(1.35f, 2.5f, 1.6f);
        }
    }

    private void OnEnable()
    {
        if (observer != null)
            observer.OnTargetStatusChanged += HandleTargetStatusChanged;
    }

    private void OnDisable()
    {
        if (isTracked)
        {
            isTracked = false;
            trackedCount = Mathf.Max(0, trackedCount - 1);
        }
        if (observer != null)
            observer.OnTargetStatusChanged -= HandleTargetStatusChanged;
    }

    private void Start()
    {
        SetContentVisible(false);
    }

    private void Update()
    {
        if (!isTracked || floatingVisual == null) return;

        float yOff = Mathf.Sin(Time.time * floatSpeed) * floatAmplitude;
        floatingVisual.localPosition = initialVisualLocalPos + new Vector3(0f, yOff, 0f);
        floatingVisual.Rotate(Vector3.up, 28f * Time.deltaTime, Space.Self);
    }

    private void HandleTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        bool tracked = status.Status == Status.TRACKED || status.Status == Status.EXTENDED_TRACKED;
        if (tracked == isTracked) return;

        isTracked = tracked;
        trackedCount = Mathf.Max(0, trackedCount + (isTracked ? 1 : -1));
        SetContentVisible(isTracked);
    }

    private void SetContentVisible(bool visible)
    {
        if (floatingVisual != null)
            floatingVisual.gameObject.SetActive(visible);
        if (virtualButtonTransform != null)
            virtualButtonTransform.gameObject.SetActive(visible);
    }

    public void OnVirtualButtonPressed()
    {
        if (!isTracked || gameManager == null) return;

        if (pressCoroutine != null) StopCoroutine(pressCoroutine);
        pressCoroutine = StartCoroutine(AnimatePress());

        gameManager.SetAmmoColor(ammoToEquip);
    }

    private IEnumerator AnimatePress()
    {
        if (virtualButtonTransform == null) yield break;
        virtualButtonTransform.localPosition = initialButtonLocalPos - new Vector3(0f, 0.025f, 0f);
        yield return new WaitForSeconds(0.14f);
        virtualButtonTransform.localPosition = initialButtonLocalPos;
        pressCoroutine = null;
    }
}

/// <summary>
/// Hitbox del botón virtual 3D debajo de cada marca de munición.
/// </summary>
public class AmmoVirtualButtonHitbox : MonoBehaviour
{
    public AmmoMarkController controller;
}
