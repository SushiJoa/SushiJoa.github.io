using UnityEngine;

public abstract class BountyDeathBehaviour : MonoBehaviour
{
    public abstract void BeginDeath(
        Bounty bounty,
        BountyKillContext killContext,
        Vector3 launchDirection);

    public virtual void ResetForPool() { }
    public virtual void ForceStop() { }
}
