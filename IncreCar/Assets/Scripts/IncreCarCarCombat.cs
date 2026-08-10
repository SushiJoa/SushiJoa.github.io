using DG.Tweening;
using UnityEngine;

public class IncreCarCarCombat : MonoBehaviour
{
    private CarController car;
    private float baseMaxSpeed;
    private Vector3 baseScale;
    private Vector3 appliedScale;
    private float upgradedCollisionDamage = 2f;
    private float upgradedMaxSpeed;
    private float turboSpeedMultiplier = 1f;
    private float turboDamageMultiplier = 1f;
    private bool configured;
    private Tween scaleTween;

    [SerializeField, Min(1f)] private float destroyedPulseScale = 1.06f;
    [SerializeField, Min(1f)] private float blockedPulseScale = 1.14f;

    public float BountyDestroyedPulseScale => 1f + (Mathf.Max(1f, blockedPulseScale) - 1f) * 2f;
    public float CurrentCollisionDamage => upgradedCollisionDamage * turboDamageMultiplier;
    public float UpgradedCollisionDamage => upgradedCollisionDamage;
    public float UpgradedMaxSpeed => upgradedMaxSpeed;
    public bool IsTurboActive => turboSpeedMultiplier > 1f || turboDamageMultiplier > 1f;

    public void Configure(CarController targetCar)
    {
        if (configured)
            return;

        car = targetCar;
        baseMaxSpeed = car.MaxSpeed;
        upgradedMaxSpeed = baseMaxSpeed;
        baseScale = car.transform.localScale;
        appliedScale = baseScale;
        configured = true;
    }

    public void ApplyStats(float damage, float speedBonus, float sizeMultiplier)
    {
        upgradedCollisionDamage = Mathf.Max(0.01f, damage);
        upgradedMaxSpeed = Mathf.Max(0.1f, baseMaxSpeed + speedBonus);
        appliedScale = baseScale * Mathf.Max(0.25f, sizeMultiplier);
        RefreshRuntimeStats();
        KillScaleTween();
        car.transform.localScale = appliedScale;
    }

    public void SetTurboModifiers(bool active, float speedMultiplier, float damageMultiplier)
    {
        turboSpeedMultiplier = active ? Mathf.Max(1f, speedMultiplier) : 1f;
        turboDamageMultiplier = active ? Mathf.Max(1f, damageMultiplier) : 1f;
        RefreshRuntimeStats();
    }

    public void ResetForRun()
    {
        KillScaleTween();
        car.transform.localScale = appliedScale;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount == 0)
            return;

        Bounty breakable = collision.collider.GetComponentInParent<Bounty>();

        if (breakable == null)
        {
            if (collision.collider.CompareTag(car.WallTag))
                PulseScale(blockedPulseScale);

            return;
        }

        ContactPoint contact = collision.GetContact(0);
        bool destroyed = breakable.ApplyImpact(
            CurrentCollisionDamage,
            gameObject,
            contact.point,
            car.MovementDirection,
            BountyDestroyedPulseScale
        );

        PulseScale(destroyed ? destroyedPulseScale : blockedPulseScale);

        if (!destroyed)
            car.ReflectFromSurface(contact.normal);
    }

    private void OnDisable()
    {
        KillScaleTween();

        if (configured && car != null)
            car.transform.localScale = appliedScale;
    }

    private void PulseScale(float multiplier)
    {
        KillScaleTween();
        car.transform.localScale = appliedScale;

        Sequence sequence = DOTween.Sequence();
        sequence.Append(
            car.transform.DOScale(appliedScale * multiplier, 0.07f)
                .SetEase(Ease.OutQuad)
        );
        sequence.Append(
            car.transform.DOScale(appliedScale, 0.13f)
                .SetEase(Ease.OutBack)
        );
        scaleTween = sequence;
    }

    private void KillScaleTween()
    {
        if (scaleTween != null && scaleTween.IsActive())
            scaleTween.Kill();

        scaleTween = null;
    }

    private void RefreshRuntimeStats()
    {
        if (car != null)
            car.MaxSpeed = Mathf.Max(0.1f, upgradedMaxSpeed * turboSpeedMultiplier);
    }
}
