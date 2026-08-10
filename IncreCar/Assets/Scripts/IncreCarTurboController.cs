using System;
using UnityEngine;

public sealed class IncreCarTurboController : MonoBehaviour
{
    private IncreCarTurboDefinition definition;
    private UpgradeTreeManager upgradeTree;
    private IncreCarCarCombat carCombat;
    private RunController runController;
    private Transform car;
    private string upgradeNodeId;
    private int kills;
    private float remainingDuration;

    public int UpgradeLevel => upgradeTree != null ? upgradeTree.GetLevel(upgradeNodeId) : 0;
    public bool IsUnlocked => UpgradeLevel > 0;
    public bool IsActive { get; private set; }
    public int CurrentKills => kills;
    public int RequiredKills => definition != null ? definition.GetKillsRequired(UpgradeLevel) : 1;
    public float RemainingDuration => remainingDuration;

    public event Action<int, int> OnGaugeChanged;
    public event Action<bool, float> OnTurboStateChanged;

    public void Configure(
        IncreCarTurboDefinition turboDefinition,
        UpgradeTreeManager tree,
        IncreCarCarCombat combat,
        RunController run,
        Transform carTransform,
        string nodeId)
    {
        Unsubscribe();
        definition = turboDefinition;
        upgradeTree = tree;
        carCombat = combat;
        runController = run;
        car = carTransform;
        upgradeNodeId = nodeId;
        Subscribe();
        ResetGauge();
    }

    private void Update()
    {
        if (!IsActive)
            return;

        if (runController == null || !runController.IsRunning)
        {
            StopTurbo();
            return;
        }

        remainingDuration -= Time.deltaTime;
        OnTurboStateChanged?.Invoke(true, Mathf.Max(0f, remainingDuration));

        if (remainingDuration <= 0f)
            StopTurbo();
    }

    public void RefreshUpgrade()
    {
        if (!IsUnlocked)
        {
            ResetGauge();
            return;
        }

        kills = Mathf.Min(kills, RequiredKills - 1);
        OnGaugeChanged?.Invoke(kills, RequiredKills);
    }

    public void ResetForRun()
    {
        StopTurbo();
        ResetGauge();
    }

    private void HandleBountyKilled(BountyKillContext context)
    {
        if (!IsUnlocked || IsActive || runController == null || !runController.IsRunning)
            return;

        if (!WasCausedByCar(context.Instigator))
            return;

        kills++;
        OnGaugeChanged?.Invoke(kills, RequiredKills);

        if (kills >= RequiredKills)
            StartTurbo();
    }

    private bool WasCausedByCar(GameObject instigator)
    {
        if (instigator == null || car == null)
            return false;

        Transform source = instigator.transform;
        return source == car || source.IsChildOf(car) || car.IsChildOf(source);
    }

    private void StartTurbo()
    {
        if (definition == null || carCombat == null || UpgradeLevel <= 0)
            return;

        kills = 0;
        IsActive = true;
        remainingDuration = definition.GetDuration(UpgradeLevel);
        carCombat.SetTurboModifiers(
            true,
            definition.GetSpeedMultiplier(UpgradeLevel),
            definition.GetDamageMultiplier(UpgradeLevel)
        );
        OnGaugeChanged?.Invoke(kills, RequiredKills);
        OnTurboStateChanged?.Invoke(true, remainingDuration);
    }

    private void StopTurbo()
    {
        if (carCombat != null)
            carCombat.SetTurboModifiers(false, 1f, 1f);

        if (!IsActive)
            return;

        IsActive = false;
        remainingDuration = 0f;
        OnTurboStateChanged?.Invoke(false, 0f);
    }

    private void ResetGauge()
    {
        kills = 0;
        remainingDuration = 0f;
        IsActive = false;

        if (carCombat != null)
            carCombat.SetTurboModifiers(false, 1f, 1f);

        OnGaugeChanged?.Invoke(kills, RequiredKills);
        OnTurboStateChanged?.Invoke(false, 0f);
    }

    private void Subscribe()
    {
        Bounty.OnBountyKilled += HandleBountyKilled;

        if (runController != null)
        {
            runController.OnRunStarted += ResetForRun;
            runController.OnRunCompleted += ResetForRun;
            runController.OnRunFailed += ResetForRun;
        }
    }

    private void Unsubscribe()
    {
        Bounty.OnBountyKilled -= HandleBountyKilled;

        if (runController != null)
        {
            runController.OnRunStarted -= ResetForRun;
            runController.OnRunCompleted -= ResetForRun;
            runController.OnRunFailed -= ResetForRun;
        }
    }

    private void OnDestroy()
    {
        StopTurbo();
        Unsubscribe();
    }
}
