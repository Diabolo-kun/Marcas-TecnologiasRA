using System.Collections;
using UnityEngine;
using Vuforia;

public enum MarkRole
{
    JokerReveal = 0,
    AsCorazonesUndo = 1
}

/// <summary>
/// Controla una marca física (ImageTarget) de Vuforia para el Solitario AR:
/// - JokerReveal: muestra un Joker flotando encima; al detectarse ilumina la 1ª carta oculta
///   de la última columna usada; su botón inferior la voltea.
/// - AsCorazonesUndo: muestra el As de Corazones y su botón inferior deshace la última jugada.
/// </summary>
public class SolitaireMarkController : MonoBehaviour
{
    [Header("Rol de esta Marca")]
    public MarkRole role = MarkRole.JokerReveal;
    public SolitaireBoardManager boardManager;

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

    private static int trackedMarksCount = 0;
    public static bool AnyMarkTracked => trackedMarksCount > 0;

    private void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();
        if (boardManager == null)
            boardManager = FindFirstObjectByType<SolitaireBoardManager>();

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
            trackedMarksCount = Mathf.Max(0, trackedMarksCount - 1);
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

        float offset = Mathf.Sin(Time.time * floatSpeed) * floatAmplitude;
        floatingVisual.localPosition = initialVisualLocalPos + new Vector3(0f, offset, 0f);
        floatingVisual.Rotate(Vector3.up, 25f * Time.deltaTime, Space.Self);
    }

    private void HandleTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus status)
    {
        bool tracked = status.Status == Status.TRACKED || status.Status == Status.EXTENDED_TRACKED;
        if (tracked == isTracked) return;

        isTracked = tracked;
        trackedMarksCount = Mathf.Max(0, trackedMarksCount + (isTracked ? 1 : -1));
        SetContentVisible(isTracked);

        if (role == MarkRole.JokerReveal && boardManager != null)
        {
            boardManager.SetJokerDetected(isTracked);
        }
    }

    private void SetContentVisible(bool visible)
    {
        if (floatingVisual != null)
            floatingVisual.gameObject.SetActive(visible);

        if (virtualButtonTransform != null)
            virtualButtonTransform.gameObject.SetActive(visible);
    }

    /// <summary>
    /// Invocado al pulsar el botón virtual 3D debajo de la marca.
    /// </summary>
    public void OnVirtualButtonPressed()
    {
        if (!isTracked || boardManager == null) return;

        if (pressCoroutine != null) StopCoroutine(pressCoroutine);
        pressCoroutine = StartCoroutine(AnimateButtonPress());

        if (role == MarkRole.JokerReveal)
        {
            boardManager.ActivateJokerReveal();
        }
        else if (role == MarkRole.AsCorazonesUndo)
        {
            boardManager.UndoLastMove();
        }
    }

    private IEnumerator AnimateButtonPress()
    {
        if (virtualButtonTransform == null) yield break;
        Vector3 pressedPos = initialButtonLocalPos - new Vector3(0f, 0.025f, 0f);
        virtualButtonTransform.localPosition = pressedPos;
        yield return new WaitForSeconds(0.14f);
        virtualButtonTransform.localPosition = initialButtonLocalPos;
        pressCoroutine = null;
    }
}

/// <summary>
/// Componente marcador en el collider del botón virtual 3D para detectarlo con Raycast.
/// </summary>
public class SolitaireVirtualButtonHitbox : MonoBehaviour
{
    public SolitaireMarkController controller;
}
