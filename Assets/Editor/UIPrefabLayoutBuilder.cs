using System;
using System.Collections.Generic;
using System.IO;
using Game.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class UIPrefabLayoutBuilder
{
    private const string ItemArtDir = "Assets/Art_Source/美術/UI/戰鬥介面/Item";
    private const string SettingsArtDir = "Assets/Art_Source/美術/UI/設定介面";
    private const string CubicFontPath = "Assets/Art_Source/Cubic-11-main/fonts/ttf/Cubic_11 SDF 1.asset";
    private const string MaterialsDir = "Assets/_Game/UI/Materials";
    private const string BagOutlineMatPath = "Assets/_Game/UI/Materials/Cubic_11_BagWhiteOutline.mat";

    private const string SlotItemPrefabPath = "Assets/_Game/UI/Prefabs/Base/Slot/Slot_Item.prefab";
    private const string BagMenuPrefabPath = "Assets/_Game/UI/Prefabs/Menus/BagMenu.prefab";
    private const string SettingsWindowPrefabPath = "Assets/_Game/UI/Prefabs/Windows/SettingsWindow.prefab";

    private const string PreviewOutputDir = @"C:\Users\allen\.gemini\antigravity-cli\brain\dd77265a-3866-46ff-ae0c-d420194eb22f\scratch";

    private static readonly Color ColorPureBlue = new Color(0f, 0f, 1f, 1f);
    private static readonly Color ColorPurePink = new Color(1f, 0f, 1f, 1f);
    private static readonly Color ColorSubPageTextBlue = new Color(0x5D / 255f, 0x96 / 255f, 0xEB / 255f, 1f);
    private static readonly Color ColorSubPageShadowPurple = new Color(0x9A / 255f, 0x63 / 255f, 0xBA / 255f, 1f);
    private static readonly Color ColorSettingsTitleTop = new Color(0x9A / 255f, 0x63 / 255f, 0xBA / 255f, 1f);
    private static readonly Color ColorSettingsTitleShadow = new Color(0x5C / 255f, 0x97 / 255f, 0xEB / 255f, 1f);
    private static readonly Color ColorTooltipText = new Color(0x10 / 255f, 0x10 / 255f, 0x40 / 255f, 1f);

    private class SpriteConfig
    {
        public string Path;
        public FilterMode Filter;
        public Vector4 Border;
        public SpriteConfig(string path, FilterMode filter, Vector4 border = default)
        {
            Path = path;
            Filter = filter;
            Border = border;
        }
    }

    private static readonly SpriteConfig[] AllSprites =
    {
        // Item UI (12 sprites)
        new SpriteConfig($"{ItemArtDir}/UI_Item_Bg_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_CloseBtn_Normal.png", FilterMode.Point),
        new SpriteConfig($"{ItemArtDir}/UI_Item_FolderDecor_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_HealPotion_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_ItemWin_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_MoneyWin_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_Money_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_Multiply_Blue.png", FilterMode.Point),
        new SpriteConfig($"{ItemArtDir}/UI_Item_Multiply_Pink.png", FilterMode.Point),
        new SpriteConfig($"{ItemArtDir}/UI_Item_PoisonPotion_Default.png", FilterMode.Bilinear),
        new SpriteConfig($"{ItemArtDir}/UI_Item_ReadmeIcon_Default.png", FilterMode.Point),
        new SpriteConfig($"{ItemArtDir}/UI_Item_Slot_Selected.png", FilterMode.Point),

        // Settings UI - Common (3 sprites)
        new SpriteConfig($"{SettingsArtDir}/Common/UI_Settings_Common_BackBtn_Normal.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/Common/UI_Settings_Common_BackBtn_Selected.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/Common/UI_Settings_Common_Shadow_Default.png", FilterMode.Bilinear),

        // Settings UI - Main (4 sprites)
        new SpriteConfig($"{SettingsArtDir}/Main/UI_Settings_Main_Bg_Default.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/Main/UI_Settings_Main_Cursor_Selected.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/Main/UI_Settings_Main_TabBtn_Normal.png", FilterMode.Point, new Vector4(10, 10, 10, 10)),
        new SpriteConfig($"{SettingsArtDir}/Main/UI_Settings_Main_TabBtn_Selected.png", FilterMode.Point, new Vector4(10, 10, 10, 10)),

        // Settings UI - SubPages (7 sprites)
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Bg_Default.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_RowFrame_Default.png", FilterMode.Point, new Vector4(10, 10, 10, 10)),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Slider_Bg.png", FilterMode.Point, new Vector4(8, 8, 8, 8)),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Slider_Fill.png", FilterMode.Point, new Vector4(8, 8, 8, 8)),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Slider_Handle.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Toggle_Off.png", FilterMode.Point),
        new SpriteConfig($"{SettingsArtDir}/SubPages/UI_Settings_SubPages_Toggle_On.png", FilterMode.Point),
    };

    [MenuItem("Tools/UI/Build BagMenu & Settings Prefabs")]
    public static void BuildAndVerifyAll()
    {
        Debug.Log("[UIPrefabLayoutBuilder] Starting configure + build + preview...");

        Dictionary<string, Sprite> sprites = ConfigureAndLoadSprites();
        TMP_FontAsset cubicFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(CubicFontPath);
        if (cubicFont == null)
        {
            throw new Exception($"Missing TMP_FontAsset at {CubicFontPath}");
        }

        Material bagOutlineMat = CreateOrUpdateBagOutlineMaterial(cubicFont);

        BuildSlotItemPrefab(sprites, cubicFont, bagOutlineMat);
        BuildBagMenuPrefab(sprites, cubicFont);
        BuildSettingsWindowPrefab(sprites, cubicFont);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        RenderAllPreviews(sprites);

        Debug.Log("[UIPrefabLayoutBuilder] Completed successfully!");
        if (!Application.isBatchMode)
        {
            EditorUtility.DisplayDialog("UI Layout Builder", "已完成美術設定、Prefab 排版與預覽截圖！", "OK");
        }
    }

    private static Dictionary<string, Sprite> ConfigureAndLoadSprites()
    {
        var map = new Dictionary<string, Sprite>();
        foreach (var cfg in AllSprites)
        {
            var importer = AssetImporter.GetAtPath(cfg.Path) as TextureImporter;
            if (importer == null)
            {
                throw new Exception($"TextureImporter not found for {cfg.Path}");
            }

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
            if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
            if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.maxTextureSize != 2048) { importer.maxTextureSize = 2048; dirty = true; }
            if (importer.filterMode != cfg.Filter) { importer.filterMode = cfg.Filter; dirty = true; }
            if (importer.spriteBorder != cfg.Border) { importer.spriteBorder = cfg.Border; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed && cfg.Filter == FilterMode.Point)
            {
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                dirty = true;
            }
            if (importer.textureCompression != TextureImporterCompression.CompressedHQ && cfg.Filter == FilterMode.Bilinear)
            {
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                dirty = true;
            }

            var defaultPlatform = importer.GetDefaultPlatformTextureSettings();
            if (defaultPlatform.maxTextureSize != 2048 ||
                (cfg.Filter == FilterMode.Point && defaultPlatform.textureCompression != TextureImporterCompression.Uncompressed) ||
                (cfg.Filter == FilterMode.Bilinear && defaultPlatform.textureCompression != TextureImporterCompression.CompressedHQ))
            {
                defaultPlatform.maxTextureSize = 2048;
                defaultPlatform.textureCompression = cfg.Filter == FilterMode.Point
                    ? TextureImporterCompression.Uncompressed
                    : TextureImporterCompression.CompressedHQ;
                importer.SetPlatformTextureSettings(defaultPlatform);
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        AssetDatabase.Refresh();

        foreach (var cfg in AllSprites)
        {
            Sprite s = AssetDatabase.LoadAssetAtPath<Sprite>(cfg.Path);
            if (s == null)
            {
                throw new Exception($"Failed to load Sprite at {cfg.Path}");
            }
            string key = Path.GetFileNameWithoutExtension(cfg.Path);
            map[key] = s;
        }

        Debug.Log($"[UIPrefabLayoutBuilder] Configured and loaded {map.Count} sprites.");
        return map;
    }

    private static Material CreateOrUpdateBagOutlineMaterial(TMP_FontAsset cubicFont)
    {
        if (!AssetDatabase.IsValidFolder(MaterialsDir))
        {
            AssetDatabase.CreateFolder("Assets/_Game/UI", "Materials");
        }

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(BagOutlineMatPath);
        if (mat == null)
        {
            mat = new Material(cubicFont.material);
            mat.name = "Cubic_11_BagWhiteOutline";
            AssetDatabase.CreateAsset(mat, BagOutlineMatPath);
        }
        else
        {
            mat.CopyPropertiesFromMaterial(cubicFont.material);
        }

        mat.EnableKeyword("OUTLINE_ON");
        mat.SetFloat("_FaceDilate", 0.08f);
        mat.SetFloat("_OutlineWidth", 0.08f);
        mat.SetColor("_OutlineColor", Color.white);
        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static void ClearChildren(GameObject root)
    {
        for (int i = root.transform.childCount - 1; i >= 0; i--)
        {
            UnityEngine.Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        }
    }

    private static RectTransform CreateUIObject(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        int uiLayer = LayerMask.NameToLayer("UI");
        if (uiLayer >= 0) go.layer = uiLayer;
        go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>();
        rt.localScale = Vector3.one;
        rt.localRotation = Quaternion.identity;
        return rt;
    }

    private static void SetStretch(RectTransform rt, Vector2 offsetMin, Vector2 offsetMax)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;
    }

    private static void SetCentered(RectTransform rt, Vector2 anchoredPos, Vector2 sizeDelta)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = sizeDelta;
    }

    private static TextMeshProUGUI AddTMP(
        GameObject go,
        TMP_FontAsset font,
        string text,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment,
        TextWrappingModes wrap = TextWrappingModes.NoWrap,
        Material sharedMat = null)
    {
        var tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.font = font;
        if (sharedMat != null)
        {
            tmp.fontSharedMaterial = sharedMat;
        }
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.textWrappingMode = wrap;
        tmp.overflowMode = TextOverflowModes.Overflow;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static void BuildSlotItemPrefab(Dictionary<string, Sprite> sprites, TMP_FontAsset cubicFont, Material outlineMat)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(SlotItemPrefabPath);
        try
        {
            ClearChildren(root);

            var rootRt = root.GetComponent<RectTransform>();
            rootRt.anchorMin = new Vector2(0f, 1f);
            rootRt.anchorMax = new Vector2(0f, 1f);
            rootRt.pivot = new Vector2(0.5f, 0.5f);
            rootRt.anchoredPosition = Vector2.zero;
            rootRt.sizeDelta = new Vector2(215f, 216f);

            var rootImg = root.GetComponent<Image>();
            if (rootImg == null) rootImg = root.AddComponent<Image>();
            rootImg.enabled = true;
            rootImg.sprite = null;
            rootImg.color = new Color(1f, 1f, 1f, 0f);
            rootImg.raycastTarget = true;

            var slotItem = root.GetComponent<SlotItem>();
            if (slotItem == null) slotItem = root.AddComponent<SlotItem>();

            // Root Button (same GO as raycastTarget Image so EventSystem always receives clicks)
            var btn = root.GetComponent<Button>();
            if (btn == null) btn = root.AddComponent<Button>();
            btn.enabled = true;
            btn.transition = Selectable.Transition.None;
            btn.targetGraphic = rootImg;

            // Selected highlight background
            var selectedRt = CreateUIObject("SelectedBg", root.transform);
            SetStretch(selectedRt, Vector2.zero, Vector2.zero);
            var selectedImg = selectedRt.gameObject.AddComponent<Image>();
            selectedImg.sprite = sprites["UI_Item_Slot_Selected"];
            selectedImg.color = Color.white;
            selectedImg.raycastTarget = false;
            selectedRt.gameObject.SetActive(false);

            // Item container (plain RectTransform; Button is on root Slot_Item)
            var itemRt = CreateUIObject("Item", root.transform);
            SetStretch(itemRt, Vector2.zero, Vector2.zero);

            // Item icon
            var iconRt = CreateUIObject("Item Image", itemRt);
            iconRt.anchorMin = new Vector2(0.08f, 0.08f);
            iconRt.anchorMax = new Vector2(0.92f, 0.92f);
            iconRt.pivot = new Vector2(0.5f, 0.5f);
            iconRt.offsetMin = Vector2.zero;
            iconRt.offsetMax = Vector2.zero;
            var iconImg = iconRt.gameObject.AddComponent<Image>();
            iconImg.sprite = null;
            iconImg.color = Color.white;
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;

            // QuantityGroup (bottom-right)
            var qtyGroupRt = CreateUIObject("QuantityGroup", itemRt);
            qtyGroupRt.anchorMin = new Vector2(1f, 0f);
            qtyGroupRt.anchorMax = new Vector2(1f, 0f);
            qtyGroupRt.pivot = new Vector2(1f, 0f);
            qtyGroupRt.anchoredPosition = new Vector2(-6f, 6f);
            qtyGroupRt.sizeDelta = new Vector2(140f, 52f);

            var hlg = qtyGroupRt.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.childAlignment = TextAnchor.LowerRight;
            hlg.spacing = 2f;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            var mulRt = CreateUIObject("Image_Multiply", qtyGroupRt);
            mulRt.sizeDelta = new Vector2(29f, 30f);
            var mulImg = mulRt.gameObject.AddComponent<Image>();
            mulImg.sprite = sprites["UI_Item_Multiply_Blue"];
            mulImg.color = Color.white;
            mulImg.preserveAspect = true;
            mulImg.raycastTarget = false;

            var qtyTextRt = CreateUIObject("Text_ItemQuantity", qtyGroupRt);
            qtyTextRt.sizeDelta = new Vector2(72f, 46f);
            var qtyTmp = AddTMP(qtyTextRt.gameObject, cubicFont, "01", 44f, ColorPureBlue, TextAlignmentOptions.BottomLeft, TextWrappingModes.NoWrap, outlineMat);

            // Bind SlotItem serialized fields
            var so = new SerializedObject(slotItem);
            so.FindProperty("canClickSlotItemBtn").boolValue = true;
            so.FindProperty("applyRarityColorToRoot").boolValue = false;
            so.FindProperty("objItemInSlot").objectReferenceValue = itemRt.gameObject;
            so.FindProperty("imageItemIcon").objectReferenceValue = iconImg;
            so.FindProperty("textItemQuantity").objectReferenceValue = qtyTmp;
            so.FindProperty("selectedHighlightObject").objectReferenceValue = selectedRt.gameObject;
            so.FindProperty("multiplyIcon").objectReferenceValue = mulImg;
            so.FindProperty("blueMultiplySprite").objectReferenceValue = sprites["UI_Item_Multiply_Blue"];
            so.FindProperty("pinkMultiplySprite").objectReferenceValue = sprites["UI_Item_Multiply_Pink"];
            so.FindProperty("defaultQuantityColor").colorValue = ColorPureBlue;
            so.FindProperty("pinkQuantityColor").colorValue = ColorPurePink;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, SlotItemPrefabPath);
            Debug.Log("[UIPrefabLayoutBuilder] Saved Slot_Item.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void BuildBagMenuPrefab(Dictionary<string, Sprite> sprites, TMP_FontAsset cubicFont)
    {
        GameObject slotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlotItemPrefabPath);
        if (slotPrefab == null) throw new Exception($"Missing {SlotItemPrefabPath}");

        GameObject root = PrefabUtility.LoadPrefabContents(BagMenuPrefabPath);
        try
        {
            ClearChildren(root);

            var canvas = root.GetComponent<Canvas>();
            if (canvas == null) canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1;

            var scaler = root.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (root.GetComponent<GraphicRaycaster>() == null) root.AddComponent<GraphicRaycaster>();

            var bagMenu = root.GetComponent<BagMenu>();
            if (bagMenu == null) throw new Exception("BagMenu component missing on BagMenu.prefab");

            // 1. Bg (raycastTarget = false so dragging outside ItemWindow drops into the world)
            var bgRt = CreateUIObject("Bg", root.transform);
            SetStretch(bgRt, Vector2.zero, Vector2.zero);
            var bgImg = bgRt.gameObject.AddComponent<Image>();
            bgImg.sprite = sprites["UI_Item_Bg_Default"];
            bgImg.color = Color.white;
            bgImg.raycastTarget = false;

            // 2. FolderDecor
            var folderRt = CreateUIObject("FolderDecor", root.transform);
            SetCentered(folderRt, new Vector2(49f, -8f), new Vector2(1566f, 952f));
            var folderImg = folderRt.gameObject.AddComponent<Image>();
            folderImg.sprite = sprites["UI_Item_FolderDecor_Default"];
            folderImg.color = Color.white;
            folderImg.raycastTarget = false;

            // 3. ReadmeIcon
            var readmeRt = CreateUIObject("ReadmeIcon", root.transform);
            SetCentered(readmeRt, new Vector2(-811.5f, 25f), new Vector2(115f, 148f));
            var readmeImg = readmeRt.gameObject.AddComponent<Image>();
            readmeImg.sprite = sprites["UI_Item_ReadmeIcon_Default"];
            readmeImg.color = Color.white;
            readmeImg.raycastTarget = false;

            // 4. MoneyWindow
            var moneyWinRt = CreateUIObject("MoneyWindow", root.transform);
            SetCentered(moneyWinRt, new Vector2(-555f, 284.5f), new Vector2(432f, 195f));
            var moneyWinImg = moneyWinRt.gameObject.AddComponent<Image>();
            moneyWinImg.sprite = sprites["UI_Item_MoneyWin_Default"];
            moneyWinImg.color = Color.white;
            moneyWinImg.raycastTarget = false;

            var moneyIconRt = CreateUIObject("Image_MoneyIcon", moneyWinRt);
            SetCentered(moneyIconRt, new Vector2(-94.5f, 1f), new Vector2(157f, 99f));
            var moneyIconImg = moneyIconRt.gameObject.AddComponent<Image>();
            moneyIconImg.sprite = sprites["UI_Item_Money_Default"];
            moneyIconImg.color = Color.white;
            moneyIconImg.preserveAspect = true;
            moneyIconImg.raycastTarget = false;

            var moneyTextRt = CreateUIObject("Text_MoneyCount", moneyWinRt);
            SetCentered(moneyTextRt, new Vector2(120f, -1f), new Vector2(116f, 86f));
            var moneyCountTmp = AddTMP(moneyTextRt.gameObject, cubicFont, "01", 68f, ColorPureBlue, TextAlignmentOptions.MidlineLeft);

            // 5. ItemWindow
            var itemWinRt = CreateUIObject("ItemWindow", root.transform);
            SetCentered(itemWinRt, new Vector2(226f, -54f), new Vector2(962f, 694f));
            var itemWinImg = itemWinRt.gameObject.AddComponent<Image>();
            itemWinImg.sprite = sprites["UI_Item_ItemWin_Default"];
            itemWinImg.color = Color.white;
            itemWinImg.raycastTarget = true;

            var scrollRt = CreateUIObject("ScrollView_Items", itemWinRt);
            SetStretch(scrollRt, new Vector2(16f, 16f), new Vector2(-108f, -115f));
            var scrollRect = scrollRt.gameObject.AddComponent<ScrollRect>();
            scrollRect.horizontal = false;
            scrollRect.vertical = false;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 35f;

            var viewportRt = CreateUIObject("Viewport", scrollRt);
            SetStretch(viewportRt, Vector2.zero, Vector2.zero);
            viewportRt.gameObject.AddComponent<RectMask2D>();
            var vpImg = viewportRt.gameObject.AddComponent<Image>();
            vpImg.color = new Color(1f, 1f, 1f, 0f);
            vpImg.raycastTarget = true;

            var contentRt = CreateUIObject("Content", viewportRt);
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = new Vector2(1f, 1f);
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.anchoredPosition = Vector2.zero;
            contentRt.sizeDelta = new Vector2(0f, 563f);

            var grid = contentRt.gameObject.AddComponent<GridLayoutGroup>();
            grid.padding = new RectOffset(40, 37, 80, 22);
            grid.cellSize = new Vector2(215f, 216f);
            grid.spacing = new Vector2(58f, 29f);
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 3;

            scrollRect.viewport = viewportRt;
            scrollRect.content = contentRt;

            // 6. Btn_Close
            var closeRt = CreateUIObject("Btn_Close", root.transform);
            SetCentered(closeRt, new Vector2(827.5f, 379.5f), new Vector2(113f, 117f));
            var closeImg = closeRt.gameObject.AddComponent<Image>();
            closeImg.sprite = sprites["UI_Item_CloseBtn_Normal"];
            closeImg.color = Color.white;
            closeImg.raycastTarget = true;

            var closeBtn = closeRt.gameObject.AddComponent<Button>();
            closeBtn.transition = Selectable.Transition.ColorTint;
            closeBtn.targetGraphic = closeImg;
            var cb = closeBtn.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = new Color(0xDC / 255f, 0xE8 / 255f, 1f, 1f);
            cb.pressedColor = new Color(0xB0 / 255f, 0xC8 / 255f, 1f, 1f);
            cb.selectedColor = new Color(0xDC / 255f, 0xE8 / 255f, 1f, 1f);
            closeBtn.colors = cb;

            // 7. FloatingTooltipPanel (top-left pivot matching UpdateTooltipPosition math)
            var tipRt = CreateUIObject("FloatingTooltipPanel", root.transform);
            tipRt.anchorMin = new Vector2(0f, 1f);
            tipRt.anchorMax = new Vector2(0f, 1f);
            tipRt.pivot = new Vector2(0f, 1f);
            tipRt.anchoredPosition = new Vector2(40f, -40f);
            tipRt.sizeDelta = new Vector2(320f, 380f);
            var tipBorderImg = tipRt.gameObject.AddComponent<Image>();
            tipBorderImg.color = ColorPureBlue;
            tipBorderImg.raycastTarget = false;

            var tipInnerRt = CreateUIObject("Panel_Inner", tipRt);
            SetStretch(tipInnerRt, new Vector2(4f, 4f), new Vector2(-4f, -4f));
            var tipInnerImg = tipInnerRt.gameObject.AddComponent<Image>();
            tipInnerImg.color = Color.white;
            tipInnerImg.raycastTarget = false;

            var tipHeaderRt = CreateUIObject("HeaderBar", tipInnerRt);
            tipHeaderRt.anchorMin = new Vector2(0f, 1f);
            tipHeaderRt.anchorMax = new Vector2(1f, 1f);
            tipHeaderRt.pivot = new Vector2(0.5f, 1f);
            tipHeaderRt.anchoredPosition = Vector2.zero;
            tipHeaderRt.sizeDelta = new Vector2(0f, 44f);
            var tipHeaderImg = tipHeaderRt.gameObject.AddComponent<Image>();
            tipHeaderImg.color = ColorPureBlue;
            tipHeaderImg.raycastTarget = false;

            var tipNameRt = CreateUIObject("Text_ItemName", tipHeaderRt);
            SetStretch(tipNameRt, new Vector2(8f, 2f), new Vector2(-8f, -2f));
            var tipNameTmp = AddTMP(tipNameRt.gameObject, cubicFont, "ItemName", 26f, Color.white, TextAlignmentOptions.Center);

            var tipIconRt = CreateUIObject("Image_ItemIcon", tipInnerRt);
            tipIconRt.anchorMin = new Vector2(0.5f, 1f);
            tipIconRt.anchorMax = new Vector2(0.5f, 1f);
            tipIconRt.pivot = new Vector2(0.5f, 1f);
            tipIconRt.anchoredPosition = new Vector2(0f, -64f);
            tipIconRt.sizeDelta = new Vector2(120f, 120f);
            var tipIconImg = tipIconRt.gameObject.AddComponent<Image>();
            tipIconImg.color = Color.white;
            tipIconImg.preserveAspect = true;
            tipIconImg.raycastTarget = false;

            var tipDescRt = CreateUIObject("Text_StoreItemDescription", tipInnerRt);
            SetStretch(tipDescRt, new Vector2(16f, 16f), new Vector2(-16f, -200f));
            var tipDescTmp = AddTMP(tipDescRt.gameObject, cubicFont, "道具描述", 22f, ColorTooltipText, TextAlignmentOptions.TopLeft, TextWrappingModes.Normal);
            tipDescTmp.overflowMode = TextOverflowModes.Truncate;

            tipRt.gameObject.SetActive(false);

            // Bind BagMenu serialized fields
            var so = new SerializedObject(bagMenu);
            so.FindProperty("useButton").objectReferenceValue = null;
            so.FindProperty("closeButton").objectReferenceValue = closeBtn;
            so.FindProperty("allItemTabButton").objectReferenceValue = null;
            so.FindProperty("equipmentTabButton").objectReferenceValue = null;
            so.FindProperty("consumableTabButton").objectReferenceValue = null;
            so.FindProperty("materialTabButton").objectReferenceValue = null;
            so.FindProperty("keyItemTabButton").objectReferenceValue = null;
            so.FindProperty("prefabSlotStoreItem").objectReferenceValue = slotPrefab;
            so.FindProperty("scrollViewContentStoreItemListGrid").objectReferenceValue = contentRt.gameObject;
            so.FindProperty("itemsScrollRect").objectReferenceValue = scrollRect;
            so.FindProperty("moneyCountText").objectReferenceValue = moneyCountTmp;
            so.FindProperty("useFloatingTooltip").boolValue = true;
            so.FindProperty("fixedInfoPanel").objectReferenceValue = null;
            so.FindProperty("selectedItemIcon").objectReferenceValue = null;
            so.FindProperty("selectedItemName").objectReferenceValue = null;
            so.FindProperty("selectedItemDescription").objectReferenceValue = null;
            so.FindProperty("floatingTooltipPanel").objectReferenceValue = tipRt.gameObject;
            so.FindProperty("floatingTooltipRect").objectReferenceValue = tipRt;
            so.FindProperty("tooltipItemIcon").objectReferenceValue = tipIconImg;
            so.FindProperty("tooltipItemName").objectReferenceValue = tipNameTmp;
            so.FindProperty("tooltipItemDescription").objectReferenceValue = tipDescTmp;
            so.FindProperty("floatingtooltipOffset").vector2Value = new Vector2(20f, -20f);
            so.FindProperty("_isTooltipActive").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, BagMenuPrefabPath);
            Debug.Log("[UIPrefabLayoutBuilder] Saved BagMenu.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static Button BuildSettingsMainButton(
        Transform parent,
        string name,
        string label,
        Vector2 pos,
        bool cursorOnLeft,
        Dictionary<string, Sprite> sprites,
        TMP_FontAsset cubicFont)
    {
        var btnRt = CreateUIObject(name, parent);
        SetCentered(btnRt, pos, new Vector2(824f, 111f));

        var img = btnRt.gameObject.AddComponent<Image>();
        img.sprite = sprites["UI_Settings_Main_TabBtn_Normal"];
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = true;

        var btn = btnRt.gameObject.AddComponent<Button>();
        btn.transition = Selectable.Transition.SpriteSwap;
        btn.targetGraphic = img;
        btn.spriteState = new SpriteState
        {
            highlightedSprite = sprites["UI_Settings_Main_TabBtn_Selected"],
            pressedSprite = sprites["UI_Settings_Main_TabBtn_Selected"],
            selectedSprite = sprites["UI_Settings_Main_TabBtn_Selected"],
            disabledSprite = sprites["UI_Settings_Main_TabBtn_Normal"],
        };

        var labelRt = CreateUIObject("Text (TMP)", btnRt);
        SetStretch(labelRt, Vector2.zero, Vector2.zero);
        AddTMP(labelRt.gameObject, cubicFont, label, 68f, Color.black, TextAlignmentOptions.Center);

        var cursorRt = CreateUIObject("Cursor", btnRt);
        SetCentered(cursorRt, new Vector2(cursorOnLeft ? -470f : 470f, 0f), new Vector2(81f, 81f));
        var cursorImg = cursorRt.gameObject.AddComponent<Image>();
        cursorImg.sprite = sprites["UI_Settings_Main_Cursor_Selected"];
        cursorImg.color = Color.white;
        cursorImg.preserveAspect = true;
        cursorImg.raycastTarget = false;
        cursorRt.gameObject.SetActive(false);

        var hoverVisual = btnRt.gameObject.AddComponent<SettingsButtonHoverVisual>();
        var hso = new SerializedObject(hoverVisual);
        hso.FindProperty("cursorObject").objectReferenceValue = cursorRt.gameObject;
        hso.FindProperty("targetImage").objectReferenceValue = img;
        hso.FindProperty("normalSprite").objectReferenceValue = sprites["UI_Settings_Main_TabBtn_Normal"];
        hso.FindProperty("selectedSprite").objectReferenceValue = sprites["UI_Settings_Main_TabBtn_Selected"];
        hso.ApplyModifiedPropertiesWithoutUndo();

        return btn;
    }

    private static RectTransform CreateRowFrame(Transform parent, string name, Sprite rowSprite)
    {
        var rowRt = CreateUIObject(name, parent);
        rowRt.sizeDelta = new Vector2(951f, 138f);
        var img = rowRt.gameObject.AddComponent<Image>();
        img.sprite = rowSprite;
        img.type = Image.Type.Sliced;
        img.color = Color.white;
        img.raycastTarget = false;
        return rowRt;
    }

    private static void AddTwoToneTitle(Transform parent, string baseName, TMP_FontAsset font, string text, float fontSize, Color topColor, Color shadowColor, Vector2 shadowOffset, Vector2 pos, Vector2 size, TextAlignmentOptions align)
    {
        var shadowRt = CreateUIObject(baseName + "_Shadow", parent);
        shadowRt.anchorMin = new Vector2(0f, 0.5f);
        shadowRt.anchorMax = new Vector2(0f, 0.5f);
        shadowRt.pivot = new Vector2(0f, 0.5f);
        shadowRt.anchoredPosition = pos + shadowOffset;
        shadowRt.sizeDelta = size;
        AddTMP(shadowRt.gameObject, font, text, fontSize, shadowColor, align);

        var mainRt = CreateUIObject(baseName, parent);
        mainRt.anchorMin = new Vector2(0f, 0.5f);
        mainRt.anchorMax = new Vector2(0f, 0.5f);
        mainRt.pivot = new Vector2(0f, 0.5f);
        mainRt.anchoredPosition = pos;
        mainRt.sizeDelta = size;
        AddTMP(mainRt.gameObject, font, text, fontSize, topColor, align);
    }

    private static GameObject BuildVolumeRow(Transform parent, string goName, string label, Dictionary<string, Sprite> sprites, TMP_FontAsset cubicFont)
    {
        var rowRt = CreateRowFrame(parent, goName, sprites["UI_Settings_SubPages_RowFrame_Default"]);

        // Two-tone pixel title
        AddTwoToneTitle(
            rowRt,
            "Text_Title",
            cubicFont,
            label,
            44f,
            ColorSubPageTextBlue,
            ColorSubPageShadowPurple,
            new Vector2(0f, -3f),
            new Vector2(26f, 0f),
            new Vector2(195f, 70f),
            TextAlignmentOptions.MidlineLeft);

        // Slider
        var sliderRt = CreateUIObject("Slider", rowRt);
        sliderRt.anchorMin = new Vector2(0f, 0.5f);
        sliderRt.anchorMax = new Vector2(0f, 0.5f);
        sliderRt.pivot = new Vector2(0f, 0.5f);
        sliderRt.anchoredPosition = new Vector2(235f, 0f);
        sliderRt.sizeDelta = new Vector2(575f, 52f);

        var slider = sliderRt.gameObject.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.wholeNumbers = false;
        slider.value = 0.5f;
        slider.transition = Selectable.Transition.None;

        var bgRt = CreateUIObject("Background", sliderRt);
        SetStretch(bgRt, Vector2.zero, Vector2.zero);
        var bgImg = bgRt.gameObject.AddComponent<Image>();
        bgImg.sprite = sprites["UI_Settings_SubPages_Slider_Bg"];
        bgImg.type = Image.Type.Sliced;
        bgImg.color = Color.white;
        bgImg.raycastTarget = true;

        var fillAreaRt = CreateUIObject("Fill Area", sliderRt);
        SetStretch(fillAreaRt, Vector2.zero, Vector2.zero);

        var fillRt = CreateUIObject("Fill", fillAreaRt);
        fillRt.anchorMin = new Vector2(0f, 0f);
        fillRt.anchorMax = new Vector2(0.5f, 1f);
        fillRt.pivot = new Vector2(0.5f, 0.5f);
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        var fillImg = fillRt.gameObject.AddComponent<Image>();
        fillImg.sprite = sprites["UI_Settings_SubPages_Slider_Fill"];
        fillImg.type = Image.Type.Sliced;
        fillImg.color = Color.white;
        fillImg.raycastTarget = false;

        var handleAreaRt = CreateUIObject("Handle Slide Area", sliderRt);
        SetStretch(handleAreaRt, new Vector2(16.5f, -4.5f), new Vector2(-16.5f, 4.5f));

        var handleRt = CreateUIObject("Handle", handleAreaRt);
        handleRt.anchorMin = new Vector2(0.5f, 0f);
        handleRt.anchorMax = new Vector2(0.5f, 1f);
        handleRt.pivot = new Vector2(0.5f, 0.5f);
        handleRt.anchoredPosition = Vector2.zero;
        handleRt.sizeDelta = new Vector2(33f, 0f);
        var handleImg = handleRt.gameObject.AddComponent<Image>();
        handleImg.sprite = sprites["UI_Settings_SubPages_Slider_Handle"];
        handleImg.type = Image.Type.Simple;
        handleImg.color = Color.white;
        handleImg.raycastTarget = true;

        slider.fillRect = fillRt;
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;

        // Direct child Text_Volume (SettingsWindow finds by transform.Find("Text_Volume"))
        var volTextRt = CreateUIObject("Text_Volume", rowRt);
        volTextRt.anchorMin = new Vector2(1f, 0.5f);
        volTextRt.anchorMax = new Vector2(1f, 0.5f);
        volTextRt.pivot = new Vector2(1f, 0.5f);
        volTextRt.anchoredPosition = new Vector2(-24f, 0f);
        volTextRt.sizeDelta = new Vector2(108f, 60f);
        AddTMP(volTextRt.gameObject, cubicFont, "50%", 36f, ColorSubPageTextBlue, TextAlignmentOptions.MidlineRight);

        return rowRt.gameObject;
    }

    private static void BuildSettingsWindowPrefab(Dictionary<string, Sprite> sprites, TMP_FontAsset cubicFont)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(SettingsWindowPrefabPath);
        try
        {
            ClearChildren(root);

            var canvas = root.GetComponent<Canvas>();
            if (canvas == null) canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1;

            var scaler = root.GetComponent<CanvasScaler>();
            if (scaler == null) scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            if (root.GetComponent<GraphicRaycaster>() == null) root.AddComponent<GraphicRaycaster>();

            var settingsWin = root.GetComponent<SettingsWindow>();
            if (settingsWin == null) throw new Exception("SettingsWindow component missing on SettingsWindow.prefab");

            // 1. Bg_Shadow
            var shadowRt = CreateUIObject("Bg_Shadow", root.transform);
            SetStretch(shadowRt, Vector2.zero, Vector2.zero);
            var shadowImg = shadowRt.gameObject.AddComponent<Image>();
            shadowImg.sprite = sprites["UI_Settings_Common_Shadow_Default"];
            shadowImg.color = Color.white;
            shadowImg.raycastTarget = true;

            // 2. MainPage
            var mainPageRt = CreateUIObject("MainPage", root.transform);
            SetStretch(mainPageRt, Vector2.zero, Vector2.zero);

            var mainBgRt = CreateUIObject("Main_Bg", mainPageRt);
            SetCentered(mainBgRt, new Vector2(0f, 10f), new Vector2(1920f, 924f));
            var mainBgImg = mainBgRt.gameObject.AddComponent<Image>();
            mainBgImg.sprite = sprites["UI_Settings_Main_Bg_Default"];
            mainBgImg.color = Color.white;
            mainBgImg.raycastTarget = false;

            Button btnGraphics = BuildSettingsMainButton(mainBgRt, "Btn_Graphics", "圖像", new Vector2(40.5f, 213.5f), true, sprites, cubicFont);
            Button btnSound = BuildSettingsMainButton(mainBgRt, "Btn_Sound", "音效", new Vector2(-18f, 34.5f), false, sprites, cubicFont);
            Button btnControls = BuildSettingsMainButton(mainBgRt, "Btn_Controls", "操作", new Vector2(40f, -145.5f), true, sprites, cubicFont);
            Button btnReturnMain = BuildSettingsMainButton(mainBgRt, "Btn_Return_To_MainMenu", "返回主介面", new Vector2(-18f, -324.5f), false, sprites, cubicFont);

            // 3. SubPagesRoot
            var subPagesRootRt = CreateUIObject("SubPagesRoot", root.transform);
            SetStretch(subPagesRootRt, Vector2.zero, Vector2.zero);

            var subBgRt = CreateUIObject("SubPages_Bg", subPagesRootRt);
            SetCentered(subBgRt, new Vector2(0f, 10f), new Vector2(1920f, 924f));
            var subBgImg = subBgRt.gameObject.AddComponent<Image>();
            subBgImg.sprite = sprites["UI_Settings_SubPages_Bg_Default"];
            subBgImg.color = Color.white;
            subBgImg.raycastTarget = false;

            var containerRt = CreateUIObject("SubPageContainer", subBgRt);
            SetCentered(containerRt, new Vector2(10.5f, -82f), new Vector2(951f, 630f));

            // 3a. GraphicsMenu (4 placeholder RowFrames)
            var graphicsRt = CreateUIObject("GraphicsMenu", containerRt);
            SetStretch(graphicsRt, Vector2.zero, Vector2.zero);
            var gVlg = graphicsRt.gameObject.AddComponent<VerticalLayoutGroup>();
            gVlg.spacing = 26f;
            gVlg.childAlignment = TextAnchor.UpperCenter;
            gVlg.childControlWidth = false;
            gVlg.childControlHeight = false;
            gVlg.childForceExpandWidth = false;
            gVlg.childForceExpandHeight = false;
            for (int i = 1; i <= 4; i++)
            {
                CreateRowFrame(graphicsRt, $"Row_Graphics_{i}", sprites["UI_Settings_SubPages_RowFrame_Default"]);
            }
            graphicsRt.gameObject.SetActive(false);

            // 3b. SoundMenu (ScrollView with 5 volume sliders)
            var soundRt = CreateUIObject("SoundMenu", containerRt);
            SetStretch(soundRt, Vector2.zero, Vector2.zero);

            var sScrollRt = CreateUIObject("ScrollView", soundRt);
            SetStretch(sScrollRt, Vector2.zero, Vector2.zero);
            var sScroll = sScrollRt.gameObject.AddComponent<ScrollRect>();
            sScroll.horizontal = false;
            sScroll.vertical = true;
            sScroll.movementType = ScrollRect.MovementType.Clamped;
            sScroll.scrollSensitivity = 40f;

            var sVpRt = CreateUIObject("Viewport", sScrollRt);
            SetStretch(sVpRt, Vector2.zero, Vector2.zero);
            sVpRt.gameObject.AddComponent<RectMask2D>();
            var sVpImg = sVpRt.gameObject.AddComponent<Image>();
            sVpImg.color = new Color(1f, 1f, 1f, 0f);
            sVpImg.raycastTarget = true;

            var sContentRt = CreateUIObject("Content", sVpRt);
            sContentRt.anchorMin = new Vector2(0f, 1f);
            sContentRt.anchorMax = new Vector2(1f, 1f);
            sContentRt.pivot = new Vector2(0.5f, 1f);
            sContentRt.anchoredPosition = Vector2.zero;
            sContentRt.sizeDelta = Vector2.zero;
            var sVlg = sContentRt.gameObject.AddComponent<VerticalLayoutGroup>();
            sVlg.spacing = 26f;
            sVlg.childAlignment = TextAnchor.UpperCenter;
            sVlg.childControlWidth = false;
            sVlg.childControlHeight = false;
            sVlg.childForceExpandWidth = false;
            sVlg.childForceExpandHeight = false;
            var sFitter = sContentRt.gameObject.AddComponent<ContentSizeFitter>();
            sFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            sFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            sScroll.viewport = sVpRt;
            sScroll.content = sContentRt;

            GameObject masterRow = BuildVolumeRow(sContentRt, "Slider_Master_Volume", "主音量", sprites, cubicFont);
            GameObject ambientRow = BuildVolumeRow(sContentRt, "Slider_Ambient_Volume", "環境音量", sprites, cubicFont);
            GameObject musicRow = BuildVolumeRow(sContentRt, "Slider_Music_Volume", "音樂音量", sprites, cubicFont);
            GameObject sfxRow = BuildVolumeRow(sContentRt, "Slider_SFX_Volume", "音效音量", sprites, cubicFont);
            GameObject uiRow = BuildVolumeRow(sContentRt, "Slider_UI_Volume", "UI音量", sprites, cubicFont);
            soundRt.gameObject.SetActive(false);

            // 3c. ControlsMenu (Row 1 = AutoPlay toggle, Rows 2-4 = placeholders)
            var controlsRt = CreateUIObject("ControlsMenu", containerRt);
            SetStretch(controlsRt, Vector2.zero, Vector2.zero);
            var cVlg = controlsRt.gameObject.AddComponent<VerticalLayoutGroup>();
            cVlg.spacing = 26f;
            cVlg.childAlignment = TextAnchor.UpperCenter;
            cVlg.childControlWidth = false;
            cVlg.childControlHeight = false;
            cVlg.childForceExpandWidth = false;
            cVlg.childForceExpandHeight = false;

            var toggleRowRt = CreateRowFrame(controlsRt, "Toggle_AutoPlayDialogue", sprites["UI_Settings_SubPages_RowFrame_Default"]);
            AddTwoToneTitle(
                toggleRowRt,
                "Text_Title",
                cubicFont,
                "自動撥放對話",
                44f,
                ColorSubPageTextBlue,
                ColorSubPageShadowPurple,
                new Vector2(0f, -3f),
                new Vector2(26f, 0f),
                new Vector2(480f, 70f),
                TextAlignmentOptions.MidlineLeft);

            var toggleRt = CreateUIObject("Toggle", toggleRowRt);
            toggleRt.anchorMin = new Vector2(1f, 0.5f);
            toggleRt.anchorMax = new Vector2(1f, 0.5f);
            toggleRt.pivot = new Vector2(1f, 0.5f);
            toggleRt.anchoredPosition = new Vector2(-34f, 0f);
            toggleRt.sizeDelta = new Vector2(70f, 70f);

            var toggleBgRt = CreateUIObject("Background", toggleRt);
            SetStretch(toggleBgRt, Vector2.zero, Vector2.zero);
            var toggleBgImg = toggleBgRt.gameObject.AddComponent<Image>();
            toggleBgImg.sprite = sprites["UI_Settings_SubPages_Toggle_Off"];
            toggleBgImg.color = Color.white;
            toggleBgImg.raycastTarget = true;

            var toggleCheckRt = CreateUIObject("Checkmark", toggleRt);
            SetStretch(toggleCheckRt, Vector2.zero, Vector2.zero);
            var toggleCheckImg = toggleCheckRt.gameObject.AddComponent<Image>();
            toggleCheckImg.sprite = sprites["UI_Settings_SubPages_Toggle_On"];
            toggleCheckImg.color = Color.white;
            toggleCheckImg.raycastTarget = false;

            var toggle = toggleRt.gameObject.AddComponent<Toggle>();
            toggle.transition = Selectable.Transition.None;
            toggle.targetGraphic = toggleBgImg;
            toggle.graphic = toggleCheckImg;
            toggle.isOn = false;

            for (int i = 2; i <= 4; i++)
            {
                CreateRowFrame(controlsRt, $"Row_Controls_{i}", sprites["UI_Settings_SubPages_RowFrame_Default"]);
            }
            controlsRt.gameObject.SetActive(false);

            subPagesRootRt.gameObject.SetActive(false);

            // 4. Common Title "設定" (2-tone pixel text using shadow TMP behind main TMP)
            var titleShadowRt = CreateUIObject("Text_SettingsTitle_Shadow", root.transform);
            SetCentered(titleShadowRt, new Vector2(740f, -334f), new Vector2(380f, 160f));
            AddTMP(titleShadowRt.gameObject, cubicFont, "設定", 112f, ColorSettingsTitleShadow, TextAlignmentOptions.Center);

            var titleRt = CreateUIObject("Text_SettingsTitle", root.transform);
            SetCentered(titleRt, new Vector2(740f, -328f), new Vector2(380f, 160f));
            AddTMP(titleRt.gameObject, cubicFont, "設定", 112f, ColorSettingsTitleTop, TextAlignmentOptions.Center);

            // 5. Common Btn_Back (top-right hanging plug)
            var backRt = CreateUIObject("Btn_Back", root.transform);
            backRt.anchorMin = new Vector2(1f, 1f);
            backRt.anchorMax = new Vector2(1f, 1f);
            backRt.pivot = new Vector2(0.5f, 1f);
            backRt.anchoredPosition = new Vector2(-213.5f, 0f);
            backRt.sizeDelta = new Vector2(177f, 560f);
            var backImg = backRt.gameObject.AddComponent<Image>();
            backImg.sprite = sprites["UI_Settings_Common_BackBtn_Normal"];
            backImg.color = Color.white;
            backImg.raycastTarget = true;

            var backBtn = backRt.gameObject.AddComponent<Button>();
            backBtn.transition = Selectable.Transition.SpriteSwap;
            backBtn.targetGraphic = backImg;
            backBtn.spriteState = new SpriteState
            {
                highlightedSprite = sprites["UI_Settings_Common_BackBtn_Selected"],
                pressedSprite = sprites["UI_Settings_Common_BackBtn_Selected"],
                selectedSprite = sprites["UI_Settings_Common_BackBtn_Selected"],
                disabledSprite = sprites["UI_Settings_Common_BackBtn_Normal"],
            };

            // Bind SettingsWindow serialized fields (keep existing audio_NormalBtn intact!)
            var so = new SerializedObject(settingsWin);
            so.FindProperty("applicationButton").objectReferenceValue = null;
            so.FindProperty("closeButton").objectReferenceValue = backBtn;
            so.FindProperty("returnToMainMenuButton").objectReferenceValue = btnReturnMain;
            so.FindProperty("graphicsTabButton").objectReferenceValue = btnGraphics;
            so.FindProperty("soundTabButton").objectReferenceValue = btnSound;
            so.FindProperty("controlsTabButton").objectReferenceValue = btnControls;
            so.FindProperty("masterVolumeSlider").objectReferenceValue = masterRow;
            so.FindProperty("ambientVolumeSlider").objectReferenceValue = ambientRow;
            so.FindProperty("musicVolumeSlider").objectReferenceValue = musicRow;
            so.FindProperty("sfxVolumeSlider").objectReferenceValue = sfxRow;
            so.FindProperty("uiVolumeSlider").objectReferenceValue = uiRow;
            so.FindProperty("mainPageRoot").objectReferenceValue = mainPageRt.gameObject;
            so.FindProperty("subPagesRoot").objectReferenceValue = subPagesRootRt.gameObject;
            so.FindProperty("graphicsSubPage").objectReferenceValue = graphicsRt.gameObject;
            so.FindProperty("soundSubPage").objectReferenceValue = soundRt.gameObject;
            so.FindProperty("controlsSubPage").objectReferenceValue = controlsRt.gameObject;
            so.FindProperty("autoPlayDialogueToggle").objectReferenceValue = toggle;
            so.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, SettingsWindowPrefabPath);
            Debug.Log("[UIPrefabLayoutBuilder] Saved SettingsWindow.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void RenderAllPreviews(Dictionary<string, Sprite> sprites)
    {
        Directory.CreateDirectory(PreviewOutputDir);
        Scene previewScene = EditorSceneManager.NewPreviewScene();
        GameObject camGo = null;
        RenderTexture rt = null;
        try
        {
            camGo = new GameObject("PreviewCamera");
            SceneManager.MoveGameObjectToScene(camGo, previewScene);
            var cam = camGo.AddComponent<Camera>();
            cam.scene = previewScene;
            cam.cullingMask = ~0;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.12f, 1f);
            cam.orthographic = true;
            cam.orthographicSize = 540f;
            cam.nearClipPlane = -100f;
            cam.farClipPlane = 100f;
            cam.transform.position = new Vector3(0f, 0f, -10f);

            rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            cam.targetTexture = rt;

            // 1. BagMenu preview
            {
                GameObject bagPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(BagMenuPrefabPath);
                GameObject slotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SlotItemPrefabPath);
                var bag = PrefabUtility.InstantiatePrefab(bagPrefab) as GameObject;
                SceneManager.MoveGameObjectToScene(bag, previewScene);
                var canvas = bag.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;

                var content = bag.transform.Find("ItemWindow/ScrollView_Items/Viewport/Content");
                var s0 = PrefabUtility.InstantiatePrefab(slotPrefab, content) as GameObject;
                s0.transform.Find("SelectedBg").gameObject.SetActive(true);
                s0.transform.Find("Item/Item Image").GetComponent<Image>().sprite = sprites["UI_Item_HealPotion_Default"];
                s0.transform.Find("Item/QuantityGroup/Image_Multiply").GetComponent<Image>().sprite = sprites["UI_Item_Multiply_Blue"];
                var q0 = s0.transform.Find("Item/QuantityGroup/Text_ItemQuantity").GetComponent<TMP_Text>();
                q0.text = "01";
                q0.color = ColorPureBlue;

                var s1 = PrefabUtility.InstantiatePrefab(slotPrefab, content) as GameObject;
                s1.transform.Find("SelectedBg").gameObject.SetActive(false);
                s1.transform.Find("Item/Item Image").GetComponent<Image>().sprite = sprites["UI_Item_PoisonPotion_Default"];
                s1.transform.Find("Item/QuantityGroup/Image_Multiply").GetComponent<Image>().sprite = sprites["UI_Item_Multiply_Pink"];
                var q1 = s1.transform.Find("Item/QuantityGroup/Text_ItemQuantity").GetComponent<TMP_Text>();
                q1.text = "01";
                q1.color = ColorPurePink;

                Capture(cam, rt, bag, Path.Combine(PreviewOutputDir, "preview_bagmenu.png"));
                UnityEngine.Object.DestroyImmediate(bag);
            }

            // 2-4. SettingsWindow previews
            {
                GameObject setPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsWindowPrefabPath);
                var set = PrefabUtility.InstantiatePrefab(setPrefab) as GameObject;
                SceneManager.MoveGameObjectToScene(set, previewScene);
                var canvas = set.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = cam;
                canvas.planeDistance = 10f;

                // Main page (with Btn_Graphics previewing selected + cursor)
                set.transform.Find("MainPage").gameObject.SetActive(true);
                set.transform.Find("SubPagesRoot").gameObject.SetActive(false);
                var btnG = set.transform.Find("MainPage/Main_Bg/Btn_Graphics");
                btnG.GetComponent<Image>().sprite = sprites["UI_Settings_Main_TabBtn_Selected"];
                btnG.Find("Cursor").gameObject.SetActive(true);
                Capture(cam, rt, set, Path.Combine(PreviewOutputDir, "preview_settings_main.png"));

                // Restore Btn_Graphics visual
                btnG.GetComponent<Image>().sprite = sprites["UI_Settings_Main_TabBtn_Normal"];
                btnG.Find("Cursor").gameObject.SetActive(false);

                // Sound sub-page
                set.transform.Find("MainPage").gameObject.SetActive(false);
                set.transform.Find("SubPagesRoot").gameObject.SetActive(true);
                set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/GraphicsMenu").gameObject.SetActive(false);
                set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/SoundMenu").gameObject.SetActive(true);
                set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/ControlsMenu").gameObject.SetActive(false);

                string[] rowNames = { "Slider_Master_Volume", "Slider_Ambient_Volume", "Slider_Music_Volume", "Slider_SFX_Volume", "Slider_UI_Volume" };
                float[] vals = { 0.85f, 0.60f, 0.75f, 0.50f, 1.00f };
                var soundContent = set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/SoundMenu/ScrollView/Viewport/Content");
                for (int i = 0; i < rowNames.Length; i++)
                {
                    var row = soundContent.Find(rowNames[i]);
                    row.GetComponentInChildren<Slider>().SetValueWithoutNotify(vals[i]);
                    row.Find("Text_Volume").GetComponent<TMP_Text>().text = $"{Mathf.RoundToInt(vals[i] * 100)}%";
                }
                Capture(cam, rt, set, Path.Combine(PreviewOutputDir, "preview_settings_sound.png"));

                // Controls sub-page (toggle ON)
                set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/SoundMenu").gameObject.SetActive(false);
                set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/ControlsMenu").gameObject.SetActive(true);
                var toggle = set.transform.Find("SubPagesRoot/SubPages_Bg/SubPageContainer/ControlsMenu/Toggle_AutoPlayDialogue/Toggle").GetComponent<Toggle>();
                toggle.SetIsOnWithoutNotify(true);
                toggle.graphic.canvasRenderer.SetAlpha(1f);
                Capture(cam, rt, set, Path.Combine(PreviewOutputDir, "preview_settings_controls.png"));

                UnityEngine.Object.DestroyImmediate(set);
            }

            cam.targetTexture = null;
        }
        finally
        {
            if (rt != null)
            {
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
            }
            if (camGo != null)
            {
                UnityEngine.Object.DestroyImmediate(camGo);
            }
            EditorSceneManager.ClosePreviewScene(previewScene);
        }
    }

    private static void Capture(Camera cam, RenderTexture rt, GameObject root, string outPath)
    {
        foreach (var tmp in root.GetComponentsInChildren<TMP_Text>(false))
        {
            tmp.ForceMeshUpdate(true, true);
        }
        Canvas.ForceUpdateCanvases();
        foreach (var rtChild in root.GetComponentsInChildren<RectTransform>(false))
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(rtChild);
        }
        Canvas.ForceUpdateCanvases();

        cam.Render();
        RenderTexture prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;

        File.WriteAllBytes(outPath, tex.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(tex);
        Debug.Log($"[UIPrefabLayoutBuilder] Rendered {outPath}");
    }
}
