using System;
using System.Collections.Generic;
using UnityEngine;

public class IncreCarSpawner : MonoBehaviour
{
    [Serializable]
    public class TierConfig
    {
        public string poolKey;
        [Min(0)] public int tier;
        [Min(0f)] public float baseWeight;

        public TierConfig(string poolKey, int tier, float baseWeight)
        {
            this.poolKey = poolKey;
            this.tier = tier;
            this.baseWeight = baseWeight;
        }
    }

    private readonly List<TierConfig> tiers = new();
    private readonly List<GameObject> spawnedObjects = new();

    private PoolManager poolManager;
    private RunController runController;
    private Transform spawnParent;
    private Transform car;
    private IncreCarMapDefinition currentMap;
    private float spawnInterval = 1f;
    private float highTierBoost;
    private float spawnTimer;
    private bool spawning;

    public int TrackedObjectCount => spawnedObjects.Count;

    public void Configure(
        PoolManager pool,
        RunController run,
        Transform parent,
        Transform carTransform)
    {
        poolManager = pool;
        runController = run;
        spawnParent = parent;
        car = carTransform;
    }

    public void SetMap(IncreCarMapDefinition mapDefinition)
    {
        currentMap = mapDefinition;

        tiers.Clear();

        if (currentMap == null)
            return;

        foreach (BountySpawnDefinition spawnDefinition in currentMap.EnumerateBounties())
            tiers.Add(new TierConfig(spawnDefinition.PoolKey, spawnDefinition.Tier, spawnDefinition.Weight));
    }

    private void Update()
    {
        if (!spawning || runController == null || !runController.IsRunning)
            return;

        spawnTimer += Time.deltaTime;

        while (spawnTimer >= spawnInterval)
        {
            spawnTimer -= spawnInterval;
            SpawnOne();
        }
    }

    public void BeginRun(float interval, float rarityBoost)
    {
        ClearArena();
        spawnInterval = Mathf.Max(0.15f, interval);
        highTierBoost = Mathf.Clamp01(rarityBoost);
        spawnTimer = 0f;
        spawning = true;

        for (int i = 0; i < 8; i++)
            SpawnOne();
    }

    public void StopRun()
    {
        spawning = false;
        ClearArena();
    }

    public void ClearArena()
    {
        for (int i = spawnedObjects.Count - 1; i >= 0; i--)
        {
            GameObject spawnedObject = spawnedObjects[i];

            if (spawnedObject == null || !spawnedObject.activeSelf)
                continue;

            poolManager.Release(spawnedObject);
        }

        spawnedObjects.Clear();
    }

    private void SpawnOne()
    {
        PruneInactiveObjects();

        if (CountGameplayObjects() >= 45 || tiers.Count == 0 || poolManager == null || currentMap == null)
            return;

        TierConfig tier = PickTier();

        if (tier == null || !poolManager.TryGetGO(tier.poolKey, out GameObject spawnedObject))
            return;

        spawnedObject.transform.SetParent(spawnParent, true);
        Vector3 spawnPosition = FindSpawnPosition(spawnedObject.transform.localScale.y * 0.5f);
        Quaternion spawnRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
        Rigidbody spawnedBody = spawnedObject.GetComponent<Rigidbody>();
        Bounty bounty = spawnedObject.GetComponent<Bounty>();
        BountyMovement movement = spawnedObject.GetComponent<BountyMovement>();

        if (bounty != null)
            bounty.SetRewardMultiplier(currentMap.RewardMultiplier);

        if (movement != null)
            movement.SetArena(currentMap);

        if (spawnedBody != null)
        {
            spawnedBody.constraints = RigidbodyConstraints.None;
            spawnedBody.velocity = Vector3.zero;
            spawnedBody.angularVelocity = Vector3.zero;
            spawnedBody.isKinematic = true;
            spawnedObject.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
            spawnedBody.position = spawnPosition;
            spawnedBody.rotation = spawnRotation;
        }
        else
        {
            spawnedObject.transform.SetPositionAndRotation(spawnPosition, spawnRotation);
        }

        Physics.SyncTransforms();

        spawnedObjects.Add(spawnedObject);
    }

    private TierConfig PickTier()
    {
        float tier0Base = GetTierWeight(0);
        float tier1Base = GetTierWeight(1);
        float tier2Base = GetTierWeight(2);
        float tier0Adjusted = Mathf.Max(0.05f, tier0Base - highTierBoost);
        float tier1Adjusted = tier1Base + highTierBoost * 0.65f;
        float tier2Adjusted = tier2Base + highTierBoost * 0.35f;
        float total = 0f;

        foreach (TierConfig config in tiers)
            total += GetAdjustedWeight(config, tier0Base, tier1Base, tier2Base, tier0Adjusted, tier1Adjusted, tier2Adjusted);

        if (total <= 0f)
            return tiers[0];

        float roll = UnityEngine.Random.value * total;

        foreach (TierConfig config in tiers)
        {
            float weight = GetAdjustedWeight(config, tier0Base, tier1Base, tier2Base, tier0Adjusted, tier1Adjusted, tier2Adjusted);

            if (roll < weight)
                return config;

            roll -= weight;
        }

        return tiers[tiers.Count - 1];
    }

    private float GetTierWeight(int tier)
    {
        float total = 0f;

        foreach (TierConfig config in tiers)
        {
            if (config.tier == tier)
                total += Mathf.Max(0f, config.baseWeight);
        }

        return total;
    }

    private static float GetAdjustedWeight(
        TierConfig config,
        float tier0Base,
        float tier1Base,
        float tier2Base,
        float tier0Adjusted,
        float tier1Adjusted,
        float tier2Adjusted)
    {
        float baseTotal;
        float adjustedTotal;

        switch (config.tier)
        {
            case 0:
                baseTotal = tier0Base;
                adjustedTotal = tier0Adjusted;
                break;
            case 1:
                baseTotal = tier1Base;
                adjustedTotal = tier1Adjusted;
                break;
            case 2:
                baseTotal = tier2Base;
                adjustedTotal = tier2Adjusted;
                break;
            default:
                return Mathf.Max(0f, config.baseWeight);
        }

        return baseTotal > 0f
            ? Mathf.Max(0f, config.baseWeight) * adjustedTotal / baseTotal
            : 0f;
    }

    private Vector3 FindSpawnPosition(float halfHeight)
    {
        Vector3 position = Vector3.zero;

        for (int attempt = 0; attempt < 12; attempt++)
        {
            position = currentMap != null
                ? currentMap.GetRandomSpawnPosition(halfHeight, 1f)
                : new Vector3(0f, halfHeight, 0f);

            if (car == null || (position - car.position).sqrMagnitude > 9f)
                break;
        }

        return position;
    }

    private void PruneInactiveObjects()
    {
        spawnedObjects.RemoveAll(item => item == null || !item.activeSelf);
    }

    private int CountGameplayObjects()
    {
        int count = 0;

        foreach (GameObject spawnedObject in spawnedObjects)
        {
            if (spawnedObject == null || !spawnedObject.activeSelf)
                continue;

            Bounty breakable = spawnedObject.GetComponent<Bounty>();

            if (breakable == null || !breakable.IsDeathVisualActive)
                count++;
        }

        return count;
    }
}
