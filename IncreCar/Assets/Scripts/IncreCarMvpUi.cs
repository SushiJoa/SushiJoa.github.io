using System;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class IncreCarMvpUi : MonoBehaviour
{
    private sealed class NodeView
    {
        public Button button;
        public Image background;
        public Text label;
    }

    private sealed class MoneyPopup
    {
        public GameObject root;
        public RectTransform rect;
        public CanvasGroup canvasGroup;
        public Text text;
        public Sequence tween;
    }

    private readonly Dictionary<string, NodeView> nodeViews = new();
    private readonly Stack<MoneyPopup> availableMoneyPopups = new();

    private UpgradeTreeManager upgradeTree;
    private Font font;
    private GameObject settlementPanel;
    private GameObject upgradePanel;
    private Text moneyText;
    private Text mapText;
    private Text timerText;
    private Text runMoneyText;
    private Text speedText;
    private Text settlementSummaryText;
    private Text upgradeBalanceText;
    private RectTransform moneyPopupLayer;
    private Image turboFill;
    private RectTransform turboFillRect;
    private Text turboText;

    public string LastMoneyPopupText { get; private set; }
    public int ActiveMoneyPopupCount { get; private set; }
    public string CurrentMapLabel => mapText != null ? mapText.text : string.Empty;
    public string TurboLabel => turboText != null ? turboText.text : string.Empty;
    public string SpeedLabel => speedText != null ? speedText.text : string.Empty;

    private static readonly Color Background = new(0.055f, 0.075f, 0.11f, 1f);
    private static readonly Color Panel = new(0.09f, 0.12f, 0.17f, 0.98f);
    private static readonly Color Accent = new(0.25f, 0.85f, 0.69f, 1f);
    private static readonly Color Gold = new(0.97f, 0.73f, 0.25f, 1f);
    private static readonly Color Locked = new(0.18f, 0.2f, 0.25f, 1f);
    private static readonly Color Available = new(0.12f, 0.36f, 0.5f, 1f);

    public void Build(
        UpgradeTreeManager tree,
        Action continueRun,
        Action openUpgrades,
        Action startFromTree,
        Action openMapSelect)
    {
        upgradeTree = tree;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        EnsureEventSystem();

        Canvas canvas = CreateCanvas();
        BuildHud(canvas.transform);
        BuildSettlement(canvas.transform, continueRun, openUpgrades, openMapSelect);
        BuildUpgradeTree(canvas.transform, startFromTree);
        BuildMoneyPopupLayer(canvas.transform);

        settlementPanel.SetActive(false);
        upgradePanel.SetActive(false);
    }

    public void SetHud(int totalMoney, int runMoney, float remainingTime)
    {
        moneyText.text = $"CASH  {FormatMoney(totalMoney)}";
        runMoneyText.text = $"THIS RUN  +{FormatMoney(runMoney)}";
        timerText.text = $"TIME  {Mathf.CeilToInt(Mathf.Max(0f, remainingTime)):00}s";
    }

    public void SetMapName(string displayName)
    {
        mapText.text = string.IsNullOrWhiteSpace(displayName) ? "MAP  -" : $"MAP  {displayName.ToUpperInvariant()}";
    }

    public void SetSpeed(float currentSpeed, float maxSpeed)
    {
        if (speedText != null)
            speedText.text = $"SPEED  {Mathf.Max(0f, currentSpeed):0.0} / {Mathf.Max(0f, maxSpeed):0.0}";
    }

    public void SetTurbo(int current, int required, bool active, float remaining, bool unlocked)
    {
        if (turboFill == null || turboText == null)
            return;

        if (!unlocked)
        {
            SetTurboFill(0f);
            turboText.text = "TURBO  LOCKED";
            return;
        }

        required = Mathf.Max(1, required);
        SetTurboFill(active ? 1f : Mathf.Clamp01((float)current / required));
        turboText.text = active
            ? $"TURBO ACTIVE  {Mathf.Max(0f, remaining):0.0}s"
            : $"TURBO  {Mathf.Clamp(current, 0, required)} / {required}";
    }

    public void ShowMoneyPopup(Vector3 worldPosition, int amount)
    {
        if (moneyPopupLayer == null || amount <= 0)
            return;

        Camera worldCamera = Camera.main;

        if (worldCamera == null)
            return;

        Vector3 screenPosition = worldCamera.WorldToScreenPoint(worldPosition);

        if (screenPosition.z <= 0f ||
            !RectTransformUtility.ScreenPointToLocalPointInRectangle(
                moneyPopupLayer,
                screenPosition,
                null,
                out Vector2 localPosition))
            return;

        MoneyPopup popup = availableMoneyPopups.Count > 0
            ? availableMoneyPopups.Pop()
            : CreateMoneyPopup();

        popup.tween?.Kill();
        popup.root.SetActive(true);
        popup.rect.anchoredPosition = localPosition;
        popup.rect.localScale = Vector3.one * 0.85f;
        popup.canvasGroup.alpha = 1f;
        LastMoneyPopupText = $"+${FormatMoney(amount)}";
        popup.text.text = LastMoneyPopupText;
        ActiveMoneyPopupCount++;

        Sequence sequence = DOTween.Sequence();
        popup.tween = sequence;
        sequence.Join(popup.rect.DOAnchorPos(localPosition + Vector2.up * 90f, 0.85f).SetEase(Ease.OutCubic));
        sequence.Join(popup.rect.DOScale(1f, 0.12f).SetEase(Ease.OutBack));
        sequence.Insert(0.35f, popup.canvasGroup.DOFade(0f, 0.5f).SetEase(Ease.InQuad));
        sequence.SetLink(popup.root, LinkBehaviour.KillOnDestroy);
        sequence.OnComplete(() => RecycleMoneyPopup(popup));
    }

    public void ShowRunning()
    {
        settlementPanel.SetActive(false);
        upgradePanel.SetActive(false);
    }

    public void ShowSettlement(
        IncreCarMapRunResult result,
        int totalMoney,
        IncreCarMapDefinition nextMap)
    {
        string best = result.IsNewBest ? $"${FormatMoney(result.BestRunEarnings)}  NEW BEST!" : $"${FormatMoney(result.BestRunEarnings)}";
        string unlockText;

        if (result.NewlyUnlockedMaps.Count > 0)
        {
            unlockText = $"NEW MAP UNLOCKED: {result.NewlyUnlockedMaps[0].DisplayName.ToUpperInvariant()}";
        }
        else if (nextMap != null)
        {
            unlockText = $"NEXT MAP  ${FormatMoney(result.BestRunEarnings)} / ${FormatMoney(nextMap.UnlockRequiredRunEarnings)}";
        }
        else
        {
            unlockText = "ALL CURRENT MAPS UNLOCKED";
        }

        settlementSummaryText.text =
            $"RUN COMPLETE\n{result.Map.DisplayName.ToUpperInvariant()}\n\nEARNED  +${FormatMoney(result.Earnings)}\nBEST  {best}\nTOTAL  ${FormatMoney(totalMoney)}\n\n{unlockText}";

        upgradePanel.SetActive(false);
        settlementPanel.SetActive(true);
    }

    public void ShowUpgradeTree()
    {
        settlementPanel.SetActive(false);
        upgradePanel.SetActive(true);
        RefreshUpgradeTree();
    }

    public void RefreshUpgradeTree()
    {
        if (upgradeTree == null || upgradeTree.Definition == null)
            return;

        int balance = upgradeTree.Wallet != null ? upgradeTree.Wallet.Gold : 0;
        upgradeBalanceText.text = $"AVAILABLE CASH  {FormatMoney(balance)}";

        foreach (UpgradeNodeDefinition node in upgradeTree.Definition.Nodes)
        {
            if (node == null || !nodeViews.TryGetValue(node.Id, out NodeView view))
                continue;

            int level = upgradeTree.GetLevel(node.Id);
            bool isMaxed = level >= node.MaxLevel;
            bool requirementsMet = RequirementsMet(node);
            int cost = upgradeTree.GetCost(node.Id);

            string stateText = isMaxed
                ? "MAX"
                : requirementsMet
                    ? $"${FormatMoney(cost)}"
                    : "LOCKED";

            view.label.text = $"{node.DisplayName}\nLv {level}/{node.MaxLevel}   {stateText}";
            view.button.interactable = upgradeTree.CanPurchase(node.Id);
            view.background.color = isMaxed
                ? Accent
                : requirementsMet
                    ? Available
                    : Locked;
        }
    }

    private void BuildHud(Transform parent)
    {
        GameObject panel = CreatePanel(
            "Run HUD",
            parent,
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(0f, 1f),
            new Vector2(370f, 182f),
            new Vector2(24f, -24f),
            Panel
        );

        mapText = CreateText("Map", panel.transform, 20, TextAnchor.MiddleLeft, Color.white);
        SetRect(mapText.rectTransform, new Vector2(18f, -14f), new Vector2(334f, 28f), new Vector2(0f, 1f));

        moneyText = CreateText("Money", panel.transform, 28, TextAnchor.MiddleLeft, Gold);
        SetRect(moneyText.rectTransform, new Vector2(18f, -50f), new Vector2(334f, 38f), new Vector2(0f, 1f));

        runMoneyText = CreateText("Run Money", panel.transform, 20, TextAnchor.MiddleLeft, Accent);
        SetRect(runMoneyText.rectTransform, new Vector2(18f, -101f), new Vector2(334f, 30f), new Vector2(0f, 1f));

        speedText = CreateText("Speed", panel.transform, 19, TextAnchor.MiddleLeft, Color.white);
        SetRect(speedText.rectTransform, new Vector2(18f, -137f), new Vector2(334f, 28f), new Vector2(0f, 1f));
        SetSpeed(0f, 0f);

        GameObject timerPanel = CreatePanel(
            "Run Timer",
            parent,
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f),
            new Vector2(280f, 78f),
            new Vector2(0f, -24f),
            Panel
        );

        timerText = CreateText("Timer", timerPanel.transform, 34, TextAnchor.MiddleCenter, Color.white);
        Stretch(timerText.rectTransform);

        GameObject turboPanel = CreatePanel(
            "Turbo HUD",
            parent,
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(1f, 1f),
            new Vector2(360f, 92f),
            new Vector2(-24f, -24f),
            Panel
        );
        turboText = CreateText("Turbo Label", turboPanel.transform, 22, TextAnchor.MiddleCenter, Color.white);
        SetRect(turboText.rectTransform, new Vector2(0f, -10f), new Vector2(328f, 34f), new Vector2(0.5f, 1f));
        GameObject turboTrack = CreatePanel(
            "Turbo Track",
            turboPanel.transform,
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f),
            new Vector2(320f, 18f),
            new Vector2(0f, 14f),
            Locked
        );
        GameObject turboFillObject = CreatePanel(
            "Turbo Fill",
            turboTrack.transform,
            Vector2.zero,
            Vector2.one,
            new Vector2(0f, 0.5f),
            Vector2.zero,
            Vector2.zero,
            Gold
        );
        turboFill = turboFillObject.GetComponent<Image>();
        turboFillRect = turboFillObject.GetComponent<RectTransform>();
        SetTurboFill(0f);
    }

    private void SetTurboFill(float amount)
    {
        if (turboFillRect == null)
            return;

        amount = Mathf.Clamp01(amount);
        turboFillRect.anchorMin = Vector2.zero;
        turboFillRect.anchorMax = new Vector2(amount, 1f);
        turboFillRect.offsetMin = Vector2.zero;
        turboFillRect.offsetMax = Vector2.zero;
    }

    private void BuildMoneyPopupLayer(Transform parent)
    {
        GameObject layer = new GameObject("Money Popups", typeof(RectTransform));
        layer.transform.SetParent(parent, false);
        moneyPopupLayer = layer.GetComponent<RectTransform>();
        Stretch(moneyPopupLayer);
    }

    private MoneyPopup CreateMoneyPopup()
    {
        GameObject popupObject = new GameObject(
            "Money Popup",
            typeof(RectTransform),
            typeof(CanvasGroup),
            typeof(Text),
            typeof(Outline)
        );
        popupObject.transform.SetParent(moneyPopupLayer, false);

        RectTransform rect = popupObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = new Vector2(240f, 64f);

        CanvasGroup canvasGroup = popupObject.GetComponent<CanvasGroup>();
        canvasGroup.blocksRaycasts = false;
        canvasGroup.interactable = false;

        Text popupText = popupObject.GetComponent<Text>();
        popupText.font = font;
        popupText.fontSize = 34;
        popupText.fontStyle = FontStyle.Bold;
        popupText.alignment = TextAnchor.MiddleCenter;
        popupText.color = Gold;
        popupText.raycastTarget = false;

        Outline outline = popupObject.GetComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);

        return new MoneyPopup
        {
            root = popupObject,
            rect = rect,
            canvasGroup = canvasGroup,
            text = popupText
        };
    }

    private void RecycleMoneyPopup(MoneyPopup popup)
    {
        popup.tween = null;
        popup.root.SetActive(false);
        popup.rect.localScale = Vector3.one;
        popup.canvasGroup.alpha = 1f;
        ActiveMoneyPopupCount = Mathf.Max(0, ActiveMoneyPopupCount - 1);
        availableMoneyPopups.Push(popup);
    }

    private void BuildSettlement(
        Transform parent,
        Action continueRun,
        Action openUpgrades,
        Action openMapSelect)
    {
        settlementPanel = CreateStretchPanel("Settlement Overlay", parent, new Color(0.02f, 0.03f, 0.05f, 0.78f));

        GameObject card = CreatePanel(
            "Settlement Card",
            settlementPanel.transform,
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(940f, 500f),
            Vector2.zero,
            Background
        );

        settlementSummaryText = CreateText("Summary", card.transform, 32, TextAnchor.MiddleCenter, Color.white);
        SetRect(settlementSummaryText.rectTransform, new Vector2(0f, 74f), new Vector2(850f, 300f), new Vector2(0.5f, 0.5f));

        Button continueButton = CreateButton("RUN AGAIN", card.transform, new Vector2(-300f, -180f), new Vector2(250f, 72f), Accent);
        continueButton.onClick.AddListener(() => continueRun?.Invoke());

        Button upgradeButton = CreateButton("UPGRADES", card.transform, new Vector2(0f, -180f), new Vector2(250f, 72f), Gold);
        upgradeButton.onClick.AddListener(() => openUpgrades?.Invoke());

        Button mapButton = CreateButton("MAP SELECT", card.transform, new Vector2(300f, -180f), new Vector2(250f, 72f), Available);
        mapButton.onClick.AddListener(() => openMapSelect?.Invoke());
    }

    private void BuildUpgradeTree(Transform parent, Action startFromTree)
    {
        upgradePanel = CreateStretchPanel("Upgrade Tree", parent, Background);

        Text title = CreateText("INCREMENT TREE", upgradePanel.transform, 38, TextAnchor.MiddleCenter, Color.white);
        SetRect(title.rectTransform, new Vector2(0f, -34f), new Vector2(600f, 52f), new Vector2(0.5f, 1f));

        upgradeBalanceText = CreateText("Balance", upgradePanel.transform, 24, TextAnchor.MiddleCenter, Gold);
        SetRect(upgradeBalanceText.rectTransform, new Vector2(0f, -88f), new Vector2(600f, 40f), new Vector2(0.5f, 1f));

        GameObject core = CreatePanel(
            "Core",
            upgradePanel.transform,
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(0.5f, 0.5f),
            new Vector2(150f, 76f),
            Vector2.zero,
            new Color(0.18f, 0.22f, 0.3f, 1f)
        );

        Text coreLabel = CreateText("CORE", core.transform, 24, TextAnchor.MiddleCenter, Color.white);
        coreLabel.text = "CORE";
        Stretch(coreLabel.rectTransform);

        if (upgradeTree != null && upgradeTree.Definition != null)
        {
            foreach (UpgradeNodeDefinition node in upgradeTree.Definition.Nodes)
            {
                if (node == null)
                    continue;

                CreateConnection(upgradePanel.transform, Vector2.zero, node.UiPosition);
            }

            foreach (UpgradeNodeDefinition node in upgradeTree.Definition.Nodes)
            {
                if (node == null)
                    continue;

                string nodeId = node.Id;
                Button button = CreateButton(node.DisplayName, upgradePanel.transform, node.UiPosition, new Vector2(230f, 92f), Available);
                button.onClick.AddListener(() =>
                {
                    if (upgradeTree.TryPurchase(nodeId))
                        RefreshUpgradeTree();
                });

                nodeViews[nodeId] = new NodeView
                {
                    button = button,
                    background = button.GetComponent<Image>(),
                    label = button.GetComponentInChildren<Text>()
                };
            }
        }

        Button startButton = CreateButton("START NEXT RUN", upgradePanel.transform, new Vector2(0f, 76f), new Vector2(360f, 68f), Accent);
        RectTransform startRect = startButton.GetComponent<RectTransform>();
        startRect.anchorMin = new Vector2(0.5f, 0f);
        startRect.anchorMax = new Vector2(0.5f, 0f);
        startRect.pivot = new Vector2(0.5f, 0f);
        startRect.anchoredPosition = new Vector2(0f, 34f);
        startButton.onClick.AddListener(() => startFromTree?.Invoke());
    }

    private bool RequirementsMet(UpgradeNodeDefinition node)
    {
        foreach (UpgradeNodeRequirement requirement in node.Requirements)
        {
            if (requirement != null && upgradeTree.GetLevel(requirement.NodeId) < requirement.RequiredLevel)
                return false;
        }

        return true;
    }

    private Canvas CreateCanvas()
    {
        GameObject canvasObject = new GameObject("IncreCar MVP Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObject.transform.SetParent(transform, false);

        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        return canvas;
    }

    private void EnsureEventSystem()
    {
        if (FindObjectOfType<EventSystem>() != null)
            return;

        new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
    }

    private GameObject CreateStretchPanel(string name, Transform parent, Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);
        panel.GetComponent<Image>().color = color;
        Stretch(panel.GetComponent<RectTransform>());
        return panel;
    }

    private GameObject CreatePanel(
        string name,
        Transform parent,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 size,
        Vector2 position,
        Color color)
    {
        GameObject panel = new GameObject(name, typeof(RectTransform), typeof(Image));
        panel.transform.SetParent(parent, false);

        RectTransform rect = panel.GetComponent<RectTransform>();
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        panel.GetComponent<Image>().color = color;
        return panel;
    }

    private Text CreateText(string name, Transform parent, int fontSize, TextAnchor alignment, Color color)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text));
        textObject.transform.SetParent(parent, false);

        Text text = textObject.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Truncate;
        return text;
    }

    private Button CreateButton(string label, Transform parent, Vector2 position, Vector2 size, Color color)
    {
        GameObject buttonObject = new GameObject(label, typeof(RectTransform), typeof(Image), typeof(Button));
        buttonObject.transform.SetParent(parent, false);

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;

        Image image = buttonObject.GetComponent<Image>();
        image.color = color;

        Button button = buttonObject.GetComponent<Button>();
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
        colors.pressedColor = new Color(0.75f, 0.75f, 0.75f, 1f);
        colors.disabledColor = new Color(0.45f, 0.45f, 0.45f, 0.75f);
        colors.colorMultiplier = 1f;
        button.colors = colors;

        Text text = CreateText("Label", buttonObject.transform, 22, TextAnchor.MiddleCenter, Color.white);
        Stretch(text.rectTransform);
        text.text = label;
        return button;
    }

    private static void CreateConnection(Transform parent, Vector2 from, Vector2 to)
    {
        GameObject line = new GameObject("Branch", typeof(RectTransform), typeof(Image));
        line.transform.SetParent(parent, false);
        line.transform.SetAsFirstSibling();
        line.GetComponent<Image>().color = new Color(0.22f, 0.35f, 0.42f, 0.9f);

        Vector2 direction = to - from;
        RectTransform rect = line.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.anchoredPosition = from;
        rect.sizeDelta = new Vector2(direction.magnitude, 6f);
        rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
    }

    private static void SetRect(RectTransform rect, Vector2 position, Vector2 size, Vector2 pivot)
    {
        rect.anchorMin = pivot;
        rect.anchorMax = pivot;
        rect.pivot = pivot;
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

    private static string FormatMoney(int amount)
    {
        if (amount >= 1_000_000)
            return $"{amount / 1_000_000f:0.##}M";

        if (amount >= 1_000)
            return $"{amount / 1_000f:0.##}K";

        return amount.ToString("N0");
    }
}
