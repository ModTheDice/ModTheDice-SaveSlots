using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using ModTheDice.Hooks;
using ModTheDice.Modding;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SaveSlots
{
    /// <summary>
    /// Slay-the-Spire-inspired 3-Save-Slot switcher rendered in DICEOMANCER's native
    /// storybook parchment + vivid tangerine-orange card style.
    /// - Top-left Main Menu profile banner (auto-hides in Settings and outside Main Menu)
    /// - 3-slot modal selector with active indicator, inline rename, metadata summary, and 2-step delete
    /// </summary>
    public sealed class SaveSlotsUI : MonoBehaviour
    {
        private static readonly FieldInfo? OptionMenuField = AccessTools.Field(typeof(MainMenu), "optionMenu");

        // DICEOMANCER Settings-inspired Storybook Palette
        private static readonly Color InkDark = Hex("#2E221C");
        private static readonly Color InkMedium = Hex("#524136");
        private static readonly Color InkMuted = Hex("#7A6759");
        private static readonly Color TangerineBanner = Hex("#EE7B18");
        private static readonly Color TangerineHover = Hex("#FA9133");
        private static readonly Color TangerinePressed = Hex("#C9600D");
        private static readonly Color ParchmentBg = Hex("#F7F1E1");
        private static readonly Color ParchmentCard = Hex("#FCF8EE");
        private static readonly Color ParchmentActive = Hex("#FFF4D8");
        private static readonly Color ParchmentSubtle = Hex("#EAE0C8");
        private static readonly Color CreamText = Hex("#FFFDF5");
        private static readonly Color SageGreen = Hex("#4B8857");
        private static readonly Color SageHover = Hex("#5C9E69");
        private static readonly Color TealPill = Hex("#4A7D8B");
        private static readonly Color CrimsonBtn = Hex("#C24B3E");
        private static readonly Color CrimsonHover = Hex("#D65E51");
        private static readonly Color NeutralBtn = Hex("#E5D8BA");
        private static readonly Color NeutralHover = Hex("#F0E5CB");
        private static readonly Color[] SlotColors = { Hex("#EE7B18"), Hex("#4E82B4"), Hex("#A873B0") };

        private ModContext _ctx = null!;
        private SaveSlotsConfig _config = null!;

        private Canvas? _canvas;
        private GameObject? _bannerObj;
        private TextMeshProUGUI? _bannerSlotNum;
        private Image? _bannerMedallionBg;
        private TextMeshProUGUI? _bannerNameText;
        private TextMeshProUGUI? _bannerSubText;

        private GameObject? _modalRoot;
        private RectTransform? _slotsContainer;
        private TextMeshProUGUI? _footerText;

        private Sprite? _panelSprite;
        private Sprite? _orangeCardSprite;
        private Sprite? _cardSprite;
        private Sprite? _bannerHeaderSprite;
        private Sprite? _pillSprite;
        private Sprite? _inputSprite;
        private Sprite? _hexSprite;
        private TMP_FontAsset? _font;

        private MainMenu? _currentMainMenu;
        private Transform? _currentOptionMenu;
        private bool _modalOpen;
        private int _renamingSlot = -1;
        private int _confirmDeleteSlot = -1;
        private float _confirmDeleteExpire;
        private string? _toastText;
        private float _toastExpire;

        public bool IsModalOpen => _modalOpen;

        public void Initialize(ModContext ctx, SaveSlotsConfig config)
        {
            _ctx = ctx;
            _config = config;
            _config.OnSettingsUpdated += RefreshAll;
            SaveSlotService.OnActiveSlotChanged += _ => RefreshAll();
            DiceEvents.OnMainMenuInitialized += OnMainMenuInitialized;
            SceneManager.sceneLoaded += OnSceneLoaded;

            SaveSlotsI18n.RefreshFromGameLocale();
            try { LocalizationSettings.SelectedLocaleChanged += OnLocaleChanged; } catch { }

            var existingMenu = UnityEngine.Object.FindObjectOfType<MainMenu>();
            if (existingMenu != null)
            {
                OnMainMenuInitialized(existingMenu);
            }
        }

        private void OnDestroy()
        {
            DiceEvents.OnMainMenuInitialized -= OnMainMenuInitialized;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            try { LocalizationSettings.SelectedLocaleChanged -= OnLocaleChanged; } catch { }
        }

        private void OnLocaleChanged(Locale _)
        {
            SaveSlotsI18n.RefreshFromGameLocale();
            if (_canvas != null)
            {
                Destroy(_canvas.gameObject);
                _canvas = null;
                _bannerObj = null;
                _modalRoot = null;
                if (_currentMainMenu != null)
                {
                    EnsureCanvasBuilt();
                    RefreshAll();
                }
            }
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool isMainMenu = string.Equals(scene.name, "Main Menu", StringComparison.OrdinalIgnoreCase);
            if (!isMainMenu)
            {
                _currentMainMenu = null;
                _currentOptionMenu = null;
                CloseModal();
                if (_bannerObj != null) _bannerObj.SetActive(false);
            }
        }

        private void OnMainMenuInitialized(MainMenu menu)
        {
            _currentMainMenu = menu;
            _currentOptionMenu = OptionMenuField?.GetValue(menu) as Transform;
            DiscoverFont(menu);
            EnsureCanvasBuilt();
            RefreshAll();
        }

        private void Update()
        {
            if (_toastText != null && Time.unscaledTime >= _toastExpire)
            {
                _toastText = null;
                UpdateFooterText();
            }

            if (_confirmDeleteSlot != -1 && Time.unscaledTime >= _confirmDeleteExpire)
            {
                _confirmDeleteSlot = -1;
                if (_modalOpen) RebuildSlotCards();
            }

            // Auto-hide top-left banner when Settings panel is open or outside Main Menu
            if (_bannerObj != null)
            {
                bool onMainMenu = _currentMainMenu != null && _currentMainMenu.gameObject.activeInHierarchy;
                bool optionOpen = _currentOptionMenu != null && _currentOptionMenu.gameObject.activeInHierarchy;
                bool shouldShow = onMainMenu && !optionOpen && _config.ShowMainMenuBanner;
                if (_bannerObj.activeSelf != shouldShow)
                {
                    _bannerObj.SetActive(shouldShow);
                }
            }

            if (_modalOpen && Input.GetKeyDown(KeyCode.Escape))
            {
                if (_renamingSlot != -1)
                {
                    _renamingSlot = -1;
                    RebuildSlotCards();
                }
                else
                {
                    CloseModal();
                }
            }
        }

        public void OpenModal()
        {
            SaveSlotsI18n.RefreshFromGameLocale();
            DiscoverFont(_currentMainMenu);
            EnsureCanvasBuilt();
            _renamingSlot = -1;
            _confirmDeleteSlot = -1;
            _modalOpen = true;
            if (_modalRoot != null) _modalRoot.SetActive(true);
            RefreshAll();
        }

        public void CloseModal()
        {
            _modalOpen = false;
            _renamingSlot = -1;
            _confirmDeleteSlot = -1;
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        private void RefreshAll()
        {
            RefreshBanner();
            if (_modalOpen)
            {
                RebuildSlotCards();
                UpdateFooterText();
            }
        }

        private void RefreshBanner()
        {
            if (_bannerObj == null || _config == null) return;
            int slot = Mathf.Clamp(_config.ActiveSlot, 1, 3);
            if (_bannerSlotNum != null) _bannerSlotNum.text = slot.ToString();
            if (_bannerMedallionBg != null) _bannerMedallionBg.color = SlotColors[slot - 1];
            if (_bannerNameText != null) _bannerNameText.text = _config.GetSlotName(slot);
            if (_bannerSubText != null)
            {
                string mode = SaveSlotService.IsModdedIsolated()
                    ? SaveSlotsI18n.T("profile_modded")
                    : SaveSlotsI18n.T("profile_vanilla");
                _bannerSubText.text = $"{SaveSlotsI18n.T("banner_switch_hint")}  ·  {mode}";
            }
        }

        private void EnsureCanvasBuilt()
        {
            if (_canvas != null) return;
            EnsureSprites();

            var go = new GameObject("ModTheDice_SaveSlotsCanvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            DontDestroyOnLoad(go);

            _canvas = go.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 490; // Below ModMenu (520) so ModMenu can sit cleanly above it

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            BuildTopLeftBanner(go.transform);
            BuildModal(go.transform);
        }

        private void BuildTopLeftBanner(Transform parent)
        {
            // Slay-the-Spire-style profile plate in top-left corner, DICEOMANCER tangerine-ink parchment look
            var cardImg = CreateImage("ProfileBanner", parent, _orangeCardSprite, Color.white, Image.Type.Sliced);
            var rt = cardImg.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(28f, -26f);
            rt.sizeDelta = new Vector2(316f, 82f);

            var btn = cardImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = cardImg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = Hex("#FFF6DF"),
                selectedColor = Hex("#FFF6DF"),
                pressedColor = Hex("#EADBB8"),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            btn.onClick.AddListener(OpenModal);

            var hlg = cardImg.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(14, 14, 11, 11);
            hlg.spacing = 12f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Hex-die slot medallion
            _bannerMedallionBg = CreateImage("SlotMedallion", cardImg.transform, _hexSprite, SlotColors[0], Image.Type.Simple);
            var medLe = _bannerMedallionBg.gameObject.AddComponent<LayoutElement>();
            medLe.minWidth = 52f;
            medLe.preferredWidth = 52f;
            medLe.minHeight = 52f;
            medLe.preferredHeight = 52f;
            medLe.flexibleHeight = 0f;

            _bannerSlotNum = CreateText("SlotNum", _bannerMedallionBg.transform, "1", 26f, CreamText, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(_bannerSlotNum.rectTransform);

            // Text stack
            var col = CreateRect("TextCol", cardImg.transform);
            var colLe = col.gameObject.AddComponent<LayoutElement>();
            colLe.flexibleWidth = 1f;
            colLe.minHeight = 56f;
            colLe.flexibleHeight = 0f;
            var vlg = col.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 2f;
            vlg.childAlignment = TextAnchor.MiddleLeft;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            _bannerNameText = CreateText("SlotName", col, "存档 1", 23f, InkDark, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var nameLe = _bannerNameText.gameObject.AddComponent<LayoutElement>();
            nameLe.minHeight = 30f;
            nameLe.flexibleHeight = 0f;

            _bannerSubText = CreateText("SlotSub", col, "切换存档 · 模组档", 14f, InkMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var subLe = _bannerSubText.gameObject.AddComponent<LayoutElement>();
            subLe.minHeight = 20f;
            subLe.flexibleHeight = 0f;

            // Right chevron indicator (clean procedural downward triangle inside orange pill)
            var arrowPill = CreateImage("ChevronPill", cardImg.transform, _pillSprite, TangerineBanner, Image.Type.Sliced);
            var arrowLe = arrowPill.gameObject.AddComponent<LayoutElement>();
            arrowLe.minWidth = 30f;
            arrowLe.preferredWidth = 30f;
            arrowLe.minHeight = 30f;
            arrowLe.preferredHeight = 30f;
            arrowLe.flexibleHeight = 0f;
            var arrowIcon = CreateImage("Arrow", arrowPill.transform, CreateDownTriangleSprite(28, CreamText), Color.white, Image.Type.Simple);
            arrowIcon.preserveAspect = true;
            Stretch(arrowIcon.rectTransform, 6, 7, 6, 7);

            _bannerObj = cardImg.gameObject;
        }

        private void BuildModal(Transform parent)
        {
            var root = CreateRect("ModalRoot", parent);
            Stretch(root);
            _modalRoot = root.gameObject;

            // Dim scrim
            var scrim = CreateImage("Scrim", root, null, new Color(0.08f, 0.06f, 0.08f, 0.72f), Image.Type.Simple);
            Stretch(scrim.rectTransform);
            var scrimBtn = scrim.gameObject.AddComponent<Button>();
            scrimBtn.transition = Selectable.Transition.None;
            scrimBtn.onClick.AddListener(CloseModal);

            // Centered parchment board
            var board = CreateImage("Board", root, _panelSprite, Color.white, Image.Type.Sliced);
            var brt = board.rectTransform;
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(980f, 650f);

            var vlg = board.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 4, 10);
            vlg.spacing = 0f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Vivid Tangerine-Orange Header Ribbon (mirroring DICEOMANCER's Settings title banner!)
            var header = CreateImage("Header", board.transform, _bannerHeaderSprite, Color.white, Image.Type.Sliced);
            var hLe = header.gameObject.AddComponent<LayoutElement>();
            hLe.minHeight = 76f;
            hLe.preferredHeight = 76f;
            hLe.flexibleHeight = 0f;

            var hhlg = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            hhlg.padding = new RectOffset(24, 18, 12, 14);
            hhlg.spacing = 12f;
            hhlg.childAlignment = TextAnchor.MiddleLeft;
            hhlg.childControlWidth = true;
            hhlg.childControlHeight = true;
            hhlg.childForceExpandWidth = false;
            hhlg.childForceExpandHeight = false;

            var title = CreateText("Title", header.transform, SaveSlotsI18n.T("modal_title"), 31f, CreamText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var tLe = title.gameObject.AddComponent<LayoutElement>();
            tLe.flexibleWidth = 1f;
            tLe.minHeight = 44f;
            tLe.flexibleHeight = 0f;

            CreateButton("BtnClose", header.transform, SaveSlotsI18n.T("btn_close"),
                InkDark, Hex("#46352C"), Hex("#201713"), CreamText, 18f, CloseModal, 96f, 42f);

            // Slots Container
            var body = CreateRect("SlotsContainer", board.transform);
            var bodyLe = body.gameObject.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            bodyLe.minHeight = 420f;
            var bvlg = body.gameObject.AddComponent<VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(24, 24, 20, 14);
            bvlg.spacing = 16f;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true;
            bvlg.childForceExpandHeight = false;
            _slotsContainer = body;

            // Footer
            var footerWrap = CreateRect("FooterWrap", board.transform);
            var fLe = footerWrap.gameObject.AddComponent<LayoutElement>();
            fLe.minHeight = 52f;
            fLe.preferredHeight = 52f;
            fLe.flexibleHeight = 0f;
            var fhlg = footerWrap.gameObject.AddComponent<HorizontalLayoutGroup>();
            fhlg.padding = new RectOffset(24, 24, 2, 6);
            fhlg.childControlWidth = true;
            fhlg.childControlHeight = true;
            fhlg.childForceExpandWidth = true;
            fhlg.childForceExpandHeight = true;

            var footerCard = CreateImage("FooterCard", footerWrap, _cardSprite, ParchmentSubtle, Image.Type.Sliced);
            _footerText = CreateText("FooterText", footerCard.transform, SaveSlotsI18n.T("footer_note"), 15f, InkMedium, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            Stretch(_footerText.rectTransform, 16, 2, 16, 2);

            _modalRoot.SetActive(false);
        }

        private void RebuildSlotCards()
        {
            if (_slotsContainer == null) return;
            for (int i = _slotsContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(_slotsContainer.GetChild(i).gameObject);
            }

            for (int slot = 1; slot <= 3; slot++)
            {
                var snap = SaveSlotService.InspectSlot(slot);
                BuildSingleSlotCard(snap);
            }
        }

        private void BuildSingleSlotCard(SlotSnapshot snap)
        {
            int slotIndex = snap.SlotIndex;
            var cardImg = CreateImage(
                $"SlotCard_{slotIndex}",
                _slotsContainer!,
                snap.IsActive ? _orangeCardSprite : _cardSprite,
                snap.IsActive ? Color.white : ParchmentCard,
                Image.Type.Sliced);

            var le = cardImg.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 136f;
            le.preferredHeight = 136f;
            le.flexibleHeight = 0f;

            var hlg = cardImg.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(18, 18, 16, 16);
            hlg.spacing = 16f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Left: Slot hex-die emblem
            var med = CreateImage("Medallion", cardImg.transform, _hexSprite, SlotColors[slotIndex - 1], Image.Type.Simple);
            var medLe = med.gameObject.AddComponent<LayoutElement>();
            medLe.minWidth = 72f;
            medLe.preferredWidth = 72f;
            medLe.minHeight = 72f;
            medLe.preferredHeight = 72f;
            medLe.flexibleHeight = 0f;
            var numTxt = CreateText("Num", med.transform, slotIndex.ToString(), 34f, CreamText, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(numTxt.rectTransform);

            // Middle: Name + Badges + Metadata
            var mid = CreateRect("MidCol", cardImg.transform);
            var midLe = mid.gameObject.AddComponent<LayoutElement>();
            midLe.flexibleWidth = 1f;
            midLe.minHeight = 96f;
            midLe.flexibleHeight = 0f;

            var midVlg = mid.gameObject.AddComponent<VerticalLayoutGroup>();
            midVlg.spacing = 6f;
            midVlg.childAlignment = TextAnchor.MiddleLeft;
            midVlg.childControlWidth = true;
            midVlg.childControlHeight = true;
            midVlg.childForceExpandWidth = true;
            midVlg.childForceExpandHeight = false;

            // Row 1: Name (or rename input) + status badges
            var nameRow = CreateRect("NameRow", mid);
            var nrLe = nameRow.gameObject.AddComponent<LayoutElement>();
            nrLe.minHeight = 40f;
            nrLe.preferredHeight = 40f;
            nrLe.flexibleHeight = 0f;
            var nrHlg = nameRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            nrHlg.spacing = 8f;
            nrHlg.childAlignment = TextAnchor.MiddleLeft;
            nrHlg.childControlWidth = true;
            nrHlg.childControlHeight = true;
            nrHlg.childForceExpandWidth = false;
            nrHlg.childForceExpandHeight = false;

            if (_renamingSlot == slotIndex)
            {
                var input = CreateInputField("RenameInput", nameRow, snap.Name, 20f, 38f, 240f);
                input.text = snap.Name;
                CreateButton("BtnSaveName", nameRow, SaveSlotsI18n.T("btn_save_name"),
                    SageGreen, SageHover, SageGreen, CreamText, 16f, () =>
                    {
                        _config.SetSlotName(slotIndex, input.text);
                        _config.Save();
                        _renamingSlot = -1;
                        RefreshAll();
                    }, 76f, 36f);
            }
            else
            {
                var nameTxt = CreateText("SlotTitle", nameRow, snap.Name, 25f, InkDark, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                var ntLe = nameTxt.gameObject.AddComponent<LayoutElement>();
                ntLe.minHeight = 36f;
                ntLe.preferredWidth = Mathf.Clamp(snap.Name.Length * 22f + 26f, 96f, 240f);
                ntLe.flexibleHeight = 0f;

                if (snap.IsActive)
                    CreateBadge(nameRow, SaveSlotsI18n.T("badge_active"), SageGreen, CreamText);

                if (snap.HasActiveRun)
                    CreateBadge(nameRow, SaveSlotsI18n.T("badge_in_run"), TangerineBanner, CreamText);
                else if (snap.HasCareerProgress)
                    CreateBadge(nameRow, SaveSlotsI18n.T("badge_progress"), TealPill, CreamText);
                else
                    CreateBadge(nameRow, SaveSlotsI18n.T("badge_empty"), InkMuted, CreamText);

                CreateBadge(
                    nameRow,
                    snap.IsModdedIsolated ? SaveSlotsI18n.T("profile_modded") : SaveSlotsI18n.T("profile_vanilla"),
                    InkMedium,
                    CreamText);
            }

            // Row 2: Metadata summary
            string metaStr = snap.HasCareerProgress
                ? SaveSlotsI18n.T("slot_meta_progress", snap.LastPlayedText, snap.UnlockedCards, snap.UnlockedRelics)
                : SaveSlotsI18n.T("slot_meta_empty");
            var metaTxt = CreateText("MetaText", mid, metaStr, 15f, InkMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            var mLe = metaTxt.gameObject.AddComponent<LayoutElement>();
            mLe.minHeight = 26f;
            mLe.flexibleHeight = 0f;

            // Right: Action buttons column
            var right = CreateRect("Actions", cardImg.transform);
            var rLe = right.gameObject.AddComponent<LayoutElement>();
            rLe.minWidth = 224f;
            rLe.preferredWidth = 224f;
            rLe.minHeight = 96f;
            rLe.flexibleHeight = 0f;

            var rVlg = right.gameObject.AddComponent<VerticalLayoutGroup>();
            rVlg.spacing = 8f;
            rVlg.childAlignment = TextAnchor.MiddleRight;
            rVlg.childControlWidth = true;
            rVlg.childControlHeight = true;
            rVlg.childForceExpandWidth = true;
            rVlg.childForceExpandHeight = false;

            // Primary Switch / Active button
            if (snap.IsActive)
            {
                CreateButton("BtnActive", right, SaveSlotsI18n.T("btn_active"),
                    SageGreen, SageGreen, SageGreen, CreamText, 18f, () => { }, 220f, 42f);
            }
            else
            {
                CreateButton("BtnSwitch", right, SaveSlotsI18n.T("btn_switch"),
                    TangerineBanner, TangerineHover, TangerinePressed, CreamText, 18f, () =>
                    {
                        SaveSlotService.SwitchSlot(slotIndex, _currentMainMenu);
                        ShowToast(SaveSlotsI18n.T("switched_toast", _config.GetSlotName(slotIndex), slotIndex));
                        RefreshAll();
                    }, 220f, 42f);
            }

            // Secondary row: Rename + Clear
            var subRow = CreateRect("SubActions", right);
            var srLe = subRow.gameObject.AddComponent<LayoutElement>();
            srLe.minHeight = 36f;
            srLe.preferredHeight = 36f;
            srLe.flexibleHeight = 0f;
            var srHlg = subRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            srHlg.spacing = 8f;
            srHlg.childControlWidth = true;
            srHlg.childControlHeight = true;
            srHlg.childForceExpandWidth = true;
            srHlg.childForceExpandHeight = true;

            CreateButton("BtnRename", subRow, SaveSlotsI18n.T("btn_rename"),
                NeutralBtn, NeutralHover, ParchmentSubtle, InkDark, 15f, () =>
                {
                    _renamingSlot = (_renamingSlot == slotIndex) ? -1 : slotIndex;
                    RebuildSlotCards();
                }, -1f, 36f);

            bool confirming = _confirmDeleteSlot == slotIndex;
            CreateButton(
                "BtnClear",
                subRow,
                confirming ? SaveSlotsI18n.T("btn_clear_confirm") : SaveSlotsI18n.T("btn_clear"),
                confirming ? CrimsonBtn : NeutralBtn,
                confirming ? CrimsonHover : Hex("#E8C4BE"),
                CrimsonBtn,
                confirming ? CreamText : CrimsonBtn,
                15f,
                () =>
                {
                    if (_confirmDeleteSlot == slotIndex)
                    {
                        _confirmDeleteSlot = -1;
                        SaveSlotService.ClearSlot(slotIndex, _currentMainMenu);
                        ShowToast(SaveSlotsI18n.T("cleared_toast", slotIndex));
                        RefreshAll();
                    }
                    else
                    {
                        _confirmDeleteSlot = slotIndex;
                        _confirmDeleteExpire = Time.unscaledTime + 4.0f;
                        RebuildSlotCards();
                    }
                },
                -1f,
                36f);
        }

        private void ShowToast(string msg)
        {
            _toastText = msg;
            _toastExpire = Time.unscaledTime + 4.5f;
            UpdateFooterText();
        }

        private void UpdateFooterText()
        {
            if (_footerText == null) return;
            if (_toastText != null)
            {
                _footerText.text = _toastText;
                _footerText.color = TangerinePressed;
            }
            else
            {
                _footerText.text = SaveSlotsI18n.T("footer_note");
                _footerText.color = InkMedium;
            }
        }

        private void DiscoverFont(MainMenu? menu)
        {
            if (_font != null) return;
            try
            {
                if (menu != null)
                {
                    var t = menu.GetComponentInChildren<TextMeshProUGUI>(true);
                    if (t != null && t.font != null) { _font = t.font; return; }
                }
                var texts = UnityEngine.Object.FindObjectsOfType<TextMeshProUGUI>(true);
                foreach (var t in texts)
                {
                    if (t != null && t.font != null && (t.font.name?.IndexOf("LiberationSans", StringComparison.OrdinalIgnoreCase) ?? -1) < 0)
                    {
                        _font = t.font;
                        return;
                    }
                }
                _font = Resources.FindObjectsOfTypeAll<TMP_FontAsset>().FirstOrDefault(f => f != null) ?? TMP_Settings.defaultFontAsset;
            }
            catch
            {
                _font = TMP_Settings.defaultFontAsset;
            }
        }

        private void EnsureSprites()
        {
            if (_panelSprite != null) return;
            _panelSprite = CreateInkCardSprite(96, 18, 4.0f, ParchmentBg, InkDark, true);
            _orangeCardSprite = CreateInkCardSprite(84, 15, 4.2f, ParchmentActive, TangerineBanner, true, InkDark);
            _cardSprite = CreateInkCardSprite(72, 13, 2.6f, Color.white, InkDark, false);
            _bannerHeaderSprite = CreateTopHeaderSprite(96, 16, TangerineBanner, Hex("#F7B866"), InkDark);
            _pillSprite = CreatePillSprite(64, 30, 2.0f, Color.white, InkDark);
            _inputSprite = CreateInkCardSprite(64, 10, 2.4f, Hex("#FFFDF6"), InkMedium, false);
            _hexSprite = CreateHexSprite(72, Color.white, InkDark);
        }

        // --- Lightweight self-contained UGUI + procedural sprite helpers ---

        private static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.localScale = Vector3.one;
            return rt;
        }

        private static void Stretch(RectTransform rt, float l = 0, float b = 0, float r = 0, float t = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b);
            rt.offsetMax = new Vector2(-r, -t);
        }

        private static Image CreateImage(string name, Transform parent, Sprite? sprite, Color color, Image.Type type)
        {
            var rt = CreateRect(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = sprite != null ? type : Image.Type.Simple;
            return img;
        }

        private TextMeshProUGUI CreateText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align, FontStyles style)
        {
            var rt = CreateRect(name, parent);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            if (_font != null) tmp.font = _font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.color = color;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Ellipsis;
            tmp.raycastTarget = false;
            return tmp;
        }

        private Button CreateButton(string name, Transform parent, string label, Color normal, Color hover, Color pressed, Color textCol, float size, Action onClick, float width, float height)
        {
            var img = CreateImage(name, parent, _cardSprite, Color.white, Image.Type.Sliced);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = new ColorBlock
            {
                normalColor = normal,
                highlightedColor = hover,
                selectedColor = hover,
                pressedColor = pressed,
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            btn.onClick.AddListener(() => onClick());
            var le = img.gameObject.AddComponent<LayoutElement>();
            if (width > 0) { le.minWidth = width; le.preferredWidth = width; }
            if (height > 0) { le.minHeight = height; le.preferredHeight = height; le.flexibleHeight = 0f; }
            var txt = CreateText("Label", img.transform, label, size, textCol, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(txt.rectTransform, 8, 2, 8, 2);
            return btn;
        }

        private void CreateBadge(Transform parent, string text, Color bg, Color fg)
        {
            var img = CreateImage("Badge_" + text, parent, _pillSprite, bg, Image.Type.Sliced);
            var hlg = img.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(11, 11, 2, 2);
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;
            var csf = img.gameObject.AddComponent<ContentSizeFitter>();
            csf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            var le = img.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 26f;
            le.preferredHeight = 26f;
            le.flexibleHeight = 0f;
            CreateText("Txt", img.transform, text, 14f, fg, TextAlignmentOptions.Center, FontStyles.Bold);
        }

        private TMP_InputField CreateInputField(string name, Transform parent, string placeholder, float size, float height, float width)
        {
            var bg = CreateImage(name, parent, _inputSprite, Color.white, Image.Type.Sliced);
            var le = bg.gameObject.AddComponent<LayoutElement>();
            le.minWidth = width;
            le.preferredWidth = width;
            le.minHeight = height;
            le.preferredHeight = height;
            le.flexibleHeight = 0f;

            var area = CreateRect("Area", bg.transform);
            Stretch(area, 12, 2, 12, 2);
            area.gameObject.AddComponent<RectMask2D>();
            var ph = CreateText("Ph", area, placeholder, size, InkMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Italic);
            Stretch(ph.rectTransform);
            var txt = CreateText("Txt", area, "", size, InkDark, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
            Stretch(txt.rectTransform);

            var input = bg.gameObject.AddComponent<TMP_InputField>();
            input.textViewport = area;
            input.textComponent = txt;
            input.placeholder = ph;
            input.fontAsset = _font;
            input.pointSize = size;
            input.caretColor = InkDark;
            input.customCaretColor = true;
            input.characterLimit = 20;
            return input;
        }

        private static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.white;

        private static Sprite CreateInkCardSprite(int size, int radius, float borderWidth, Color fill, Color border, bool doubleOutline, Color? outerInk = null)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            float bx = half - radius - 1f;
            float by = half - radius - 1f;
            var pixels = new Color[size * size];
            Color outer = outerInk ?? border;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x - half) - bx;
                    float dy = Mathf.Abs(y - half) - by;
                    float sd = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
                    if (sd > 1.0f) { pixels[y * size + x] = Color.clear; continue; }
                    float alpha = Mathf.Clamp01(0.6f - sd);
                    float inner = -sd;
                    Color col;
                    if (outerInk.HasValue && inner < 2.2f) col = outer;
                    else if (inner < borderWidth + (outerInk.HasValue ? 2.2f : 0f)) col = border;
                    else col = fill;
                    col.a *= alpha;
                    pixels[y * size + x] = col;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);
            int slice = Mathf.Min(size / 2 - 2, radius + Mathf.CeilToInt(borderWidth) + 5);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, slice, slice, slice));
        }

        private static Sprite CreateTopHeaderSprite(int size, int radius, Color fill, Color trim, Color outline)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float half = (size - 1) * 0.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool top = y > size / 2;
                    float dx = Mathf.Abs(x - half) - (half - radius - 1f);
                    float dy = top ? (y - (size - 1 - radius - 1f)) : -radius;
                    float sd = Mathf.Sqrt(Mathf.Max(dx, 0f) * Mathf.Max(dx, 0f) + Mathf.Max(dy, 0f) * Mathf.Max(dy, 0f)) + Mathf.Min(Mathf.Max(dx, dy), 0f) - radius;
                    if (sd > 1.0f) { pixels[y * size + x] = Color.clear; continue; }
                    float alpha = Mathf.Clamp01(0.5f - sd);
                    Color col = y < 3 ? outline : (y < 6 ? trim : (-sd < 3.0f ? outline : fill));
                    col.a *= alpha;
                    pixels[y * size + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            int slice = radius + 6;
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(slice, 10, slice, slice));
        }

        private static Sprite CreatePillSprite(int w, int h, float borderWidth, Color fill, Color border)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float r = (h - 2f) * 0.5f;
            float cx = (w - 1) * 0.5f;
            float cy = (h - 1) * 0.5f;
            float bx = cx - r - 1f;
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float dx = Mathf.Max(Mathf.Abs(x - cx) - bx, 0f);
                    float dy = y - cy;
                    float sd = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    if (sd > 1.0f) { pixels[y * w + x] = Color.clear; continue; }
                    float alpha = Mathf.Clamp01(0.6f - sd);
                    Color col = -sd < borderWidth ? border : fill;
                    col.a *= alpha;
                    pixels[y * w + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            int sx = Mathf.FloorToInt(r) + 2;
            int sy = Mathf.Max(4, h / 3);
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(sx, sy, sx, sy));
        }

        private static Sprite CreateHexSprite(int size, Color fill, Color border)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float c = (size - 1) * 0.5f;
            float r = c - 3.5f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = Mathf.Abs(x - c);
                    float py = Mathf.Abs(y - c);
                    float sd = Mathf.Max(px * 0.8660254f + py * 0.5f, py) - r * 0.8660254f;
                    if (sd > 1.0f) { pixels[y * size + x] = Color.clear; continue; }
                    float alpha = Mathf.Clamp01(0.6f - sd);
                    Color col = -sd < 3.4f ? border : fill;
                    col.a *= alpha;
                    pixels[y * size + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateDownTriangleSprite(int size, Color color)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color[size * size];
            float pad = size * 0.14f;
            float topY = size - pad;
            float botY = pad;
            float cx = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                float t = Mathf.InverseLerp(botY, topY, y);
                float halfW = t * (size * 0.42f);
                for (int x = 0; x < size; x++)
                {
                    if (y >= botY && y <= topY && Mathf.Abs(x - cx) <= halfW)
                        pixels[y * size + x] = color;
                    else
                        pixels[y * size + x] = Color.clear;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
