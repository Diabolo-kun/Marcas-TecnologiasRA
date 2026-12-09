using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Interfaz de usuario (HUD) clara para móvil (APK) que guía al jugador,
/// muestra estadísticas (Fundaciones, Movimientos, Puntos) y explica cómo jugar.
/// </summary>
public class SolitaireHUD : MonoBehaviour
{
    public SolitaireBoardManager boardManager;
    public SolitaireGroundPlaneSetup groundPlaneSetup;

    [Header("Modo Pruebas (Sin mover teléfono ni marcas)")]
    public bool allowTestPanel = true;

    private Text statusText;
    private Text statsText;
    private GameObject helpPanel;
    private GameObject victoryPanel;
    private Text victorySummaryText;
    private GameObject testPanel;
    private Text jokerToggleBtnText;
    private Text zoomLabelText;
    private Slider zoomSlider;
    private bool simulatedJokerOn = false;

    private void Awake()
    {
        // Forzar orientación horizontal (Landscape) solo en esta escena de la Práctica 4
        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        Screen.orientation = ScreenOrientation.AutoRotation;

        if (boardManager == null) boardManager = FindFirstObjectByType<SolitaireBoardManager>();
        if (groundPlaneSetup == null) groundPlaneSetup = FindFirstObjectByType<SolitaireGroundPlaneSetup>();

        BuildHUD();
    }

    private void OnEnable()
    {
        if (boardManager != null)
        {
            boardManager.OnBoardChanged += RefreshStats;
            boardManager.OnStatusMessage += SetStatus;
            boardManager.OnVictoryAchieved += ShowVictory;
        }
        if (groundPlaneSetup != null)
        {
            groundPlaneSetup.OnPlacementChanged += HandlePlacementChanged;
            groundPlaneSetup.OnSurfaceDetectedChanged += HandleSurfaceChanged;
            groundPlaneSetup.OnTestModeChanged += HandleTestModeChanged;
        }
    }

    private void OnDisable()
    {
        if (boardManager != null)
        {
            boardManager.OnBoardChanged -= RefreshStats;
            boardManager.OnStatusMessage -= SetStatus;
            boardManager.OnVictoryAchieved -= ShowVictory;
        }
        if (groundPlaneSetup != null)
        {
            groundPlaneSetup.OnPlacementChanged -= HandlePlacementChanged;
            groundPlaneSetup.OnSurfaceDetectedChanged -= HandleSurfaceChanged;
            groundPlaneSetup.OnTestModeChanged -= HandleTestModeChanged;
        }
    }

    private void Start()
    {
        HandlePlacementChanged(groundPlaneSetup != null && groundPlaneSetup.IsBoardPlaced);
        RefreshStats();
    }

    private void HandleSurfaceChanged(bool detected)
    {
        if (groundPlaneSetup != null && !groundPlaneSetup.IsBoardPlaced && !groundPlaneSetup.IsTestMode)
            HandlePlacementChanged(false);
    }

    private void HandleTestModeChanged(bool testActive)
    {
        if (testPanel != null)
            testPanel.SetActive(testActive);

        if (!testActive)
        {
            simulatedJokerOn = false;
            if (jokerToggleBtnText != null)
                jokerToggleBtnText.text = "Joker: OFF";
        }
    }

    private void HandlePlacementChanged(bool placed)
    {
        if (groundPlaneSetup != null && groundPlaneSetup.IsTestMode)
        {
            SetStatus("MODO TEST: Tapete fijado delante de la cámara. Pulsa 'Test' para volver a RA.");
        }
        else if (placed)
        {
            SetStatus("Tapete colocado. Toca una carta para moverla o el mazo para robar.");
        }
        else if (groundPlaneSetup != null && groundPlaneSetup.IsSurfaceDetected)
        {
            SetStatus("✓ Superficie detectada. Toca la pantalla para colocar el tapete.");
        }
        else
        {
            SetStatus("Buscando superficie plana... Mueve el móvil suavemente apuntando a la mesa.");
        }
    }

    private void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
    }

    private void RefreshStats()
    {
        if (statsText == null || boardManager == null) return;
        statsText.text = $"♥ {boardManager.HeartsCount}/9   ♠ {boardManager.SpadesCount}/9   |   Movs: {boardManager.MovesCount}   |   Pts: {boardManager.Score}";
    }

    private void ShowVictory()
    {
        if (victoryPanel != null)
        {
            victoryPanel.SetActive(true);
            if (victorySummaryText != null && boardManager != null)
                victorySummaryText.text = $"¡Has completado las 2 fundaciones!\nMovimientos: {boardManager.MovesCount}  |  Puntuación: {boardManager.Score}";
        }
    }

    private void BuildHUD()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();

        Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Barra superior (adaptada a horizontal)
        GameObject topBar = CreatePanel("TopBar", transform, new Color(0.06f, 0.08f, 0.11f, 0.86f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -115), new Vector2(0, 0));

        statsText = CreateText("StatsText", topBar.transform, defaultFont, 28, FontStyle.Bold, Color.white,
            new Vector2(0, 0.5f), new Vector2(1, 1), new Vector2(24, 0), new Vector2(-24, -6));
        statsText.alignment = TextAnchor.MiddleCenter;

        statusText = CreateText("StatusText", topBar.transform, defaultFont, 22, FontStyle.Normal, new Color(0.85f, 0.95f, 0.85f),
            new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(24, 6), new Vector2(-24, 0));
        statusText.alignment = TextAnchor.MiddleCenter;

        // Botones inferiores
        GameObject bottomBar = CreatePanel("BottomBar", transform, new Color(0, 0, 0, 0),
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 12), new Vector2(0, 86));

        CreateButton("BtnHelp", bottomBar.transform, defaultFont, "Ayuda", new Color(0.18f, 0.48f, 0.85f, 0.95f),
            new Vector2(0.02f, 0), new Vector2(0.25f, 1), () => helpPanel.SetActive(!helpPanel.activeSelf));

        CreateButton("BtnReposition", bottomBar.transform, defaultFont, "Mover Tapete", new Color(0.25f, 0.30f, 0.36f, 0.95f),
            new Vector2(0.27f, 0), new Vector2(0.54f, 1), () => groundPlaneSetup?.RepositionBoard());

        CreateButton("BtnRestart", bottomBar.transform, defaultFont, "Reiniciar", new Color(0.75f, 0.22f, 0.22f, 0.95f),
            new Vector2(0.56f, 0), new Vector2(0.79f, 1), () =>
            {
                victoryPanel?.SetActive(false);
                boardManager?.StartNewGame();
            });

        if (allowTestPanel)
        {
            CreateButton("BtnToggleTest", bottomBar.transform, defaultFont, "Test", new Color(0.55f, 0.35f, 0.78f, 0.95f),
                new Vector2(0.81f, 0), new Vector2(0.98f, 1), () =>
                {
                    if (groundPlaneSetup != null)
                        groundPlaneSetup.SetTestMode(!groundPlaneSetup.IsTestMode);
                });

            BuildTestPanel(defaultFont);
        }

        // Panel de Ayuda (Cómo jugar)
        helpPanel = CreatePanel("HelpPanel", transform, new Color(0.07f, 0.10f, 0.14f, 0.95f),
            new Vector2(0.10f, 0.12f), new Vector2(0.90f, 0.88f), Vector2.zero, Vector2.zero);

        Text helpTitle = CreateText("HelpTitle", helpPanel.transform, defaultFont, 34, FontStyle.Bold, new Color(1f, 0.85f, 0.2f),
            new Vector2(0, 0.85f), new Vector2(1, 0.97f), new Vector2(24, 0), new Vector2(-24, 0));
        helpTitle.text = "SOLITARIO AR — CÓMO JUGAR";
        helpTitle.alignment = TextAnchor.MiddleCenter;

        Text helpBody = CreateText("HelpBody", helpPanel.transform, defaultFont, 22, FontStyle.Normal, Color.white,
            new Vector2(0, 0.16f), new Vector2(1, 0.84f), new Vector2(36, 0), new Vector2(-36, 0));
        helpBody.alignment = TextAnchor.UpperLeft;
        helpBody.text =
            "1. COLOCAR EL TAPETE (Ground Plane):\n" +
            "   Apunta con el móvil a una mesa plana y toca la pantalla para colocar el tapete verde.\n\n" +
            "2. OBJETIVO Y REGLAS:\n" +
            "   • Completa las 2 fundaciones (Corazones ♥ y Picas ♠) en orden ascendente:\n" +
            "     A → 2 → 3 → 4 → 5 → 6 → J → Q → K.\n" +
            "   • En las 4 columnas, apila alternando color (Rojo ↔ Negro) en orden descendente.\n" +
            "   • Toca una carta para seleccionarla y toca otra columna/fundación para moverla (doble toque = subir directo a fundación).\n\n" +
            "3. MAZO DE ROBAR:\n" +
            "   Toca el cubo rojo de la esquina izquierda para sacar 3 cartas a su derecha. Solo puedes jugar la carta superior.\n\n" +
            "4. MARCAS DE REALIDAD AUMENTADA:\n" +
            "   • Marca JOKER: Al detectarla, ilumina con brillo dorado la 1ª carta oculta de la última columna usada. Pulsa el botón bajo el Joker para darle la vuelta.\n" +
            "   • Marca AS DE CORAZONES: Pulsa su botón para DESHACER la última jugada.";

        CreateButton("BtnCloseHelp", helpPanel.transform, defaultFont, "Entendido", new Color(0.14f, 0.62f, 0.32f, 1f),
            new Vector2(0.28f, 0.03f), new Vector2(0.72f, 0.13f), () => helpPanel.SetActive(false));
        helpPanel.SetActive(false);

        // Panel de Victoria
        victoryPanel = CreatePanel("VictoryPanel", transform, new Color(0.06f, 0.16f, 0.10f, 0.94f),
            new Vector2(0.24f, 0.24f), new Vector2(0.76f, 0.76f), Vector2.zero, Vector2.zero);

        Text vicTitle = CreateText("VicTitle", victoryPanel.transform, defaultFont, 46, FontStyle.Bold, new Color(1f, 0.85f, 0.2f),
            new Vector2(0, 0.6f), new Vector2(1, 0.92f), Vector2.zero, Vector2.zero);
        vicTitle.text = "¡VICTORIA!";
        vicTitle.alignment = TextAnchor.MiddleCenter;

        victorySummaryText = CreateText("VicSummary", victoryPanel.transform, defaultFont, 28, FontStyle.Normal, Color.white,
            new Vector2(0, 0.3f), new Vector2(1, 0.6f), new Vector2(20, 0), new Vector2(-20, 0));
        victorySummaryText.alignment = TextAnchor.MiddleCenter;

        CreateButton("BtnPlayAgain", victoryPanel.transform, defaultFont, "Jugar otra vez", new Color(0.18f, 0.65f, 0.32f, 1f),
            new Vector2(0.25f, 0.08f), new Vector2(0.75f, 0.26f), () =>
            {
                victoryPanel.SetActive(false);
                boardManager?.StartNewGame();
            });
        victoryPanel.SetActive(false);
    }

    private void BuildTestPanel(Font font)
    {
        testPanel = CreatePanel("TestPanel", transform, new Color(0.10f, 0.08f, 0.16f, 0.90f),
            new Vector2(0.08f, 0.10f), new Vector2(0.92f, 0.25f), Vector2.zero, Vector2.zero);

        // Fila superior del TestPanel: Control de Zoom (slider para móvil/ratón)
        zoomLabelText = CreateText("ZoomLabel", testPanel.transform, font, 22, FontStyle.Bold, Color.white,
            new Vector2(0.02f, 0.56f), new Vector2(0.24f, 0.94f), Vector2.zero, Vector2.zero);
        zoomLabelText.text = "Zoom: 1.00x";
        zoomLabelText.alignment = TextAnchor.MiddleLeft;

        zoomSlider = CreateSlider("ZoomSlider", testPanel.transform, 0.5f, 1.5f, 1.0f,
            new Vector2(0.25f, 0.60f), new Vector2(0.97f, 0.90f), val =>
            {
                groundPlaneSetup?.SetTestZoom(val);
                if (zoomLabelText != null)
                    zoomLabelText.text = $"Zoom: {val:F2}x";
            });

        // Fila inferior del TestPanel: Botones de prueba
        GameObject jokerBtn = CreateButtonReturn("BtnTestJoker", testPanel.transform, font, "Joker: OFF", new Color(0.78f, 0.56f, 0.10f, 1f),
            new Vector2(0.01f, 0.08f), new Vector2(0.24f, 0.52f), () =>
            {
                simulatedJokerOn = !simulatedJokerOn;
                boardManager?.SetJokerDetected(simulatedJokerOn);
                if (jokerToggleBtnText != null)
                    jokerToggleBtnText.text = simulatedJokerOn ? "Joker: ON" : "Joker: OFF";
            });
        jokerToggleBtnText = jokerBtn.GetComponentInChildren<Text>();

        CreateButton("BtnTestFlip", testPanel.transform, font, "Voltear (Joker)", new Color(0.88f, 0.45f, 0.15f, 1f),
            new Vector2(0.26f, 0.08f), new Vector2(0.49f, 0.52f), () => boardManager?.ActivateJokerReveal());

        CreateButton("BtnTestUndo", testPanel.transform, font, "Deshacer (As ♥)", new Color(0.80f, 0.22f, 0.28f, 1f),
            new Vector2(0.51f, 0.08f), new Vector2(0.74f, 0.52f), () => boardManager?.UndoLastMove());

        CreateButton("BtnTestClose", testPanel.transform, font, "Cerrar Test (RA)", new Color(0.25f, 0.45f, 0.72f, 1f),
            new Vector2(0.76f, 0.08f), new Vector2(0.99f, 0.52f), () => groundPlaneSetup?.SetTestMode(false));

        testPanel.SetActive(false);
    }

    private static Slider CreateSlider(string name, Transform parent, float min, float max, float value, Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Events.UnityAction<float> onValueChanged)
    {
        GameObject root = CreatePanel(name, parent, new Color(0.22f, 0.22f, 0.28f, 1f), anchorMin, anchorMax, Vector2.zero, Vector2.zero);
        Slider slider = root.AddComponent<Slider>();
        slider.minValue = min;
        slider.maxValue = max;
        slider.value = value;

        GameObject fillArea = CreatePanel("Fill Area", root.transform, new Color(0, 0, 0, 0), new Vector2(0.02f, 0.2f), new Vector2(0.98f, 0.8f), Vector2.zero, Vector2.zero);
        GameObject fill = CreatePanel("Fill", fillArea.transform, new Color(0.25f, 0.75f, 0.45f, 1f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        slider.fillRect = fill.GetComponent<RectTransform>();

        GameObject handleArea = CreatePanel("Handle Slide Area", root.transform, new Color(0, 0, 0, 0), new Vector2(0.02f, 0f), new Vector2(0.98f, 1f), Vector2.zero, Vector2.zero);
        GameObject handle = CreatePanel("Handle", handleArea.transform, Color.white, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(-18, 0), new Vector2(18, 0));
        slider.handleRect = handle.GetComponent<RectTransform>();
        slider.targetGraphic = handle.GetComponent<Image>();

        slider.onValueChanged.AddListener(onValueChanged);
        return slider;
    }

    private static GameObject CreateButtonReturn(string name, Transform parent, Font font, string label, Color bgColor, Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = CreatePanel(name, parent, bgColor, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
        Button btn = obj.AddComponent<Button>();
        btn.onClick.AddListener(onClick);
        Text t = CreateText("Text", obj.transform, font, 24, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.text = label;
        t.alignment = TextAnchor.MiddleCenter;
        return obj;
    }

    private static GameObject CreatePanel(string name, Transform parent, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        if (color.a > 0f)
        {
            Image img = obj.AddComponent<Image>();
            img.color = color;
        }
        return obj;
    }

    private static Text CreateText(string name, Transform parent, Font font, int fontSize, FontStyle style, Color color, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
    {
        GameObject obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        RectTransform rt = obj.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
        Text t = obj.AddComponent<Text>();
        t.font = font;
        t.fontSize = fontSize;
        t.fontStyle = style;
        t.color = color;
        return t;
    }

    private static void CreateButton(string name, Transform parent, Font font, string label, Color bgColor, Vector2 anchorMin, Vector2 anchorMax, UnityEngine.Events.UnityAction onClick)
    {
        GameObject obj = CreatePanel(name, parent, bgColor, anchorMin, anchorMax, Vector2.zero, Vector2.zero);
        Button btn = obj.AddComponent<Button>();
        btn.onClick.AddListener(onClick);
        Text t = CreateText("Text", obj.transform, font, 28, FontStyle.Bold, Color.white, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        t.text = label;
        t.alignment = TextAnchor.MiddleCenter;
    }
}
