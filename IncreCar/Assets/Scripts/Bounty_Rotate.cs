using UnityEngine;

public sealed class Bounty_Rotate : BountyMovement
{
    [SerializeField, Min(0f)] private float moveSpeed = 1.8f;
    [SerializeField] private float circleTurnSpeed = 55f;
    [SerializeField, Min(0.05f)] private float straightInterval = 4f;
    [SerializeField, Min(0.05f)] private float straightDuration = 1.2f;

    private bool movingStraight;
    private float modeTimer;

    protected override void ResetMovement()
    {
        moveDirection = RandomPlanarDirection();
        movingStraight = false;
        modeTimer = straightInterval;
    }

    protected override void TickMovement(float deltaTime)
    {
        modeTimer -= deltaTime;

        if (movingStraight)
        {
            if (modeTimer <= 0f)
            {
                movingStraight = false;
                modeTimer = straightInterval;
            }
        }
        else
        {
            moveDirection = Quaternion.AngleAxis(circleTurnSpeed * deltaTime, Vector3.up) * moveDirection;
            moveDirection = FlattenDirection(moveDirection);

            if (modeTimer <= 0f)
            {
                movingStraight = true;
                modeTimer = straightDuration;
            }
        }

        SetPlanarVelocity(moveDirection * moveSpeed);
    }
}
