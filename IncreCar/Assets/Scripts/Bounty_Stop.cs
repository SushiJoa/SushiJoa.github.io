using UnityEngine;

public sealed class Bounty_Stop : BountyMovement
{
    protected override RigidbodyConstraints AliveConstraints => RigidbodyConstraints.FreezeAll;

    protected override void ResetMovement()
    {
        moveDirection = Vector3.zero;
    }

    protected override void TickMovement(float deltaTime)
    {
        body.velocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
    }
}
