using System;
using System.Collections.Generic;
using UnityEngine;

public enum IncreCarMapShape
{
    Square,
    Circle
}

public enum BountyArchetype
{
    Stop,
    Wander,
    Rotate,
    PostDeathExploder
}

[Serializable]
public sealed class BountySpawnDefinition
{
    [SerializeField] private BountyArchetype archetype;
    [SerializeField, Range(0, 2)] private int tier;
    [SerializeField, Min(0f)] private float weight = 1f;

    public BountyArchetype Archetype => archetype;
    public int Tier => Mathf.Clamp(tier, 0, 2);
    public float Weight => Mathf.Max(0f, weight);
    public string PoolKey => $"bounty_{GetPoolName(archetype)}_tier_{Tier}";

    public string DisplayName => archetype switch
    {
        BountyArchetype.Stop => "Stop",
        BountyArchetype.Wander => "Wander",
        BountyArchetype.Rotate => "Rotate",
        BountyArchetype.PostDeathExploder => "Blast Runner",
        _ => archetype.ToString()
    };

    public BountySpawnDefinition(BountyArchetype bountyArchetype, int bountyTier, float spawnWeight)
    {
        archetype = bountyArchetype;
        tier = Mathf.Clamp(bountyTier, 0, 2);
        weight = Mathf.Max(0f, spawnWeight);
    }

    private static string GetPoolName(BountyArchetype value)
    {
        return value switch
        {
            BountyArchetype.Stop => "stop",
            BountyArchetype.Wander => "wander",
            BountyArchetype.Rotate => "rotate",
            BountyArchetype.PostDeathExploder => "exploder",
            _ => "stop"
        };
    }
}

[CreateAssetMenu(menuName = "IncreCar/Map Definition", fileName = "IncreCarMap")]
public sealed class IncreCarMapDefinition : ScriptableObject
{
    [Header("Identity")]
    [SerializeField] private string id;
    [SerializeField] private string displayName;
    [SerializeField, TextArea] private string description;
    [SerializeField] private int sortOrder;

    [Header("Arena")]
    [SerializeField] private GameObject mapPrefab;
    [SerializeField] private IncreCarMapShape shape = IncreCarMapShape.Square;
    [SerializeField] private Vector3 carStartPosition = Vector3.zero;
    [SerializeField] private float carStartYaw;
    [SerializeField] private Vector2 squareSize = new(20f, 20f);
    [SerializeField, Min(3f)] private float circleRadius = 10f;
    [SerializeField, Min(8)] private int circleWallSegments = 40;
    [SerializeField, Min(0.25f)] private float wallThickness = 1.5f;
    [SerializeField, Range(0f, 0.75f)] private float circularCenterReflectionBias = 0.18f;
    [SerializeField] private Color floorColor = new(0.25f, 0.23f, 0.45f);
    [SerializeField] private Color wallColor = new(0.85f, 0.95f, 0.97f);

    [Header("Progression")]
    [SerializeField] private string requiredPreviousMapId;
    [SerializeField, Min(0)] private int unlockRequiredRunEarnings;
    [SerializeField, Min(0.01f)] private float rewardMultiplier = 1f;

    [Header("Bounties")]
    [SerializeField] private List<BountySpawnDefinition> defaultBounties = new();
    [SerializeField] private List<BountySpawnDefinition> specialBounties = new();
    [SerializeField, Min(0)] private int externalSpecialBountySlots = 1;

    public string Id => id;
    public string DisplayName => displayName;
    public string Description => description;
    public int SortOrder => sortOrder;
    public GameObject MapPrefab => mapPrefab;
    public IncreCarMapShape Shape => shape;
    public Vector3 CarStartPosition => carStartPosition;
    public float CarStartYaw => carStartYaw;
    public Vector2 SquareSize => new(Mathf.Max(6f, squareSize.x), Mathf.Max(6f, squareSize.y));
    public float CircleRadius => Mathf.Max(3f, circleRadius);
    public int CircleWallSegments => Mathf.Max(8, circleWallSegments);
    public float WallThickness => Mathf.Max(0.25f, wallThickness);
    public float CircularCenterReflectionBias => Mathf.Clamp(circularCenterReflectionBias, 0f, 0.75f);
    public Color FloorColor => floorColor;
    public Color WallColor => wallColor;
    public string RequiredPreviousMapId => requiredPreviousMapId;
    public int UnlockRequiredRunEarnings => Mathf.Max(0, unlockRequiredRunEarnings);
    public float RewardMultiplier => Mathf.Max(0.01f, rewardMultiplier);
    public IReadOnlyList<BountySpawnDefinition> DefaultBounties => defaultBounties;
    public IReadOnlyList<BountySpawnDefinition> SpecialBounties => specialBounties;
    public int ExternalSpecialBountySlots => Mathf.Max(0, externalSpecialBountySlots);
    public bool IsFirstMap => string.IsNullOrWhiteSpace(requiredPreviousMapId);

    public IEnumerable<BountySpawnDefinition> EnumerateBounties()
    {
        foreach (BountySpawnDefinition definition in defaultBounties)
            if (definition != null)
                yield return definition;

        foreach (BountySpawnDefinition definition in specialBounties)
            if (definition != null)
                yield return definition;
    }

    public Vector3 GetRandomSpawnPosition(float y, float edgeMargin)
    {
        edgeMargin = Mathf.Max(0f, edgeMargin);

        if (shape == IncreCarMapShape.Circle)
        {
            float radius = Mathf.Max(0.5f, CircleRadius - WallThickness * 0.5f - edgeMargin);
            Vector2 point = UnityEngine.Random.insideUnitCircle * radius;
            return new Vector3(point.x, y, point.y);
        }

        Vector2 halfSize = SquareSize * 0.5f;
        float x = Mathf.Max(0.5f, halfSize.x - WallThickness * 0.5f - edgeMargin);
        float z = Mathf.Max(0.5f, halfSize.y - WallThickness * 0.5f - edgeMargin);
        return new Vector3(UnityEngine.Random.Range(-x, x), y, UnityEngine.Random.Range(-z, z));
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (string.IsNullOrWhiteSpace(id))
            id = name.Trim().ToLowerInvariant().Replace(' ', '_');

        squareSize.x = Mathf.Max(6f, squareSize.x);
        squareSize.y = Mathf.Max(6f, squareSize.y);
        circleRadius = Mathf.Max(3f, circleRadius);
        circleWallSegments = Mathf.Max(8, circleWallSegments);
        wallThickness = Mathf.Max(0.25f, wallThickness);
        rewardMultiplier = Mathf.Max(0.01f, rewardMultiplier);
    }
#endif
}
