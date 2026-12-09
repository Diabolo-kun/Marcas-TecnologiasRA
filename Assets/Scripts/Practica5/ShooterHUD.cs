using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Interfaz horizontal (Landscape) para "Balatro Pop AR" (Práctica 5):
/// - Bloquea orientación a horizontal SOLO en esta escena.
/// - Retícula central tintada según munición activa (Roja ♥ / Negra ♠).
/// - Indicador claro de munición actual, ronda, tiempo, globos, puntos y combo.
/// - Botón de respaldo si Ground Plane tarda > 5s en una mesa lisa.
/// - Panel "¿Cómo jugar?" pensado para uso 100% autónomo por otro compañero.
/// </summary>
public class ShooterHUD : MonoBehaviour
{
    public ShooterGameManager gameManager;
    public ShooterARSetup arSetup;

    [Header("Modo Pruebas (Desmarcar en Inspector para el APK final si se desea)")]
    public bool allowTestPanel = true;

    private Text statsText;
    private Text statusText;
    private Image ammoBadgeBg;
    private Text ammoBadgeText;
    private Image crosshairH;
    private Image crosshairV;
    private GameObject fallbackPlaceButtonObj;
    private GameObject helpPanel;
    private GameObject endPanel;
    private Text endTitleText;
    private Text endSummaryText;
    private GameObject testPanel;

    private float uiRefreshTimer = 0f;

    private void Awake()
    {
        // Orientación vertical (Portrait) solo en Escena 5
        Screen.autorotateToLandscapeLeft = false;
        Screen.autorotateToLandscapeRight = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToPortrait = true;
        Screen.orientation = ScreenOrientation.Portrait;

        if (gameManager == null) gameManager = FindFirstObjectByType<ShooterGameManager>();
        if (arSetup == null) arSetup = FindFirstObjectByType<ShooterARSetup>();

        BuildHUD();
    }

    private void OnEnable()
    {
        if (gameManager != null)
        {
            gameManager.OnStateChanged += RefreshHUD;
            gameManager.OnFeedbackMessage += SetStatus;
            gameManager.OnGameEnded += ShowEndPanel;
        }
        if (arSetup != null)
        {
            arSetup.OnZonePlacedChanged += HandleZonePlacedChanged;
            arSetup.OnSurfaceDetectedChanged += HandleSurfaceChanged;
            arSetup.OnTestModeChanged += HandleTestModeChanged;
        }
    }

    private void OnDisable()
    {
        if (gameManager != null)
        {
            gameManager.OnStateChanged -= RefreshHUD;
            gameManager.OnFeedbackMessage -= SetStatus;
            gameManager.OnGameEnded -= ShowEndPanel;
        }
        if (arSetup != null)
        {
            arSetup.OnZonePlacedChanged -= HandleZonePlacedChanged;
            arSetup.OnSurfaceDetectedChanged -= HandleSurfaceChanged;
            arSetup.OnTestModeChanged -= HandleTestModeChanged;
        }
    }

    private void Start()
    {
        HandleZonePlacedChanged(arSetup != null && arSetup.IsZonePlaced);
        RefreshHUD();
    }

    private void Update()
    {
        // Refresco ligero del reloj (4 veces por segundo en vez de cada frame para ahorrar GC/CPU en móvil)
        uiRefreshTimer += Time.deltaTime;
        if (uiRefreshTimer >= 0.25f)
        {
            uiRefreshTimer = 0f;
            if (gameManager != null && gameManager.IsPlaying)
                RefreshStatsText();

            if (fallbackPlaceButtonObj != null && arSetup != null)
            {
                bool showFallback = !arSetup.IsZonePlaced && !arSetup.IsTestMode && arSetup.WaitingForPlaneSeconds >= 5f;
                if (fallbackPlaceButtonObj.activeSelf != showFallback)
                    fallbackPlaceButtonObj.SetActive(showFallback);
            }
        }
    }

    private void HandleSurfaceChanged(bool detected)
    {
        if (arSetup != null && !arSetup.IsZonePlaced && !arSetup.IsTestMode)
            HandleZonePlacedChanged(false);
    }

    private void HandleTestModeChanged(bool active)
    {
        if (testPanel != null) testPanel.SetActive(active);
    }

    private void HandleZonePlacedChanged(bool placed)
    {
        if (fallbackPlaceButtonObj != null)
            fallbackPlaceButtonObj.SetActive(false);

        if (arSetup != null && arSetup.IsTestMode)
            SetStatus("MODO TEST: Zona fija delante de ti. Toca para disparar y usa los botones para cambiar color.");
        else if (placed)
            SetStatus("Zona fijada en X. Toca para disparar. Usa tus cartas As ♥ / As ♠ para cambiar munición.");
        else if (arSetup != null && arSetup.IsSurfaceDetected)
            SetStatus("✓ Superficie detectada. Toca la pantalla para fijar el centro X de los globos.");
        else
            SetStatus("Paso 1: Apunta a una superficie con textura y mueve el móvil suavemente.");
    }

    private void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
    }

    private void RefreshHUD()
    {
        RefreshStatsText();
        if (gameManager == null) return;

        bool isRed = gameManager.CurrentAmmo == AmmoColor.Red;
        Color ammoColor = isRed ? new Color(0.86f, 0.16f, 0.22f, 0.95f) : new Color(0.14f, 0.16f, 0.24f, 0.95f);
        Color reticleColor = isRed ? new Color(1f, 0.30f, 0.35f, 0.9f) : new Color(0.75f, 0.85f, 1f, 0.9f);

        if (ammoBadgeBg != null) ammoBadgeBg.color = ammoColor;
        if (ammoBadgeText != null) ammoBadgeText.text = isRed ? "MUNICIÓN: ROJA ♥" : "MUNICIÓN: NEGRA ♠";
        if (crosshairH != null) crosshairH.color = reticleColor;
        if (crosshairV != null) crosshairV.color = reticleColor;
    }

    private void RefreshStatsText()
    {
        if (statsText == null || gameManager == null) return;
        int secs = Mathf.CeilToInt(gameManager.TimeRemaining);
        statsText.text = $"Ronda {gameManager.CurrentRoundIndex + 1}/{gameManager.TotalRounds}   |   Tiempo: {secs}s   |   Globos: {gameManager.RemainingBalloons}   |   Pts: {gameManager.Score}   |   Combo: x{Mathf.Max(1, gameManager.Combo)}";
    }

    private void ShowEndPanel(bool victory)
    {
        if (endPanel == null || gameManager == null) return;
        endPanel.SetActive(true);
        if (endTitleText != null)
        {
            endTitleText.text = victory ? "¡VICTORIA!" : "TIEMPO AGOTADO";
            endTitleText.color = victory ? new Color(1f, 0.85f, 0.2f) : new Color(1f, 0.35f, 0.35f);
        }
        if (endSummaryText != null)
        {
            endSummaryText.text = $"Puntuación final: {gameManager.Score}\nMejor racha: x{Mathf.Max(1, gameManager.MaxCombo)}\nRondas completadas: {(victory ? gameManager.TotalRounds : gameManager.CurrentRoundIndex)}/{gameManager.TotalRounds}";
        }
    }

    private void BuildHUD()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;

        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0.5f;

        gameObject.AddComponent<GraphicRaycaster>();
        Font defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Retícula central (sin RaycastTarget para no bloquear disparos)
        GameObject chH = CreatePanel("CrosshairH", transform, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-24, -3), new Vector2(24, 3));
        crosshairH = chH.GetComponent<Image>();
        crosshairH.raycastTarget = false;

        GameObject chV = CreatePanel("CrosshairV", transform, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-3, -24), new Vector2(3, 24));
        crosshairV = chV.GetComponent<Image>();
        crosshairV.raycastTarget = false;

        // Barra superior (adaptada a vertical)
        GameObject topBar = CreatePanel("TopBar", transform, new Color(0.06f, 0.08f, 0.11f, 0.85f),
            new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -175), Vector2.zero);

        statsText = CreateText("StatsText", topBar.transform, defaultFont, 27, FontStyle.Bold, Color.white,
            new Vector2(0, 0.52f), new Vector2(1, 1), new Vector2(18, 0), new Vector2(-18, -6));
        statsText.alignment = TextAnchor.MiddleCenter;

        statusText = CreateText("StatusText", topBar.transform, defaultFont, 24, FontStyle.Normal, new Color(0.85f, 0.96f, 0.85f),
            new Vector2(0, 0), new Vector2(1, 0.52f), new Vector2(18, 6), new Vector2(-18, 0));
        statusText.alignment = TextAnchor.MiddleCenter;

        // Indicador grande de munición activa (abajo izquierda, encima de barra inferior)
        GameObject ammoBadge = CreatePanel("AmmoBadge", transform, new Color(0.86f, 0.16f, 0.22f, 0.95f),
            new Vector2(0.04f, 0.085f), new Vector2(0.54f, 0.135f), Vector2.zero, Vector2.zero);
        ammoBadgeBg = ammoBadge.GetComponent<Image>();
        ammoBadgeBg.raycastTarget = false;
        ammoBadgeText = CreateText("AmmoBadgeText", ammoBadge.transform, defaultFont, 26, FontStyle.Bold, Color.white,
            Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
        ammoBadgeText.alignment = TextAnchor.MiddleCenter;
        ammoBadgeText.raycastTarget = false;

        // Botón de respaldo si la mesa tarda > 5s en detectarse
        fallbackPlaceButtonObj = CreateButtonReturn("BtnFallbackPlace", transform, defaultFont, "¿Mesa lisa? Fijar zona aquí",
            new Color(0.14f, 0.58f, 0.34f, 0.96f), new Vector2(0.15f, 0.22f), new Vector2(0.85f, 0.29f),
            () => arSetup?.ForcePlaceZoneInFrontOfCamera());
        fallbackPlaceButtonObj.SetActive(false);

        // Barra inferior de botones
        GameObject bottomBar = CreatePanel("BottomBar", transform, new Color(0, 0, 0, 0),
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 18), new Vector2(0, 112));

        if (allowTestPanel)
        {
            CreateButton("BtnHelp", bottomBar.transform, defaultFont, "¿Cómo jugar?", new Color(0.18f, 0.48f, 0.85f, 0.95f),
                new Vector2(0.02f, 0), new Vector2(0.25f, 1), () => helpPanel.SetActive(!helpPanel.activeSelf));
            CreateButton("BtnMoveZone", bottomBar.transform, defaultFont, "Mover Zona", new Color(0.25f, 0.30f, 0.36f, 0.95f),
                new Vector2(0.27f, 0), new Vector2(0.52f, 1), () => { endPanel?.SetActive(false); arSetup?.RepositionZone(); });
            CreateButton("BtnRestart", bottomBar.transform, defaultFont, "Reiniciar", new Color(0.75f, 0.22f, 0.22f, 0.95f),
                new Vector2(0.54f, 0), new Vector2(0.77f, 1), () => { endPanel?.SetActive(false); if (arSetup != null && arSetup.IsZonePlaced) gameManager?.StartNewMatch(); });
            CreateButton("BtnTest", bottomBar.transform, defaultFont, "Test", new Color(0.55f, 0.35f, 0.78f, 0.95f),
                new Vector2(0.79f, 0), new Vector2(0.98f, 1), () => arSetup?.SetTestMode(!arSetup.IsTestMode));

            BuildTestPanel(defaultFont);
        }
        else
        {
            CreateButton("BtnHelp", bottomBar.transform, defaultFont, "¿Cómo jugar?", new Color(0.18f, 0.48f, 0.85f, 0.95f),
                new Vector2(0.04f, 0), new Vector2(0.34f, 1), () => helpPanel.SetActive(!helpPanel.activeSelf));
            CreateButton("BtnMoveZone", bottomBar.transform, defaultFont, "Mover Zona", new Color(0.25f, 0.30f, 0.36f, 0.95f),
                new Vector2(0.36f, 0), new Vector2(0.65f, 1), () => { endPanel?.SetActive(false); arSetup?.RepositionZone(); });
            CreateButton("BtnRestart", bottomBar.transform, defaultFont, "Reiniciar", new Color(0.75f, 0.22f, 0.22f, 0.95f),
                new Vector2(0.67f, 0), new Vector2(0.96f, 1), () => { endPanel?.SetActive(false); if (arSetup != null && arSetup.IsZonePlaced) gameManager?.StartNewMatch(); });
        }

        // Panel de Ayuda (para uso autónomo por otro compañero)
        helpPanel = CreatePanel("HelpPanel", transform, new Color(0.07f, 0.10f, 0.14f, 0.96f),
            new Vector2(0.05f, 0.14f), new Vector2(0.95f, 0.86f), Vector2.zero, Vector2.zero);

        Text helpTitle = CreateText("HelpTitle", helpPanel.transform, defaultFont, 36, FontStyle.Bold, new Color(1f, 0.85f, 0.2f),
            new Vector2(0, 0.86f), new Vector2(1, 0.97f), new Vector2(20, 0), new Vector2(-20, 0));
        helpTitle.text = "BALATRO POP AR — CÓMO JUGAR";
        helpTitle.alignment = TextAnchor.MiddleCenter;

        Text helpBody = CreateText("HelpBody", helpPanel.transform, defaultFont, 26, FontStyle.Normal, Color.white,
            new Vector2(0, 0.15f), new Vector2(1, 0.85f), new Vector2(32, 0), new Vector2(-32, 0));
        helpBody.alignment = TextAnchor.UpperLeft;
        helpBody.text =
            "1. FIJAR EL CENTRO DE LA ZONA (Ground Plane):\n" +
            "   Apunta a una mesa o suelo con textura y toca la pantalla para fijar el centro X.\n" +
            "   Los globos flotarán en 3D alrededor de ese punto fijo (solo cambia si pulsas 'Mover Zona').\n\n" +
            "2. DISPARAR Y REGLA DE COLOR:\n" +
            "   • Muévete y gira con el móvil para apuntar a los globos con la retícula y toca para lanzar cartas.\n" +
            "   • Munición ROJA (♥) solo revienta globos ROJOS (♥/♦).\n" +
            "   • Munición NEGRA (♠) solo revienta globos NEGROS (♠/♣).\n" +
            "   • Globos DORADOS (Joker) se rompen con cualquier color y valen x2.\n" +
            "   • Si disparas con el color equivocado, el globo rebota y pierdes tu combo.\n\n" +
            "3. CAMBIAR DE MUNICIÓN (Marcas Físicas + Botones Virtuales):\n" +
            "   • Apunta a la carta física AS DE CORAZONES y pulsa su botón para cargar ROJAS ♥.\n" +
            "   • Apunta a la carta física AS DE PICAS y pulsa su botón para cargar NEGRAS ♠.";

        CreateButton("BtnCloseHelp", helpPanel.transform, defaultFont, "Entendido", new Color(0.14f, 0.62f, 0.32f, 1f),
            new Vector2(0.32f, 0.03f), new Vector2(0.68f, 0.13f), () => helpPanel.SetActive(false));
        helpPanel.SetActive(false);

        // Panel Fin de Partida (Victoria / Tiempo Agotado)
        endPanel = CreatePanel("EndPanel", transform, new Color(0.06f, 0.12f, 0.10f, 0.95f),
            new Vector2(0.08f, 0.30f), new Vector2(0.92f, 0.70f), Vector2.zero, Vector2.zero);

        endTitleText = CreateText("EndTitle", endPanel.transform, defaultFont, 44, FontStyle.Bold, Color.yellow,
            new Vector2(0, 0.64f), new Vector2(1, 0.92f), Vector2.zero, Vector2.zero);
        endTitleText.alignment = TextAnchor.MiddleCenter;

        endSummaryText = CreateText("EndSummary", endPanel.transform, defaultFont, 26, FontStyle.Normal, Color.white,
            new Vector2(0, 0.30f), new Vector2(1, 0.64f), new Vector2(20, 0), new Vector2(-20, 0));
        endSummaryText.alignment = TextAnchor.MiddleCenter;

        CreateButton("BtnPlayAgain", endPanel.transform, defaultFont, "Jugar otra vez", new Color(0.18f, 0.65f, 0.32f, 1f),
            new Vector2(0.26f, 0.08f), new Vector2(0.74f, 0.26f), () =>
            {
                endPanel.SetActive(false);
                gameManager?.StartNewMatch();
            });
        endPanel.SetActive(false);
    }

    private void BuildTestPanel(Font font)
    {
        testPanel = CreatePanel("TestPanel", transform, new Color(0.10f, 0.08f, 0.16f, 0.92f),
            new Vector2(0.04f, 0.145f), new Vector2(0.96f, 0.205f), Vector2.zero, Vector2.zero);

        CreateButton("BtnTestRed", testPanel.transform, font, "Cargar Rojas ♥", new Color(0.82f, 0.18f, 0.22f, 1f),
            new Vector2(0.02f, 0.12f), new Vector2(0.33f, 0.88f), () => gameManager?.SetAmmoColor(AmmoColor.Red));

        CreateButton("BtnTestBlack", testPanel.transform, font, "Cargar Negras ♠", new Color(0.16f, 0.20f, 0.30f, 1f),
            new Vector2(0.35f, 0.12f), new Vector2(0.66f, 0.88f), () => gameManager?.SetAmmoColor(AmmoColor.Black));

        CreateButton("BtnTestClose", testPanel.transform, font, "Cerrar Test (RA)", new Color(0.25f, 0.45f, 0.72f, 1f),
            new Vector2(0.68f, 0.12f), new Vector2(0.98f, 0.88f), () => arSetup?.SetTestMode(false));

        testPanel.SetActive(false);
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
        CreateButtonReturn(name, parent, font, label, bgColor, anchorMin, anchorMax, onClick);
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
}
