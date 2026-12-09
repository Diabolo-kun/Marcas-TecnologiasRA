using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Slot interactivo del tapete (Mazo de robar, Fundaciones o Columnas vacías).
/// </summary>
public class SolitaireSlotTarget : MonoBehaviour
{
    public PileType pileType;
    public int pileIndex;
}

/// <summary>
/// Controlador principal de la lógica del Solitario AR (Práctica 4).
/// - 18 cartas: A..6, J, Q, K de Corazones (♥) y Picas (♠), dorso rojo.
/// - Tapete verde con:
///   * Fila superior: Mazo (cubo 3D que crece/encoge según cartas), Descarte (hasta 3 cartas a su derecha, solo interactuable la superior), 2 Fundaciones (♥ y ♠).
///   * Fila inferior: 4 Columnas de juego (reparto: 1, 2, 3, 4 cartas -> hasta 3 ocultas + 1 visible).
/// - Integración directa con Marca Joker (brillo y giro de la 1ª carta oculta de la última columna usada)
///   y Marca As de Corazones (Deshacer jugada).
/// </summary>
public class SolitaireBoardManager : MonoBehaviour
{
    [Header("Configuración Visual del Tapete")]
    public Vector2 feltSize = new Vector2(0.56f, 0.42f);
    public Color feltColor = new Color(0.05f, 0.30f, 0.14f, 1f);
    public Color rimColor = new Color(0.24f, 0.14f, 0.07f, 1f);

    [Header("Prefabs de Celebración")]
    public GameObject victoryBalloonPrefab;

    // Definición de los 9 rangos permitidos: A, 2, 3, 4, 5, 6, J, Q, K
    private static readonly string[] RankLabels = { "A", "2", "3", "4", "5", "6", "J", "Q", "K" };
    private static readonly string[] RankFileSuffixes = { "01_A", "02", "03", "04", "05", "06", "11_J", "12_Q", "13_K" };

    // Estado de las pilas
    private readonly List<SolitaireCard> allCards = new List<SolitaireCard>();
    private readonly List<SolitaireCard> stockPile = new List<SolitaireCard>();
    private readonly List<SolitaireCard> wastePile = new List<SolitaireCard>();
    private readonly List<SolitaireCard>[] foundationPiles = new List<SolitaireCard>[2]
    {
        new List<SolitaireCard>(), // 0: Hearts
        new List<SolitaireCard>()  // 1: Spades
    };
    private readonly List<SolitaireCard>[] columnPiles = new List<SolitaireCard>[4]
    {
        new List<SolitaireCard>(),
        new List<SolitaireCard>(),
        new List<SolitaireCard>(),
        new List<SolitaireCard>()
    };

    // Posiciones locales de anclaje sobre el tapete
    private Vector3 stockAnchor;
    private Vector3 wasteAnchor;
    private readonly Vector3[] foundationAnchors = new Vector3[2];
    private readonly Vector3[] columnAnchors = new Vector3[4];

    // Cubo 3D del mazo de robar
    private Transform stockCubeVisual;
    private Renderer stockCubeRenderer;
    private SpriteRenderer stockTopCardRenderer;
    private TextMesh stockCountLabel;

    // Selección e interacción
    private SolitaireCard selectedCard = null;
    private float lastTapTime = -1f;
    private SolitaireCard lastTappedCard = null;
    private int lastInteractedColumn = 3; // Por defecto la columna con más cartas ocultas

    // Estado Joker
    private bool isJokerDetected = false;
    private SolitaireCard highlightedHiddenCard = null;

    // Estadísticas e historial (para Deshacer)
    public int MovesCount { get; private set; }
    public int Score { get; private set; }
    public bool IsVictory { get; private set; }
    public int HeartsCount => foundationPiles[0].Count;
    public int SpadesCount => foundationPiles[1].Count;
    public int StockCount => stockPile.Count;

    public event Action OnBoardChanged;
    public event Action<string> OnStatusMessage;
    public event Action OnVictoryAchieved;

    private readonly Stack<BoardSnapshot> undoHistory = new Stack<BoardSnapshot>();
    private readonly List<GameObject> spawnedBalloons = new List<GameObject>();

    private Sprite redBackSprite;
    private readonly Dictionary<(CardSuit, int), Sprite> cardSprites = new Dictionary<(CardSuit, int), Sprite>();
    private Material sharedCardCubeMat;

    [Serializable]
    private class BoardSnapshot
    {
        public List<CardState> states = new List<CardState>();
        public List<int> stockIds = new List<int>();
        public List<int> wasteIds = new List<int>();
        public List<int>[] foundationIds = new List<int>[2];
        public List<int>[] columnIds = new List<int>[4];
        public int moves;
        public int score;
        public int lastColumn;
    }

    [Serializable]
    private struct CardState
    {
        public int cardId;
        public bool faceUp;
    }

    private bool isInitialized = false;

    private void Awake()
    {
        EnsureInitialized();
    }

    public void EnsureInitialized()
    {
        if (isInitialized) return;
        isInitialized = true;

        LoadCardSprites();
        BuildFeltTable();
        CreateDeckCards();
        StartNewGame();
    }

    private void LoadCardSprites()
    {
        redBackSprite = Resources.Load<Sprite>("Cartas/Dorso_Rojo");
        if (redBackSprite == null)
        {
            Texture2D tex = Resources.Load<Texture2D>("Cartas/Dorso_Rojo");
            if (tex != null)
                redBackSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        LoadSuitSprites(CardSuit.Hearts, "Corazones");
        LoadSuitSprites(CardSuit.Spades, "Picas");
    }

    private void LoadSuitSprites(CardSuit suit, string folderName)
    {
        for (int i = 0; i < RankFileSuffixes.Length; i++)
        {
            int rankIndex = i + 1;
            string resourcePath = $"Cartas/{folderName}/{folderName}_{RankFileSuffixes[i]}";
            Sprite sp = Resources.Load<Sprite>(resourcePath);
            if (sp == null)
            {
                Texture2D tex = Resources.Load<Texture2D>(resourcePath);
                if (tex != null)
                    sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            }
            cardSprites[(suit, rankIndex)] = sp;
        }
    }

    private void BuildFeltTable()
    {
        // Marco de madera del tapete
        GameObject rim = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rim.name = "TableRim";
        rim.transform.SetParent(transform, false);
        rim.transform.localPosition = new Vector3(0f, -0.008f, 0f);
        rim.transform.localScale = new Vector3(feltSize.x + 0.03f, 0.014f, feltSize.y + 0.03f);
        ApplyColor(rim.GetComponent<Renderer>(), rimColor);
        Destroy(rim.GetComponent<Collider>());

        // Tapete verde
        GameObject felt = GameObject.CreatePrimitive(PrimitiveType.Cube);
        felt.name = "GreenFelt";
        felt.transform.SetParent(transform, false);
        felt.transform.localPosition = new Vector3(0f, -0.004f, 0f);
        felt.transform.localScale = new Vector3(feltSize.x, 0.01f, feltSize.y);
        ApplyColor(felt.GetComponent<Renderer>(), feltColor);
        Destroy(felt.GetComponent<Collider>());

        // Posiciones fila superior (Z = +0.115)
        float topZ = 0.115f;
        stockAnchor = new Vector3(-0.205f, 0.005f, topZ);
        wasteAnchor = new Vector3(-0.105f, 0.005f, topZ);
        foundationAnchors[0] = new Vector3(0.105f, 0.005f, topZ); // Corazones
        foundationAnchors[1] = new Vector3(0.205f, 0.005f, topZ); // Picas

        // Posiciones fila inferior (4 columnas en Z = -0.005 y creciendo hacia -Z)
        float colStartZ = -0.005f;
        float[] colXs = { -0.18f, -0.06f, 0.06f, 0.18f };
        for (int i = 0; i < 4; i++)
        {
            columnAnchors[i] = new Vector3(colXs[i], 0.005f, colStartZ);
        }

        // Crear bloque/cubo del mazo de robar
        CreateStockCube(stockAnchor);

        // Indicador visual para el espacio de descarte
        CreateSlotBase("WasteSlot", wasteAnchor, PileType.Waste, 0, new Color(0.05f, 0.28f, 0.12f, 1f), "DESCARTE", Color.white * 0.8f);

        // 2 pilas de fundación
        CreateSlotBase("Foundation_Hearts", foundationAnchors[0], PileType.Foundation, 0, new Color(0.26f, 0.10f, 0.12f, 1f), "♥", new Color(1f, 0.35f, 0.4f));
        CreateSlotBase("Foundation_Spades", foundationAnchors[1], PileType.Foundation, 1, new Color(0.12f, 0.14f, 0.18f, 1f), "♠", new Color(0.85f, 0.9f, 1f));

        // 4 bases de columna (interactuables cuando una columna está vacía)
        for (int i = 0; i < 4; i++)
        {
            CreateSlotBase($"ColumnSlot_{i}", columnAnchors[i], PileType.Column, i, new Color(0.05f, 0.30f, 0.14f, 1f), $"C{i + 1}", Color.white * 0.7f);
        }
    }

    private void CreateStockCube(Vector3 anchor)
    {
        GameObject stockRoot = new GameObject("StockPileCube");
        stockRoot.transform.SetParent(transform, false);
        stockRoot.transform.localPosition = new Vector3(anchor.x, 0.002f, anchor.z);

        // Collider amplio para tocar el mazo fácilmente
        BoxCollider col = stockRoot.AddComponent<BoxCollider>();
        col.size = new Vector3(SolitaireCard.CardWorldSize.x + 0.01f, 0.04f, SolitaireCard.CardWorldSize.y + 0.01f);
        col.center = new Vector3(0f, 0.015f, 0f);

        SolitaireSlotTarget slot = stockRoot.AddComponent<SolitaireSlotTarget>();
        slot.pileType = PileType.Stock;
        slot.pileIndex = 0;

        // Base plana cuando el mazo está vacío
        GameObject emptyBase = GameObject.CreatePrimitive(PrimitiveType.Quad);
        emptyBase.name = "StockEmptyBase";
        emptyBase.transform.SetParent(stockRoot.transform, false);
        emptyBase.transform.localPosition = new Vector3(0f, 0.001f, 0f);
        emptyBase.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        emptyBase.transform.localScale = new Vector3(SolitaireCard.CardWorldSize.x, SolitaireCard.CardWorldSize.y, 1f);
        ApplyColor(emptyBase.GetComponent<Renderer>(), new Color(0.05f, 0.25f, 0.12f, 1f));
        Destroy(emptyBase.GetComponent<Collider>());

        // Cubo 3D del tamaño de la carta que crece/encoge en Y según nº de cartas (laterales color papel de mazo)
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "StockCube";
        cube.transform.SetParent(stockRoot.transform, false);
        Destroy(cube.GetComponent<Collider>());
        stockCubeVisual = cube.transform;
        stockCubeRenderer = cube.GetComponent<Renderer>();
        ApplyColor(stockCubeRenderer, new Color(0.92f, 0.90f, 0.85f, 1f));

        // Tapa superior del mazo con el sprite del dorso rojo
        GameObject topCard = new GameObject("StockTopBackSprite");
        topCard.transform.SetParent(stockRoot.transform, false);
        topCard.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        topCard.transform.localScale = Vector3.one * 0.1f;
        stockTopCardRenderer = topCard.AddComponent<SpriteRenderer>();
        stockTopCardRenderer.sprite = redBackSprite;
        stockTopCardRenderer.sortingOrder = 5;

        // Texto indicador del número de cartas restantes
        GameObject txtObj = new GameObject("StockCountLabel");
        txtObj.transform.SetParent(stockRoot.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 0.003f, -0.06f);
        txtObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        txtObj.transform.localScale = Vector3.one * 0.004f;
        stockCountLabel = txtObj.AddComponent<TextMesh>();
        stockCountLabel.alignment = TextAlignment.Center;
        stockCountLabel.anchor = TextAnchor.MiddleCenter;
        stockCountLabel.fontSize = 36;
        stockCountLabel.color = Color.white;
    }

    private void CreateSlotBase(string objName, Vector3 anchor, PileType type, int index, Color bgColor, string label, Color labelColor)
    {
        GameObject slotObj = new GameObject(objName);
        slotObj.transform.SetParent(transform, false);
        slotObj.transform.localPosition = new Vector3(anchor.x, 0.002f, anchor.z);

        BoxCollider col = slotObj.AddComponent<BoxCollider>();
        col.size = new Vector3(SolitaireCard.CardWorldSize.x + 0.006f, 0.002f, SolitaireCard.CardWorldSize.y + 0.006f);
        col.center = new Vector3(0f, -0.001f, 0f);

        SolitaireSlotTarget target = slotObj.AddComponent<SolitaireSlotTarget>();
        target.pileType = type;
        target.pileIndex = index;

        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "SlotQuad";
        quad.transform.SetParent(slotObj.transform, false);
        quad.transform.localPosition = Vector3.zero;
        quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        quad.transform.localScale = new Vector3(SolitaireCard.CardWorldSize.x, SolitaireCard.CardWorldSize.y, 1f);
        ApplyColor(quad.GetComponent<Renderer>(), bgColor);
        Destroy(quad.GetComponent<Collider>());

        GameObject txtObj = new GameObject("Label");
        txtObj.transform.SetParent(slotObj.transform, false);
        txtObj.transform.localPosition = new Vector3(0f, 0.001f, 0f);
        txtObj.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        txtObj.transform.localScale = Vector3.one * 0.0045f;
        TextMesh tm = txtObj.AddComponent<TextMesh>();
        tm.text = label;
        tm.alignment = TextAlignment.Center;
        tm.anchor = TextAnchor.MiddleCenter;
        tm.fontSize = 42;
        tm.color = labelColor;
    }

    private void CreateDeckCards()
    {
        foreach (CardSuit suit in new[] { CardSuit.Hearts, CardSuit.Spades })
        {
            for (int r = 1; r <= 9; r++)
            {
                GameObject cardObj = new GameObject();
                cardObj.transform.SetParent(transform, false);
                SolitaireCard card = cardObj.AddComponent<SolitaireCard>();
                Sprite front = cardSprites.TryGetValue((suit, r), out Sprite s) ? s : null;
                card.Initialize(suit, r, RankLabels[r - 1], front, redBackSprite);
                allCards.Add(card);
            }
        }
    }

    public void StartNewGame()
    {
        ClearVictoryBalloons();
        undoHistory.Clear();
        selectedCard = null;
        lastTappedCard = null;
        MovesCount = 0;
        Score = 0;
        IsVictory = false;
        lastInteractedColumn = 3;

        foreach (SolitaireCard c in allCards)
        {
            c.SetSelected(false);
            c.SetJokerHighlight(false);
        }

        stockPile.Clear();
        wastePile.Clear();
        foundationPiles[0].Clear();
        foundationPiles[1].Clear();
        for (int i = 0; i < 4; i++) columnPiles[i].Clear();

        // Barajar las 18 cartas
        List<SolitaireCard> shuffled = new List<SolitaireCard>(allCards);
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }

        // Repartir en 4 columnas: Col 0=1, Col 1=2, Col 2=3, Col 3=4 (3 ocultas + 1 visible en Col 3)
        int idx = 0;
        for (int col = 0; col < 4; col++)
        {
            int count = col + 1;
            for (int c = 0; c < count; c++)
            {
                SolitaireCard card = shuffled[idx++];
                bool faceUp = (c == count - 1);
                card.SetFaceUpImmediate(faceUp);
                columnPiles[col].Add(card);
            }
        }

        // El resto (8 cartas) al mazo de robar
        while (idx < shuffled.Count)
        {
            SolitaireCard card = shuffled[idx++];
            card.SetFaceUpImmediate(false);
            stockPile.Add(card);
        }

        RefreshBoardLayout(instant: true);
        RefreshJokerHighlight();
        OnStatusMessage?.Invoke("Tapete listo. Toca una carta para moverla o el mazo para robar.");
        OnBoardChanged?.Invoke();
    }

    // =========================================================================
    // INTERACCIÓN DEL USUARIO
    // =========================================================================

    public void HandleCardClicked(SolitaireCard card)
    {
        if (IsVictory || card == null) return;

        // Si pulsa una carta del mazo por error, robar
        if (card.CurrentPileType == PileType.Stock)
        {
            DrawFromStock();
            return;
        }

        // Si pulsa una carta del descarte que NO es la superior, ignorar (solo interactuable la de arriba)
        if (card.CurrentPileType == PileType.Waste)
        {
            if (wastePile.Count == 0 || wastePile[wastePile.Count - 1] != card)
            {
                OnStatusMessage?.Invoke("Solo puedes jugar la carta superior del descarte.");
                return;
            }
        }

        // Si pulsa una carta boca abajo de columna, no se puede jugar directamente (para eso está el Joker o despejarla)
        if (!card.IsFaceUp)
        {
            if (card.CurrentPileType == PileType.Column)
                lastInteractedColumn = card.CurrentPileIndex;
            RefreshJokerHighlight();
            OnStatusMessage?.Invoke("Carta oculta. Usa el Joker (marca RA) o mueve las cartas encima.");
            return;
        }

        if (card.CurrentPileType == PileType.Column)
        {
            lastInteractedColumn = card.CurrentPileIndex;
            RefreshJokerHighlight();
        }

        // Si no hay carta seleccionada -> seleccionar (o doble toque para enviar a fundación)
        if (selectedCard == null)
        {
            SelectCard(card);
            return;
        }

        // Si toca la misma carta seleccionada: comprobar doble toque rápido para enviar a Fundación
        if (selectedCard == card)
        {
            if (Time.time - lastTapTime < 0.45f && lastTappedCard == card)
            {
                if (TryAutoMoveToFoundation(card))
                    return;
            }
            ClearSelection();
            return;
        }

        // Intentar mover la carta seleccionada sobre el destino de `card`
        if (card.CurrentPileType == PileType.Column)
        {
            if (TryMoveSelectedToColumn(card.CurrentPileIndex))
                return;
        }
        else if (card.CurrentPileType == PileType.Foundation)
        {
            if (TryMoveSelectedToFoundation(card.CurrentPileIndex))
                return;
        }

        // Si no se pudo mover ahí, cambiar selección si la nueva carta es seleccionable
        SelectCard(card);
    }

    public void HandleSlotClicked(SolitaireSlotTarget slot)
    {
        if (IsVictory || slot == null) return;

        if (slot.pileType == PileType.Stock)
        {
            ClearSelection();
            DrawFromStock();
            return;
        }

        if (slot.pileType == PileType.Column)
        {
            lastInteractedColumn = slot.pileIndex;
            RefreshJokerHighlight();

            if (selectedCard != null)
            {
                TryMoveSelectedToColumn(slot.pileIndex);
            }
            return;
        }

        if (slot.pileType == PileType.Foundation && selectedCard != null)
        {
            TryMoveSelectedToFoundation(slot.pileIndex);
        }
    }

    private void SelectCard(SolitaireCard card)
    {
        ClearSelection();
        selectedCard = card;
        selectedCard.SetSelected(true);
        lastTapTime = Time.time;
        lastTappedCard = card;
        OnStatusMessage?.Invoke($"Seleccionada: {card.GetDisplayName()}. Toca destino (o doble toque para fundación).");
    }

    public void ClearSelection()
    {
        if (selectedCard != null)
        {
            selectedCard.SetSelected(false);
            selectedCard = null;
        }
    }

    // =========================================================================
    // REGLAS DE MOVIMIENTO Y ROBO
    // =========================================================================

    public void DrawFromStock()
    {
        if (IsVictory) return;

        if (stockPile.Count == 0 && wastePile.Count == 0)
        {
            OnStatusMessage?.Invoke("No quedan cartas en el mazo ni en el descarte.");
            return;
        }

        PushUndoSnapshot();

        if (stockPile.Count > 0)
        {
            int drawCount = Mathf.Min(3, stockPile.Count);
            for (int i = 0; i < drawCount; i++)
            {
                SolitaireCard c = stockPile[stockPile.Count - 1];
                stockPile.RemoveAt(stockPile.Count - 1);
                // Posicionar en el mazo antes de animar para que salgan desde el mazo hacia la derecha, sin cruzar el tablero
                c.transform.localPosition = stockAnchor + new Vector3(0f, 0.012f, 0f);
                c.SetFaceUpImmediate(true);
                wastePile.Add(c);
            }
            MovesCount++;
            OnStatusMessage?.Invoke($"Robadas {drawCount} carta(s). Solo la de arriba es jugable.");
        }
        else
        {
            // Reciclar descarte al mazo en orden
            for (int i = wastePile.Count - 1; i >= 0; i--)
            {
                SolitaireCard c = wastePile[i];
                c.SetFaceUpImmediate(false);
                stockPile.Add(c);
            }
            wastePile.Clear();
            MovesCount++;
            OnStatusMessage?.Invoke("Mazo reciclado desde el descarte.");
        }

        RefreshBoardLayout(instant: false);
        OnBoardChanged?.Invoke();
    }

    private bool TryAutoMoveToFoundation(SolitaireCard card)
    {
        int foundationIdx = (int)card.Suit;
        selectedCard = card;
        return TryMoveSelectedToFoundation(foundationIdx);
    }

    private bool TryMoveSelectedToFoundation(int foundationIdx)
    {
        if (selectedCard == null) return false;

        // Solo puede ir a su palo correspondiente
        if ((int)selectedCard.Suit != foundationIdx)
        {
            OnStatusMessage?.Invoke("Esa carta no corresponde a este palo de fundación.");
            return false;
        }

        // Debe ser la carta superior si viene de una columna
        if (selectedCard.CurrentPileType == PileType.Column)
        {
            List<SolitaireCard> srcCol = columnPiles[selectedCard.CurrentPileIndex];
            if (srcCol.Count == 0 || srcCol[srcCol.Count - 1] != selectedCard)
            {
                OnStatusMessage?.Invoke("Solo puedes subir a fundación la carta superior de la columna.");
                return false;
            }
        }

        List<SolitaireCard> targetFoundation = foundationPiles[foundationIdx];
        int expectedRank = targetFoundation.Count + 1; // 1=A, 2=2 ... 6=6, 7=J, 8=Q, 9=K

        if (selectedCard.RankIndex != expectedRank)
        {
            string expectedLabel = expectedRank <= 9 ? RankLabels[expectedRank - 1] : "-";
            OnStatusMessage?.Invoke($"Necesitas un {expectedLabel} para esta fundación.");
            return false;
        }

        PushUndoSnapshot();
        RemoveCardFromCurrentPile(selectedCard);
        targetFoundation.Add(selectedCard);

        FlipTopCardOfSourceColumnIfNeeded(selectedCard);

        MovesCount++;
        Score += 100;
        string movedName = selectedCard.GetDisplayName();
        ClearSelection();
        RefreshBoardLayout(instant: false);
        RefreshJokerHighlight();
        CheckVictory();
        OnStatusMessage?.Invoke($"¡{movedName} colocada en fundación!");
        OnBoardChanged?.Invoke();
        return true;
    }

    private bool TryMoveSelectedToColumn(int targetColIdx)
    {
        if (selectedCard == null) return false;
        if (selectedCard.CurrentPileType == PileType.Column && selectedCard.CurrentPileIndex == targetColIdx)
            return false;

        List<SolitaireCard> targetCol = columnPiles[targetColIdx];

        if (targetCol.Count > 0)
        {
            SolitaireCard topTarget = targetCol[targetCol.Count - 1];
            if (!topTarget.IsFaceUp) return false;

            // Alternancia de color (Corazones rojo <-> Picas negro) y descendente en orden A..6,J,Q,K
            if (selectedCard.IsRed == topTarget.IsRed || selectedCard.RankIndex != topTarget.RankIndex - 1)
            {
                OnStatusMessage?.Invoke("Movimiento inválido: debe alternar color y bajar un rango.");
                return false;
            }
        }

        PushUndoSnapshot();

        // Mover una carta o un grupo si viene de una columna
        List<SolitaireCard> movingGroup = new List<SolitaireCard>();
        int oldColIdx = selectedCard.CurrentPileType == PileType.Column ? selectedCard.CurrentPileIndex : -1;

        if (selectedCard.CurrentPileType == PileType.Column)
        {
            List<SolitaireCard> srcCol = columnPiles[oldColIdx];
            int startIdx = srcCol.IndexOf(selectedCard);
            for (int i = startIdx; i < srcCol.Count; i++)
                movingGroup.Add(srcCol[i]);
            srcCol.RemoveRange(startIdx, srcCol.Count - startIdx);

            if (srcCol.Count > 0 && !srcCol[srcCol.Count - 1].IsFaceUp)
            {
                srcCol[srcCol.Count - 1].AnimateFlip(true);
                Score += 25;
            }
        }
        else
        {
            RemoveCardFromCurrentPile(selectedCard);
            movingGroup.Add(selectedCard);
        }

        targetCol.AddRange(movingGroup);
        lastInteractedColumn = targetColIdx;
        MovesCount++;
        Score += 15;

        ClearSelection();
        RefreshBoardLayout(instant: false);
        RefreshJokerHighlight();
        OnStatusMessage?.Invoke($"Movido a Columna {targetColIdx + 1}.");
        OnBoardChanged?.Invoke();
        return true;
    }

    private void RemoveCardFromCurrentPile(SolitaireCard card)
    {
        switch (card.CurrentPileType)
        {
            case PileType.Waste:
                wastePile.Remove(card);
                break;
            case PileType.Foundation:
                foundationPiles[card.CurrentPileIndex].Remove(card);
                break;
            case PileType.Column:
                columnPiles[card.CurrentPileIndex].Remove(card);
                break;
        }
    }

    private void FlipTopCardOfSourceColumnIfNeeded(SolitaireCard movedCard)
    {
        if (movedCard.CurrentPileType == PileType.Column)
        {
            List<SolitaireCard> col = columnPiles[movedCard.CurrentPileIndex];
            if (col.Count > 0 && !col[col.Count - 1].IsFaceUp)
            {
                col[col.Count - 1].AnimateFlip(true);
                Score += 25;
            }
        }
    }

    // =========================================================================
    // INTEGRACIÓN CON MARCA JOKER Y MARCA AS DE CORAZONES (DESHACER)
    // =========================================================================

    public void SetJokerDetected(bool detected)
    {
        isJokerDetected = detected;
        RefreshJokerHighlight();
    }

    /// <summary>
    /// Devuelve la primera carta oculta (boca abajo) de la última columna con la que se ha interactuado.
    /// </summary>
    public SolitaireCard GetTargetHiddenCardForJoker()
    {
        if (lastInteractedColumn >= 0 && lastInteractedColumn < 4)
        {
            List<SolitaireCard> col = columnPiles[lastInteractedColumn];
            for (int i = 0; i < col.Count; i++)
            {
                if (!col[i].IsFaceUp)
                    return col[i];
            }
        }

        // Si la última columna no tiene ocultas, buscar en cualquier columna que aún tenga ocultas
        for (int c = 0; c < 4; c++)
        {
            for (int i = 0; i < columnPiles[c].Count; i++)
            {
                if (!columnPiles[c][i].IsFaceUp)
                    return columnPiles[c][i];
            }
        }
        return null;
    }

    private void RefreshJokerHighlight()
    {
        if (highlightedHiddenCard != null)
        {
            highlightedHiddenCard.SetJokerHighlight(false);
            highlightedHiddenCard = null;
        }

        if (!isJokerDetected || IsVictory) return;

        SolitaireCard target = GetTargetHiddenCardForJoker();
        if (target != null)
        {
            highlightedHiddenCard = target;
            highlightedHiddenCard.SetJokerHighlight(true);
        }
    }

    /// <summary>
    /// Acción del botón virtual debajo del Joker: da la vuelta a la primera carta oculta brillante.
    /// </summary>
    public bool ActivateJokerReveal()
    {
        if (IsVictory) return false;
        if (!gameObject.activeInHierarchy)
        {
            OnStatusMessage?.Invoke("Primero coloca el tapete sobre una superficie.");
            return false;
        }

        SolitaireCard target = GetTargetHiddenCardForJoker();
        if (target == null)
        {
            OnStatusMessage?.Invoke("No quedan cartas ocultas por revelar.");
            return false;
        }

        PushUndoSnapshot();
        target.SetJokerHighlight(false);
        target.AnimateFlip(true);
        Score += 50;
        MovesCount++;

        RefreshJokerHighlight();
        OnStatusMessage?.Invoke($"¡Joker activado! Carta {target.GetDisplayName()} revelada.");
        OnBoardChanged?.Invoke();
        return true;
    }

    /// <summary>
    /// Acción del botón virtual del As de Corazones: Deshacer última jugada.
    /// </summary>
    public bool UndoLastMove()
    {
        if (!gameObject.activeInHierarchy)
        {
            OnStatusMessage?.Invoke("Primero coloca el tapete sobre una superficie.");
            return false;
        }
        if (undoHistory.Count == 0)
        {
            OnStatusMessage?.Invoke("No hay jugadas anteriores para deshacer.");
            return false;
        }

        ClearSelection();
        BoardSnapshot snap = undoHistory.Pop();

        stockPile.Clear();
        wastePile.Clear();
        foundationPiles[0].Clear();
        foundationPiles[1].Clear();
        for (int i = 0; i < 4; i++) columnPiles[i].Clear();

        foreach (CardState st in snap.states)
            allCards[st.cardId].SetFaceUpImmediate(st.faceUp);

        foreach (int id in snap.stockIds) stockPile.Add(allCards[id]);
        foreach (int id in snap.wasteIds) wastePile.Add(allCards[id]);
        for (int f = 0; f < 2; f++)
            foreach (int id in snap.foundationIds[f]) foundationPiles[f].Add(allCards[id]);
        for (int c = 0; c < 4; c++)
            foreach (int id in snap.columnIds[c]) columnPiles[c].Add(allCards[id]);

        MovesCount = snap.moves;
        Score = snap.score;
        lastInteractedColumn = snap.lastColumn;
        IsVictory = false;
        ClearVictoryBalloons();

        RefreshBoardLayout(instant: false);
        RefreshJokerHighlight();
        OnStatusMessage?.Invoke("Jugada deshecha.");
        OnBoardChanged?.Invoke();
        return true;
    }

    private void PushUndoSnapshot()
    {
        BoardSnapshot snap = new BoardSnapshot
        {
            moves = MovesCount,
            score = Score,
            lastColumn = lastInteractedColumn,
            foundationIds = new List<int>[2] { new List<int>(), new List<int>() },
            columnIds = new List<int>[4] { new List<int>(), new List<int>(), new List<int>(), new List<int>() }
        };

        for (int i = 0; i < allCards.Count; i++)
        {
            snap.states.Add(new CardState { cardId = i, faceUp = allCards[i].IsFaceUp });
        }
        foreach (SolitaireCard c in stockPile) snap.stockIds.Add(allCards.IndexOf(c));
        foreach (SolitaireCard c in wastePile) snap.wasteIds.Add(allCards.IndexOf(c));
        for (int f = 0; f < 2; f++)
            foreach (SolitaireCard c in foundationPiles[f]) snap.foundationIds[f].Add(allCards.IndexOf(c));
        for (int col = 0; col < 4; col++)
            foreach (SolitaireCard c in columnPiles[col]) snap.columnIds[col].Add(allCards.IndexOf(c));

        undoHistory.Push(snap);
    }

    // =========================================================================
    // POSICIONAMIENTO VISUAL DE CARTAS Y CUBO DEL MAZO
    // =========================================================================

    private void RefreshBoardLayout(bool instant)
    {
        // 1. Mazo de robar: las cartas físicas se ocultan en la posición del mazo
        UpdateStockCubeVisual();
        for (int i = 0; i < stockPile.Count; i++)
        {
            SolitaireCard c = stockPile[i];
            c.CurrentPileType = PileType.Stock;
            c.CurrentPileIndex = 0;
            c.SetSelected(false);
            c.transform.localPosition = stockAnchor;
            c.gameObject.SetActive(false);
        }

        // 2. Descarte (a la derecha inmediata del mazo, mostrando hasta 3 cartas escalonadas)
        int totalWaste = wastePile.Count;
        int firstVisibleWaste = Mathf.Max(0, totalWaste - 3);
        for (int i = 0; i < totalWaste; i++)
        {
            SolitaireCard c = wastePile[i];
            c.CurrentPileType = PileType.Waste;
            c.CurrentPileIndex = 0;

            if (i < firstVisibleWaste)
            {
                c.gameObject.SetActive(false);
            }
            else
            {
                c.gameObject.SetActive(true);
                int offsetSlot = i - firstVisibleWaste; // 0, 1 o 2
                Vector3 pos = wasteAnchor + new Vector3(offsetSlot * 0.028f, offsetSlot * 0.002f, 0f);
                c.SetSortingOrder(10 + offsetSlot * 4);
                c.MoveToLocalPosition(pos, instant);
            }
        }

        // 3. Fundaciones (Corazones y Picas)
        for (int f = 0; f < 2; f++)
        {
            List<SolitaireCard> pile = foundationPiles[f];
            for (int i = 0; i < pile.Count; i++)
            {
                SolitaireCard c = pile[i];
                c.CurrentPileType = PileType.Foundation;
                c.CurrentPileIndex = f;
                bool isTop = (i == pile.Count - 1);
                c.gameObject.SetActive(isTop);
                if (isTop)
                {
                    c.SetSortingOrder(20 + i * 2);
                    c.MoveToLocalPosition(foundationAnchors[f] + new Vector3(0f, 0.003f, 0f), instant);
                }
            }
        }

        // 4. 4 Columnas de juego (cada carta se desplaza hacia abajo en -Z)
        for (int col = 0; col < 4; col++)
        {
            List<SolitaireCard> pile = columnPiles[col];
            for (int i = 0; i < pile.Count; i++)
            {
                SolitaireCard c = pile[i];
                c.CurrentPileType = PileType.Column;
                c.CurrentPileIndex = col;
                c.gameObject.SetActive(true);
                Vector3 pos = columnAnchors[col] + new Vector3(0f, i * 0.0022f, -i * 0.028f);
                c.SetSortingOrder(30 + i * 4);
                c.MoveToLocalPosition(pos, instant);
            }
        }
    }

    private void UpdateStockCubeVisual()
    {
        if (stockCubeVisual == null) return;

        int count = stockPile.Count;
        if (count <= 0)
        {
            stockCubeVisual.gameObject.SetActive(false);
            if (stockTopCardRenderer != null) stockTopCardRenderer.gameObject.SetActive(false);
        }
        else
        {
            stockCubeVisual.gameObject.SetActive(true);
            float height = 0.003f + count * 0.0035f; // Crece o encoge proporcionalmente según nº de cartas
            stockCubeVisual.localScale = new Vector3(SolitaireCard.CardWorldSize.x, height, SolitaireCard.CardWorldSize.y);
            stockCubeVisual.localPosition = new Vector3(0f, height * 0.5f, 0f);

            if (stockTopCardRenderer != null)
            {
                stockTopCardRenderer.gameObject.SetActive(true);
                stockTopCardRenderer.transform.localPosition = new Vector3(0f, height + 0.0008f, 0f);
            }
        }

        if (stockCountLabel != null)
        {
            stockCountLabel.text = count > 0 ? $"Mazo: {count}" : "Reciclar";
        }
    }

    private void CheckVictory()
    {
        if (foundationPiles[0].Count == 9 && foundationPiles[1].Count == 9)
        {
            IsVictory = true;
            RefreshJokerHighlight();
            SpawnVictoryBalloons();
            OnStatusMessage?.Invoke("¡ENHORABUENA! Has completado el Solitario AR.");
            OnVictoryAchieved?.Invoke();
        }
    }

    private void SpawnVictoryBalloons()
    {
        if (victoryBalloonPrefab == null) return;
        Vector3[] offsets =
        {
            new Vector3(-0.22f, 0.08f, 0.12f),
            new Vector3(0.22f, 0.10f, 0.12f),
            new Vector3(-0.20f, 0.09f, -0.15f),
            new Vector3(0.20f, 0.11f, -0.15f)
        };

        foreach (Vector3 offset in offsets)
        {
            GameObject balloon = Instantiate(victoryBalloonPrefab, transform);
            balloon.transform.localPosition = offset;
            balloon.transform.localScale = Vector3.one * 0.12f;
            spawnedBalloons.Add(balloon);
        }
    }

    private void ClearVictoryBalloons()
    {
        foreach (GameObject b in spawnedBalloons)
        {
            if (b != null) Destroy(b);
        }
        spawnedBalloons.Clear();
    }

    private static void ApplyColor(Renderer r, Color color, float smoothness = 0.03f, bool disableSpecular = true)
    {
        if (r == null) return;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(shader);
        mat.color = color;

        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

        if (disableSpecular)
        {
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        }

        r.sharedMaterial = mat;
    }
}
