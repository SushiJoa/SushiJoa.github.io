using UnityEngine;

public enum BountyKillCause
{
    Collision,
    Explosion,
    Other
}

public readonly struct BountyKillContext
{
    public Bounty Bounty { get; }
    public GameObject Source { get; }
    public GameObject Instigator { get; }
    public Vector3 Position { get; }
    public int Reward { get; }
    public BountyKillCause Cause { get; }

    public BountyKillContext(
        Bounty bounty,
        GameObject source,
        GameObject instigator,
        Vector3 position,
        int reward,
        BountyKillCause cause)
    {
        Bounty = bounty;
        Source = source;
        Instigator = instigator;
        Position = position;
        Reward = reward;
        Cause = cause;
    }
}
