using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Componente de interacción para los objetos virtuales colocados sobre el Ground Plane (Práctica 3).
/// Proporciona acciones observables sobre el objeto seleccionado:
/// - Rotar / Voltear carta / Auto-rotación
/// - Escalar (+ / -) con límites y feedback elástico
/// - Cambiar color o variante de Joker (Balatro)
/// - Activar animación especial (salto acrobático + flotación)
/// - Desplazar sobre el plano horizontal (ejes locales X / Z)
/// - Indicador visual de selección en la base
/// </summary>
public class GroundPlaneObjectInteractable : MonoBehaviour
{
    public enum VirtualObjectType
    {
        CardPedestal = 0,
        Balloon3D = 1,
        CasinoTrophy3D = 2
    }

    [Header("Identificación del Objeto Virtual")]
    public VirtualObjectType objectType = VirtualObjectType.CardPedestal;
    public string displayName = "Carta Joker 3D";

    [Header("Personalización Rápida (Sprite / Color Inicial)")]
    [Tooltip("Si se asigna, este Sprite se usará como cara inicial de la carta o imagen del elemento.")]
    public Sprite customInitialFrontSprite;
    [Tooltip("Si se asigna, este Sprite se usará como dorso de la carta.")]
    public Sprite customInitialBackSprite;
    [Tooltip("Si está activo, aplica el color inicial personalizado al objeto 3D.")]
    public bool useCustomInitialColor = false;
    public Color customInitialColor = new Color(0.95f, 0.22f, 0.27f, 1f);

    [Header("Referencias Opcionales")]
    public CardView cardView;
    public BalloonAnimator balloonAnimator;
    public Transform visualRoot;
    public GameObject selectionRing;

    [Header("Configuración de Transformación")]
    public float minScaleMultiplier = 0.45f;
    public float maxScaleMultiplier = 2.4f;
    public float moveRangeLimit = 1.5f;
    public bool autoRotate = false;
    public bool floatAnimation = false;

    private Vector3 initialLocalPosition;
    private Quaternion initialLocalRotation;
    private Vector3 initialLocalScale;
    private float currentScaleMultiplier = 1f;

    private Vector3 baseLocalPosition;
    private float targetYaw;
    private bool isCardFlipped = false;
    private int currentVariantIndex = 0;
    private bool isSelected = false;
    private bool isAnimatingAction = false;
    private float floatTimer = 0f;

    [HideInInspector]
    public bool isPlacedInWorld = false;

    private readonly List<Renderer> colorableRenderers = new List<Renderer>();
    private Sprite[] jokerSprites;
    private Sprite defaultBackSprite;

    private static readonly Color[] PaletteColors = new Color[]
    {
        new Color(0.95f, 0.22f, 0.27f, 1f), // Rojo Casino
        new Color(0.18f, 0.55f, 0.98f, 1f), // Azul Eléctrico
        new Color(0.98f, 0.78f, 0.15f, 1f), // Dorado Trofeo
        new Color(0.20f, 0.85f, 0.45f, 1f), // Verde Tapete
        new Color(0.68f, 0.28f, 0.95f, 1f), // Púrpura Joker
        new Color(1.00f, 0.48f, 0.12f, 1f), // Naranja Neón
        new Color(0.15f, 0.90f, 0.88f, 1f)  // Turquesa
    };

    private static readonly string[] JokerNames = new string[]
    {
        "Jimbo Clásico",
        "Mimo",
        "Ballot",
        "Jimbo Picas",
        "Jimbo Corazones"
    };

    private void Awake()
    {
        if (visualRoot == null)
            visualRoot = transform;

        initialLocalPosition = transform.localPosition;
        initialLocalRotation = transform.localRotation;
        initialLocalScale = transform.localScale;
        if (initialLocalScale.sqrMagnitude < 0.00001f)
            initialLocalScale = Vector3.one;

        baseLocalPosition = initialLocalPosition;
        targetYaw = transform.localEulerAngles.y;

        if (cardView == null)
            cardView = GetComponentInChildren<CardView>(true);

        if (balloonAnimator == null)
            balloonAnimator = GetComponentInChildren<BalloonAnimator>(true);

        CacheColorableRenderers();
        LoadJokerSpritesIfNeeded();
        ApplyInitialCustomization();
        EnsureSelectionRing();
        UpdateSelectionVisual();
    }

    /// <summary>
    /// Aplica el Sprite o Color personalizado desde el Inspector si el usuario lo ha modificado.
    /// </summary>
    public void ApplyInitialCustomization()
    {
        if (cardView != null && customInitialFrontSprite != null)
        {
            CardData customCard = new CardData
            {
                cardName = displayName,
                frontSprite = customInitialFrontSprite,
                backSprite = customInitialBackSprite != null ? customInitialBackSprite : defaultBackSprite
            };
            cardView.Initialize(customCard);
        }

        if (useCustomInitialColor)
        {
            if (colorableRenderers.Count == 0)
                CacheColorableRenderers();

            foreach (Renderer r in colorableRenderers)
            {
                ApplyColorToRenderer(r, customInitialColor);
            }
        }
    }

    private void Update()
    {
        if (autoRotate && !isAnimatingAction)
        {
            targetYaw = (targetYaw + 65f * Time.deltaTime) % 360f;
            transform.localRotation = Quaternion.Euler(0f, targetYaw, 0f);
        }

        if (floatAnimation && !isAnimatingAction)
        {
            floatTimer += Time.deltaTime * 3.2f;
            float bobOffset = Mathf.Sin(floatTimer) * 0.035f + 0.035f;
            transform.localPosition = new Vector3(
                baseLocalPosition.x,
                baseLocalPosition.y + bobOffset,
                baseLocalPosition.z
            );
        }

        if (isSelected && selectionRing != null && selectionRing.activeSelf)
        {
            selectionRing.transform.Rotate(Vector3.up, 50f * Time.deltaTime, Space.Self);
        }
    }

    private void OnEnable()
    {
        if (isPlacedInWorld)
        {
            EnsureRenderersAndCollidersEnabled();
        }
    }

    private void LateUpdate()
    {
        if (isPlacedInWorld)
        {
            EnsureRenderersAndCollidersEnabled();
        }
    }

    /// <summary>
    /// Garantiza que todos los MeshRenderers y Colliders del objeto colocado permanezcan activos
    /// incluso si DefaultObserverEventHandler intenta desactivarlos en estados LIMITED / NOT_OBSERVED.
    /// </summary>
    public void EnsureRenderersAndCollidersEnabled()
    {
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in allRenderers)
        {
            if (r == null || r is SpriteRenderer)
                continue;

            if (selectionRing != null && (r.gameObject == selectionRing || r.transform.IsChildOf(selectionRing.transform)))
            {
                r.enabled = isSelected;
                continue;
            }

            if (!r.gameObject.activeSelf)
                r.gameObject.SetActive(true);
            r.enabled = true;
        }

        Collider[] allColliders = GetComponentsInChildren<Collider>(true);
        foreach (Collider c in allColliders)
        {
            if (c != null)
                c.enabled = true;
        }
    }

    /// <summary>
    /// Re-captura la pose base cuando el objeto acaba de ser posicionado sobre el plano.
    /// </summary>
    public void CaptureCurrentAsBasePose()
    {
        initialLocalPosition = transform.localPosition;
        initialLocalRotation = transform.localRotation;
        if (initialLocalScale.sqrMagnitude < 0.00001f)
            initialLocalScale = transform.localScale;

        baseLocalPosition = transform.localPosition;
        targetYaw = transform.localEulerAngles.y;
    }

    /// <summary>
    /// Registra los Renderers que pueden cambiar de color al interactuar.
    /// </summary>
    public void CacheColorableRenderers()
    {
        colorableRenderers.Clear();
        Renderer[] allRenderers = GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in allRenderers)
        {
            if (r == null || r is SpriteRenderer)
                continue;
            if (selectionRing != null && r.transform.IsChildOf(selectionRing.transform))
                continue;
            if (r.gameObject.name.Contains("Shadow") || r.gameObject.name.Contains("Cordel"))
                continue;

            colorableRenderers.Add(r);
        }
    }

    private void LoadJokerSpritesIfNeeded()
    {
        Sprite[] allJokers = Resources.LoadAll<Sprite>("PC _ Computer - Balatro - Jokers and Consumables - Jokers");
        if (allJokers != null && allJokers.Length > 0)
        {
            int count = Mathf.Min(10, allJokers.Length);
            jokerSprites = new Sprite[count];
            for (int i = 0; i < count; i++)
                jokerSprites[i] = allJokers[i];
        }

        Sprite[] backs = Resources.LoadAll<Sprite>("PC _ Computer - Balatro - Playing Cards - Enhancers and Backs");
        if (backs != null && backs.Length > 0)
            defaultBackSprite = backs[0];
    }

    private void EnsureSelectionRing()
    {
        if (selectionRing != null)
            return;

        Transform existing = transform.Find("SelectionRing");
        if (existing != null)
        {
            selectionRing = existing.gameObject;
            return;
        }

        selectionRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        selectionRing.name = "SelectionRing";
        selectionRing.transform.SetParent(transform, false);
        selectionRing.transform.localPosition = new Vector3(0f, 0.004f, 0f);
        selectionRing.transform.localRotation = Quaternion.identity;
        selectionRing.transform.localScale = new Vector3(0.26f, 0.003f, 0.26f);

        Collider col = selectionRing.GetComponent<Collider>();
        if (col != null)
            Destroy(col);

        Renderer rend = selectionRing.GetComponent<Renderer>();
        if (rend != null)
        {
            Material mat = null;
            if (rend.sharedMaterial != null && rend.sharedMaterial.shader != null &&
                !rend.sharedMaterial.shader.name.Contains("InternalErrorShader"))
            {
                mat = new Material(rend.sharedMaterial);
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
                Color ringColor = new Color(0.15f, 0.95f, 0.65f, 1f);
                mat.color = ringColor;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", ringColor);
                if (mat.HasProperty("_Color"))
                    mat.SetColor("_Color", ringColor);
                if (mat.HasProperty("_EmissionColor"))
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", ringColor * 0.6f);
                }
                rend.material = mat;
            }
        }
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        UpdateSelectionVisual();
    }

    private void UpdateSelectionVisual()
    {
        if (selectionRing != null)
            selectionRing.SetActive(isSelected);
    }

    /// <summary>
    /// Acción 1: Rota el objeto 45 grados (y si es una carta, alterna el giro/volteo de la carta).
    /// </summary>
    public string RotateStep(float angleDegrees = 45f)
    {
        targetYaw = (targetYaw + angleDegrees) % 360f;
        StopCoroutine(nameof(AnimateRotationRoutine));
        StartCoroutine(AnimateRotationRoutine(targetYaw, 0.22f));

        if (cardView != null && cardView.frontRenderer != null)
        {
            isCardFlipped = !isCardFlipped;
            StartCoroutine(FlipCardVisualRoutine(cardView.transform, isCardFlipped));
            return $"{displayName}: Girado +{(int)angleDegrees}° y carta volteada";
        }

        return $"{displayName}: Rotado a {(int)targetYaw}°";
    }

    /// <summary>
    /// Alterna la rotación continua sobre el eje vertical.
    /// </summary>
    public string ToggleAutoRotate()
    {
        autoRotate = !autoRotate;
        return $"{displayName}: Rotación continua {(autoRotate ? "ACTIVADA" : "DESACTIVADA")}";
    }

    /// <summary>
    /// Acción 2: Escala el objeto hacia arriba o hacia abajo con efecto elástico.
    /// </summary>
    public string ModifyScale(float deltaMultiplier)
    {
        currentScaleMultiplier = Mathf.Clamp(
            currentScaleMultiplier + deltaMultiplier,
            minScaleMultiplier,
            maxScaleMultiplier
        );

        Vector3 targetScale = initialLocalScale * currentScaleMultiplier;
        StopCoroutine(nameof(AnimateScaleRoutine));
        StartCoroutine(AnimateScaleRoutine(targetScale, 0.2f));

        int pct = Mathf.RoundToInt(currentScaleMultiplier * 100f);
        return $"{displayName}: Escala ajustada al {pct}%";
    }

    /// <summary>
    /// Acción 3: Cambia el color del objeto 3D o cambia el Joker si es la carta Balatro.
    /// </summary>
    public string CycleColorOrVariant()
    {
        return SetSpecificVariant(currentVariantIndex + 1);
    }

    /// <summary>
    /// Permite elegir directamente una variante de Joker o Color en vivo desde la app de Android/PC.
    /// </summary>
    public string SetSpecificVariant(int variantIndex)
    {
        currentVariantIndex = Mathf.Abs(variantIndex);
        Color chosenColor = PaletteColors[currentVariantIndex % PaletteColors.Length];

        if (cardView != null && jokerSprites != null && jokerSprites.Length > 0)
        {
            Sprite nextFront = jokerSprites[currentVariantIndex % jokerSprites.Length];
            Sprite back = cardView.backRenderer != null && cardView.backRenderer.sprite != null
                ? cardView.backRenderer.sprite
                : defaultBackSprite;

            CardData tempCard = new CardData();
            int nameIdx = currentVariantIndex % JokerNames.Length;
            tempCard.cardName = JokerNames[nameIdx];
            tempCard.frontSprite = nextFront;
            tempCard.backSprite = back;
            cardView.Initialize(tempCard);
        }

        if (colorableRenderers.Count == 0)
            CacheColorableRenderers();

        for (int i = 0; i < colorableRenderers.Count; i++)
        {
            Renderer r = colorableRenderers[i];
            if (r == null)
                continue;

            Color c = (objectType == VirtualObjectType.CasinoTrophy3D && i % 2 == 1)
                ? PaletteColors[(currentVariantIndex + i) % PaletteColors.Length]
                : chosenColor;

            ApplyColorToRenderer(r, c);
        }

        StartCoroutine(QuickPulseRoutine());

        if (objectType == VirtualObjectType.CardPedestal)
        {
            string jName = JokerNames[currentVariantIndex % JokerNames.Length];
            return $"{displayName}: Configurado Joker '{jName}' y color de pedestal";
        }

        return $"{displayName}: Color configurado (Variante #{(currentVariantIndex % PaletteColors.Length) + 1})";
    }

    /// <summary>
    /// Acción 4: Ejecuta una animación especial de salto + giro 360° y alterna el modo de flotación/animación.
    /// </summary>
    public string TriggerActionAnimation()
    {
        floatAnimation = !floatAnimation;
        if (balloonAnimator != null)
        {
            balloonAnimator.bobbingAmplitude = floatAnimation ? 0.08f : 0.03f;
            balloonAnimator.bobbingFrequency = floatAnimation ? 2.8f : 1.5f;
        }

        if (!isAnimatingAction)
            StartCoroutine(ActionJumpAndSpinRoutine());

        return $"{displayName}: ¡Animación activada! (Flotación {(floatAnimation ? "ON" : "OFF")})";
    }

    /// <summary>
    /// Acción 5: Desplaza el objeto sobre el plano horizontal (ejes X / Z locales).
    /// </summary>
    public string MoveOnPlane(Vector2 planarDelta)
    {
        Vector3 nextPos = baseLocalPosition + new Vector3(planarDelta.x, 0f, planarDelta.y);
        nextPos.x = Mathf.Clamp(nextPos.x, -moveRangeLimit, moveRangeLimit);
        nextPos.z = Mathf.Clamp(nextPos.z, -moveRangeLimit, moveRangeLimit);

        baseLocalPosition = nextPos;
        StopCoroutine(nameof(AnimateMoveRoutine));
        StartCoroutine(AnimateMoveRoutine(baseLocalPosition, 0.16f));

        return $"{displayName}: Desplazado a ({baseLocalPosition.x:F2}, {baseLocalPosition.z:F2}) m";
    }

    /// <summary>
    /// Posiciona el objeto directamente sobre una coordenada local del plano (p.ej. al arrastrar).
    /// </summary>
    public void SetPlanarLocalPosition(Vector3 localPos)
    {
        baseLocalPosition = new Vector3(
            Mathf.Clamp(localPos.x, -moveRangeLimit, moveRangeLimit),
            initialLocalPosition.y,
            Mathf.Clamp(localPos.z, -moveRangeLimit, moveRangeLimit)
        );
        transform.localPosition = baseLocalPosition;
    }

    /// <summary>
    /// Restaura posición, rotación y escala originales sobre el Stage.
    /// </summary>
    public string ResetObjectState()
    {
        autoRotate = false;
        floatAnimation = false;
        isCardFlipped = false;
        currentScaleMultiplier = 1f;
        baseLocalPosition = initialLocalPosition;
        targetYaw = initialLocalRotation.eulerAngles.y;

        transform.localPosition = initialLocalPosition;
        transform.localRotation = initialLocalRotation;
        transform.localScale = initialLocalScale;

        return $"{displayName}: Transformación reiniciada";
    }

    private void ApplyColorToRenderer(Renderer rend, Color color)
    {
        if (rend == null)
            return;

        Material mat = rend.material;
        if (mat == null)
            return;

        mat.color = color;
        if (mat.HasProperty("_BaseColor"))
            mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color"))
            mat.SetColor("_Color", color);
    }

    private IEnumerator AnimateRotationRoutine(float targetYAngle, float duration)
    {
        Quaternion startRot = transform.localRotation;
        Quaternion endRot = Quaternion.Euler(0f, targetYAngle, 0f);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transform.localRotation = Quaternion.Slerp(startRot, endRot, t);
            yield return null;
        }

        transform.localRotation = endRot;
    }

    private IEnumerator FlipCardVisualRoutine(Transform cardTransform, bool flipped)
    {
        if (cardTransform == null)
            yield break;

        Quaternion startRot = cardTransform.localRotation;
        Vector3 euler = startRot.eulerAngles;
        Quaternion endRot = Quaternion.Euler(euler.x, flipped ? 180f : 0f, euler.z);
        float duration = 0.25f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            cardTransform.localRotation = Quaternion.Slerp(startRot, endRot, t);
            yield return null;
        }

        cardTransform.localRotation = endRot;
    }

    private IEnumerator AnimateScaleRoutine(Vector3 targetScale, float duration)
    {
        Vector3 startScale = transform.localScale;
        Vector3 overshootScale = targetScale * 1.12f;
        float half = duration * 0.55f;
        float elapsed = 0f;

        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / half);
            transform.localScale = Vector3.Lerp(startScale, overshootScale, t);
            yield return null;
        }

        elapsed = 0f;
        float secondHalf = duration * 0.45f;
        while (elapsed < secondHalf)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / secondHalf);
            transform.localScale = Vector3.Lerp(overshootScale, targetScale, t);
            yield return null;
        }

        transform.localScale = targetScale;
    }

    private IEnumerator AnimateMoveRoutine(Vector3 targetLocalPos, float duration)
    {
        Vector3 startPos = transform.localPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            transform.localPosition = Vector3.Lerp(startPos, targetLocalPos, t);
            yield return null;
        }

        transform.localPosition = targetLocalPos;
    }

    private IEnumerator QuickPulseRoutine()
    {
        Vector3 baseScale = initialLocalScale * currentScaleMultiplier;
        Vector3 pulseScale = baseScale * 1.14f;
        float duration = 0.16f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float s = Mathf.Sin(Mathf.Clamp01(elapsed / duration) * Mathf.PI);
            transform.localScale = Vector3.Lerp(baseScale, pulseScale, s);
            yield return null;
        }

        transform.localScale = baseScale;
    }

    private IEnumerator ActionJumpAndSpinRoutine()
    {
        isAnimatingAction = true;
        Vector3 startPos = baseLocalPosition;
        float startYaw = targetYaw;
        float jumpHeight = 0.16f;
        float duration = 0.65f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float parabola = 4f * normalized * (1f - normalized);
            float currentY = startPos.y + parabola * jumpHeight;
            float spinYaw = startYaw + normalized * 360f;

            transform.localPosition = new Vector3(startPos.x, currentY, startPos.z);
            transform.localRotation = Quaternion.Euler(0f, spinYaw, 0f);
            yield return null;
        }

        transform.localPosition = startPos;
        transform.localRotation = Quaternion.Euler(0f, startYaw, 0f);
        isAnimatingAction = false;
    }
}
