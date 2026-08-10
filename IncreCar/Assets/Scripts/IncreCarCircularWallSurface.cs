using UnityEngine;

public sealed class IncreCarCircularWallSurface : MonoBehaviour
{
    [SerializeField] private Vector3 arenaCenter;
    [SerializeField, Range(0f, 0.75f)] private float centerDirectionBias = 0.18f;

    public float CenterDirectionBias => centerDirectionBias;

    public void Configure(Vector3 center, float bias)
    {
        arenaCenter = center;
        centerDirectionBias = Mathf.Clamp(bias, 0f, 0.75f);
    }

    public Vector3 AdjustReflectedDirection(Vector3 reflectedDirection, Vector3 hitPosition)
    {
        reflectedDirection.y = 0f;
        Vector3 centerDirection = arenaCenter - hitPosition;
        centerDirection.y = 0f;

        if (reflectedDirection.sqrMagnitude < 0.0001f || centerDirection.sqrMagnitude < 0.0001f)
            return reflectedDirection.normalized;

        return Vector3.Slerp(
            reflectedDirection.normalized,
            centerDirection.normalized,
            centerDirectionBias
        ).normalized;
    }
}
