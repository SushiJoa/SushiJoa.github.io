using System;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-500)]
public class IncreCarMvpBootstrap : MonoBehaviour
{
    private const string DamageId = "car_damage";
    private const string SpeedId = "car_speed";
    private const string SizeId = "car_size";
    private const string DurationId = "run_duration";
    private const string SpawnRateId = "spawn_rate";
    private const string RarityId = "spawn_rarity";
    private const string TurboId = "turbo_engine";
    private const float WebGlTrailAlphaScale = 0.5f;

    private readonly List<IncreCarMapDefinition> mapDefinitions = new();
    private CarController car;
    private IncreCarCarCombat carCombat;
    private PlayerProgress wallet;
    private UpgradeTreeManager upgradeTree;
    private RunController runController;
    private PoolManager poolManager;
    private IncreCarSpawner spawner;
    private IncreCarMvpUi ui;
    private IncreCarMapManager mapManager;
    private IncreCarMapSelectUi mapSelectUi;
    private IncreCarMapProgressRepository mapProgress;
    private IncreCarTurboController turboController;
    private IncreCarTurboDefinition turboDefinition;
    private UpgradeTreeDefinition treeDefinition;
    private Transform systemRoot;
    private Transform spawnRoot;
    private IncreCarMapDefinition currentMap;
    private int runStartMoney;
    private bool runControllerHasStarted;

    public IReadOnlyList<IncreCarMapDefinition> MapDefinitions => mapDefinitions;
    public IncreCarMapDefinition CurrentMap => currentMap;
    public IncreCarMapProgressRepository MapProgress => mapProgress;
    public IncreCarTurboController TurboController => turboController;
    public IncreCarMapManager MapManager => mapManager;
    public IncreCarMapSelectUi MapSelectUi => mapSelectUi;

    private void Awake()
    {
        Time.timeScale = 1f;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 120;

        SpawnManager legacySpawner = GetComponent<SpawnManager>();

        if (legacySpawner != null)
            legacySpawner.enabled = false;

        car = FindObjectOfType<CarController>();

        if (car == null)
        {
            Debug.LogError("IncreCar MVP requires a CarController in the scene.", this);
            enabled = false;
            return;
        }

        ApplyPlatformTrailAppearance();

        carCombat = car.GetComponent<IncreCarCarCombat>();

        if (carCombat == null)
            carCombat = car.gameObject.AddComponent<IncreCarCarCombat>();

        carCombat.Configure(car);
        car.enabled = false;

        BuildCoreSystems();
        LoadMapDefinitions();
        BuildMapSystems();
        BuildTierPools();
        BuildSpawner();
        BuildUi();
        BuildTurbo();
        SubscribeEvents();
        ApplyUpgradeStats();

        runController.SetDuration(GetRunDuration());
        PrepareInitialMap();
    }

    private void ApplyPlatformTrailAppearance()
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        TrailRenderer[] trails = car.GetComponentsInChildren<TrailRenderer>(true);

        foreach (TrailRenderer trail in trails)
        {
            if (trail == null)
                continue;

            Gradient gradient = trail.colorGradient;
            GradientAlphaKey[] alphaKeys = gradient.alphaKeys;

            for (int i = 0; i < alphaKeys.Length; i++)
                alphaKeys[i].alpha = Mathf.Clamp01(alphaKeys[i].alpha * WebGlTrailAlphaScale);

            gradient.SetKeys(gradient.colorKeys, alphaKeys);
            trail.colorGradient = gradient;
        }
#endif
    }

    private void Update()
    {
        if (ui != null && car != null)
            ui.SetSpeed(car.CurrentSpeed, car.MaxSpeed);

        if (runController != null && runController.IsRunning && Input.GetKeyDown(KeyCode.Space))
            EndRunEarly();
    }

    public void EndRunEarly()
    {
        if (runController != null && runController.IsRunning)
            runController.CompleteRun();
    }

    public bool TryStartMap(string mapId)
    {
        IncreCarMapDefinition definition = mapDefinitions.Find(candidate => candidate.Id == mapId);

        if (definition == null || !mapProgress.IsUnlocked(definition))
            return false;

        StartMapRun(definition);
        return true;
    }

    public void ShowMapSelection()
    {
        OpenMapSelect();
    }

    private void OnDestroy()
    {
        if (wallet != null)
            wallet.OnGoldChanged -= HandleGoldChanged;

        if (upgradeTree != null)
            upgradeTree.OnNodePurchased -= HandleNodePurchased;

        if (runController != null)
        {
            runController.OnRunStarted -= HandleRunStarted;
            runController.OnTimeChanged -= HandleRunTimeChanged;
            runController.OnRunCompleted -= HandleRunCompleted;
        }

        if (turboController != null)
        {
            turboController.OnGaugeChanged -= HandleTurboGaugeChanged;
            turboController.OnTurboStateChanged -= HandleTurboStateChanged;
        }

        Bounty.OnRewardGranted -= HandleRewardGranted;

        if (treeDefinition != null)
            Destroy(treeDefinition);

        if (turboDefinition != null && turboDefinition.hideFlags == HideFlags.DontSave)
            Destroy(turboDefinition);
    }

    private void BuildCoreSystems()
    {
        GameObject rootObject = new GameObject("IncreCar MVP Systems");
        systemRoot = rootObject.transform;

        wallet = PlayerProgress.Instance;

        if (wallet == null)
            wallet = rootObject.AddComponent<PlayerProgress>();

        treeDefinition = BuildTreeDefinition();
        upgradeTree = rootObject.AddComponent<UpgradeTreeManager>();
        upgradeTree.Configure(treeDefinition, wallet, "IncreCar.UpgradeTree");

        poolManager = rootObject.AddComponent<PoolManager>();
        runController = rootObject.AddComponent<RunController>();
        runController.enabled = false;

        GameObject existingSpawnRoot = GameObject.Find("Spawns");
        spawnRoot = existingSpawnRoot != null
            ? existingSpawnRoot.transform
            : new GameObject("Spawns").transform;
    }

    private void LoadMapDefinitions()
    {
        mapDefinitions.Clear();
        mapDefinitions.AddRange(Resources.LoadAll<IncreCarMapDefinition>(string.Empty));
        mapDefinitions.RemoveAll(definition => definition == null || string.IsNullOrWhiteSpace(definition.Id));
        mapDefinitions.Sort((left, right) => left.SortOrder.CompareTo(right.SortOrder));

        if (mapDefinitions.Count == 0)
        {
            Debug.LogError("IncreCar requires at least one IncreCarMapDefinition in a Resources folder.", this);
            enabled = false;
        }
    }

    private void BuildMapSystems()
    {
        mapProgress = new IncreCarMapProgressRepository(mapDefinitions);
        mapManager = systemRoot.gameObject.AddComponent<IncreCarMapManager>();
        mapManager.Configure(mapDefinitions);
    }

    private void PrepareInitialMap()
    {
        currentMap = mapDefinitions.Find(mapProgress.IsUnlocked);

        if (currentMap == null)
            return;

        mapManager.ActivateMap(currentMap);
        spawner.SetMap(currentMap);
        ui.SetMapName(currentMap.DisplayName);
        UpdateTurboUi();
        mapSelectUi.Show();
    }

    private void BuildTierPools()
    {
        Transform templateRoot = new GameObject("Bounty Templates").transform;
        templateRoot.SetParent(systemRoot, false);

        Color tier1Color = Color.white;
        Color tier2Color = new Color(0.18f, 0.7f, 1f);
        Color tier3Color = new Color(0.78f, 0.28f, 0.95f);

        RegisterTier(templateRoot, "bounty_stop_tier_0", "Bounty_Stop", typeof(Bounty_Stop), 0, 2f, 2, 0.85f, tier1Color, 6);
        RegisterTier(templateRoot, "bounty_wander_tier_0", "Bounty_Wander", typeof(Bounty_Wander), 0, 2f, 2, 0.85f, tier1Color, 6);
        RegisterTier(templateRoot, "bounty_rotate_tier_0", "Bounty_Rotate", typeof(Bounty_Rotate), 0, 2f, 2, 0.85f, tier1Color, 4);

        RegisterTier(templateRoot, "bounty_stop_tier_1", "Bounty_Stop", typeof(Bounty_Stop), 1, 6f, 8, 1.05f, tier2Color, 4);
        RegisterTier(templateRoot, "bounty_wander_tier_1", "Bounty_Wander", typeof(Bounty_Wander), 1, 6f, 8, 1.05f, tier2Color, 4);
        RegisterTier(templateRoot, "bounty_rotate_tier_1", "Bounty_Rotate", typeof(Bounty_Rotate), 1, 6f, 8, 1.05f, tier2Color, 4);

        RegisterTier(templateRoot, "bounty_stop_tier_2", "Bounty_Stop", typeof(Bounty_Stop), 2, 18f, 30, 1.3f, tier3Color, 3);
        RegisterTier(templateRoot, "bounty_wander_tier_2", "Bounty_Wander", typeof(Bounty_Wander), 2, 18f, 30, 1.3f, tier3Color, 3);
        RegisterTier(templateRoot, "bounty_rotate_tier_2", "Bounty_Rotate", typeof(Bounty_Rotate), 2, 18f, 30, 1.3f, tier3Color, 2);

        RegisterTier(templateRoot, "bounty_exploder_tier_0", "Bounty_BlastRunner", typeof(Bounty_Stop), 0, 2f, 3, 0.9f, tier1Color, 4, PrimitiveType.Sphere, typeof(BountyPostDeathExploder));
        RegisterTier(templateRoot, "bounty_exploder_tier_1", "Bounty_BlastRunner", typeof(Bounty_Stop), 1, 6f, 10, 1.1f, tier2Color, 3, PrimitiveType.Sphere, typeof(BountyPostDeathExploder));
        RegisterTier(templateRoot, "bounty_exploder_tier_2", "Bounty_BlastRunner", typeof(Bounty_Stop), 2, 18f, 36, 1.35f, tier3Color, 2, PrimitiveType.Sphere, typeof(BountyPostDeathExploder));
    }

    private void RegisterTier(
        Transform templateRoot,
        string poolKey,
        string bountyName,
        Type movementType,
        int tier,
        float durability,
        int reward,
        float scale,
        Color color,
        int prewarmCount,
        PrimitiveType primitiveType = PrimitiveType.Cube,
        Type deathBehaviourType = null)
    {
        GameObject template = GameObject.CreatePrimitive(primitiveType);
        template.name = $"{bountyName}_Tier_{tier + 1}";
        template.transform.SetParent(templateRoot, false);

        Renderer renderer = template.GetComponent<Renderer>();
        Shader shader = Shader.Find("Standard");

        if (shader != null)
        {
            Material material = new Material(shader)
            {
                name = $"Object Tier {tier} Runtime Material",
                color = color
            };

            renderer.sharedMaterial = material;
        }

        Rigidbody objectBody = template.AddComponent<Rigidbody>();
        objectBody.useGravity = false;
        objectBody.isKinematic = false;
        objectBody.constraints = RigidbodyConstraints.FreezeAll;
        objectBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        Health health = template.AddComponent<Health>();
        Bounty breakable = template.AddComponent<Bounty>();
        template.AddComponent(movementType);

        if (deathBehaviourType != null)
            template.AddComponent(deathBehaviourType);

        template.AddComponent<Poolable>();

        health.Configure(durability);
        breakable.Configure(tier, durability, reward, scale);
        template.SetActive(false);

        poolManager.Register(poolKey, template, prewarmCount, 64);
    }

    private void BuildSpawner()
    {
        spawner = systemRoot.gameObject.AddComponent<IncreCarSpawner>();
        spawner.Configure(
            poolManager,
            runController,
            spawnRoot,
            car.transform
        );
    }

    private void BuildUi()
    {
        ui = gameObject.AddComponent<IncreCarMvpUi>();
        ui.Build(
            upgradeTree,
            StartNextRun,
            ui.ShowUpgradeTree,
            StartNextRun,
            OpenMapSelect
        );

        ui.SetHud(wallet.Gold, 0, GetRunDuration());
        mapSelectUi = gameObject.AddComponent<IncreCarMapSelectUi>();
        mapSelectUi.Build(mapDefinitions, mapProgress, StartMapRun);
    }

    private void BuildTurbo()
    {
        turboDefinition = Resources.Load<IncreCarTurboDefinition>("IncreCarTurbo_Default");

        if (turboDefinition == null)
        {
            turboDefinition = ScriptableObject.CreateInstance<IncreCarTurboDefinition>();
            turboDefinition.name = "IncreCar Runtime Turbo Definition";
            turboDefinition.hideFlags = HideFlags.DontSave;
        }

        turboController = systemRoot.gameObject.AddComponent<IncreCarTurboController>();
        turboController.Configure(
            turboDefinition,
            upgradeTree,
            carCombat,
            runController,
            car.transform,
            TurboId
        );
        turboController.OnGaugeChanged += HandleTurboGaugeChanged;
        turboController.OnTurboStateChanged += HandleTurboStateChanged;
    }

    private void SubscribeEvents()
    {
        wallet.OnGoldChanged += HandleGoldChanged;
        upgradeTree.OnNodePurchased += HandleNodePurchased;
        runController.OnRunStarted += HandleRunStarted;
        runController.OnTimeChanged += HandleRunTimeChanged;
        runController.OnRunCompleted += HandleRunCompleted;
        Bounty.OnRewardGranted += HandleRewardGranted;
    }

    private void HandleRunStarted()
    {
        runControllerHasStarted = true;
        runStartMoney = wallet.Gold;
        carCombat.ResetForRun();
        car.enabled = true;
        spawner.BeginRun(GetSpawnInterval(), GetRarityBoost());
        ui.ShowRunning();
        ui.SetMapName(currentMap != null ? currentMap.DisplayName : string.Empty);
        ui.SetHud(wallet.Gold, 0, runController.RemainingTime);
        UpdateTurboUi();
    }

    private void HandleRunTimeChanged(float elapsedTime)
    {
        ui.SetHud(wallet.Gold, GetCurrentRunEarnings(), runController.RemainingTime);
    }

    private void HandleRunCompleted()
    {
        int earnings = GetCurrentRunEarnings();
        spawner.StopRun();
        car.enabled = false;
        IncreCarMapRunResult result = mapProgress.RecordRun(currentMap, earnings, mapDefinitions);
        ui.ShowSettlement(result, wallet.Gold, GetNextMap(currentMap));
        mapSelectUi.Refresh();
    }

    private void HandleGoldChanged(int totalMoney)
    {
        ui.SetHud(totalMoney, GetCurrentRunEarnings(), runController.RemainingTime);
        ui.RefreshUpgradeTree();
    }

    private void HandleRewardGranted(Bounty bounty, int reward)
    {
        ui.SetHud(wallet.Gold, GetCurrentRunEarnings(), runController.RemainingTime);
        ui.ShowMoneyPopup(bounty.transform.position + Vector3.up * bounty.transform.lossyScale.y, reward);
    }

    private void HandleNodePurchased(UpgradeNodeDefinition node, int level)
    {
        ApplyUpgradeStats();
        turboController.RefreshUpgrade();
        UpdateTurboUi();
        ui.RefreshUpgradeTree();
    }

    private void StartNextRun()
    {
        if (currentMap == null)
        {
            OpenMapSelect();
            return;
        }

        StartMapRun(currentMap);
    }

    private void StartMapRun(IncreCarMapDefinition mapDefinition)
    {
        if (mapDefinition == null || !mapProgress.IsUnlocked(mapDefinition))
            return;

        Time.timeScale = 1f;
        spawner.StopRun();
        currentMap = mapDefinition;
        mapManager.ActivateMap(currentMap);
        car.ResetForMap(
            currentMap.CarStartPosition,
            Quaternion.Euler(0f, currentMap.CarStartYaw, 0f)
        );
        spawner.SetMap(currentMap);
        mapSelectUi.Hide();
        ui.ShowRunning();
        ui.SetMapName(currentMap.DisplayName);
        ApplyUpgradeStats();
        runController.SetDuration(GetRunDuration());

        if (!runControllerHasStarted)
        {
            runController.enabled = true;
        }
        else
        {
            runController.StartRun();
        }
    }

    private void OpenMapSelect()
    {
        Time.timeScale = 1f;
        spawner.StopRun();
        turboController.ResetForRun();
        car.enabled = false;
        ui.ShowRunning();
        mapSelectUi.Show();
    }

    private void HandleTurboGaugeChanged(int current, int required)
    {
        UpdateTurboUi();
    }

    private void HandleTurboStateChanged(bool active, float remaining)
    {
        UpdateTurboUi();
    }

    private void UpdateTurboUi()
    {
        if (ui == null || turboController == null)
            return;

        ui.SetTurbo(
            turboController.CurrentKills,
            turboController.RequiredKills,
            turboController.IsActive,
            turboController.RemainingDuration,
            turboController.IsUnlocked
        );
    }

    private void ApplyUpgradeStats()
    {
        float damage = 2f + upgradeTree.GetLevel(DamageId) * 1.5f;
        float speedBonus = upgradeTree.GetLevel(SpeedId) * 0.8f;
        float size = 1f + upgradeTree.GetLevel(SizeId) * 0.08f;
        carCombat.ApplyStats(damage, speedBonus, size);
    }

    private float GetRunDuration()
    {
        return 20f + upgradeTree.GetLevel(DurationId) * 5f;
    }

    private float GetSpawnInterval()
    {
        int level = upgradeTree.GetLevel(SpawnRateId);
        return Mathf.Max(0.25f, 1.25f * Mathf.Pow(0.88f, level));
    }

    private float GetRarityBoost()
    {
        return Mathf.Clamp01(upgradeTree.GetLevel(RarityId) * 0.07f);
    }

    private int GetCurrentRunEarnings()
    {
        return Mathf.Max(0, wallet.Gold - runStartMoney);
    }

    private IncreCarMapDefinition GetNextMap(IncreCarMapDefinition map)
    {
        return map == null
            ? null
            : mapDefinitions.Find(candidate => candidate.RequiredPreviousMapId == map.Id);
    }

    private static UpgradeTreeDefinition BuildTreeDefinition()
    {
        UpgradeTreeDefinition definition = ScriptableObject.CreateInstance<UpgradeTreeDefinition>();
        definition.name = "IncreCar Runtime Upgrade Tree";
        definition.hideFlags = HideFlags.DontSave;

        definition.SetNodes(new List<UpgradeNodeDefinition>
        {
            new(
                DamageId,
                "IMPACT",
                "Increase collision damage.",
                10,
                5,
                1.7f,
                new Vector2(-300f, 0f)
            ),
            new(
                SpeedId,
                "MAX SPEED",
                "Increase constant driving speed.",
                8,
                15,
                1.8f,
                new Vector2(-570f, 180f),
                new[] { new UpgradeNodeRequirement(DamageId, 2) }
            ),
            new(
                SizeId,
                "CAR SIZE",
                "Increase the collision footprint.",
                6,
                18,
                1.9f,
                new Vector2(-570f, -180f),
                new[] { new UpgradeNodeRequirement(DamageId, 2) }
            ),
            new(
                DurationId,
                "RUN TIME",
                "Add five seconds to every run.",
                6,
                8,
                1.85f,
                new Vector2(300f, 0f)
            ),
            new(
                SpawnRateId,
                "SPAWN RATE",
                "Spawn objects more frequently.",
                8,
                20,
                1.85f,
                new Vector2(570f, 180f),
                new[] { new UpgradeNodeRequirement(DurationId, 2) }
            ),
            new(
                RarityId,
                "HIGHER TIER",
                "Increase Tier 1 and Tier 2 spawn odds.",
                8,
                25,
                1.9f,
                new Vector2(570f, -180f),
                new[] { new UpgradeNodeRequirement(DurationId, 2) }
            ),
            new(
                TurboId,
                "TURBO ENGINE",
                "Automatically trigger turbo after enough Bounty kills.",
                6,
                30,
                1.9f,
                new Vector2(0f, -285f),
                new[] { new UpgradeNodeRequirement(DamageId, 2) }
            )
        });

        return definition;
    }
}
