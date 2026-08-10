using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

[RequireComponent(typeof(Bounty))]
[RequireComponent(typeof(Rigidbody))]
public sealed class BountyPostDeathExploder : BountyDeathBehaviour
{
    [Header("Post-death movement")]
    [SerializeField, Min(0.1f)] private float postDeathDuration = 2.4f;
    [SerializeField, Min(0f)] private float launchSpeed = 9f;
    [SerializeField, Min(0f)] private float vehicleSpeedMultiplier = 1.5f;
    [SerializeField] private AnimationCurve speedOverLifetime = new(
        new Keyframe(0f, 1f),
        new Keyframe(1f, 0.72f)
    );

    [Header("Explosion")]
    [SerializeField, Min(0.1f)] private float explosionRadius = 3.2f;
    [SerializeField, Min(0f)] private float explosionDamage = 5f;
    [SerializeField] private LayerMask bountyLayer = ~0;

    [Header("Feedback")]
    [SerializeField] private Color postDeathColor = new(1f, 0.28f, 0.05f);
    [SerializeField] private Color warningColor = Color.white;
    [SerializeField, Min(0.05f)] private float warningDuration = 0.65f;
    [SerializeField, Min(0.05f)] private float explosionVisualDuration = 0.18f;

    private readonly HashSet<Bounty> hitBounties = new();
    private Bounty owner;
    private BountyMovement arenaMovement;
    private Rigidbody body;
    private Collider bodyCollider;
    private BountyKillContext killContext;
    private Vector3 moveDirection;
    private float activeLaunchSpeed;
    private float elapsed;
    private bool postDeathActive;
    private bool exploding;
    private Sequence visualSequence;

    public bool IsPostDeathActive => postDeathActive;
    public float PostDeathDuration => postDeathDuration;
    public float ExplosionRadius => explosionRadius;
    public float ExplosionDamage => explosionDamage;
    public float ActiveLaunchSpeed => activeLaunchSpeed;
    public int WallReflectionCount { get; private set; }

    public void Configure(
        float duration,
        float speed,
        float radius,
        float damage,
        AnimationCurve lifetimeSpeed = null,
        LayerMask? targetLayers = null)
    {
        postDeathDuration = Mathf.Max(0.1f, duration);
        launchSpeed = Mathf.Max(0f, speed);
        explosionRadius = Mathf.Max(0.1f, radius);
        explosionDamage = Mathf.Max(0f, damage);

        if (lifetimeSpeed != null)
            speedOverLifetime = lifetimeSpeed;

        if (targetLayers.HasValue)
            bountyLayer = targetLayers.Value;
    }

    public override void BeginDeath(
        Bounty bounty,
        BountyKillContext context,
        Vector3 launchDirection)
    {
        owner = bounty;
        arenaMovement = GetComponent<BountyMovement>();
        body = GetComponent<Rigidbody>();
        bodyCollider = GetComponent<Collider>();
        killContext = context;
        elapsed = 0f;
        WallReflectionCount = 0;
        exploding = false;
        postDeathActive = true;
        hitBounties.Clear();
        moveDirection = Flatten(launchDirection);
        activeLaunchSpeed = ResolveLaunchSpeed(context);

        if (moveDirection.sqrMagnitude < 0.0001f)
            moveDirection = Flatten(transform.forward);

        owner.PrepareCustomDeathPhysics();
        owner.EnableOtherBountyCollisions();
        body.velocity = moveDirection * activeLaunchSpeed;
        BeginPostDeathFeedback();
    }

    private void Update()
    {
        if (!postDeathActive || exploding)
            return;

        elapsed += Time.deltaTime;
        float remaining = Mathf.Max(0f, postDeathDuration - elapsed);

        if (remaining <= warningDuration)
        {
            float urgency = 1f - remaining / warningDuration;
            float blink = Mathf.PingPong(Time.time * Mathf.Lerp(6f, 18f, urgency), 1f);
            owner.SetVisualColor(Color.Lerp(postDeathColor, warningColor, blink));
        }

        if (elapsed >= postDeathDuration)
            Explode();
    }

    private void FixedUpdate()
    {
        if (!postDeathActive || exploding || body == null)
            return;

        float normalizedTime = postDeathDuration > 0f ? Mathf.Clamp01(elapsed / postDeathDuration) : 1f;
        float speedMultiplier = speedOverLifetime != null ? Mathf.Max(0f, speedOverLifetime.Evaluate(normalizedTime)) : 1f;
        body.velocity = moveDirection * activeLaunchSpeed * speedMultiplier;

        if (arenaMovement != null && arenaMovement.ConstrainToArena(body, bodyCollider, ref moveDirection))
            WallReflectionCount++;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!postDeathActive || exploding)
            return;

        Bounty otherBounty = collision.collider.GetComponentInParent<Bounty>();

        if (otherBounty != null && otherBounty != owner)
        {
            Explode();
            return;
        }

        if (!collision.collider.CompareTag("Wall") || collision.contactCount == 0)
            return;

        Vector3 normal = collision.GetContact(0).normal;
        normal.y = 0f;

        if (normal.sqrMagnitude < 0.0001f)
            return;

        normal.Normalize();

        if (Vector3.Dot(moveDirection, normal) > 0f)
            return;

        moveDirection = Flatten(Vector3.Reflect(moveDirection, normal));
        body.position += normal * 0.06f;
        WallReflectionCount++;
    }

    public override void ResetForPool()
    {
        postDeathActive = false;
        exploding = false;
        elapsed = 0f;
        activeLaunchSpeed = 0f;
        WallReflectionCount = 0;
        visualSequence?.Kill();
        visualSequence = null;
        hitBounties.Clear();

        if (owner != null)
            owner.RestoreVisualColor();
    }

    public override void ForceStop()
    {
        ResetForPool();
    }

    private void Explode()
    {
        if (!postDeathActive || exploding)
            return;

        exploding = true;
        postDeathActive = false;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        hitBounties.Clear();

        Collider[] hits = Physics.OverlapSphere(
            transform.position,
            explosionRadius,
            bountyLayer,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider hit in hits)
        {
            Bounty target = hit != null ? hit.GetComponentInParent<Bounty>() : null;

            if (target == null || target == owner || target.IsDestroyed || !hitBounties.Add(target))
                continue;

            Vector3 direction = target.transform.position - transform.position;
            target.ApplyImpact(
                explosionDamage,
                gameObject,
                hit.ClosestPoint(transform.position),
                direction,
                -1f,
                killContext.Instigator,
                BountyKillCause.Explosion
            );
        }

        owner.SetCollidersEnabled(false);
        owner.SetVisualColor(warningColor);
        visualSequence?.Kill();
        visualSequence = DOTween.Sequence();
        visualSequence.Append(
            transform.DOScale(
                owner.ConfiguredScale * Mathf.Max(1.5f, explosionRadius * 1.25f),
                explosionVisualDuration
            ).SetEase(Ease.OutQuad)
        );
        visualSequence.SetUpdate(true);
        visualSequence.OnComplete(() => owner.ReleaseNow());
    }

    private void BeginPostDeathFeedback()
    {
        visualSequence?.Kill();
        visualSequence = DOTween.Sequence();
        visualSequence.AppendInterval(0.13f);
        visualSequence.AppendCallback(() => owner.SetVisualColor(postDeathColor));
        visualSequence.AppendInterval(0.1f);
        visualSequence.Append(
            transform.DOScale(owner.ConfiguredScale * 1.12f, 0.16f)
                .SetEase(Ease.InOutSine)
                .SetLoops(-1, LoopType.Yoyo)
        );
    }

    private float ResolveLaunchSpeed(BountyKillContext context)
    {
        if (context.Instigator == null)
            return launchSpeed;

        CarController sourceCar = context.Instigator.GetComponentInParent<CarController>();
        return sourceCar != null
            ? Mathf.Max(0f, sourceCar.CurrentSpeed * vehicleSpeedMultiplier)
            : launchSpeed;
    }

    private static Vector3 Flatten(Vector3 direction)
    {
        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.zero;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.25f, 0.05f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, explosionRadius);
    }
#endif
}
