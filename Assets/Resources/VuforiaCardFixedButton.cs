using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using Vuforia;
using TMPro;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// Opciones de acción para el botón interactivo de cada ImageTarget.
/// </summary>
public enum ButtonActionType
{
    FlipCard,            // Volteo de la carta adelante / atrás (comportamiento original)
    PlayCustomAnimation, // Reproducir un estado/clip personalizado en el Animator
    ScaleBounce,         // Rebote / pulso de escala sobre la carta
    CustomEventOnly      // Acción 100% personalizada arrastrada en el Inspector (UnityEvent)
}

/// <summary>
/// Controlador para la Escena 2 (Práctica 2 - Vuforia Botones Virtuales y Exclusión de Targets).
/// - Permite rastrear 2 targets en la Escena 2 simultáneamente.
/// - Exclusión Mutua: Cuando se localiza un target en la cámara, asegura que el otro NO esté visible.
/// - Acciones diferenciadas por target: Voltear carta, reproducir animación personalizada o disparar evento arrastrado en Inspector.
/// - Muestra la carta adecuada buscando su nombre y verificándolo en el componente interior de la carta para depuración.
/// </summary>
public class VuforiaCardFixedButton : MonoBehaviour
{
    [Header("Exclusión Mutua y Estabilidad")]
    [Tooltip("Si está activo, al localizar este target se asegura de que cualquier otro target en la escena quede oculto")]
    public bool ensureExclusiveTarget = true;

    [Tooltip("Tiempo mínimo en segundos que este target retiene la prioridad frente al otro para evitar confusiones por ruido de cámara")]
    public float detectionLockTime = 0.8f;

    [Header("Configuración de la Acción del Botón")]
    [Tooltip("Elige qué acción ejecutará el botón de este target al pulsarlo")]
    public ButtonActionType actionType = ButtonActionType.FlipCard;

    [Tooltip("Nombre del estado en el Animator a reproducir (si actionType es PlayCustomAnimation)")]
    public string customAnimationStateName = "Girar";

    [Header("Acción Personalizada en Inspector (Arrastrable)")]
    [Tooltip("Arrastra aquí cualquier objeto o componente y elige qué método ejecutar al pulsar el botón")]
    public UnityEvent onButtonClickedEvent = new UnityEvent();

    [Header("Referencias de la Carta")]
    [Tooltip("Componente CardView en el CardPrefab hijo")]
    public CardView cardViewComponent;

    [Tooltip("Transform que rotará o animará (si se deja vacío, usa cardViewComponent.transform)")]
    public Transform cardTransform;

    [Header("Búsqueda y Selección de Carta")]
    [Tooltip("Carta por defecto a mostrar en este target")]
    public CardData fixedCard;

    [Tooltip("Nombre de la carta a buscar y mostrar (si está vacío, usa fixedCard)")]
    public string cardNameToSearch = "";

    [Tooltip("Lista opcional de cartas disponibles en el target para buscar por nombre")]
    public List<CardData> availableCards = new List<CardData>();

    [Header("Opciones de Tracking Vuforia")]
    [Tooltip("Si está activo, la carta solo se muestra mientras el target sea visible (TRACKED)")]
    public bool onlyWhenTracked = true;

    [Header("Botón Interactivo")]
    [Tooltip("Transform o GameObject del botón al lado de la carta")]
    public Transform buttonTransform;
    public string virtualButtonName = "Boton";

    [Header("Orientación / Paralelo al Target")]
    [Tooltip("Rotación boca arriba. Por defecto (90, 0, 0) para que esté tumbada paralela al Image Target")]
    public Vector3 faceUpRotation = new Vector3(90f, 0f, 0f);

    [Tooltip("Rotación boca abajo. Por defecto (90, 0, 180) para voltearse sobre el eje Z")]
    public Vector3 faceDownRotation = new Vector3(90f, 0f, 180f);

    [Header("Configuración de Rotación / Volteo")]
    [Tooltip("Duración en segundos de la animación")]
    [Range(0.2f, 2f)]
    public float flipDuration = 0.6f;

    [Tooltip("Efecto de pulsación física en el botón (hundimiento y compresión breve)")]
    public bool animateButtonPress = true;

    [Header("Opciones de Animación")]
    [Tooltip("Si está activo, usa el componente Animator de Unity (Girar). Si está desactivado, rota por código.")]
    public bool useAnimator = true;
    public Animator cardAnimator;
    public string flipAnimationStateName = "Girar";
    public string reverseAnimationStateName = "GirarReverso";
    public string idleStateName = "none";

    [Header("Estado Actual (Solo lectura)")]
    [SerializeField] private bool isTargetVisible = false;
    [SerializeField] private bool isFaceDown = false;
    [SerializeField] private bool isFlipping = false;

    public bool IsTargetVisible => isTargetVisible;

    // Registro estático global para gestionar la exclusión mutua de los 2 targets
    private static readonly List<VuforiaCardFixedButton> allControllers = new List<VuforiaCardFixedButton>();
    private static VuforiaCardFixedButton currentlyActiveTarget = null;
    private static float activeTargetStartTime = 0f;

    private ObserverBehaviour observer;
    private Coroutine currentFlipCoroutine;
    private Coroutine currentButtonPressCoroutine;
    private Camera mainCam;
    private Vector3 originalButtonLocalPos;
    private Vector3 originalButtonLocalScale;

    private void Awake()
    {
        observer = GetComponent<ObserverBehaviour>();

        // Autocorrección de referencias para evitar que apunten a otro Image Target si se ha duplicado
        if (cardViewComponent == null || !cardViewComponent.transform.IsChildOf(transform))
            cardViewComponent = GetComponentInChildren<CardView>(true);

        if (cardTransform == null || !cardTransform.IsChildOf(transform))
            cardTransform = cardViewComponent != null ? cardViewComponent.transform : null;

        if (cardAnimator == null || !cardAnimator.transform.IsChildOf(transform))
            cardAnimator = cardTransform != null ? cardTransform.GetComponent<Animator>() : null;

        mainCam = Camera.main;
    }

    private void OnEnable()
    {
        if (!allControllers.Contains(this))
            allControllers.Add(this);

        if (observer != null)
            observer.OnTargetStatusChanged += HandleTargetStatusChanged;
    }

    private void OnDisable()
    {
        allControllers.Remove(this);
        if (currentlyActiveTarget == this)
            currentlyActiveTarget = null;

        if (observer != null)
            observer.OnTargetStatusChanged -= HandleTargetStatusChanged;
    }

    private void Start()
    {
        // 1. Configurar botón interactivo propio
        SetupButton();

        // 2. Si no usamos el Animator, deshabilitarlo para evitar que sobreescriba el Transform
        if (cardAnimator != null)
        {
            cardAnimator.enabled = useAnimator;
        }

        // 3. La carta y botón inician ocultos hasta que el target sea detectado
        ForceHide();

        // 4. Inicializar rotación base (boca arriba paralela = 90 grados en X)
        ResetCardState();
    }

    private void ResetCardState()
    {
        isFaceDown = false;
        isFlipping = false;

        if (cardTransform != null)
            cardTransform.localRotation = Quaternion.Euler(faceUpRotation);

        if (useAnimator && cardAnimator != null && cardAnimator.enabled && !string.IsNullOrEmpty(idleStateName))
        {
            cardAnimator.speed = 1f;
            cardAnimator.Play(idleStateName, 0, 0f);
        }
    }

    private void SetupButton()
    {
        // Si no está asignado o pertenece a otro Image Target (al duplicar)
        if (buttonTransform == null || !buttonTransform.IsChildOf(transform))
        {
            Transform found = transform.Find(virtualButtonName);
            if (found != null)
            {
                buttonTransform = found;
            }
            else
            {
                // Buscar cualquier hijo con el nombre del botón dentro de este propio target
                Transform[] children = GetComponentsInChildren<Transform>(true);
                foreach (Transform child in children)
                {
                    if (child != transform && child.name.IndexOf(virtualButtonName, System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        buttonTransform = child;
                        break;
                    }
                }
            }
        }

        if (buttonTransform != null)
        {
            originalButtonLocalPos = buttonTransform.localPosition;
            originalButtonLocalScale = buttonTransform.localScale;

            // Asegurar que tenga un Collider en él o sus hijos para detectar clics y toques
            Collider col = buttonTransform.GetComponentInChildren<Collider>();
            if (col == null)
            {
                buttonTransform.gameObject.AddComponent<BoxCollider>();
            }

            Debug.Log($"[VuforiaCardFixedButton] Botón configurado en '{gameObject.name}': '{buttonTransform.name}' con Collider.");
        }
        else
        {
            Debug.LogWarning($"[VuforiaCardFixedButton] No se encontró el objeto del botón en '{gameObject.name}'. Asigna 'buttonTransform' en el Inspector.");
        }
    }

    // Callbacks de Vuforia
    private void HandleTargetStatusChanged(ObserverBehaviour behaviour, TargetStatus targetStatus)
    {
        bool tracked = targetStatus.Status == Status.TRACKED ||
                       (!onlyWhenTracked && (targetStatus.Status == Status.EXTENDED_TRACKED ||
                                             targetStatus.Status == Status.LIMITED));

        if (tracked && !isTargetVisible)
            OnTrackingFound();
        else if (!tracked && isTargetVisible)
            OnTrackingLost();
    }

    public void OnTrackingFound()
    {
        // EXCLUSIÓN MUTUA: Al localizar este target, nos aseguramos de que el otro target NO esté visible
        if (ensureExclusiveTarget)
        {
            // Filtro de estabilidad: si otro target se acaba de activar hace muy pocos instantes, evitar saltos erráticos por ruido
            if (currentlyActiveTarget != null && currentlyActiveTarget != this && currentlyActiveTarget.isTargetVisible)
            {
                if (Time.time - activeTargetStartTime < detectionLockTime)
                {
                    return; // Mantiene prioridad temporal del target activo
                }
            }

            foreach (var other in allControllers)
            {
                if (other != this && other != null && other.isTargetVisible)
                {
                    Debug.Log($"[Vuforia Exclusión Mutua] Target '{gameObject.name}' LOCALIZADO en cámara. Asegurando que '{other.gameObject.name}' NO esté visible.");
                    other.ForceHide();
                }
            }
            currentlyActiveTarget = this;
            activeTargetStartTime = Time.time;
        }

        isTargetVisible = true;

        // 1. Resolver la carta que tiene que mostrar (buscando por nombre o fija)
        CardData cardToShow = ResolveCardToDisplay();

        // 2. Mostrar la carta y verificar el nombre dentro de ella para depuración
        if (cardViewComponent != null)
        {
            cardViewComponent.gameObject.SetActive(true);

            if (cardToShow != null && (cardToShow.frontSprite != null || cardToShow.backSprite != null))
            {
                cardViewComponent.Initialize(cardToShow);

                // Comprobación de depuración: buscar dentro de la carta el texto donde se muestra su nombre
                TMP_Text innerText = cardViewComponent.GetComponentInChildren<TMP_Text>(true);
                string debugNameFound = innerText != null ? innerText.text : cardToShow.cardName;

                Debug.Log($"[DEPURACIÓN CARTA] Target '{gameObject.name}' -> Mostrando carta: '{cardToShow.cardName}'. " +
                          $"Nombre verificado en componente interior de la carta: '{debugNameFound}'.");
            }
            else
            {
                Debug.LogWarning($"[VuforiaCardFixedButton] No hay carta asignada válida para mostrar en '{gameObject.name}'.");
            }
        }

        if (buttonTransform != null)
            buttonTransform.gameObject.SetActive(true);

        Debug.Log($"[VuforiaCardFixedButton] Target '{gameObject.name}' activo en pantalla. Carta y botón visibles.");
    }

    public void OnTrackingLost()
    {
        isTargetVisible = false;

        if (currentlyActiveTarget == this)
            currentlyActiveTarget = null;

        ForceHide();

        Debug.Log($"[VuforiaCardFixedButton] Target '{gameObject.name}' perdido de vista: Ocultando carta y botón.");
    }

    /// <summary>
    /// Oculta inmediatamente la carta y el botón de este target (usado para exclusión mutua).
    /// </summary>
    public void ForceHide()
    {
        isTargetVisible = false;

        if (cardViewComponent != null)
            cardViewComponent.gameObject.SetActive(false);

        if (buttonTransform != null)
            buttonTransform.gameObject.SetActive(false);
    }

    /// <summary>
    /// Resuelve la carta a mostrar, buscando por nombre dentro de availableCards o fixedCard.
    /// </summary>
    public CardData ResolveCardToDisplay()
    {
        // Si se indicó un nombre específico a buscar
        if (!string.IsNullOrEmpty(cardNameToSearch))
        {
            if (availableCards != null && availableCards.Count > 0)
            {
                CardData foundInList = availableCards.Find(c => c != null &&
                    string.Equals(c.cardName, cardNameToSearch, System.StringComparison.OrdinalIgnoreCase));
                if (foundInList != null)
                {
                    Debug.Log($"[Vuforia Depuración] Carta '{cardNameToSearch}' encontrada con éxito en la lista de '{gameObject.name}'.");
                    return foundInList;
                }
            }

            if (fixedCard != null && string.Equals(fixedCard.cardName, cardNameToSearch, System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.Log($"[Vuforia Depuración] Carta '{cardNameToSearch}' coincide con la fixedCard de '{gameObject.name}'.");
                return fixedCard;
            }

            Debug.LogWarning($"[Vuforia Depuración] No se encontró ninguna carta con nombre '{cardNameToSearch}' en '{gameObject.name}'. Usando fixedCard.");
        }

        return fixedCard;
    }

    /// <summary>
    /// Evento de pulsación del botón (Click único).
    /// Si una animación está en curso o el target no es visible, se ignora la pulsación.
    /// </summary>
    public void OnButtonClicked()
    {
        // 1. Si no hay tracking y estamos en el editor, activar para permitir pruebas
        if (Application.isEditor && !isTargetVisible)
        {
            OnTrackingFound();
        }

        // Si este target no está visible, ignorar pulsaciones
        if (!isTargetVisible)
            return;

        // 2. REGLA: Si ya está animando, IGNORAR la pulsación
        if (isFlipping)
        {
            Debug.Log($"[VuforiaCardFixedButton] Pulsación en '{gameObject.name}' ignorada: la animación sigue en curso.");
            return;
        }

        Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' ejecutando acción: {actionType}");

        // 3. Feedback visual de pulsación física en el botón
        if (animateButtonPress && buttonTransform != null)
        {
            if (currentButtonPressCoroutine != null)
                StopCoroutine(currentButtonPressCoroutine);
            currentButtonPressCoroutine = StartCoroutine(ButtonPressFeedbackRoutine());
        }

        // 4. Invocar el evento configurable en el Inspector (si se arrastró alguno)
        if (onButtonClickedEvent != null)
        {
            onButtonClickedEvent.Invoke();
        }

        // 5. Iniciar la acción seleccionada para este target
        if (currentFlipCoroutine != null) StopCoroutine(currentFlipCoroutine);

        switch (actionType)
        {
            case ButtonActionType.FlipCard:
                if (useAnimator && cardAnimator != null)
                {
                    currentFlipCoroutine = StartCoroutine(FlipWithAnimatorRoutine(!isFaceDown));
                }
                else
                {
                    currentFlipCoroutine = StartCoroutine(FlipWithRotationRoutine(!isFaceDown));
                }
                break;

            case ButtonActionType.PlayCustomAnimation:
                if (cardAnimator != null && !string.IsNullOrEmpty(customAnimationStateName))
                {
                    currentFlipCoroutine = StartCoroutine(PlayCustomAnimationRoutine(customAnimationStateName));
                }
                else
                {
                    Debug.LogWarning($"[VuforiaCardFixedButton] Animator o estado no configurado en '{gameObject.name}'.");
                }
                break;

            case ButtonActionType.ScaleBounce:
                currentFlipCoroutine = StartCoroutine(ScaleBounceRoutine());
                break;

            case ButtonActionType.CustomEventOnly:
                Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' ejecutó acción asignada exclusivamente en el Inspector.");
                break;
        }
    }

    /// <summary>
    /// Corutina que reproduce una animación personalizada en el Animator.
    /// </summary>
    private IEnumerator PlayCustomAnimationRoutine(string stateName)
    {
        isFlipping = true;

        if (cardAnimator != null)
        {
            cardAnimator.enabled = true;
            cardAnimator.speed = 1f;
            cardAnimator.Play(stateName, 0, 0f);
        }

        yield return new WaitForSeconds(flipDuration);

        isFlipping = false;
        currentFlipCoroutine = null;

        Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' Animación personalizada '{stateName}' terminada.");
    }

    /// <summary>
    /// Corutina que realiza un efecto de escala / pulso elástico sobre la carta.
    /// </summary>
    private IEnumerator ScaleBounceRoutine()
    {
        isFlipping = true;

        Vector3 originalScale = cardTransform != null ? cardTransform.localScale : Vector3.one;
        float elapsed = 0f;

        while (elapsed < flipDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / flipDuration;
            float multiplier = 1f + Mathf.Sin(t * Mathf.PI) * 0.35f;

            if (cardTransform != null)
                cardTransform.localScale = originalScale * multiplier;

            yield return null;
        }

        if (cardTransform != null)
            cardTransform.localScale = originalScale;

        isFlipping = false;
        currentFlipCoroutine = null;

        Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' Efecto ScaleBounce completado.");
    }

    /// <summary>
    /// Corutina que voltea la carta con rotación 3D suave por código.
    /// </summary>
    private IEnumerator FlipWithRotationRoutine(bool targetFaceDown)
    {
        isFlipping = true;

        if (cardAnimator != null) cardAnimator.enabled = false;

        Quaternion startRot = cardTransform.localRotation;
        Quaternion targetRot = Quaternion.Euler(targetFaceDown ? faceDownRotation : faceUpRotation);

        float elapsed = 0f;
        while (elapsed < flipDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, elapsed / flipDuration);
            cardTransform.localRotation = Quaternion.Slerp(startRot, targetRot, t);
            yield return null;
        }

        cardTransform.localRotation = targetRot;
        isFaceDown = targetFaceDown;

        isFlipping = false;
        currentFlipCoroutine = null;

        Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' Giro terminado. Estado: {(isFaceDown ? "Boca Abajo (180º)" : "Boca Arriba (0º)")}");
    }

    /// <summary>
    /// Corutina que reproduce la animación 'Girar' en el Animator (hacia adelante y hacia atrás).
    /// </summary>
    private IEnumerator FlipWithAnimatorRoutine(bool targetFaceDown)
    {
        isFlipping = true;

        cardAnimator.enabled = true;
        cardAnimator.speed = 1f;

        if (targetFaceDown)
        {
            // De boca arriba a boca abajo: ejecutar 'Girar'
            cardAnimator.Play(flipAnimationStateName, 0, 0f);
        }
        else
        {
            // De boca abajo a boca arriba: ejecutar 'GirarReverso'
            cardAnimator.Play(reverseAnimationStateName, 0, 0f);
        }

        yield return new WaitForSeconds(flipDuration);

        // Al terminar, pausar en la pose final
        cardAnimator.speed = 0f;

        isFaceDown = targetFaceDown;
        isFlipping = false;
        currentFlipCoroutine = null;

        Debug.Log($"[VuforiaCardFixedButton] '{gameObject.name}' Animación terminada. Estado: {(isFaceDown ? "Boca Abajo (Dorso)" : "Boca Arriba (Frente)")}");
    }

    /// <summary>
    /// Efecto visual para que el botón 3D se comprima brevemente al hacer click.
    /// </summary>
    private IEnumerator ButtonPressFeedbackRoutine()
    {
        Vector3 pressedPos = originalButtonLocalPos - new Vector3(0f, 0.012f, 0f);
        Vector3 pressedScale = new Vector3(originalButtonLocalScale.x, originalButtonLocalScale.y * 0.4f, originalButtonLocalScale.z);

        buttonTransform.localPosition = pressedPos;
        buttonTransform.localScale = pressedScale;

        yield return new WaitForSeconds(0.12f);

        buttonTransform.localPosition = originalButtonLocalPos;
        buttonTransform.localScale = originalButtonLocalScale;
        currentButtonPressCoroutine = null;
    }

    // Detección de Entrada (Compatible con Nuevo Input System y Legacy Input)
    private void Update()
    {
        // Si la exclusión mutua está activa y otro target tomó la exclusividad, asegurarse de permanecer oculto
        if (ensureExclusiveTarget && isTargetVisible && currentlyActiveTarget != null && currentlyActiveTarget != this)
        {
            ForceHide();
            return;
        }

        // Si no estamos visibles y no estamos probando en el editor, ignorar input
        if (!isTargetVisible && !Application.isEditor)
            return;

        // 1. Barra Espaciadora para pruebas rápidas
        if (IsSpacePressed())
        {
            Debug.Log($"[VuforiaCardFixedButton] Tecla Espacio presionada en '{gameObject.name}'.");
            OnButtonClicked();
            return;
        }

        // 2. Click con ratón (PC) o Toque en pantalla (Android)
        if (GetPointerDown(out Vector2 screenPos))
        {
            ProcessScreenClick(screenPos);
        }
    }

    private bool IsSpacePressed()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
            return true;
#endif
        try
        {
            if (Input.GetKeyDown(KeyCode.Space))
                return true;
        }
        catch { }

        return false;
    }

    private bool GetPointerDown(out Vector2 screenPos)
    {
        screenPos = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            screenPos = Mouse.current.position.ReadValue();
            return true;
        }
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            screenPos = Touchscreen.current.primaryTouch.position.ReadValue();
            return true;
        }
#endif
        try
        {
            if (Input.GetMouseButtonDown(0))
            {
                screenPos = Input.mousePosition;
                return true;
            }
        }
        catch { }

        return false;
    }

    private void ProcessScreenClick(Vector2 screenPos)
    {
        if (mainCam == null)
            mainCam = Camera.main ?? FindFirstObjectByType<Camera>();

        if (mainCam == null) return;

        Ray ray = mainCam.ScreenPointToRay(screenPos);

        // Raycast contra todos los colliders en la escena
        if (Physics.Raycast(ray, out RaycastHit hit, 100f))
        {
            // Comprobar si golpeó al botón o a cualquiera de sus hijos de ESTE target
            if (buttonTransform != null && (hit.transform == buttonTransform || hit.transform.IsChildOf(buttonTransform)))
            {
                OnButtonClicked();
            }
        }
    }
}
