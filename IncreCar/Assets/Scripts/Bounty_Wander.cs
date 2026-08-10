using UnityEngine;

public sealed class Bounty_Wander : BountyMovement
{
    [SerializeField, Min(0f)] private float moveSpeed = 1.2f;
    [SerializeField, Min(0.05f)] private float moveDuration = 2.5f;
    [SerializeField, Min(0.05f)] private float stopDuration = 1.5f;

    private bool isMoving;
    private float stateTimer;

    protected override void ResetMovement()
    {
        BeginMove();
    }

    protected override void TickMovement(float deltaTime)
    {
        stateTimer -= deltaTime;

        if (stateTimer <= 0f)
        {
            if (isMoving)
                BeginStop();
            else
                BeginMove();
        }

        SetPlanarVelocity(isMoving ? moveDirection * moveSpeed : Vector3.zero);
    }

    private void BeginMove()
    {
        isMoving = true;
        stateTimer = moveDuration;
        moveDirection = RandomPlanarDirection();
    }

    private void BeginStop()
    {
        isMoving = false;
        stateTimer = stopDuration;
        SetPlanarVelocity(Vector3.zero);
    }
}
