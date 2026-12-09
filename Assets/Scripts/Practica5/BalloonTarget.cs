using UnityEngine;
using UnityEngine.Rendering;

public enum AmmoColor
{
    Red = 0,
    Black = 1
}

public enum BalloonType
{
    Red = 0,
    Black = 1,
    Gold = 2 // Comodín Joker: se rompe con cualquier color y vale x2
}

/// <summary>
/// Globo 3D optimizado para móvil (reutilizable en Object Pool, sin Animator ni Rigidbody).
/// Lleva una carta de Balatro colgando que mira suavemente a la cámara.
/// </summary>
public class BalloonTarget : MonoBehaviour
{
    public BalloonType Type { get; private set; }
    public int CardPoints { get; private set; }
    public bool IsAlive { get; private set; }

    private MeshRenderer balloonRenderer;
    private SpriteRenderer cardSpriteRenderer;
    private Transform cardHolder;
    private SphereCollider hitCollider;

    private Vector3 baseLocalPos;
    private float bobPhase;
    private float bobAmplitude;
    private float bobSpeed;
    private float orbitRadius;
    private float orbitSpeed;
    private float bounceTimer;
    private Camera cachedCam;

    private static Material sharedStringMat;

    public void BuildOnce()
    {
        // Collider generoso en espacio local para que acertar en RA sea fluido
        hitCollider = gameObject.AddComponent<SphereCollider>();
        hitCollider.radius = 0.26f;
        hitCollider.center = new Vector3(0f, 0.04f, 0f);

        // Esfera del globo (grande y sin sombras para máximo rendimiento en móvil)
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = "BalloonMesh";
        sphere.transform.SetParent(transform, false);
        sphere.transform.localPosition = new Vector3(0f, 0.08f, 0f);
        sphere.transform.localScale = new Vector3(0.34f, 0.42f, 0.34f);
        Destroy(sphere.GetComponent<Collider>());

        balloonRenderer = sphere.GetComponent<MeshRenderer>();
        balloonRenderer.shadowCastingMode = ShadowCastingMode.Off;
        balloonRenderer.receiveShadows = false;

        // Cuerda fina
        GameObject rope = GameObject.CreatePrimitive(PrimitiveType.Cube);
        rope.name = "String";
        rope.transform.SetParent(transform, false);
        rope.transform.localPosition = new Vector3(0f, -0.15f, 0f);
        rope.transform.localScale = new Vector3(0.008f, 0.12f, 0.008f);
        Destroy(rope.GetComponent<Collider>());

        MeshRenderer ropeRend = rope.GetComponent<MeshRenderer>();
        ropeRend.shadowCastingMode = ShadowCastingMode.Off;
        ropeRend.receiveShadows = false;
        if (sharedStringMat == null)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            if (s != null)
            {
                sharedStringMat = new Material(s);
                sharedStringMat.color = new Color(0.92f, 0.90f, 0.86f, 1f);
            }
            else if (ropeRend.sharedMaterial != null)
            {
                sharedStringMat = new Material(ropeRend.sharedMaterial);
                sharedStringMat.color = new Color(0.92f, 0.90f, 0.86f, 1f);
            }
        }
        if (sharedStringMat != null)
            ropeRend.sharedMaterial = sharedStringMat;

        // Carta de Balatro colgando debajo del globo
        GameObject holder = new GameObject("CardHolder");
        holder.transform.SetParent(transform, false);
        holder.transform.localPosition = new Vector3(0f, -0.32f, 0f);
        cardHolder = holder.transform;

        GameObject spriteObj = new GameObject("CardSprite");
        spriteObj.transform.SetParent(cardHolder, false);
        spriteObj.transform.localScale = Vector3.one * 0.28f;
        cardSpriteRenderer = spriteObj.AddComponent<SpriteRenderer>();
        cardSpriteRenderer.sortingOrder = 5;

        IsAlive = false;
        gameObject.SetActive(false);
    }

    public void ResetAndActivate(
        BalloonType type,
        int points,
        Sprite cardSprite,
        Material sharedBalloonMat,
        Vector3 localPos,
        float speedMultiplier)
    {
        Type = type;
        CardPoints = points;
        baseLocalPos = localPos;
        transform.localPosition = localPos;
        transform.localScale = Vector3.one;

        bobPhase = Random.Range(0f, Mathf.PI * 2f);
        bobAmplitude = Random.Range(0.04f, 0.09f);
        bobSpeed = Random.Range(1.4f, 2.3f) * speedMultiplier;
        orbitRadius = Random.Range(0.03f, 0.10f) * speedMultiplier;
        orbitSpeed = Random.Range(0.7f, 1.3f) * speedMultiplier * (Random.value > 0.5f ? 1f : -1f);
        bounceTimer = 0f;

        if (balloonRenderer != null && sharedBalloonMat != null)
            balloonRenderer.sharedMaterial = sharedBalloonMat;

        if (cardSpriteRenderer != null)
            cardSpriteRenderer.sprite = cardSprite;

        IsAlive = true;
        gameObject.SetActive(true);
    }

    public bool MatchesAmmo(AmmoColor ammo)
    {
        if (Type == BalloonType.Gold) return true;
        return (Type == BalloonType.Red && ammo == AmmoColor.Red) ||
               (Type == BalloonType.Black && ammo == AmmoColor.Black);
    }

    public void PlayWrongColorBounce()
    {
        bounceTimer = 0.28f;
    }

    public void DeactivateToPool()
    {
        IsAlive = false;
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!IsAlive) return;

        float t = Time.time;
        float yOff = Mathf.Sin(t * bobSpeed + bobPhase) * bobAmplitude;
        float xOff = Mathf.Cos(t * orbitSpeed + bobPhase) * orbitRadius;
        float zOff = Mathf.Sin(t * orbitSpeed + bobPhase) * orbitRadius;
        transform.localPosition = baseLocalPos + new Vector3(xOff, yOff, zOff);

        if (bounceTimer > 0f)
        {
            bounceTimer -= Time.deltaTime;
            float s = 1f + Mathf.Sin((bounceTimer / 0.28f) * Mathf.PI) * 0.25f;
            transform.localScale = new Vector3(s, 2f - s, s);
            if (bounceTimer <= 0f)
                transform.localScale = Vector3.one;
        }

        // Hacer que la carta colgando mire suavemente hacia la cámara (billboard ligero en Y)
        if (cardHolder != null)
        {
            if (cachedCam == null) cachedCam = Camera.main;
            if (cachedCam != null)
            {
                Vector3 toCam = cachedCam.transform.position - cardHolder.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.0001f)
                    cardHolder.rotation = Quaternion.LookRotation(-toCam, Vector3.up);
            }
        }
    }
}
