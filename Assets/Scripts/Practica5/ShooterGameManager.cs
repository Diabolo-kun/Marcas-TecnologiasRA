using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Gestor principal del minijuego "Balatro Pop AR" (Práctica 5).
/// Optimizado para móvil:
/// - Object Pooling para globos (16) y proyectiles (10).
/// - 3 materiales compartidos (Rojo, Negro, Dorado) sin sombras.
/// - 1 único ParticleSystem reciclado para explosiones.
/// - Parámetros públicos editables en el Inspector para cambios rápidos en la defensa.
/// </summary>
public class ShooterGameManager : MonoBehaviour
{
    [Header("Configuración de Rondas (Modificable en Inspector)")]
    public int[] balloonsPerRound = { 8, 12, 16 };
    public float[] roundDurations = { 50f, 55f, 60f };
    public int maxComboMultiplier = 5;

    [Header("Volumen 3D de Generación alrededor del Centro X")]
    public float minSpawnRadius = 0.45f;
    public float maxSpawnRadius = 1.30f;
    public float minSpawnHeight = 0.22f;
    public float maxSpawnHeight = 0.92f;

    [Header("Física de Disparo")]
    public float projectileSpeed = 4.2f;
    public float projectileGravity = 1.4f;
    public float fireCooldown = 0.20f;

    [Header("Feedback")]
    public bool enableHapticFeedback = true;

    // Estado público para HUD
    public AmmoColor CurrentAmmo { get; private set; } = AmmoColor.Red;
    public int CurrentRoundIndex { get; private set; } = 0; // 0..2
    public int TotalRounds => balloonsPerRound != null ? balloonsPerRound.Length : 3;
    public float TimeRemaining { get; private set; }
    public int RemainingBalloons { get; private set; }
    public int Score { get; private set; }
    public int Combo { get; private set; }
    public int MaxCombo { get; private set; }
    public bool IsPlaying { get; private set; }
    public bool IsGameOver { get; private set; }
    public bool IsVictory { get; private set; }

    public event Action OnStateChanged;
    public event Action<string> OnFeedbackMessage;
    public event Action<bool> OnGameEnded; // true = victoria, false = tiempo agotado

    // Pools reutilizables (cero Instantiate/Destroy durante la partida)
    private readonly List<BalloonTarget> balloonPool = new List<BalloonTarget>(16);
    private readonly List<CardProjectile> projectilePool = new List<CardProjectile>(10);
    private const int BalloonPoolSize = 16;
    private const int ProjectilePoolSize = 10;

    // Materiales compartidos
    private Material redBalloonMat;
    private Material blackBalloonMat;
    private Material goldBalloonMat;

    // Sprites cacheados una sola vez
    private readonly List<(Sprite sprite, int points)> redCards = new List<(Sprite, int)>();
    private readonly List<(Sprite sprite, int points)> blackCards = new List<(Sprite, int)>();
    private Sprite redAmmoSprite;
    private Sprite blackAmmoSprite;
    private Sprite jokerSprite;

    // Un único sistema de partículas reciclado
    private ParticleSystem popParticles;
    private ParticleSystemRenderer popParticlesRenderer;

    private bool isInitialized = false;
    private float lastFireTime = -10f;
    private GameObject centerPortalVisual;

    private static readonly string[] AllRankSuffixes =
        { "01_A", "02", "03", "04", "05", "06", "07", "08", "09", "10", "11_J", "12_Q", "13_K" };
    private static readonly int[] AllRankPoints =
        { 11, 2, 3, 4, 5, 6, 7, 8, 9, 10, 10, 10, 10 };

    private void Awake()
    {
        EnsureInitialized();
    }

    public void EnsureInitialized()
    {
        if (isInitialized) return;
        isInitialized = true;

        LoadSpritesOnce();
        CreateSharedMaterials();
        BuildCenterPortalVisual();
        BuildPools();
        BuildRecycledParticles();
    }

    private void LoadSpritesOnce()
    {
        LoadSuitInto("Corazones", redCards);
        LoadSuitInto("Diamantes", redCards);
        LoadSuitInto("Picas", blackCards);
        LoadSuitInto("Treboles", blackCards);

        redAmmoSprite = LoadSpriteSafe("Cartas/Corazones/Corazones_01_A");
        blackAmmoSprite = LoadSpriteSafe("Cartas/Picas/Picas_01_A");
        jokerSprite = LoadSpriteSafe("Cartas/Dorso_Rojo");
    }

    private void LoadSuitInto(string folder, List<(Sprite, int)> targetList)
    {
        for (int i = 0; i < AllRankSuffixes.Length; i++)
        {
            Sprite s = LoadSpriteSafe($"Cartas/{folder}/{folder}_{AllRankSuffixes[i]}");
            if (s != null)
                targetList.Add((s, AllRankPoints[i]));
        }
    }

    private static Sprite LoadSpriteSafe(string resourcePath)
    {
        Sprite sp = Resources.Load<Sprite>(resourcePath);
        if (sp == null)
        {
            Texture2D tex = Resources.Load<Texture2D>(resourcePath);
            if (tex != null)
                sp = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }
        return sp;
    }

    private void CreateSharedMaterials()
    {
        redBalloonMat = CreateMat(new Color(0.88f, 0.16f, 0.22f, 1f), 0.25f);
        blackBalloonMat = CreateMat(new Color(0.14f, 0.16f, 0.22f, 1f), 0.25f);
        goldBalloonMat = CreateMat(new Color(0.98f, 0.78f, 0.15f, 1f), 0.45f);
    }

    private static Material CreateMat(Color color, float smoothness)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        if (shader == null) return null;
        Material mat = new Material(shader);
        mat.color = color;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        return mat;
    }

    private void BuildCenterPortalVisual()
    {
        // Marca discreta en el punto X (centro del mundo en Ground Plane)
        centerPortalVisual = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        centerPortalVisual.name = "CenterAnchorPortal";
        centerPortalVisual.transform.SetParent(transform, false);
        centerPortalVisual.transform.localPosition = new Vector3(0f, 0.004f, 0f);
        centerPortalVisual.transform.localScale = new Vector3(0.28f, 0.004f, 0.28f);
        Destroy(centerPortalVisual.GetComponent<Collider>());

        MeshRenderer r = centerPortalVisual.GetComponent<MeshRenderer>();
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        Material portalMat = CreateMat(new Color(0.08f, 0.42f, 0.22f, 1f), 0.05f);
        if (portalMat != null) r.sharedMaterial = portalMat;
    }

    private void BuildPools()
    {
        // Pool de globos (hijos directos de este objeto anclado en el punto X)
        for (int i = 0; i < BalloonPoolSize; i++)
        {
            GameObject obj = new GameObject($"Balloon_{i}");
            obj.transform.SetParent(transform, false);
            BalloonTarget bt = obj.AddComponent<BalloonTarget>();
            bt.BuildOnce();
            balloonPool.Add(bt);
        }

        // Pool de proyectiles en espacio mundo (contenedor propio)
        GameObject projRoot = new GameObject("ProjectilePool");
        for (int i = 0; i < ProjectilePoolSize; i++)
        {
            GameObject obj = new GameObject($"CardProj_{i}");
            obj.transform.SetParent(projRoot.transform, false);
            CardProjectile cp = obj.AddComponent<CardProjectile>();
            cp.BuildOnce(this);
            projectilePool.Add(cp);
        }
    }

    private void BuildRecycledParticles()
    {
        GameObject pObj = new GameObject("RecycledPopParticles");
        popParticles = pObj.AddComponent<ParticleSystem>();
        var main = popParticles.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = 0.45f;
        main.startSpeed = 1.6f;
        main.startSize = 0.045f;
        main.gravityModifier = 0.6f;
        main.maxParticles = 32;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

        var emission = popParticles.emission;
        emission.enabled = false; // Solo usamos Emit() manual para máximo ahorro

        var shape = popParticles.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.05f;

        popParticlesRenderer = pObj.GetComponent<ParticleSystemRenderer>();
        popParticlesRenderer.shadowCastingMode = ShadowCastingMode.Off;
        popParticlesRenderer.receiveShadows = false;
        Shader unlit = Shader.Find("Universal Render Pipeline/Particles/Unlit")
            ?? Shader.Find("Particles/Standard Unlit")
            ?? Shader.Find("Sprites/Default");
        if (unlit != null)
            popParticlesRenderer.sharedMaterial = new Material(unlit);
    }

    // =========================================================================
    // FLUJO DE PARTIDA Y RONDAS
    // =========================================================================

    public void StartNewMatch()
    {
        EnsureInitialized();
        Score = 0;
        Combo = 0;
        MaxCombo = 0;
        CurrentRoundIndex = 0;
        IsGameOver = false;
        IsVictory = false;
        IsPlaying = true;
        CurrentAmmo = AmmoColor.Red;

        ReturnAllProjectilesToPool();
        SpawnRound(0);
        OnFeedbackMessage?.Invoke("¡Ronda 1! Dispara a los globos de tu color. Cambia munición con As ♥ / As ♠.");
        OnStateChanged?.Invoke();
    }

    public void PauseAndClearMatch()
    {
        IsPlaying = false;
        ReturnAllProjectilesToPool();
        for (int i = 0; i < balloonPool.Count; i++)
            balloonPool[i].DeactivateToPool();
        RemainingBalloons = 0;
        OnStateChanged?.Invoke();
    }

    private void SpawnRound(int roundIdx)
    {
        for (int i = 0; i < balloonPool.Count; i++)
            balloonPool[i].DeactivateToPool();

        int count = Mathf.Clamp(balloonsPerRound[roundIdx], 1, BalloonPoolSize);
        TimeRemaining = roundDurations[Mathf.Clamp(roundIdx, 0, roundDurations.Length - 1)];
        RemainingBalloons = count;

        float speedMult = 1f + roundIdx * 0.25f;
        int goldCount = roundIdx == 0 ? 0 : (roundIdx == 1 ? 1 : 2);

        for (int i = 0; i < count; i++)
        {
            BalloonType bType;
            if (i < goldCount)
                bType = BalloonType.Gold;
            else
                bType = (i % 2 == 0) ? BalloonType.Red : BalloonType.Black;

            // Distribución en círculo 360° alrededor del punto X (con ligera variación radial y de altura)
            float angle = ((float)i / count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.18f, 0.18f);
            float radius = UnityEngine.Random.Range(minSpawnRadius, maxSpawnRadius);
            float height = UnityEngine.Random.Range(minSpawnHeight, maxSpawnHeight);
            Vector3 localPos = new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius);

            Sprite cardSp;
            int pts;
            Material mat;

            if (bType == BalloonType.Gold)
            {
                cardSp = jokerSprite != null ? jokerSprite : redAmmoSprite;
                pts = 25;
                mat = goldBalloonMat;
            }
            else if (bType == BalloonType.Red)
            {
                PickRandomCard(redCards, out cardSp, out pts, redAmmoSprite);
                mat = redBalloonMat;
            }
            else
            {
                PickRandomCard(blackCards, out cardSp, out pts, blackAmmoSprite);
                mat = blackBalloonMat;
            }

            balloonPool[i].ResetAndActivate(bType, pts, cardSp, mat, localPos, speedMult);
        }
    }

    private static void PickRandomCard(List<(Sprite sprite, int points)> list, out Sprite sprite, out int points, Sprite fallback)
    {
        if (list != null && list.Count > 0)
        {
            var entry = list[UnityEngine.Random.Range(0, list.Count)];
            sprite = entry.sprite;
            points = entry.points;
        }
        else
        {
            sprite = fallback;
            points = 10;
        }
    }

    private void Update()
    {
        if (!IsPlaying || IsGameOver) return;

        TimeRemaining -= Time.deltaTime;
        if (TimeRemaining <= 0f)
        {
            TimeRemaining = 0f;
            IsPlaying = false;
            IsGameOver = true;
            IsVictory = false;
            OnFeedbackMessage?.Invoke("¡Tiempo agotado! Pulsa Reiniciar para volver a intentarlo.");
            OnStateChanged?.Invoke();
            OnGameEnded?.Invoke(false);
        }
    }

    // =========================================================================
    // MUNICIÓN Y DISPARO
    // =========================================================================

    public void SetAmmoColor(AmmoColor newAmmo)
    {
        CurrentAmmo = newAmmo;
        string label = newAmmo == AmmoColor.Red ? "ROJA (♥ / ♦)" : "NEGRA (♠ / ♣)";
        OnFeedbackMessage?.Invoke($"Munición cambiada a {label}");
        OnStateChanged?.Invoke();
    }

    public void FireFromCamera(Camera cam, Vector3 aimDirection)
    {
        if (!IsPlaying || IsGameOver || cam == null) return;
        if (Time.time - lastFireTime < fireCooldown) return;
        lastFireTime = Time.time;

        CardProjectile proj = GetAvailableProjectile();
        if (proj == null) return;

        Vector3 spawnPos = cam.transform.position + cam.transform.forward * 0.22f - cam.transform.up * 0.06f;
        Vector3 velocity = aimDirection.normalized * projectileSpeed;
        Sprite ammoSprite = CurrentAmmo == AmmoColor.Red ? redAmmoSprite : blackAmmoSprite;

        proj.Launch(spawnPos, velocity, projectileGravity, CurrentAmmo, ammoSprite);
    }

    private CardProjectile GetAvailableProjectile()
    {
        for (int i = 0; i < projectilePool.Count; i++)
        {
            if (!projectilePool[i].IsActive)
                return projectilePool[i];
        }
        return null;
    }

    private void ReturnAllProjectilesToPool()
    {
        for (int i = 0; i < projectilePool.Count; i++)
            projectilePool[i].ReturnToPool();
    }

    public void HandleProjectileHit(CardProjectile proj, BalloonTarget balloon, Vector3 hitPoint)
    {
        if (!IsPlaying || balloon == null || !balloon.IsAlive) return;

        if (balloon.MatchesAmmo(proj.AmmoType))
        {
            Combo = Mathf.Min(Combo + 1, maxComboMultiplier);
            if (Combo > MaxCombo) MaxCombo = Combo;

            int gained = balloon.CardPoints * Combo * (balloon.Type == BalloonType.Gold ? 2 : 1);
            Score += gained;
            RemainingBalloons = Mathf.Max(0, RemainingBalloons - 1);

            EmitPopEffect(hitPoint, balloon.Type);
            balloon.DeactivateToPool();

#if UNITY_ANDROID && !UNITY_EDITOR
            if (enableHapticFeedback) Handheld.Vibrate();
#endif

            if (RemainingBalloons <= 0)
            {
                if (CurrentRoundIndex + 1 < TotalRounds)
                {
                    CurrentRoundIndex++;
                    SpawnRound(CurrentRoundIndex);
                    OnFeedbackMessage?.Invoke($"¡Ronda {CurrentRoundIndex + 1}/{TotalRounds}! Globos más rápidos.");
                }
                else
                {
                    IsPlaying = false;
                    IsGameOver = true;
                    IsVictory = true;
                    OnFeedbackMessage?.Invoke("¡VICTORIA! Has completado las 3 rondas.");
                    OnGameEnded?.Invoke(true);
                }
            }
            else
            {
                string goldTag = balloon.Type == BalloonType.Gold ? " (DORADO x2!)" : "";
                OnFeedbackMessage?.Invoke($"+{gained} pts{goldTag} | Racha x{Combo}");
            }
        }
        else
        {
            // Color incorrecto -> rebota y reinicia racha
            Combo = 0;
            balloon.PlayWrongColorBounce();
            string needed = balloon.Type == BalloonType.Red ? "ROJA (As ♥)" : "NEGRA (As ♠)";
            OnFeedbackMessage?.Invoke($"¡Color incorrecto! Usa munición {needed}.");
        }

        OnStateChanged?.Invoke();
    }

    private void EmitPopEffect(Vector3 worldPos, BalloonType type)
    {
        if (popParticles == null) return;
        popParticles.transform.position = worldPos;

        var main = popParticles.main;
        if (type == BalloonType.Red) main.startColor = new Color(1f, 0.25f, 0.3f, 1f);
        else if (type == BalloonType.Black) main.startColor = new Color(0.25f, 0.3f, 0.45f, 1f);
        else main.startColor = new Color(1f, 0.85f, 0.2f, 1f);

        popParticles.Emit(12);
    }
}
