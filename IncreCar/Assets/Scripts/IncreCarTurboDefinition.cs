using UnityEngine;

[CreateAssetMenu(menuName = "IncreCar/Turbo Definition", fileName = "IncreCarTurbo")]
public sealed class IncreCarTurboDefinition : ScriptableObject
{
    [SerializeField, Min(1)] private int baseKillsRequired = 8;
    [SerializeField, Min(0)] private int killsReducedPerLevel = 1;
    [SerializeField, Min(1)] private int minimumKillsRequired = 3;
    [SerializeField, Min(0.1f)] private float baseDuration = 3f;
    [SerializeField, Min(0f)] private float durationPerLevel = 0.4f;
    [SerializeField, Min(1f)] private float baseSpeedMultiplier = 1.65f;
    [SerializeField, Min(0f)] private float speedMultiplierPerLevel = 0.08f;
    [SerializeField, Min(1f)] private float baseDamageMultiplier = 1.8f;
    [SerializeField, Min(0f)] private float damageMultiplierPerLevel = 0.12f;

    public int GetKillsRequired(int level)
    {
        return Mathf.Max(
            Mathf.Max(1, minimumKillsRequired),
            Mathf.Max(1, baseKillsRequired) - Mathf.Max(0, level - 1) * Mathf.Max(0, killsReducedPerLevel)
        );
    }

    public float GetDuration(int level)
    {
        return Mathf.Max(0.1f, baseDuration + Mathf.Max(0, level - 1) * durationPerLevel);
    }

    public float GetSpeedMultiplier(int level)
    {
        return Mathf.Max(1f, baseSpeedMultiplier + Mathf.Max(0, level - 1) * speedMultiplierPerLevel);
    }

    public float GetDamageMultiplier(int level)
    {
        return Mathf.Max(1f, baseDamageMultiplier + Mathf.Max(0, level - 1) * damageMultiplierPerLevel);
    }
}
