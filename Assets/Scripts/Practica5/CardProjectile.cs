using UnityEngine;

/// <summary>
/// Proyectil de carta 3D ultraligero para móvil:
/// - Sin Rigidbody (cinemática parabólica por código + SphereCast sin tunneling).
/// - Reutilizado mediante Object Pool en ShooterGameManager.
/// </summary>
public class CardProjectile : MonoBehaviour
{
    public AmmoColor AmmoType { get; private set; }
    public bool IsActive { get; private set; }

    private SpriteRenderer cardRenderer;
    private Vector3 velocity;
    private float gravity;
    private float lifeTimer;
    private float maxLifetime = 2.4f;
    private float hitRadius = 0.075f;
    private ShooterGameManager ownerManager;

    public void BuildOnce(ShooterGameManager manager)
    {
        ownerManager = manager;

        GameObject visual = new GameObject("ProjectileCardSprite");
        visual.transform.SetParent(transform, false);
        visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        visual.transform.localScale = Vector3.one * 0.11f;
        cardRenderer = visual.AddComponent<SpriteRenderer>();
        cardRenderer.sortingOrder = 15;

        IsActive = false;
        gameObject.SetActive(false);
    }

    public void Launch(Vector3 startWorldPos, Vector3 initialVelocity, float gravityAccel, AmmoColor ammo, Sprite sprite)
    {
        AmmoType = ammo;
        velocity = initialVelocity;
        gravity = gravityAccel;
        lifeTimer = 0f;

        transform.position = startWorldPos;
        transform.rotation = Quaternion.LookRotation(initialVelocity.normalized, Vector3.up);

        if (cardRenderer != null)
            cardRenderer.sprite = sprite;

        IsActive = true;
        gameObject.SetActive(true);
    }

    public void ReturnToPool()
    {
        IsActive = false;
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!IsActive) return;

        float dt = Time.deltaTime;
        lifeTimer += dt;
        if (lifeTimer >= maxLifetime)
        {
            ReturnToPool();
            return;
        }

        Vector3 currentPos = transform.position;
        velocity.y -= gravity * dt;
        Vector3 step = velocity * dt;
        float dist = step.magnitude;

        if (dist > 0.0001f)
        {
            // SphereCast entre posición anterior y siguiente: evita atravesar globos sin usar Rigidbody
            if (Physics.SphereCast(currentPos, hitRadius, step / dist, out RaycastHit hit, dist))
            {
                BalloonTarget balloon = hit.collider.GetComponent<BalloonTarget>();
                if (balloon != null && balloon.IsAlive)
                {
                    ownerManager?.HandleProjectileHit(this, balloon, hit.point);
                    ReturnToPool();
                    return;
                }
            }
        }

        transform.position = currentPos + step;
        // Giro visual rápido de carta lanzada
        transform.Rotate(0f, 720f * dt, 0f, Space.Self);
    }
}
