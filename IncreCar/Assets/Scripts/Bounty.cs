using System;
using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

[RequireComponent(typeof(Health))]
[RequireComponent(typeof(Collider))]
[RequireComponent(typeof(Rigidbody))]
public class Bounty : MonoBehaviour
{
    private static readonly List<Bounty> ActiveBounties = new();
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");
    private static readonly int BaseColorProperty = Shader.PropertyToID("_BaseColor");

    private Health health;
    private Poolable poolable;
    private Collider hitCollider;
    private Collider[] bountyColliders;
    private Renderer[] bountyRenderers;
    private Color[] rendererBaseColors;
    private int[] rendererColorProperties;
    private MaterialPropertyBlock materialPropertyBlock;
    private Rigidbody body;
    private BountyDeathBehaviour deathBehaviour;

    [SerializeField] private int tier;
    [SerializeField] private int reward;
    [SerializeField, Min(0f)] private float deathVisualDuration = 10f;
    [SerializeField, Min(0f)] private float forwardImpulse = 18f;
    [SerializeField, Min(0f)] private float upwardImpulse = 9f;
    [SerializeField, Min(0f)] private float spinImpulse = 4f;
    [SerializeField, Min(1f)] private float deathCollisionScale = 1.12f;
    [SerializeField] private Color hitFlashColor = Color.white;
    [SerializeField, Min(0.01f)] private float hitFlashDuration = 0.12f;

    private bool rewardGranted;
    private GameObject lastAttacker;
    private GameObject lastInstigator;
    private BountyKillCause lastKillCause;
    private Vector3 lastHitDirection;
    private Vector3 configuredScale = Vector3.one;
    private Coroutine releaseRoutine;
    private Tween collisionScaleTween;
    private Tween hitFlashTween;
    private bool deathScalePulsePlayed;
    private float deathPulseScaleMultiplier;
    private float rewardMultiplier = 1f;
    private int grantedReward;
    private bool collidesWithOtherBounties;
    private readonly List<Collider> ignoredVehicleColliders = new();

    public int Tier => tier;
    public int Reward => reward;
    public int GrantedReward => grantedReward;
    public bool IsDestroyed => health == null || health.IsDead;
    public bool IsDeathVisualActive => rewardGranted && gameObject.activeSelf;
    public float DeathVisualDuration => deathVisualDuration;
    public float DeathPulseScaleMultiplier => deathPulseScaleMultiplier;
    public int HitFlashCount { get; private set; }
    public Vector3 ConfiguredScale => configuredScale;
    public BountyDeathBehaviour DeathBehaviour => deathBehaviour;

    public static event Action<Bounty, int> OnRewardGranted;
    public static event Action<BountyKillContext> OnBountyKilled;

    private void Awake()
    {
        health = GetComponent<Health>();
        poolable = GetComponent<Poolable>();
        hitCollider = GetComponent<Collider>();
        bountyColliders = GetComponentsInChildren<Collider>(true);
        CacheRendererColors();
        body = GetComponent<Rigidbody>();
        deathBehaviour = GetComponent<BountyDeathBehaviour>();
        configuredScale = transform.localScale;
    }

    private void OnEnable()
    {
        if (health == null)
            health = GetComponent<Health>();

        KillCollisionTween();
        KillHitFlashTween();
        ApplyHitFlash(0f);
        SetCollidersEnabled(true);
        transform.localScale = configuredScale;
        RestoreVehicleCollisions();
        IgnoreOtherBountyCollisions();
        ResetVisualPhysics();
        rewardGranted = false;
        deathScalePulsePlayed = false;
        deathPulseScaleMultiplier = deathCollisionScale;
        rewardMultiplier = 1f;
        grantedReward = 0;
        collidesWithOtherBounties = false;
        HitFlashCount = 0;
        lastAttacker = null;
        lastInstigator = null;
        lastKillCause = BountyKillCause.Other;
        lastHitDirection = transform.forward;
        releaseRoutine = null;
        deathBehaviour?.ResetForPool();
        health.ResetHealth();
        health.OnDamaged += HandleDamaged;
        health.OnDied += HandleDied;
    }

    private void OnDisable()
    {
        ActiveBounties.Remove(this);

        if (health != null)
        {
            health.OnDamaged -= HandleDamaged;
            health.OnDied -= HandleDied;
        }

        KillCollisionTween();
        KillHitFlashTween();
        ApplyHitFlash(0f);
        deathBehaviour?.ForceStop();
        transform.localScale = configuredScale;
        RestoreVehicleCollisions();
        ResetVisualPhysics();
        releaseRoutine = null;
    }

    public void Configure(int bountyTier, float durability, int moneyReward, float scale)
    {
        tier = Mathf.Max(0, bountyTier);
        reward = Mathf.Max(0, moneyReward);
        configuredScale = Vector3.one * Mathf.Max(0.1f, scale);
        transform.localScale = configuredScale;

        if (health == null)
            health = GetComponent<Health>();

        health.Configure(durability);
    }

    public void SetRewardMultiplier(float multiplier)
    {
        rewardMultiplier = Mathf.Max(0.01f, multiplier);
    }

    public bool ApplyImpact(
        float damage,
        GameObject attacker,
        Vector3 hitPoint,
        Vector3 hitDirection,
        float destroyedScaleMultiplier = -1f,
        GameObject instigator = null,
        BountyKillCause killCause = BountyKillCause.Collision)
    {
        if (health == null || health.IsDead)
            return true;

        lastAttacker = attacker;
        lastInstigator = instigator != null ? instigator : attacker;
        lastKillCause = killCause;
        lastHitDirection = FlattenDirection(hitDirection);
        deathPulseScaleMultiplier = destroyedScaleMultiplier >= 1f
            ? destroyedScaleMultiplier
            : deathCollisionScale;

        health.TakeDamage(new DamageInfo
        {
            amount = Mathf.Max(0f, damage),
            attacker = attacker,
            hitPoint = hitPoint,
            hitDirection = hitDirection,
            knockbackPower = 0f
        });

        return health.IsDead;
    }

    private void HandleDied()
    {
        if (rewardGranted)
            return;

        rewardGranted = true;
        grantedReward = Mathf.Max(0, Mathf.RoundToInt(reward * rewardMultiplier));

        if (PlayerProgress.Instance != null)
            PlayerProgress.Instance.AddGold(grantedReward);

        BountyKillContext killContext = new(
            this,
            lastAttacker,
            lastInstigator,
            transform.position,
            grantedReward,
            lastKillCause
        );

        OnRewardGranted?.Invoke(this, grantedReward);
        OnBountyKilled?.Invoke(killContext);
        IgnoreVehicleCollisions(lastInstigator);
        PulseDeathLaunch();

        if (deathBehaviour != null && deathBehaviour.enabled)
        {
            deathBehaviour.BeginDeath(this, killContext, lastHitDirection);
            return;
        }

        LaunchDeathVisual();

        if (releaseRoutine != null)
            StopCoroutine(releaseRoutine);

        releaseRoutine = StartCoroutine(ReleaseAfterDeathVisual());
    }

    private void HandleDamaged(DamageInfo damageInfo)
    {
        if (damageInfo.amount <= 0f)
            return;

        HitFlashCount++;
        KillHitFlashTween();
        ApplyHitFlash(1f);

        float flashAmount = 1f;
        hitFlashTween = DOTween.To(
                () => flashAmount,
                value =>
                {
                    flashAmount = value;
                    ApplyHitFlash(value);
                },
                0f,
                hitFlashDuration
            )
            .SetEase(Ease.OutQuad)
            .OnComplete(() => hitFlashTween = null);
    }

    private void LaunchDeathVisual()
    {
        if (body == null)
            body = GetComponent<Rigidbody>();

        if (hitCollider == null)
            hitCollider = GetComponent<Collider>();

        body.isKinematic = false;
        body.constraints = RigidbodyConstraints.None;
        body.useGravity = true;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.AddForce(
            lastHitDirection * forwardImpulse + Vector3.up * upwardImpulse,
            ForceMode.Impulse
        );
        body.AddTorque(UnityEngine.Random.onUnitSphere * spinImpulse, ForceMode.Impulse);
    }

    private void PulseDeathLaunch()
    {
        if (deathScalePulsePlayed)
            return;

        deathScalePulsePlayed = true;
        KillCollisionTween();
        transform.localScale = configuredScale;

        Sequence sequence = DOTween.Sequence();
        sequence.Append(
            transform.DOScale(configuredScale * deathPulseScaleMultiplier, 0.07f)
                .SetEase(Ease.OutQuad)
        );
        sequence.Append(
            transform.DOScale(configuredScale, 0.14f)
                .SetEase(Ease.OutBack)
        );
        collisionScaleTween = sequence;
    }

    private IEnumerator ReleaseAfterDeathVisual()
    {
        yield return new WaitForSecondsRealtime(deathVisualDuration);
        releaseRoutine = null;

        ReleaseNow();
    }

    public void PrepareCustomDeathPhysics()
    {
        if (body == null)
            body = GetComponent<Rigidbody>();

        body.isKinematic = false;
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }

    public void EnableOtherBountyCollisions()
    {
        collidesWithOtherBounties = true;

        if (bountyColliders == null || bountyColliders.Length == 0)
            bountyColliders = GetComponentsInChildren<Collider>(true);

        for (int i = ActiveBounties.Count - 1; i >= 0; i--)
        {
            Bounty otherBounty = ActiveBounties[i];

            if (otherBounty == null || !otherBounty.isActiveAndEnabled)
            {
                ActiveBounties.RemoveAt(i);
                continue;
            }

            if (otherBounty == this)
                continue;

            Collider[] otherColliders = otherBounty.bountyColliders;

            if (otherColliders == null || otherColliders.Length == 0)
                otherColliders = otherBounty.GetComponentsInChildren<Collider>(true);

            foreach (Collider ownCollider in bountyColliders)
            {
                if (ownCollider == null)
                    continue;

                foreach (Collider otherCollider in otherColliders)
                {
                    if (otherCollider != null && otherCollider != ownCollider)
                        Physics.IgnoreCollision(ownCollider, otherCollider, false);
                }
            }
        }
    }

    public void SetCollidersEnabled(bool enabledState)
    {
        if (bountyColliders == null || bountyColliders.Length == 0)
            bountyColliders = GetComponentsInChildren<Collider>(true);

        foreach (Collider bountyCollider in bountyColliders)
            if (bountyCollider != null)
                bountyCollider.enabled = enabledState;
    }

    public void SetVisualColor(Color color)
    {
        if (bountyRenderers == null || rendererColorProperties == null)
            CacheRendererColors();

        for (int i = 0; i < bountyRenderers.Length; i++)
        {
            Renderer targetRenderer = bountyRenderers[i];
            int property = rendererColorProperties[i];

            if (targetRenderer == null || property < 0)
                continue;

            materialPropertyBlock.Clear();
            targetRenderer.GetPropertyBlock(materialPropertyBlock);
            materialPropertyBlock.SetColor(property, color);
            targetRenderer.SetPropertyBlock(materialPropertyBlock);
        }
    }

    public void RestoreVisualColor()
    {
        ApplyHitFlash(0f);
    }

    public void ReleaseNow()
    {
        if (releaseRoutine != null)
        {
            StopCoroutine(releaseRoutine);
            releaseRoutine = null;
        }

        deathBehaviour?.ForceStop();

        if (poolable == null)
            poolable = GetComponent<Poolable>();

        if (poolable != null)
            poolable.ReleaseObject();
        else
            Destroy(gameObject);
    }

    private void IgnoreVehicleCollisions(GameObject attacker)
    {
        if (attacker == null || hitCollider == null)
            return;

        Collider[] vehicleColliders = attacker.GetComponentsInChildren<Collider>();

        foreach (Collider vehicleCollider in vehicleColliders)
        {
            if (vehicleCollider == null || vehicleCollider == hitCollider)
                continue;

            Physics.IgnoreCollision(hitCollider, vehicleCollider, true);
            ignoredVehicleColliders.Add(vehicleCollider);
        }
    }

    private void RestoreVehicleCollisions()
    {
        if (hitCollider != null)
        {
            foreach (Collider vehicleCollider in ignoredVehicleColliders)
            {
                if (vehicleCollider != null)
                    Physics.IgnoreCollision(hitCollider, vehicleCollider, false);
            }
        }

        ignoredVehicleColliders.Clear();
    }

    private void IgnoreOtherBountyCollisions()
    {
        if (bountyColliders == null || bountyColliders.Length == 0)
            bountyColliders = GetComponentsInChildren<Collider>(true);

        for (int i = ActiveBounties.Count - 1; i >= 0; i--)
        {
            Bounty otherBounty = ActiveBounties[i];

            if (otherBounty == null || !otherBounty.isActiveAndEnabled)
            {
                ActiveBounties.RemoveAt(i);
                continue;
            }

            Collider[] otherColliders = otherBounty.bountyColliders;

            if (otherColliders == null || otherColliders.Length == 0)
                otherColliders = otherBounty.GetComponentsInChildren<Collider>(true);

            foreach (Collider ownCollider in bountyColliders)
            {
                if (ownCollider == null)
                    continue;

                foreach (Collider otherCollider in otherColliders)
                {
                    if (otherCollider != null && otherCollider != ownCollider)
                    {
                        bool shouldIgnore = !collidesWithOtherBounties &&
                                            !otherBounty.collidesWithOtherBounties;
                        Physics.IgnoreCollision(ownCollider, otherCollider, shouldIgnore);
                    }
                }
            }
        }

        if (!ActiveBounties.Contains(this))
            ActiveBounties.Add(this);
    }

    private void ResetVisualPhysics()
    {
        if (body == null)
            body = GetComponent<Rigidbody>();

        if (body == null)
            return;

        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.useGravity = false;
        body.isKinematic = false;
        body.constraints = RigidbodyConstraints.FreezeAll;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
    }

    private void KillCollisionTween()
    {
        if (collisionScaleTween != null && collisionScaleTween.IsActive())
            collisionScaleTween.Kill();

        collisionScaleTween = null;
    }

    private void CacheRendererColors()
    {
        bountyRenderers = GetComponentsInChildren<Renderer>(true);
        rendererBaseColors = new Color[bountyRenderers.Length];
        rendererColorProperties = new int[bountyRenderers.Length];
        materialPropertyBlock = new MaterialPropertyBlock();

        for (int i = 0; i < bountyRenderers.Length; i++)
        {
            Material material = bountyRenderers[i] != null ? bountyRenderers[i].sharedMaterial : null;
            int property = material != null && material.HasProperty(BaseColorProperty)
                ? BaseColorProperty
                : material != null && material.HasProperty(ColorProperty)
                    ? ColorProperty
                    : -1;

            rendererColorProperties[i] = property;
            rendererBaseColors[i] = property >= 0 ? material.GetColor(property) : Color.white;
        }
    }

    private void ApplyHitFlash(float amount)
    {
        if (bountyRenderers == null || rendererBaseColors == null || rendererColorProperties == null)
            CacheRendererColors();

        amount = Mathf.Clamp01(amount);

        for (int i = 0; i < bountyRenderers.Length; i++)
        {
            Renderer targetRenderer = bountyRenderers[i];
            int property = rendererColorProperties[i];

            if (targetRenderer == null || property < 0)
                continue;

            materialPropertyBlock.Clear();
            targetRenderer.GetPropertyBlock(materialPropertyBlock);
            materialPropertyBlock.SetColor(property, Color.Lerp(rendererBaseColors[i], hitFlashColor, amount));
            targetRenderer.SetPropertyBlock(materialPropertyBlock);
        }
    }

    private void KillHitFlashTween()
    {
        if (hitFlashTween != null && hitFlashTween.IsActive())
            hitFlashTween.Kill();

        hitFlashTween = null;
    }

    private Vector3 FlattenDirection(Vector3 direction)
    {
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
            direction = transform.forward;

        direction.y = 0f;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector3.forward;
    }
}
