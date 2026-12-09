using System.Collections;
using UnityEngine;

public enum CardSuit
{
    Hearts = 0, // Rojo
    Spades = 1  // Negro
}

public enum PileType
{
    Stock = 0,
    Waste = 1,
    Foundation = 2,
    Column = 3
}

/// <summary>
/// Representa una carta individual del Solitario AR (Corazones o Picas, A..6, J, Q, K).
/// Gestiona su visualización 3D (cara frontal, dorso rojo, selección y brillo del Joker).
/// </summary>
public class SolitaireCard : MonoBehaviour
{
    public CardSuit Suit { get; private set; }
    /// <summary>
    /// Índice secuencial en este juego: 1=A, 2=2, 3=3, 4=4, 5=5, 6=6, 7=J, 8=Q, 9=K.
    /// </summary>
    public int RankIndex { get; private set; }
    public string RankLabel { get; private set; }
    public bool IsRed => Suit == CardSuit.Hearts;
    public bool IsFaceUp { get; private set; }

    public PileType CurrentPileType { get; set; }
    public int CurrentPileIndex { get; set; }

    private SpriteRenderer frontRenderer;
    private SpriteRenderer backRenderer;
    private SpriteRenderer selectionBorder;
    private SpriteRenderer jokerGlowBorder;
    private BoxCollider cardCollider;

    private bool isSelected = false;
    private bool isJokerHighlighted = false;
    private Coroutine moveCoroutine;
    private Coroutine flipCoroutine;
    private float glowTimer = 0f;

    public static readonly Vector2 CardWorldSize = new Vector2(0.071f, 0.095f);

    public void Initialize(CardSuit suit, int rankIndex, string rankLabel, Sprite frontSprite, Sprite backSprite)
    {
        Suit = suit;
        RankIndex = rankIndex;
        RankLabel = rankLabel;
        name = $"Card_{suit}_{rankLabel}";

        BuildVisuals(frontSprite, backSprite);
        SetFaceUpImmediate(false);
        SetSelected(false);
        SetJokerHighlight(false);
    }

    private void BuildVisuals(Sprite frontSprite, Sprite backSprite)
    {
        // Collider para interacción táctil / ratón en el plano XZ del tapete
        cardCollider = gameObject.AddComponent<BoxCollider>();
        cardCollider.size = new Vector3(CardWorldSize.x, 0.008f, CardWorldSize.y);
        cardCollider.center = Vector3.zero;

        // Cara frontal mirando hacia +Y (tumbada boca arriba en el tapete)
        GameObject frontObj = new GameObject("Front");
        frontObj.transform.SetParent(transform, false);
        frontObj.transform.localPosition = new Vector3(0f, 0.001f, 0f);
        frontObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        frontObj.transform.localScale = Vector3.one * 0.1f; // 71px @ 100ppu = 0.71 * 0.1 = 0.071m
        frontRenderer = frontObj.AddComponent<SpriteRenderer>();
        frontRenderer.sprite = frontSprite;
        frontRenderer.sortingOrder = 2;

        // Dorso rojo mirando hacia -Y (al rotar 180 en Z queda hacia +Y y derecho)
        GameObject backObj = new GameObject("Back");
        backObj.transform.SetParent(transform, false);
        backObj.transform.localPosition = new Vector3(0f, -0.001f, 0f);
        backObj.transform.localRotation = Quaternion.Euler(-90f, 0f, 180f);
        backObj.transform.localScale = Vector3.one * 0.1f;
        backRenderer = backObj.AddComponent<SpriteRenderer>();
        backRenderer.sprite = backSprite;
        backRenderer.sortingOrder = 1;

        // Borde de selección (cian/amarillo)
        selectionBorder = CreateHighlightQuad("SelectionBorder", new Color(0.15f, 0.92f, 1f, 0.9f), 1.09f);
        selectionBorder.enabled = false;

        // Borde de brillo Joker (dorado intenso)
        jokerGlowBorder = CreateHighlightQuad("JokerGlowBorder", new Color(1f, 0.85f, 0.1f, 0.95f), 1.15f);
        jokerGlowBorder.enabled = false;
    }

    private SpriteRenderer CreateHighlightQuad(string objName, Color color, float scaleMultiplier)
    {
        GameObject obj = new GameObject(objName);
        obj.transform.SetParent(transform, false);
        obj.transform.localPosition = new Vector3(0f, -0.002f, 0f);
        obj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        obj.transform.localScale = Vector3.one * (0.1f * scaleMultiplier);

        SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
        sr.sprite = CreateSolidCardSprite();
        sr.color = color;
        sr.sortingOrder = 0;
        return sr;
    }

    private static Sprite cachedSolidSprite;
    private static Sprite CreateSolidCardSprite()
    {
        if (cachedSolidSprite != null) return cachedSolidSprite;
        Texture2D tex = new Texture2D(71, 95, TextureFormat.RGBA32, false);
        Color[] cols = new Color[71 * 95];
        for (int i = 0; i < cols.Length; i++) cols[i] = Color.white;
        tex.SetPixels(cols);
        tex.Apply();
        cachedSolidSprite = Sprite.Create(tex, new Rect(0, 0, 71, 95), new Vector2(0.5f, 0.5f), 100f);
        return cachedSolidSprite;
    }

    private void Update()
    {
        if (isJokerHighlighted && jokerGlowBorder != null)
        {
            glowTimer += Time.deltaTime * 5f;
            float pulse = 0.55f + 0.45f * Mathf.Sin(glowTimer);
            jokerGlowBorder.color = new Color(1f, 0.85f, 0.12f, pulse);
            float scale = 0.1f * (1.13f + 0.05f * Mathf.Sin(glowTimer));
            jokerGlowBorder.transform.localScale = new Vector3(scale, scale, scale);
        }
    }

    public int CurrentSortingOrder { get; private set; }

    public void SetSortingOrder(int order)
    {
        CurrentSortingOrder = order;
        if (frontRenderer != null) frontRenderer.sortingOrder = order + 2;
        if (backRenderer != null) backRenderer.sortingOrder = order + 1;
        if (selectionBorder != null) selectionBorder.sortingOrder = order;
        if (jokerGlowBorder != null) jokerGlowBorder.sortingOrder = order;
    }

    public void SetFaceUpImmediate(bool faceUp)
    {
        if (flipCoroutine != null)
        {
            StopCoroutine(flipCoroutine);
            flipCoroutine = null;
        }

        IsFaceUp = faceUp;
        transform.localRotation = faceUp ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f);
        UpdateFaceVisibility();
    }

    public void AnimateFlip(bool faceUp, float duration = 0.28f)
    {
        if (IsFaceUp == faceUp && flipCoroutine == null) return;
        IsFaceUp = faceUp;

        if (!gameObject.activeInHierarchy)
        {
            SetFaceUpImmediate(faceUp);
            return;
        }

        if (flipCoroutine != null) StopCoroutine(flipCoroutine);
        flipCoroutine = StartCoroutine(FlipRoutine(faceUp, duration));
    }

    private IEnumerator FlipRoutine(bool faceUp, float duration)
    {
        Quaternion startRot = transform.localRotation;
        Quaternion endRot = faceUp ? Quaternion.identity : Quaternion.Euler(0f, 0f, 180f);
        Vector3 basePos = transform.localPosition;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smooth = Mathf.SmoothStep(0f, 1f, t);
            transform.localRotation = Quaternion.Slerp(startRot, endRot, smooth);
            // Pequeño salto al voltear para que no atraviese el tapete
            float lift = Mathf.Sin(smooth * Mathf.PI) * 0.025f;
            transform.localPosition = new Vector3(basePos.x, basePos.y + lift, basePos.z);
            UpdateFaceVisibility();
            yield return null;
        }

        transform.localRotation = endRot;
        transform.localPosition = basePos;
        UpdateFaceVisibility();
        flipCoroutine = null;
    }

    public void RefreshVisibility()
    {
        UpdateFaceVisibility();
    }

    private void UpdateFaceVisibility()
    {
        // En local space del tapete, +Y apunta hacia arriba.
        bool showingFront = Vector3.Dot(transform.up, transform.parent != null ? transform.parent.up : Vector3.up) >= 0f;
        if (frontRenderer != null) frontRenderer.enabled = showingFront;
        if (backRenderer != null) backRenderer.enabled = !showingFront;
    }

    public void MoveToLocalPosition(Vector3 targetLocalPos, bool instant = false, float duration = 0.18f)
    {
        if (moveCoroutine != null) StopCoroutine(moveCoroutine);

        if ((transform.localPosition - targetLocalPos).sqrMagnitude < 0.000001f)
        {
            transform.localPosition = targetLocalPos;
            moveCoroutine = null;
            return;
        }

        if (instant || !gameObject.activeInHierarchy)
        {
            transform.localPosition = targetLocalPos;
            moveCoroutine = null;
        }
        else
        {
            moveCoroutine = StartCoroutine(MoveRoutine(targetLocalPos, duration));
        }
    }

    private IEnumerator MoveRoutine(Vector3 targetLocalPos, float duration)
    {
        Vector3 startPos = transform.localPosition;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));
            Vector3 p = Vector3.Lerp(startPos, targetLocalPos, t);
            p.y += Mathf.Sin(t * Mathf.PI) * 0.015f;
            transform.localPosition = p;
            yield return null;
        }
        transform.localPosition = targetLocalPos;
        moveCoroutine = null;
    }

    public void SetSelected(bool selected)
    {
        isSelected = selected;
        if (selectionBorder != null)
        {
            selectionBorder.enabled = selected;
            selectionBorder.transform.localPosition = IsFaceUp
                ? new Vector3(0f, -0.002f, 0f)
                : new Vector3(0f, 0.002f, 0f);
        }
    }

    public void SetJokerHighlight(bool highlighted)
    {
        isJokerHighlighted = highlighted;
        if (jokerGlowBorder != null)
        {
            jokerGlowBorder.enabled = highlighted;
            jokerGlowBorder.transform.localPosition = IsFaceUp
                ? new Vector3(0f, -0.0025f, 0f)
                : new Vector3(0f, 0.0025f, 0f);
        }
    }

    public string GetDisplayName()
    {
        string suitSymbol = Suit == CardSuit.Hearts ? "♥" : "♠";
        return $"{RankLabel}{suitSymbol}";
    }
}
