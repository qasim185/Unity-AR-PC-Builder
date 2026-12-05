using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.InputSystem;
using Building;

[System.Serializable]
public struct CategoryButtonBinding
{
    public PCPartCategory category;
    public Button button;
    public Image buttonImage;
    public TextMeshProUGUI buttonText;
}

[System.Serializable]
public class PartItemData
{
    public string partName;
    public string specs;
    public string modelPath;
    public string childName;

    public PartItemData(string partName, string specs, string modelPath = null, string childName = null)
    {
        this.partName = partName;
        this.specs = specs;
        this.modelPath = modelPath;
        this.childName = childName;
    }
}

[System.Serializable]
public struct PartPrefabEntry
{
    public string assetPath;
    public GameObject prefab;
}

public class PartSelectionUI : MonoBehaviour
{
    [Header("Header & Labels")]
    [SerializeField] private TextMeshProUGUI headerTitleText;
    [SerializeField] private TextMeshProUGUI activeCategoryTitleText;

    [Header("Category Navigation")]
    [SerializeField] private List<CategoryButtonBinding> categoryButtons = new List<CategoryButtonBinding>();

    [Header("Scroll Area & Cards")]
    [SerializeField] private ScrollRect partListScrollView;
    [SerializeField] private RectTransform partListContent;
    [SerializeField] private PartCardUI partCardPrefab;

    [Header("Category Icons")]
    [SerializeField] private Sprite cpuIcon;
    [SerializeField] private Sprite motherboardIcon;
    [SerializeField] private Sprite gpuIcon;
    [SerializeField] private Sprite ramIcon;
    [SerializeField] private Sprite storageIcon;
    [SerializeField] private Sprite psuIcon;
    [SerializeField] private Sprite coolingIcon;
    [SerializeField] private Sprite casingIcon;

    [Header("3D Hardware Models")]
    [SerializeField] private List<PartPrefabEntry> partPrefabLookup = new List<PartPrefabEntry>();
    [SerializeField] private GameObject casingModel;
    [SerializeField] private GameObject fansModel;
    [SerializeField] private GameObject graphicCardModel;
    [SerializeField] private GameObject hardiskModel;
    [SerializeField] private GameObject heatsinkModel;
    [SerializeField] private GameObject motherboardsModel;
    [SerializeField] private GameObject nvmeModel;
    [SerializeField] private GameObject processorsModel;
    [SerializeField] private GameObject psuModel;
    [SerializeField] private GameObject ramsModel;

    [Header("Chassis Installation")]
    [SerializeField] private Button installToCaseButton;

    [Header("Visual Styling")]
    [SerializeField] private Color normalButtonColor = new Color(0.14f, 0.16f, 0.20f, 1f); // #242933
    [SerializeField] private Color selectedButtonColor = new Color(0.18f, 0.45f, 0.90f, 1f); // Accent blue
    [SerializeField] private Color normalTextColor = new Color(0.75f, 0.78f, 0.85f, 1f);
    [SerializeField] private Color selectedTextColor = Color.white;

    private static PartSelectionUI _instance;
    public static PartSelectionUI Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = FindAnyObjectByType<PartSelectionUI>();
            }
            return _instance;
        }
        private set => _instance = value;
    }

    public PCPartCategory CurrentCategory { get; private set; } = PCPartCategory.CPU;

    public event Action<PCPartCategory> OnCategorySelected;
    public event Action<string, PCPartCategory> OnPartSelected;

    public TextMeshProUGUI HeaderTitleText => headerTitleText;
    public TextMeshProUGUI ActiveCategoryTitleText => activeCategoryTitleText;
    public ScrollRect PartListScrollView => partListScrollView;
    public RectTransform PartListContent => partListContent;
    public PartCardUI PartCardPrefab => partCardPrefab;
    public List<CategoryButtonBinding> CategoryButtons => categoryButtons;
    public Button InstallToCaseButton => installToCaseButton;

    public static GameObject GetCurrentMotherboard()
    {
        // 1. Check occupied Motherboard MountSlot
        var moboSlot = MountSlot.FindSlotForCategory(PCPartCategory.Motherboard);
        if (moboSlot != null && moboSlot.IsOccupied && moboSlot.InstalledPartTransform != null)
        {
            return moboSlot.InstalledPartTransform.gameObject;
        }

        // 2. Check currently staged motherboard
        if (PartStagingController.Instance != null &&
            PartStagingController.Instance.CurrentlyStagedPart != null &&
            PartStagingController.Instance.StagedCategory == PCPartCategory.Motherboard)
        {
            return PartStagingController.Instance.CurrentlyStagedPart;
        }

        return null;
    }

    public void RefreshCurrentCategory()
    {
        PopulateCategoryList(CurrentCategory);
    }

    public void SetReferences(
        TextMeshProUGUI header,
        TextMeshProUGUI activeCategory,
        List<CategoryButtonBinding> buttons,
        ScrollRect scrollView,
        RectTransform content,
        PartCardUI cardPrefab = null)
    {
        headerTitleText = header;
        activeCategoryTitleText = activeCategory;
        categoryButtons = buttons;
        partListScrollView = scrollView;
        partListContent = content;
        if (cardPrefab != null)
        {
            partCardPrefab = cardPrefab;
        }
    }

    public void SetCategoryIcons(
        Sprite cpu, Sprite mb, Sprite gpu, Sprite ram,
        Sprite storage, Sprite psu, Sprite cooling, Sprite casing)
    {
        cpuIcon = cpu;
        motherboardIcon = mb;
        gpuIcon = gpu;
        ramIcon = ram;
        storageIcon = storage;
        psuIcon = psu;
        coolingIcon = cooling;
        casingIcon = casing;
    }

    public void SetModelAssets(
        GameObject casing, GameObject fans, GameObject gpu, GameObject hardisk,
        GameObject heatsink, GameObject motherboards, GameObject nvme, GameObject psu, GameObject rams,
        GameObject processors = null)
    {
        casingModel = casing;
        fansModel = fans;
        graphicCardModel = gpu;
        hardiskModel = hardisk;
        heatsinkModel = heatsink;
        motherboardsModel = motherboards;
        nvmeModel = nvme;
        psuModel = psu;
        ramsModel = rams;
        if (processors != null) processorsModel = processors;
    }

    public GameObject GetModelAssetForPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;

        // 1. Runtime & Build-safe lookup (ensures Android & Windows builds load the exact same normalized .prefabs as Unity Editor!)
        if (partPrefabLookup != null)
        {
            string normPath = path.Replace('\\', '/').Trim();
            for (int i = 0; i < partPrefabLookup.Count; i++)
            {
                var entry = partPrefabLookup[i];
                if (entry.prefab != null && !string.IsNullOrEmpty(entry.assetPath) &&
                    string.Equals(entry.assetPath.Replace('\\', '/').Trim(), normPath, StringComparison.OrdinalIgnoreCase))
                {
                    return entry.prefab;
                }
            }
        }

#if UNITY_EDITOR
        var direct = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (direct != null) return direct;
#endif

        string lower = path.ToLowerInvariant();
        GameObject target = null;
        if (lower.Contains("casing")) target = casingModel;
        else if (lower.Contains("fans")) target = fansModel;
        else if (lower.Contains("graphic") || lower.Contains("gpu")) target = graphicCardModel;
        else if (lower.Contains("hardisk")) target = hardiskModel;
        else if (lower.Contains("heatsink")) target = heatsinkModel;
        else if (lower.Contains("motherboard")) target = motherboardsModel;
        else if (lower.Contains("nvme")) target = nvmeModel;
        else if (lower.Contains("processor") || lower.Contains("cpu")) target = processorsModel;
        else if (lower.Contains("psu")) target = psuModel;
        else if (lower.Contains("ram")) target = ramsModel;

        if (target != null) return target;

#if UNITY_EDITOR
        string normalized = path.TrimEnd('/', '\\');
        if (!normalized.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) && !normalized.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase))
        {
            var withGlb = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(normalized + ".glb");
            if (withGlb != null) return withGlb;

            string filename = System.IO.Path.GetFileName(normalized);
            var inModels = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/{filename}.glb");
            if (inModels != null) return inModels;

            var inProcessors = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Processors/{filename}.prefab");
            if (inProcessors != null) return inProcessors;
        }
#endif
        return null;
    }

    private void Awake()
    {
        Instance = this;
        InitializeButtons();
    }

    private void Start()
    {
        if (installToCaseButton != null)
        {
            installToCaseButton.onClick.AddListener(InstallCurrentPart);
        }
        SelectCategory(PCPartCategory.CPU);
    }

    public void InstallCurrentPart()
    {
        if (PartStagingController.Instance != null && PartStagingController.Instance.CurrentlyStagedPart != null)
        {
            PartStagingController.Instance.InstallStagedPart();
        }
        else if (PartSpawner.Instance != null)
        {
            PartSpawner.Instance.InstallCurrentPartToChassis();
        }
    }

    private void InitializeButtons()
    {
        if (categoryButtons == null) return;

        for (int i = 0; i < categoryButtons.Count; i++)
        {
            var binding = categoryButtons[i];
            if (binding.category == PCPartCategory.CPU && binding.buttonText != null)
            {
                binding.buttonText.text = "PROCESSOR";
            }
            if (binding.button != null)
            {
                var cat = binding.category;
                binding.button.onClick.RemoveAllListeners();
                binding.button.onClick.AddListener(() => SelectCategory(cat));
            }
        }
    }

    public void SelectCategory(string categoryName)
    {
        string normalized = categoryName.Replace(" ", "");
        if (string.Equals(normalized, "Processor", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Processors", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "CPU", StringComparison.OrdinalIgnoreCase))
        {
            SelectCategory(PCPartCategory.CPU);
            return;
        }

        if (string.Equals(normalized, "CoolingFans", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Cooler", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, "Fans", StringComparison.OrdinalIgnoreCase))
        {
            SelectCategory(PCPartCategory.Cooler);
            return;
        }

        if (Enum.TryParse<PCPartCategory>(normalized, true, out var parsedCategory))
        {
            SelectCategory(parsedCategory);
        }
        else
        {
            Debug.LogWarning($"[PartSelectionUI] Unknown category name: {categoryName}");
        }
    }

    public void SelectCategory(PCPartCategory category)
    {
        CurrentCategory = category;

        string displayName = GetCategoryDisplayName(category);

        if (activeCategoryTitleText != null)
        {
            activeCategoryTitleText.text = displayName.ToUpper();
        }

        UpdateCategoryButtonVisuals();
        PopulateCategoryList(category);

        OnCategorySelected?.Invoke(category);
    }

    private void UpdateCategoryButtonVisuals()
    {
        if (categoryButtons == null) return;

        for (int i = 0; i < categoryButtons.Count; i++)
        {
            var binding = categoryButtons[i];
            bool isSelected = binding.category == CurrentCategory;

            if (binding.buttonImage != null)
            {
                binding.buttonImage.color = isSelected ? selectedButtonColor : normalButtonColor;
            }

            if (binding.buttonText != null)
            {
                binding.buttonText.color = isSelected ? selectedTextColor : normalTextColor;
                binding.buttonText.fontStyle = isSelected ? FontStyles.Bold : FontStyles.Normal;
            }
        }
    }

    public void PopulateCategoryList(PCPartCategory category)
    {
        // 1. Destroy ALL existing children inside the container before instantiating new ones
        var existingChildren = new List<GameObject>();
        foreach (Transform child in partListContent)
        {
            existingChildren.Add(child.gameObject);
        }

        foreach (var childGo in existingChildren)
        {
            childGo.SetActive(false);
            if (Application.isPlaying)
            {
                childGo.transform.SetParent(null);
                Destroy(childGo);
            }
            else
            {
                DestroyImmediate(childGo);
            }
        }

        // 2. Get part data for category
        var parts = GetPartsForCategory(category);
        var icon = GetCategoryIcon(category);

        // Processor Compatibility Filtering: Only show processors compatible with current motherboard.
        // If no compatible processor is available, show as Out of Stock for this motherboard.
        if (category == PCPartCategory.CPU)
        {
            var currentMobo = GetCurrentMotherboard();
            if (currentMobo != null)
            {
                string moboSocket = Core.CompatibilityEngine.GetSocket(currentMobo);
                string moboName = Core.CompatibilityEngine.GetPartDisplayName(currentMobo);

                var compatibleParts = new List<PartItemData>();
                foreach (var part in parts)
                {
                    string cpuSocket = Core.CompatibilityEngine.ExtractSocket(part.specs);
                    if (string.IsNullOrEmpty(cpuSocket) || cpuSocket == "Unknown")
                    {
                        cpuSocket = Core.CompatibilityEngine.GetSocket(part.partName);
                    }

                    if (Core.CompatibilityEngine.ValidateCPUMotherboard(cpuSocket, moboSocket))
                    {
                        compatibleParts.Add(part);
                    }
                }

                if (compatibleParts.Count > 0)
                {
                    parts = compatibleParts;
                    if (activeCategoryTitleText != null)
                    {
                        activeCategoryTitleText.text = $"PROCESSOR ({moboSocket.ToUpper()} COMPATIBLE)";
                    }
                }
                else
                {
                    // No processors in stock for this motherboard's socket!
                    if (activeCategoryTitleText != null)
                    {
                        activeCategoryTitleText.text = $"PROCESSOR (OUT OF STOCK FOR {moboSocket.ToUpper()})";
                    }

                    var outOfStockCard = Instantiate(partCardPrefab, partListContent);
                    outOfStockCard.Setup(
                        $"[OUT OF STOCK] Processor",
                        $"No processor available for {moboName} ({moboSocket} socket)",
                        icon,
                        () =>
                        {
                            UI.FeedbackToastUI.Show($"Out of stock: No processor available for {moboName} ({moboSocket}).", true);
                        },
                        () =>
                        {
                            UI.FeedbackToastUI.Show($"Out of stock: Current motherboard ({moboName}) requires a {moboSocket} CPU, which is currently unavailable.", true);
                        }
                    );

                    // Force layout rebuild and return
                    LayoutRebuilder.ForceRebuildLayoutImmediate(partListContent);
                    if (partListScrollView != null)
                    {
                        partListScrollView.normalizedPosition = new Vector2(0f, 1f);
                    }
                    return;
                }
            }
        }

        // 3. Instantiate cards
        foreach (var part in parts)
        {
            var card = Instantiate(partCardPrefab, partListContent);
            string partName = part.partName;
            var currentPartData = part;

            card.Setup(partName, part.specs, icon, () =>
            {
                if (PartStagingController.BlockIfSystemPoweredOn("install or swap parts")) return;

                Debug.Log("[PartSelection] Selected: " + partName);

                // Stage 3D part at AssemblyStagingPoint outside open casing chamber
                var modelPrefab = GetModelAssetForPath(currentPartData.modelPath);
                var resolvedCategory = PartSpawner.ResolveCategory(currentPartData.childName ?? partName, currentPartData.modelPath, category);

                if (PartStagingController.Instance != null)
                {
                    if (PartStagingController.Instance.IsReAdjusting)
                    {
                        PartStagingController.Instance.ExitReAdjustmentMode();
                    }
                    PartStagingController.Instance.StagePart(modelPrefab, currentPartData.childName, resolvedCategory, currentPartData.partName, currentPartData.specs);
                }

                // If education panel is open or selected, refresh its content
                if (UI.EducationInfoUI.Instance != null && UI.EducationInfoUI.Instance.IsOpen)
                {
                    UI.EducationInfoUI.Instance.InspectPart(Core.PartInfoData.GetInfoForPart(partName, resolvedCategory));
                }

                OnPartSelected?.Invoke(partName, resolvedCategory);
            },
            () =>
            {
                // Explicit Info button clicked on card
                var resolvedCategory = PartSpawner.ResolveCategory(currentPartData.childName ?? partName, currentPartData.modelPath, category);
                if (UI.EducationInfoUI.Instance != null)
                {
                    UI.EducationInfoUI.Instance.InspectPart(Core.PartInfoData.GetInfoForPart(partName, resolvedCategory));
                }
            });
        }

        // 4. Force layout rebuild immediately to prevent card overlaps
        LayoutRebuilder.ForceRebuildLayoutImmediate(partListContent);

        // Reset scroll position to top
        if (partListScrollView != null)
        {
            partListScrollView.normalizedPosition = new Vector2(0f, 1f);
        }
    }

    private readonly Dictionary<PCPartCategory, Sprite> runtimeIconCache = new Dictionary<PCPartCategory, Sprite>();

    public Sprite GetCategoryIcon(PCPartCategory category)
    {
        // Give Fans its own distinct RGB fan icon from Resources/PartIcons/fans_icon
        if (category == PCPartCategory.Fans)
        {
            var fanSp = LoadRuntimePartIcon(PCPartCategory.Fans, "PartIcons/fans_icon");
            if (fanSp != null) return fanSp;
        }

        Sprite assigned = category switch
        {
            PCPartCategory.CPU => cpuIcon,
            PCPartCategory.Motherboard => motherboardIcon,
            PCPartCategory.GPU => gpuIcon,
            PCPartCategory.RAM => ramIcon,
            PCPartCategory.Storage => storageIcon,
            PCPartCategory.PSU => psuIcon,
            PCPartCategory.Cooler => coolingIcon,
            PCPartCategory.Fans => coolingIcon,
            PCPartCategory.Casing => casingIcon,
            _ => null
        };

        if (assigned != null) return assigned;

        string resourcePath = category switch
        {
            PCPartCategory.CPU => "PartIcons/cpu_icon",
            PCPartCategory.Motherboard => "PartIcons/motherboard_icon",
            PCPartCategory.GPU => "PartIcons/gpu_icon",
            PCPartCategory.RAM => "PartIcons/ram_icon",
            PCPartCategory.Storage => "PartIcons/storage_icon",
            PCPartCategory.PSU => "PartIcons/psu_icon",
            PCPartCategory.Cooler => "PartIcons/cooler_icon",
            PCPartCategory.Fans => "PartIcons/fans_icon",
            PCPartCategory.Casing => "PartIcons/casing_icon",
            _ => null
        };

        return LoadRuntimePartIcon(category, resourcePath);
    }

    private Sprite LoadRuntimePartIcon(PCPartCategory category, string resourcePath)
    {
        if (string.IsNullOrEmpty(resourcePath)) return null;
        if (runtimeIconCache.TryGetValue(category, out Sprite cached) && cached != null)
            return cached;

        Sprite loaded = Resources.Load<Sprite>(resourcePath);
        if (loaded != null)
        {
            runtimeIconCache[category] = loaded;
        }
        return loaded;
    }

    public List<PartItemData> GetPartsForCategory(PCPartCategory category)
    {
        var list = new List<PartItemData>();

        switch (category)
        {
            case PCPartCategory.CPU:
                list.Add(new PartItemData("AMD Ryzen 5 5600X", "AM4 • 6C / 12T • 65W TDP", "Assets/Models/Processors/AMD Ryzen 5 5600X AM4 (PGA 1331).prefab", "AMD Ryzen 5 5600X\tAM4 (PGA 1331)"));
                list.Add(new PartItemData("AMD Ryzen 5 7600", "AM5 • 6C / 12T • 65W TDP", "Assets/Models/Processors/AMD Ryzen 5 7600 AM5.prefab", "AMD Ryzen 5 7600\tAM5"));
                list.Add(new PartItemData("AMD Ryzen 7000 Series", "AM5 / LGA1700 • 105W TDP", "Assets/Models/Processors/AMD LGA1700 RYZEN 7000.prefab", "AMD LGA1700 RYZEN 7000"));
                list.Add(new PartItemData("Intel 9th Gen Core i9", "LGA 1151 • 8C / 16T • 95W TDP", "Assets/Models/Processors/Intel 9th Gen Core i9.prefab", "Intel 9th Gen Core i9"));
                list.Add(new PartItemData("Intel Core i5-661", "LGA 1156 • 2C / 4T • 87W TDP", "Assets/Models/Processors/Intel Core i5-661.prefab", "Intel Core i5-661"));
                list.Add(new PartItemData("Intel Celeron G1610", "LGA 1155 • 2C / 2T • 55W TDP", "Assets/Models/Processors/Intel Celeron G1610 LGA 1155.prefab", "Intel Celeron G1610\tLGA 1155"));
                break;

            case PCPartCategory.Motherboard:
                list.Add(new PartItemData("MSI B450 TOMAHAWK MAX", "ATX • AM4 • DDR4 • PCIe 3.0", "Assets/Models/Motherboards/MSI B450 TOMAHAWK MAX.prefab", "MSI B450 TOMAHAWK MAX"));
                list.Add(new PartItemData("ASUS ROG STRIX B550-A", "ATX • AM4 • DDR4 • PCIe 4.0", "Assets/Models/Motherboards/ASUS ROG STRIX B550-A GAMING.prefab", "ASUS ROG STRIX B550-A GAMING"));
                list.Add(new PartItemData("ASUS ROG STRIX X570-E", "ATX • AM4 • DDR4 • PCIe 4.0", "Assets/Models/Motherboards/ASUS ROG STRIX X570-E GAMING.prefab", "ASUS ROG STRIX X570-E GAMING"));
                list.Add(new PartItemData("ASUS ROG STRIX Z490-E", "ATX • LGA 1200 • DDR4 • PCIe 3.0", "Assets/Models/Motherboards/ASUS ROG STRIX Z490-E GAMING.prefab", "ASUS ROG STRIX Z490-E GAMING"));
                list.Add(new PartItemData("ASUS ROG MAXIMUS IX FORMULA", "ATX • LGA 1151 • DDR4 • Liquid Ready", "Assets/Models/Motherboards/ASUS ROG MAXIMUS IX FORMULA.prefab", "ASUS ROG MAXIMUS IX FORMULA"));
                list.Add(new PartItemData("ASUS TUF GAMING B660M-PLUS", "Micro-ATX • LGA 1700 • DDR4", "Assets/Models/Motherboards/ASUS TUF GAMING B660M-PLUS WIFI D4.prefab", "ASUS TUF GAMING B660M-PLUS WIFI D4"));
                list.Add(new PartItemData("NZXT N7 Z490", "ATX • LGA 1200 • DDR4 • Matte Armor", "Assets/Models/Motherboards/NZXT N7 Z490.prefab", "NZXT N7 Z490"));
                break;

            case PCPartCategory.GPU:
                list.Add(new PartItemData("GeForce RTX 3080 Gaming", "10GB GDDR6X • 320W • PCIe 4.0", "Assets/Models/Graphic Card/Rtx 3080.prefab", "Rtx 3080"));
                list.Add(new PartItemData("GeForce RTX 3060 Ti", "8GB GDDR6 • 200W • PCIe 4.0", "Assets/Models/Graphic Card/RTX_3060Ti.prefab", "RTX_3060Ti"));
                list.Add(new PartItemData("Radeon RX 580 Gaming", "8GB GDDR5 • 185W • PCIe 3.0", "Assets/Models/Graphic Card/AMD RX 580.prefab", "AMD RX 580"));
                list.Add(new PartItemData("Radeon RX Vega 64", "8GB HBM2 • 295W • PCIe 3.0", "Assets/Models/Graphic Card/Radeon RX Vega.prefab", "Radeon RX Vega"));
                list.Add(new PartItemData("GeForce GTX 750 Ti", "2GB GDDR5 • 60W • PCIe 3.0", "Assets/Models/Graphic Card/GTX 750 ti.prefab", "GTX 750 ti"));
                list.Add(new PartItemData("Radeon R7 Series", "2GB DDR3 • 30W • Low Profile", "Assets/Models/Graphic Card/R7 Amd.prefab", "R7 Amd"));
                break;

            case PCPartCategory.RAM:
                list.Add(new PartItemData("Kingston HyperX FURY DDR4", "16GB (2x8GB) • 3200MHz • CL16", "Assets/Models/Rams.glb", ")\tKingston HyperX FURY DDR4"));
                list.Add(new PartItemData("Crucial Ballistix DDR4", "16GB (2x8GB) • 3600MHz • CL16", "Assets/Models/Rams.glb", "Crucial Ballistix DDR4"));
                list.Add(new PartItemData("Gradient RGB DDR4", "32GB (2x16GB) • 3600MHz • RGB", "Assets/Models/Rams.glb", "GradienT RGB DDR4"));
                list.Add(new PartItemData("Standard DDR4", "8GB (1x8GB) • 2666MHz • 1.2V", "Assets/Models/Rams.glb", "Standard DDR4"));
                list.Add(new PartItemData("Performance DDR4", "16GB (2x8GB) • 3000MHz • Low Profile", "Assets/Models/Rams.glb", "DDR4"));
                break;

            case PCPartCategory.Storage:
                list.Add(new PartItemData("Gen4 Corsair NVME", "1TB M.2 NVMe • 7000 MB/s Read", "Assets/Models/Nvme.glb", "Gen4 Corsair NVME"));
                list.Add(new PartItemData("Samsung 970 EVO 500GB 2280", "500GB M.2 NVMe • 3500 MB/s", "Assets/Models/Nvme.glb", "NVME 970EVO 500GB 2280 "));
                list.Add(new PartItemData("WD Blue M.2 2280 500GB", "500GB M.2 SATA/NVMe SSD", "Assets/Models/Nvme.glb", "M2 2280 WD 500GB"));
                list.Add(new PartItemData("SSD 1TB 2.5\"", "1TB SATA III 2.5\" SSD • 560 MB/s", "Assets/Models/Hardisk.glb", "SSD 1tb 2.5"));
                list.Add(new PartItemData("SSD 250GB 2.5\"", "250GB SATA III 2.5\" SSD • 540 MB/s", "Assets/Models/Hardisk.glb", "SSD 250gb 2.5 "));
                list.Add(new PartItemData("WD Blue 1TB HDD", "1TB 3.5\" SATA • 7200 RPM", "Assets/Models/Hardisk.glb", "HDD 1tb WD"));
                list.Add(new PartItemData("Seagate Barracuda 1TB 2.5\"", "1TB 2.5\" SATA • 5400 RPM", "Assets/Models/Hardisk.glb", "HDD 1tb seagate 2.5"));
                list.Add(new PartItemData("WD Green 1TB HDD", "1TB 3.5\" SATA • Low Power Eco", "Assets/Models/Hardisk.glb", "HDD 1tb green"));
                break;

            case PCPartCategory.PSU:
                list.Add(new PartItemData("PSU 500W Standard", "500 Watt • 80 Plus Bronze Certified", "Assets/Models/PSU.glb", "PSU 500watt"));
                list.Add(new PartItemData("PSU 1000W Modular", "1000 Watt • 80 Plus Gold • Fully Modular", "Assets/Models/PSU.glb", "PSU 1000W"));
                break;

            case PCPartCategory.CoolingFans:
                list.Add(new PartItemData("AMD Heatsink w/ Fan", "AMD Wraith Air Cooler with Fan", "Assets/Models/Heatsink/AMD Heatsink w Fan.prefab", "AMD Heatsink w Fan"));
                list.Add(new PartItemData("Fan 1 RGB", "120mm PWM • ARGB Lighting • 1800 RPM", "Assets/Models/Fans/Fan 1 RGB.prefab", "Fan 1 RGB"));
                list.Add(new PartItemData("Liquid Cooling Heatsink", "240mm AIO Liquid Cooler • Dual 120mm", "Assets/Models/Heatsink.glb", "Liquid Cooling Hearsink"));
                list.Add(new PartItemData("Simple Heatsink", "Compact Tower Air Cooler", "Assets/Models/Heatsink.glb", "Simple heatsink"));
                break;

            case PCPartCategory.Casing:
                string activeCaseName = Building.CasingManager.GetActiveCasingOrFallback()?.name ?? "Casing 5";
                string Label(string baseName) => string.Equals(activeCaseName.Trim(), baseName, StringComparison.OrdinalIgnoreCase) ? baseName + " (Active)" : baseName;
                list.Add(new PartItemData(Label("Casing 1"), "Mid Tower • Glass Panel • Mesh Front", "Assets/Models/Casing.glb", "Casing 1"));
                list.Add(new PartItemData(Label("Casing 2"), "Micro-ATX Mini Tower • Compact Size", "Assets/Models/Casing.glb", "Casing 2"));
                list.Add(new PartItemData(Label("Casing 5"), "Mid Tower • Glass Side Panel • Mounted", "Assets/Models/Casing.glb", "Casing 5"));
                list.Add(new PartItemData(Label("Casing 6"), "Open Frame Showcase Chassis", "Assets/Models/Casing.glb", "Casing 6"));
                list.Add(new PartItemData(Label("Casing 9"), "Workstation ATX Chassis", "Assets/Models/Casing.glb", "Casing 9"));
                list.Add(new PartItemData(Label("Casing 10"), "Sound-Dampened Silent Tower", "Assets/Models/Casing.glb", "Casing 10"));
                break;
        }

        return list;
    }

    public string GetCategoryDisplayName(PCPartCategory category)
    {
        return category switch
        {
            PCPartCategory.CPU => "Processor",
            PCPartCategory.Motherboard => "Motherboard",
            PCPartCategory.GPU => "GPU",
            PCPartCategory.RAM => "RAM",
            PCPartCategory.Storage => "Storage",
            PCPartCategory.PSU => "PSU",
            PCPartCategory.Cooler => "Cooling Fans",
            PCPartCategory.Fans => "Cooling Fans",
            PCPartCategory.Casing => "Casing",
            _ => category.ToString()
        };
    }
}
