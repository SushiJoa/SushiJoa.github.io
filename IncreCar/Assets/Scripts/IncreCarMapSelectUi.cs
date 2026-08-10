using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class IncreCarMapSelectUi : MonoBehaviour
{
    private sealed class MapCard
    {
        public IncreCarMapDefinition definition;
        public Button button;
        public Image background;
        public Text label;
    }

    private readonly List<MapCard> cards = new();
    private readonly List<IncreCarMapDefinition> definitions = new();

    private IncreCarMapProgressRepository repository;
    private Action<IncreCarMapDefinition> startRun;
    private CanvasGroup canvasGroup;
    private RectTransform cardPanel;
    private Text detailText;
    private Text titleText;
    private Button startButton;
    private IncreCarMapDefinition selectedMap;
    private Tween showTween;

    private static readonly Color Background = new(0.035f, 0.05f, 0.075f, 0.98f);
    private static readonly Color Panel = new(0.08f, 0.11f, 0.16f, 1f);
    private static readonly Color Selected = new(0.12f, 0.48f, 0.58f, 1f);
    private static readonly Color Available = new(0.13f, 0.25f, 0.34f, 1f);
    private static readonly Color Locked = new(0.14f, 0.15f, 0.18f, 1f);
    private static readonly Color Gold = new(0.97f, 0.73f, 0.25f, 1f);
    private static readonly Color Accent = new(0.25f, 0.85f, 0.69f, 1f);

    public bool IsVisible => canvasGroup != null && canvasGroup.gameObject.activeSelf;
    public IncreCarMapDefinition SelectedMap => selectedMap;

    public void Build(
        IReadOnlyList<IncreCarMapDefinition> mapDefinitions,
        IncreCarMapProgressRepository progressRepository,
        Action<IncreCarMapDefinition> onStartRun)
    {
        definitions.Clear();

        if (mapDefinitions != null)
            definitions.AddRange(mapDefinitions);

        repository = progressRepository;
        startRun = onStartRun;
        EnsureEventSystem();
        BuildCanvas();

        if (repository != null)
            repository.OnProgressChanged += Refresh;

        selectedMap = definitions.Find(definition => repository != null && repository.IsUnlocked(definition));
        Refresh();
        Show();
    }

    public void Show()
    {
        if (canvasGroup == null)
            return;

        showTween?.Kill();
        canvasGroup.gameObject.SetActive(true);
        canvasGroup.alpha = 0f;
        cardPanel.localScale = Vector3.one * 0.96f;
        Sequence sequence = DOTween.Sequence().SetUpdate(true);
        sequence.Join(canvasGroup.DOFade(1f, 0.18f));
        sequence.Join(cardPanel.DOScale(1f, 0.22f).SetEase(Ease.OutBack));
        showTween = sequence;
        Refresh();
    }

    public void Hide()
    {
        if (canvasGroup == null)
            return;

        showTween?.Kill();
        canvasGroup.alpha = 0f;
        canvasGroup.gameObject.SetActive(false);
    }

    public void Refresh()
    {
        if (repository == null)
            return;

        if (selectedMap == null || !repository.IsUnlocked(selectedMap))
            selectedMap = definitions.Find(repository.IsUnlocked);

        foreach (MapCard card in cards)
        {
            IncreCarMapProgress progress = repository.GetProgress(card.definition);
            bool unlocked = repository.IsUnlocked(card.definition);
            bool selected = card.definition == selectedMap;
            card.button.interactable = unlocked;
            card.background.color = selected ? Selected : unlocked ? Available : Locked;
            card.label.text = BuildCardText(card.definition, progress, unlocked, selected);
        }

        startButton.interactable = selectedMap != null && repository.IsUnlocked(selectedMap);
        detailText.text = selectedMap != null ? BuildDetailText(selectedMap) : "NO MAP AVAILABLE";
    }

    private void SelectMap(IncreCarMapDefinition definition)
    {
        if (definition == null || repository == null || !repository.IsUnlocked(definition))
            return;

        selectedMap = definition;
        Refresh();
    }

    private void BuildCanvas()
    {
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        GameObject canvasObject = new(
            "IncreCar Map Select Canvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(GraphicRaycaster),
            typeof(CanvasGroup)
        );
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGroup = canvasObject.GetComponent<CanvasGroup>();

        GameObject backdrop = CreateImage("Backdrop", canvasObject.transform, Background);
        Stretch(backdrop.GetComponent<RectTransform>());

        GameObject panel = CreateImage("Map Selection", canvasObject.transform, Panel);
        cardPanel = panel.GetComponent<RectTransform>();
        SetRect(cardPanel, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1280f, 760f));

        titleText = CreateText("Title", panel.transform, font, 44, TextAnchor.MiddleCenter, Color.white);
        titleText.text = "SELECT MAP";
        SetRect(titleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(0f, -48f), new Vector2(900f, 70f));

        GameObject list = new("Map List", typeof(RectTransform));
        list.transform.SetParent(panel.transform, false);
        RectTransform listRect = list.GetComponent<RectTransform>();
        SetRect(listRect, new Vector2(0f, 0.5f), new Vector2(50f, 0f), new Vector2(520f, 570f));
        listRect.pivot = new Vector2(0f, 0.5f);

        for (int i = 0; i < definitions.Count; i++)
        {
            IncreCarMapDefinition definition = definitions[i];
            GameObject cardObject = CreateImage($"Map - {definition.DisplayName}", list.transform, Available);
            RectTransform rect = cardObject.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(0f, -i * 230f);
            rect.sizeDelta = new Vector2(520f, 210f);
            Button button = cardObject.AddComponent<Button>();
            IncreCarMapDefinition capturedDefinition = definition;
            button.onClick.AddListener(() => SelectMap(capturedDefinition));
            Text label = CreateText("Label", cardObject.transform, font, 19, TextAnchor.MiddleLeft, Color.white);
            Stretch(label.rectTransform);
            label.rectTransform.offsetMin = new Vector2(22f, 12f);
            label.rectTransform.offsetMax = new Vector2(-22f, -12f);
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            cards.Add(new MapCard
            {
                definition = definition,
                button = button,
                background = cardObject.GetComponent<Image>(),
                label = label
            });
        }

        detailText = CreateText("Map Details", panel.transform, font, 25, TextAnchor.UpperLeft, Color.white);
        SetRect(detailText.rectTransform, new Vector2(1f, 0.5f), new Vector2(-55f, 55f), new Vector2(590f, 500f));
        detailText.rectTransform.pivot = new Vector2(1f, 0.5f);
        detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
        detailText.verticalOverflow = VerticalWrapMode.Overflow;

        GameObject startObject = CreateImage("START RUN", panel.transform, Accent);
        RectTransform startRect = startObject.GetComponent<RectTransform>();
        SetRect(startRect, new Vector2(0.75f, 0f), new Vector2(0f, 42f), new Vector2(420f, 82f));
        startRect.pivot = new Vector2(0.5f, 0f);
        startButton = startObject.AddComponent<Button>();
        startButton.onClick.AddListener(() =>
        {
            if (selectedMap != null && repository.IsUnlocked(selectedMap))
                startRun?.Invoke(selectedMap);
        });
        Text startLabel = CreateText("Label", startObject.transform, font, 28, TextAnchor.MiddleCenter, Color.white);
        startLabel.text = "START RUN";
        Stretch(startLabel.rectTransform);
    }

    private string BuildCardText(
        IncreCarMapDefinition definition,
        IncreCarMapProgress progress,
        bool unlocked,
        bool selected)
    {
        string state = unlocked ? selected ? "SELECTED" : "AVAILABLE" : "LOCKED";
        string unlock = definition.IsFirstMap
            ? "UNLOCK  ALWAYS"
            : $"UNLOCK  ${definition.UnlockRequiredRunEarnings:N0} IN {definition.RequiredPreviousMapId.ToUpperInvariant()}";
        string special = definition.SpecialBounties.Count > 0 && definition.SpecialBounties[0] != null
            ? definition.SpecialBounties[0].DisplayName
            : "None";
        return $"{definition.DisplayName}   [{state}]\n{definition.Description}\nBEST  ${(progress?.BestRunEarnings ?? 0):N0}   RUNS  {progress?.RunsPlayed ?? 0}\nREWARD  x{definition.RewardMultiplier:0.##}   SPECIAL  {special}\n{unlock}";
    }

    private string BuildDetailText(IncreCarMapDefinition definition)
    {
        IncreCarMapProgress progress = repository.GetProgress(definition);
        string special = "None";

        if (definition.SpecialBounties.Count > 0 && definition.SpecialBounties[0] != null)
            special = definition.SpecialBounties[0].DisplayName;

        string unlock = definition.IsFirstMap
            ? "Always unlocked"
            : $"Requires ${definition.UnlockRequiredRunEarnings:N0} in one {definition.RequiredPreviousMapId} run";
        IncreCarMapDefinition nextMap = definitions.Find(candidate => candidate.RequiredPreviousMapId == definition.Id);
        string next = nextMap != null
            ? $"NEXT MAP GOAL\n${progress.BestRunEarnings:N0} / ${nextMap.UnlockRequiredRunEarnings:N0}"
            : "FINAL MAP IN CURRENT BUILD";

        return $"{definition.DisplayName}\n\n{definition.Description}\n\nBEST RUN   ${progress.BestRunEarnings:N0}\nREWARD     x{definition.RewardMultiplier:0.##}\nSPECIAL    {special}\nUNLOCK     {unlock}\n\n{next}";
    }

    private static GameObject CreateImage(string name, Transform parent, Color color)
    {
        GameObject instance = new(name, typeof(RectTransform), typeof(Image));
        instance.transform.SetParent(parent, false);
        instance.GetComponent<Image>().color = color;
        return instance;
    }

    private static Text CreateText(
        string name,
        Transform parent,
        Font font,
        int size,
        TextAnchor anchor,
        Color color)
    {
        GameObject instance = new(name, typeof(RectTransform), typeof(Text));
        instance.transform.SetParent(parent, false);
        Text text = instance.GetComponent<Text>();
        text.font = font;
        text.fontSize = size;
        text.alignment = anchor;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static void SetRect(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
    {
        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    private void OnDestroy()
    {
        showTween?.Kill();

        if (repository != null)
            repository.OnProgressChanged -= Refresh;
    }
}
