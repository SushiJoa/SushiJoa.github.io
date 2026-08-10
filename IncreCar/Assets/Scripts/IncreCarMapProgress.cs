using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class IncreCarMapProgress
{
    [SerializeField] private string mapId;
    [SerializeField] private bool isUnlocked;
    [SerializeField] private int bestRunEarnings;
    [SerializeField] private int runsPlayed;
    [SerializeField] private long lifetimeEarnings;

    public string MapId => mapId;
    public bool IsUnlocked => isUnlocked;
    public int BestRunEarnings => Mathf.Max(0, bestRunEarnings);
    public int RunsPlayed => Mathf.Max(0, runsPlayed);
    public long LifetimeEarnings => Math.Max(0L, lifetimeEarnings);

    public IncreCarMapProgress(string id, bool unlocked)
    {
        mapId = id;
        isUnlocked = unlocked;
    }

    public bool RecordRun(int earnings)
    {
        earnings = Mathf.Max(0, earnings);
        runsPlayed++;
        lifetimeEarnings += earnings;

        if (earnings <= bestRunEarnings)
            return false;

        bestRunEarnings = earnings;
        return true;
    }

    public bool Unlock()
    {
        if (isUnlocked)
            return false;

        isUnlocked = true;
        return true;
    }
}

public sealed class IncreCarMapRunResult
{
    public IncreCarMapDefinition Map { get; }
    public int Earnings { get; }
    public int BestRunEarnings { get; }
    public bool IsNewBest { get; }
    public IReadOnlyList<IncreCarMapDefinition> NewlyUnlockedMaps { get; }

    public IncreCarMapRunResult(
        IncreCarMapDefinition map,
        int earnings,
        int bestRunEarnings,
        bool isNewBest,
        IReadOnlyList<IncreCarMapDefinition> newlyUnlockedMaps)
    {
        Map = map;
        Earnings = earnings;
        BestRunEarnings = bestRunEarnings;
        IsNewBest = isNewBest;
        NewlyUnlockedMaps = newlyUnlockedMaps;
    }
}

public sealed class IncreCarMapProgressRepository
{
    private const int CurrentVersion = 1;
    private readonly string storageKey;
    private readonly Dictionary<string, IncreCarMapProgress> progressByMap = new();

    public event Action OnProgressChanged;

    public IncreCarMapProgressRepository(
        IEnumerable<IncreCarMapDefinition> definitions,
        string key = "IncreCar.MapProgress")
    {
        storageKey = key;
        Load(definitions);
    }

    public IncreCarMapProgress GetProgress(IncreCarMapDefinition definition)
    {
        if (definition == null)
            return null;

        return GetOrCreate(definition.Id, definition.IsFirstMap);
    }

    public bool IsUnlocked(IncreCarMapDefinition definition)
    {
        return definition != null && (definition.IsFirstMap || GetProgress(definition).IsUnlocked);
    }

    public IncreCarMapRunResult RecordRun(
        IncreCarMapDefinition currentMap,
        int earnings,
        IReadOnlyList<IncreCarMapDefinition> allMaps)
    {
        if (currentMap == null)
            throw new ArgumentNullException(nameof(currentMap));

        IncreCarMapProgress currentProgress = GetOrCreate(currentMap.Id, currentMap.IsFirstMap);
        bool isNewBest = currentProgress.RecordRun(earnings);
        List<IncreCarMapDefinition> newlyUnlocked = new();

        if (allMaps != null)
        {
            foreach (IncreCarMapDefinition candidate in allMaps)
            {
                if (candidate == null ||
                    candidate.RequiredPreviousMapId != currentMap.Id ||
                    Mathf.Max(0, earnings) < candidate.UnlockRequiredRunEarnings)
                    continue;

                IncreCarMapProgress candidateProgress = GetOrCreate(candidate.Id, candidate.IsFirstMap);

                if (candidateProgress.Unlock())
                    newlyUnlocked.Add(candidate);
            }
        }

        Save();
        OnProgressChanged?.Invoke();
        return new IncreCarMapRunResult(
            currentMap,
            Mathf.Max(0, earnings),
            currentProgress.BestRunEarnings,
            isNewBest,
            newlyUnlocked
        );
    }

    public void Save()
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return;

        SaveData data = new() { version = CurrentVersion };
        data.maps.AddRange(progressByMap.Values);
        PlayerPrefs.SetString(storageKey, JsonUtility.ToJson(data));
        PlayerPrefs.Save();
    }

    public void Reset(IEnumerable<IncreCarMapDefinition> definitions)
    {
        progressByMap.Clear();

        if (!string.IsNullOrWhiteSpace(storageKey))
            PlayerPrefs.DeleteKey(storageKey);

        EnsureDefinitions(definitions);
        Save();
        OnProgressChanged?.Invoke();
    }

    private void Load(IEnumerable<IncreCarMapDefinition> definitions)
    {
        progressByMap.Clear();

        if (!string.IsNullOrWhiteSpace(storageKey) && PlayerPrefs.HasKey(storageKey))
        {
            try
            {
                SaveData data = JsonUtility.FromJson<SaveData>(PlayerPrefs.GetString(storageKey));

                if (data != null && data.maps != null)
                {
                    foreach (IncreCarMapProgress progress in data.maps)
                    {
                        if (progress != null && !string.IsNullOrWhiteSpace(progress.MapId))
                            progressByMap[progress.MapId] = progress;
                    }
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"IncreCar map progress was invalid and has been reset: {exception.Message}");
                progressByMap.Clear();
            }
        }

        EnsureDefinitions(definitions);
        Save();
    }

    private void EnsureDefinitions(IEnumerable<IncreCarMapDefinition> definitions)
    {
        if (definitions == null)
            return;

        foreach (IncreCarMapDefinition definition in definitions)
        {
            if (definition == null || string.IsNullOrWhiteSpace(definition.Id))
                continue;

            IncreCarMapProgress progress = GetOrCreate(definition.Id, definition.IsFirstMap);

            if (definition.IsFirstMap)
                progress.Unlock();
        }
    }

    private IncreCarMapProgress GetOrCreate(string mapId, bool unlockedByDefault)
    {
        if (!progressByMap.TryGetValue(mapId, out IncreCarMapProgress progress))
        {
            progress = new IncreCarMapProgress(mapId, unlockedByDefault);
            progressByMap.Add(mapId, progress);
        }

        return progress;
    }

    [Serializable]
    private sealed class SaveData
    {
        public int version = CurrentVersion;
        public List<IncreCarMapProgress> maps = new();
    }
}
