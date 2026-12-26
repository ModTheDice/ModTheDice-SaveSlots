using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DiceUtilities;
using HarmonyLib;
using ModTheDice.Hooks;
using ModTheDice.Modding;
using TMPro;
using UI;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Utilities;

namespace SaveSlots
{
    internal sealed class IconHoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public float HoverScale = 1.09f;

        public void OnPointerEnter(PointerEventData eventData) => transform.localScale = Vector3.one * HoverScale;
        public void OnPointerExit(PointerEventData eventData) => transform.localScale = Vector3.one;
    }

    /// <summary>
    /// Slay-the-Spire-inspired 3-Save-Slot switcher rendered in DICEOMANCER's native art style:
    /// - Main Menu: single native D12 icon in the top-left showing active slot number (1 / 2 / 3)
    /// - Selector Modal: clean 3-slot list using native D12 artwork, only "Empty" badge when empty, strictly aligned buttons
    /// - Delete Confirmation: clones DICEOMANCER's native "Reset Tutorial / Abandon Run" dialog UI directly from MainMenu
    /// </summary>
    public sealed class SaveSlotsUI : MonoBehaviour
    {
        private static readonly FieldInfo? OptionMenuField = AccessTools.Field(typeof(MainMenu), "optionMenu");
        private static readonly FieldInfo? AbandonPanelField = AccessTools.Field(typeof(MainMenu), "abandonRunAndStartNewGamePanel");
        private static readonly FieldInfo? NewGamePanelField = AccessTools.Field(typeof(MainMenu), "newGamePanel");
        private static readonly FieldInfo? AbandonConfirmBtnField = AccessTools.Field(typeof(AbandonRunPanel), "confirmButton");
        private static readonly FieldInfo? AbandonTextField = AccessTools.Field(typeof(AbandonRunPanel), "abandonRunText");

        // DICEOMANCER Storybook Palette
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
        private static readonly Color CrimsonBtn = Hex("#C24B3E");
        private static readonly Color CrimsonHover = Hex("#D65E51");
        private static readonly Color NeutralBtn = Hex("#E5D8BA");
        private static readonly Color NeutralHover = Hex("#F0E5CB");

        private ModContext _ctx = null!;
        private SaveSlotsConfig _config = null!;

        private Canvas? _canvas;
        private GameObject? _mainMenuIconObj;
        private Image? _mainMenuDiceImage;
        private TextMeshProUGUI? _mainMenuDiceNumber;

        private GameObject? _modalRoot;
        private RectTransform? _slotsContainer;

        // Native cloned delete confirmation popup (mirrors "重置教程" / AbandonRunPanel)
        private GameObject? _confirmDialogObj;
        private TextMeshProUGUI? _confirmDialogText;
        private Button? _confirmDialogConfirmBtn;
        private int _pendingDeleteSlot = -1;

        // Sprites & Font
        private Sprite? _nativeD12Sprite;
        private readonly Sprite?[] _nativeD12NumberedSprites = new Sprite?[4]; // index 1..3 if pre-numbered exist
        private Sprite? _panelSprite;
        private Sprite? _orangeCardSprite;
        private Sprite? _cardSprite;
        private Sprite? _bannerHeaderSprite;
        private Sprite? _pillSprite;
        private Sprite? _inputSprite;
        private TMP_FontAsset? _font;

        private MainMenu? _currentMainMenu;
        private Transform? _currentOptionMenu;
        private bool _modalOpen;
        private int _renamingSlot = -1;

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
                _mainMenuIconObj = null;
                _modalRoot = null;
                _confirmDialogObj = null;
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
                CloseDeleteConfirm();
                CloseModal();
                if (_mainMenuIconObj != null) _mainMenuIconObj.SetActive(false);
            }
        }

        private void OnMainMenuInitialized(MainMenu menu)
        {
            _currentMainMenu = menu;
            _currentOptionMenu = OptionMenuField?.GetValue(menu) as Transform;
            DiscoverFont(menu);
            DiscoverNativeD12Sprites();
            EnsureCanvasBuilt();
            RefreshAll();
        }

        private void Update()
        {
            // Auto-hide Main Menu d12 icon when Settings panel is open or outside Main Menu
            if (_mainMenuIconObj != null)
            {
                bool onMainMenu = _currentMainMenu != null && _currentMainMenu.gameObject.activeInHierarchy;
                bool optionOpen = _currentOptionMenu != null && _currentOptionMenu.gameObject.activeInHierarchy;
                bool shouldShow = onMainMenu && !optionOpen && _config.ShowMainMenuBanner;
                if (_mainMenuIconObj.activeSelf != shouldShow)
                {
                    _mainMenuIconObj.SetActive(shouldShow);
                }
            }

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_confirmDialogObj != null && _confirmDialogObj.activeSelf)
                {
                    CloseDeleteConfirm();
                }
                else if (_modalOpen)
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
        }

        public void OpenModal()
        {
            SaveSlotsI18n.RefreshFromGameLocale();
            DiscoverFont(_currentMainMenu);
            DiscoverNativeD12Sprites();
            EnsureCanvasBuilt();
            _renamingSlot = -1;
            _modalOpen = true;
            if (_modalRoot != null) _modalRoot.SetActive(true);
            RefreshAll();
        }

        public void CloseModal()
        {
            CloseDeleteConfirm();
            _modalOpen = false;
            _renamingSlot = -1;
            if (_modalRoot != null) _modalRoot.SetActive(false);
        }

        public void OpenDeleteConfirm(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, 3);
            EnsureCanvasBuilt();
            EnsureConfirmDialogBuilt();

            _pendingDeleteSlot = clamped;
            string slotName = _config.GetSlotName(clamped);

            if (_confirmDialogText != null)
            {
                _confirmDialogText.text = SaveSlotsI18n.T("delete_confirm_prompt", slotName);
            }

            if (_confirmDialogObj != null)
            {
                _confirmDialogObj.transform.SetAsLastSibling();
                _confirmDialogObj.SetActive(true);
            }
        }

        public void CloseDeleteConfirm()
        {
            _pendingDeleteSlot = -1;
            if (_confirmDialogObj != null)
            {
                _confirmDialogObj.SetActive(false);
            }
        }

        private void ExecutePendingDelete()
        {
            int slotToDelete = _pendingDeleteSlot;
            CloseDeleteConfirm();
            if (slotToDelete >= 1 && slotToDelete <= 3)
            {
                SaveSlotService.ClearSlot(slotToDelete, _currentMainMenu);
                RefreshAll();
            }
        }

        private void RefreshAll()
        {
            RefreshMainMenuDiceIcon();
            if (_modalOpen)
            {
                RebuildSlotCards();
            }
        }

        private void RefreshMainMenuDiceIcon()
        {
            if (_mainMenuDiceImage == null || _config == null) return;
            int slot = Mathf.Clamp(_config.ActiveSlot, 1, 3);
            ApplyD12Visual(_mainMenuDiceImage, _mainMenuDiceNumber, slot);
        }

        private void ApplyD12Visual(Image img, TextMeshProUGUI? numberText, int slot)
        {
            int idx = Mathf.Clamp(slot, 1, 3);
            if (_nativeD12NumberedSprites[idx] != null)
            {
                img.sprite = _nativeD12NumberedSprites[idx];
                img.color = Color.white;
                if (numberText != null) numberText.gameObject.SetActive(false);
            }
            else if (_nativeD12Sprite != null)
            {
                img.sprite = _nativeD12Sprite;
                img.color = Color.white;
                if (numberText != null)
                {
                    numberText.gameObject.SetActive(true);
                    numberText.text = idx.ToString();
                }
            }
            else
            {
                img.sprite = CreateFallbackD12Sprite(96, Hex("#B98BB8"), InkDark);
                img.color = Color.white;
                if (numberText != null)
                {
                    numberText.gameObject.SetActive(true);
                    numberText.text = idx.ToString();
                }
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
            _canvas.sortingOrder = 490;

            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            BuildMainMenuD12Button(go.transform);
            BuildModal(go.transform);
        }

        private void BuildMainMenuD12Button(Transform parent)
        {
            // Single clean native D12 icon in the top-left corner of Main Menu (no extra box or text banner)
            var iconImg = CreateImage("MainMenuD12Icon", parent, _nativeD12Sprite, Color.white, Image.Type.Simple);
            iconImg.preserveAspect = true;

            var rt = iconImg.rectTransform;
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(88f, 88f);
            rt.anchoredPosition = new Vector2(68f, -66f);

            var btn = iconImg.gameObject.AddComponent<Button>();
            btn.targetGraphic = iconImg;
            btn.transition = Selectable.Transition.ColorTint;
            btn.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1f, 0.96f, 0.88f, 1f),
                selectedColor = new Color(1f, 0.96f, 0.88f, 1f),
                pressedColor = new Color(0.86f, 0.80f, 0.72f, 1f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            btn.onClick.AddListener(OpenModal);
            iconImg.gameObject.AddComponent<IconHoverScale>();

            var numTxt = CreateText("SlotNum", iconImg.transform, "1", 34f, CreamText, TextAlignmentOptions.Center, FontStyles.Bold);
            numTxt.outlineWidth = 0.28f;
            numTxt.outlineColor = InkDark;
            Stretch(numTxt.rectTransform, 0, 2, 0, 0);

            _mainMenuIconObj = iconImg.gameObject;
            _mainMenuDiceImage = iconImg;
            _mainMenuDiceNumber = numTxt;

            RefreshMainMenuDiceIcon();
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

            // Centered parchment board — compact height with zero extra footer clutter (900 x 520)
            var board = CreateImage("Board", root, _panelSprite, Color.white, Image.Type.Sliced);
            var brt = board.rectTransform;
            brt.anchorMin = new Vector2(0.5f, 0.5f);
            brt.anchorMax = new Vector2(0.5f, 0.5f);
            brt.pivot = new Vector2(0.5f, 0.5f);
            brt.sizeDelta = new Vector2(900f, 520f);

            var vlg = board.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 4, 12);
            vlg.spacing = 0f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Header Ribbon
            var header = CreateImage("Header", board.transform, _bannerHeaderSprite, Color.white, Image.Type.Sliced);
            var hLe = header.gameObject.AddComponent<LayoutElement>();
            hLe.minHeight = 72f;
            hLe.preferredHeight = 72f;
            hLe.flexibleHeight = 0f;

            var hhlg = header.gameObject.AddComponent<HorizontalLayoutGroup>();
            hhlg.padding = new RectOffset(24, 22, 12, 14);
            hhlg.spacing = 12f;
            hhlg.childAlignment = TextAnchor.MiddleLeft;
            hhlg.childControlWidth = true;
            hhlg.childControlHeight = true;
            hhlg.childForceExpandWidth = false;
            hhlg.childForceExpandHeight = false;

            var title = CreateText("Title", header.transform, SaveSlotsI18n.T("modal_title"), 30f, CreamText, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
            var tLe = title.gameObject.AddComponent<LayoutElement>();
            tLe.flexibleWidth = 1f;
            tLe.minHeight = 40f;
            tLe.flexibleHeight = 0f;

            CreateButton("BtnClose", header.transform, SaveSlotsI18n.T("btn_close"),
                InkDark, Hex("#46352C"), Hex("#201713"), CreamText, 17f, CloseModal, 92f, 40f);

            // 3 Slots Container
            var body = CreateRect("SlotsContainer", board.transform);
            var bodyLe = body.gameObject.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            var bvlg = body.gameObject.AddComponent<VerticalLayoutGroup>();
            bvlg.padding = new RectOffset(22, 22, 18, 12);
            bvlg.spacing = 14f;
            bvlg.childAlignment = TextAnchor.MiddleCenter;
            bvlg.childControlWidth = true;
            bvlg.childControlHeight = true;
            bvlg.childForceExpandWidth = true;
            bvlg.childForceExpandHeight = false;
            _slotsContainer = body;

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
            bool isEmpty = !snap.HasCareerProgress;

            var cardImg = CreateImage(
                $"SlotCard_{slotIndex}",
                _slotsContainer!,
                snap.IsActive ? _orangeCardSprite : _cardSprite,
                snap.IsActive ? Color.white : ParchmentCard,
                Image.Type.Sliced);

            var le = cardImg.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 124f;
            le.preferredHeight = 124f;
            le.flexibleHeight = 0f;

            var hlg = cardImg.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.padding = new RectOffset(20, 20, 16, 16);
            hlg.spacing = 18f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Left: Native DICEOMANCER D12 icon with slot number (1 / 2 / 3)
            var d12Img = CreateImage("D12Icon", cardImg.transform, _nativeD12Sprite, Color.white, Image.Type.Simple);
            d12Img.preserveAspect = true;
            var d12Le = d12Img.gameObject.AddComponent<LayoutElement>();
            d12Le.minWidth = 74f;
            d12Le.preferredWidth = 74f;
            d12Le.minHeight = 74f;
            d12Le.preferredHeight = 74f;
            d12Le.flexibleHeight = 0f;

            var d12Num = CreateText("Num", d12Img.transform, slotIndex.ToString(), 30f, CreamText, TextAlignmentOptions.Center, FontStyles.Bold);
            d12Num.outlineWidth = 0.28f;
            d12Num.outlineColor = InkDark;
            Stretch(d12Num.rectTransform, 0, 2, 0, 0);
            ApplyD12Visual(d12Img, d12Num, slotIndex);

            // Middle: Slot Name (+ ONLY "空存档" badge when empty; concise last-played line when non-empty)
            var mid = CreateRect("MidCol", cardImg.transform);
            var midLe = mid.gameObject.AddComponent<LayoutElement>();
            midLe.flexibleWidth = 1f;
            midLe.minHeight = 84f;
            midLe.preferredHeight = 84f;
            midLe.flexibleHeight = 0f;

            var midVlg = mid.gameObject.AddComponent<VerticalLayoutGroup>();
            midVlg.spacing = 6f;
            midVlg.childAlignment = TextAnchor.MiddleLeft;
            midVlg.childControlWidth = true;
            midVlg.childControlHeight = true;
            midVlg.childForceExpandWidth = true;
            midVlg.childForceExpandHeight = false;

            var nameRow = CreateRect("NameRow", mid);
            var nrLe = nameRow.gameObject.AddComponent<LayoutElement>();
            nrLe.minHeight = 38f;
            nrLe.preferredHeight = 38f;
            nrLe.flexibleHeight = 0f;
            var nrHlg = nameRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            nrHlg.spacing = 10f;
            nrHlg.childAlignment = TextAnchor.MiddleLeft;
            nrHlg.childControlWidth = true;
            nrHlg.childControlHeight = true;
            nrHlg.childForceExpandWidth = false;
            nrHlg.childForceExpandHeight = false;

            if (_renamingSlot == slotIndex)
            {
                var input = CreateInputField("RenameInput", nameRow, snap.Name, 19f, 38f, 250f);
                input.text = snap.Name;
                CreateButton("BtnSaveName", nameRow, SaveSlotsI18n.T("btn_save_name"),
                    SageGreen, SageHover, SageGreen, CreamText, 16f, () =>
                    {
                        _config.SetSlotName(slotIndex, input.text);
                        _config.Save();
                        _renamingSlot = -1;
                        RefreshAll();
                    }, 76f, 38f);
            }
            else
            {
                var nameTxt = CreateText("SlotTitle", nameRow, snap.Name, 25f, InkDark, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
                var nameCsf = nameTxt.gameObject.AddComponent<ContentSizeFitter>();
                nameCsf.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                nameCsf.verticalFit = ContentSizeFitter.FitMode.Unconstrained;
                var ntLe = nameTxt.gameObject.AddComponent<LayoutElement>();
                ntLe.minHeight = 36f;
                ntLe.preferredHeight = 36f;
                ntLe.flexibleHeight = 0f;

                // Keep ONLY the "空存档" badge when empty — zero extra tags!
                if (isEmpty)
                {
                    CreateBadge(nameRow, SaveSlotsI18n.T("badge_empty"), InkMuted, CreamText);
                }
            }

            // Show concise last-played/progress info ONLY when non-empty (zero filler text for empty slots!)
            if (!isEmpty)
            {
                string metaStr = SaveSlotsI18n.T("slot_meta_progress", snap.LastPlayedText, snap.UnlockedCards, snap.UnlockedRelics);
                var metaTxt = CreateText("MetaText", mid, metaStr, 15f, InkMuted, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                var mLe = metaTxt.gameObject.AddComponent<LayoutElement>();
                mLe.minHeight = 24f;
                mLe.preferredHeight = 24f;
                mLe.flexibleHeight = 0f;
            }

            // Right: Strictly pixel-aligned action buttons column (224px wide: top 224x40, bottom 108+8+108 = 224x36)
            var right = CreateRect("Actions", cardImg.transform);
            var rLe = right.gameObject.AddComponent<LayoutElement>();
            rLe.minWidth = 224f;
            rLe.preferredWidth = 224f;
            rLe.flexibleWidth = 0f;
            rLe.minHeight = 84f;
            rLe.preferredHeight = 84f;
            rLe.flexibleHeight = 0f;

            var rVlg = right.gameObject.AddComponent<VerticalLayoutGroup>();
            rVlg.spacing = 8f;
            rVlg.childAlignment = TextAnchor.MiddleCenter;
            rVlg.childControlWidth = true;
            rVlg.childControlHeight = true;
            rVlg.childForceExpandWidth = true;
            rVlg.childForceExpandHeight = false;

            if (snap.IsActive)
            {
                var activeBtn = CreateButton("BtnActive", right, SaveSlotsI18n.T("btn_active"),
                    SageGreen, SageGreen, SageGreen, CreamText, 17f, () => { }, 224f, 40f);
                activeBtn.interactable = true;
            }
            else
            {
                CreateButton("BtnSwitch", right, SaveSlotsI18n.T("btn_switch"),
                    TangerineBanner, TangerineHover, TangerinePressed, CreamText, 17f, () =>
                    {
                        SaveSlotService.SwitchSlot(slotIndex, _currentMainMenu);
                        RefreshAll();
                    }, 224f, 40f);
            }

            var subRow = CreateRect("SubActions", right);
            var srLe = subRow.gameObject.AddComponent<LayoutElement>();
            srLe.minWidth = 224f;
            srLe.preferredWidth = 224f;
            srLe.flexibleWidth = 0f;
            srLe.minHeight = 36f;
            srLe.preferredHeight = 36f;
            srLe.flexibleHeight = 0f;

            var srHlg = subRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            srHlg.spacing = 8f;
            srHlg.childAlignment = TextAnchor.MiddleCenter;
            srHlg.childControlWidth = true;
            srHlg.childControlHeight = true;
            srHlg.childForceExpandWidth = true;
            srHlg.childForceExpandHeight = true;

            CreateButton("BtnRename", subRow, SaveSlotsI18n.T("btn_rename"),
                NeutralBtn, NeutralHover, ParchmentSubtle, InkDark, 15f, () =>
                {
                    _renamingSlot = (_renamingSlot == slotIndex) ? -1 : slotIndex;
                    RebuildSlotCards();
                }, 108f, 36f);

            var delBtn = CreateButton("BtnDelete", subRow, SaveSlotsI18n.T("btn_delete"),
                isEmpty ? ParchmentSubtle : NeutralBtn,
                isEmpty ? ParchmentSubtle : Hex("#F2C9C2"),
                CrimsonBtn,
                isEmpty ? InkMuted : CrimsonBtn,
                15f,
                () =>
                {
                    if (!isEmpty) OpenDeleteConfirm(slotIndex);
                },
                108f,
                36f);
            delBtn.interactable = !isEmpty;
        }

        /// <summary>
        /// Clones DICEOMANCER's native "Reset Tutorial / Abandon Run" confirmation modal directly from MainMenu
        /// so deleting a save slot opens a separate window identical in style to the game's own confirmation dialog.
        /// </summary>
        private void EnsureConfirmDialogBuilt()
        {
            if (_confirmDialogObj != null || _canvas == null) return;

            if (TryCloneNativeConfirmDialog(_canvas.transform))
            {
                return;
            }

            // Fallback: clean storybook confirmation modal matching DICEOMANCER's native dialog
            BuildFallbackConfirmDialog(_canvas.transform);
        }

        private bool TryCloneNativeConfirmDialog(Transform canvasParent)
        {
            if (_currentMainMenu == null) return false;
            try
            {
                var abandonPanel = AbandonPanelField?.GetValue(_currentMainMenu) as AbandonRunPanel;
                var templateComp = (Component?)abandonPanel ?? (NewGamePanelField?.GetValue(_currentMainMenu) as Component);
                if (templateComp == null) return false;

                var templateGo = templateComp.gameObject;
                var origConfirmBtn = abandonPanel != null ? AbandonConfirmBtnField?.GetValue(abandonPanel) as Button : null;
                var origText = abandonPanel != null ? AbandonTextField?.GetValue(abandonPanel) as TextMeshProUGUI : null;

                string? confirmPath = origConfirmBtn != null ? GetRelativePath(templateGo.transform, origConfirmBtn.transform) : null;
                string? textPath = origText != null ? GetRelativePath(templateGo.transform, origText.transform) : null;

                // Wrap cloned native panel inside a full-screen dim scrim so it pops cleanly above the SaveSlots modal
                var wrapper = CreateRect("SaveSlots_NativeDeleteConfirmWrap", canvasParent);
                Stretch(wrapper);
                var scrim = CreateImage("ConfirmScrim", wrapper, null, new Color(0.06f, 0.05f, 0.06f, 0.56f), Image.Type.Simple);
                Stretch(scrim.rectTransform);
                var scrimBtn = scrim.gameObject.AddComponent<Button>();
                scrimBtn.transition = Selectable.Transition.None;
                scrimBtn.onClick.AddListener(CloseDeleteConfirm);

                var clone = Instantiate(templateGo, wrapper);
                clone.name = "SaveSlots_NativeDeleteConfirm";
                clone.SetActive(true);

                // Strip native StartNewGamePanel / AbandonRunPanel scripts & localization updaters
                foreach (var comp in clone.GetComponentsInChildren<Component>(true))
                {
                    if (comp == null) continue;
                    var t = comp.GetType();
                    if (typeof(StartNewGamePanel).IsAssignableFrom(t) ||
                        t.Name.IndexOf("Localize", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        DestroyImmediate(comp);
                    }
                }

                // Center cloned dialog cleanly on screen
                if (clone.transform is RectTransform crt)
                {
                    crt.localScale = Vector3.one;
                    crt.anchorMin = Vector2.zero;
                    crt.anchorMax = Vector2.one;
                    crt.offsetMin = Vector2.zero;
                    crt.offsetMax = Vector2.zero;

                    // Center inner paper card child if it had an off-center MainMenu offset
                    for (int i = 0; i < crt.childCount; i++)
                    {
                        if (crt.GetChild(i) is RectTransform childRt)
                        {
                            childRt.anchorMin = new Vector2(0.5f, 0.5f);
                            childRt.anchorMax = new Vector2(0.5f, 0.5f);
                            childRt.pivot = new Vector2(0.5f, 0.5f);
                            childRt.anchoredPosition = Vector2.zero;
                        }
                    }
                }

                // Make clone root image transparent/non-blocking if it had its own backdrop
                var cloneRootImg = clone.GetComponent<Image>();
                if (cloneRootImg != null)
                {
                    cloneRootImg.color = Color.clear;
                    cloneRootImg.raycastTarget = false;
                }

                // Locate cloned text
                TextMeshProUGUI? clonedText = null;
                if (!string.IsNullOrEmpty(textPath))
                {
                    var tr = clone.transform.Find(textPath);
                    if (tr != null) clonedText = tr.GetComponent<TextMeshProUGUI>();
                }
                if (clonedText == null)
                {
                    clonedText = clone.GetComponentsInChildren<TextMeshProUGUI>(true)
                        .FirstOrDefault(t => t.GetComponentInParent<Button>() == null);
                }

                // Locate cloned confirm button
                Button? clonedConfirm = null;
                if (!string.IsNullOrEmpty(confirmPath))
                {
                    var tr = clone.transform.Find(confirmPath);
                    if (tr != null) clonedConfirm = tr.GetComponent<Button>();
                }

                var allButtons = clone.GetComponentsInChildren<Button>(true);
                if (clonedConfirm == null && allButtons.Length > 0)
                {
                    clonedConfirm = allButtons.FirstOrDefault(b =>
                        b.name.IndexOf("confirm", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        b.name.IndexOf("yes", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        b.name.IndexOf("ok", StringComparison.OrdinalIgnoreCase) >= 0) ?? allButtons[0];
                }

                if (clonedConfirm == null || clonedText == null)
                {
                    Destroy(wrapper.gameObject);
                    return false;
                }

                // Rewire all buttons cleanly (Confirm -> ExecutePendingDelete, any other button -> CloseDeleteConfirm)
                foreach (var btn in allButtons)
                {
                    btn.onClick = new Button.ButtonClickedEvent();
                    btn.interactable = true;
                    if (btn == clonedConfirm)
                    {
                        btn.onClick.AddListener(ExecutePendingDelete);
                    }
                    else
                    {
                        btn.onClick.AddListener(CloseDeleteConfirm);
                    }
                }

                wrapper.gameObject.SetActive(false);
                _confirmDialogObj = wrapper.gameObject;
                _confirmDialogText = clonedText;
                _confirmDialogConfirmBtn = clonedConfirm;

                _ctx.Log.Info($"Cloned native MainMenu '{templateGo.name}' for SaveSlots delete confirmation.");
                return true;
            }
            catch (Exception ex)
            {
                _ctx.Log.Warn($"Could not clone native AbandonRunPanel ({ex.Message}); using parchment confirmation dialog.");
                return false;
            }
        }

        private void BuildFallbackConfirmDialog(Transform parent)
        {
            var root = CreateRect("SaveSlots_FallbackDeleteConfirm", parent);
            Stretch(root);

            var scrim = CreateImage("Scrim", root, null, new Color(0.06f, 0.05f, 0.06f, 0.74f), Image.Type.Simple);
            Stretch(scrim.rectTransform);
            var scrimBtn = scrim.gameObject.AddComponent<Button>();
            scrimBtn.transition = Selectable.Transition.None;
            scrimBtn.onClick.AddListener(CloseDeleteConfirm);

            var card = CreateImage("ConfirmCard", root, _orangeCardSprite, Color.white, Image.Type.Sliced);
            var rt = card.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(540f, 240f);

            var vlg = card.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(28, 28, 28, 24);
            vlg.spacing = 22f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var msg = CreateText("PromptText", card.transform, "", 22f, InkDark, TextAlignmentOptions.Center, FontStyles.Bold);
            msg.textWrappingMode = TextWrappingModes.Normal;
            var msgLe = msg.gameObject.AddComponent<LayoutElement>();
            msgLe.flexibleHeight = 1f;
            msgLe.minHeight = 96f;

            var btnRow = CreateRect("BtnRow", card.transform);
            var brLe = btnRow.gameObject.AddComponent<LayoutElement>();
            brLe.minHeight = 46f;
            brLe.preferredHeight = 46f;
            brLe.flexibleHeight = 0f;
            var brHlg = btnRow.gameObject.AddComponent<HorizontalLayoutGroup>();
            brHlg.spacing = 24f;
            brHlg.childAlignment = TextAnchor.MiddleCenter;
            brHlg.childControlWidth = true;
            brHlg.childControlHeight = true;
            brHlg.childForceExpandWidth = false;
            brHlg.childForceExpandHeight = true;

            CreateButton("BtnCancel", btnRow, SaveSlotsI18n.T("btn_cancel"),
                NeutralBtn, NeutralHover, ParchmentSubtle, InkDark, 18f, CloseDeleteConfirm, 160f, 46f);

            _confirmDialogConfirmBtn = CreateButton("BtnConfirm", btnRow, SaveSlotsI18n.T("btn_confirm"),
                CrimsonBtn, CrimsonHover, CrimsonBtn, CreamText, 18f, ExecutePendingDelete, 160f, 46f);

            _confirmDialogObj = root.gameObject;
            _confirmDialogText = msg;
            _confirmDialogObj.SetActive(false);
        }

        private void DiscoverNativeD12Sprites()
        {
            if (_nativeD12Sprite != null) return;

            try
            {
                // 1. Primary: DICEOMANCER's native QuickDicePlayer_Default AssetRefSo
                var quickDiceRef = Resources.Load<AssetRefSo>("ScriptableObjects/AssetRef/QuickDiceSprite/QuickDicePlayer_Default");
                if (quickDiceRef != null && quickDiceRef.SpriteDict != null)
                {
                    foreach (var kv in quickDiceRef.SpriteDict)
                    {
                        if (kv.Value == null) continue;
                        var key = kv.Key ?? "";
                        if (key.IndexOf("D12", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (key.EndsWith("_1") || key.Equals("D12_1", StringComparison.OrdinalIgnoreCase)) _nativeD12NumberedSprites[1] = kv.Value;
                            else if (key.EndsWith("_2") || key.Equals("D12_2", StringComparison.OrdinalIgnoreCase)) _nativeD12NumberedSprites[2] = kv.Value;
                            else if (key.EndsWith("_3") || key.Equals("D12_3", StringComparison.OrdinalIgnoreCase)) _nativeD12NumberedSprites[3] = kv.Value;
                            else if (_nativeD12Sprite == null) _nativeD12Sprite = kv.Value;
                        }
                    }

                    if (_nativeD12Sprite != null)
                    {
                        _ctx.Log.Info($"Loaded native D12 sprite from QuickDicePlayer_Default: '{_nativeD12Sprite.name}'.");
                        return;
                    }
                }

                // 2. Native DiceSkinSo ("ScriptableObjects/Dice/defaultDiceSkin") -> DiceType.D12.midDice
                var skinSo = Resources.Load<DiceSkinSo>("ScriptableObjects/Dice/defaultDiceSkin");
                if (skinSo != null && skinSo.allQuickDiceSkins != null)
                {
                    foreach (var q in skinSo.allQuickDiceSkins)
                    {
                        if (q.diceType == DiceType.D12 && q.midDice != null)
                        {
                            _nativeD12Sprite = q.midDice;
                            _ctx.Log.Info($"Loaded native D12 sprite from defaultDiceSkin: '{_nativeD12Sprite.name}'.");
                            return;
                        }
                    }
                }

                // 3. TheOneDiceSpriteForRelic / TheOneDiceSpriteForCard
                foreach (var path in new[] { "ScriptableObjects/AssetRef/TheOneDiceSpriteForRelic", "ScriptableObjects/AssetRef/TheOneDiceSpriteForCard" })
                {
                    var oneDiceRef = Resources.Load<AssetRefSo>(path);
                    if (oneDiceRef?.SpriteDict == null) continue;
                    foreach (var kv in oneDiceRef.SpriteDict)
                    {
                        if (kv.Value != null && (kv.Key?.IndexOf("12", StringComparison.OrdinalIgnoreCase) ?? -1) >= 0)
                        {
                            _nativeD12Sprite = kv.Value;
                            _ctx.Log.Info($"Loaded native D12 sprite from {path}: '{kv.Key}' -> '{_nativeD12Sprite.name}'.");
                            return;
                        }
                    }
                }

                // 4. Scan already-loaded Sprite objects
                var loaded = Resources.FindObjectsOfTypeAll<Sprite>()
                    .FirstOrDefault(s => s != null && !string.IsNullOrEmpty(s.name) && s.name.IndexOf("d12", StringComparison.OrdinalIgnoreCase) >= 0);
                if (loaded != null)
                {
                    _nativeD12Sprite = loaded;
                    _ctx.Log.Info($"Found loaded native D12 sprite: '{loaded.name}'.");
                }
            }
            catch (Exception ex)
            {
                _ctx.Log.Warn($"Native D12 sprite discovery error: {ex.Message}");
            }
        }

        private static string GetRelativePath(Transform root, Transform child)
        {
            var parts = new Stack<string>();
            var cur = child;
            while (cur != null && cur != root)
            {
                parts.Push(cur.name);
                cur = cur.parent;
            }
            return string.Join("/", parts);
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
            _panelSprite = CreateInkCardSprite(96, 18, 4.0f, ParchmentBg, InkDark);
            _orangeCardSprite = CreateInkCardSprite(84, 15, 4.2f, ParchmentActive, TangerineBanner, InkDark);
            _cardSprite = CreateInkCardSprite(72, 13, 2.6f, Color.white, InkDark);
            _bannerHeaderSprite = CreateTopHeaderSprite(96, 16, TangerineBanner, Hex("#F7B866"), InkDark);
            _pillSprite = CreatePillSprite(64, 30, 2.0f, Color.white, InkDark);
            _inputSprite = CreateInkCardSprite(64, 10, 2.4f, Hex("#FFFDF6"), InkMedium);
        }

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
                disabledColor = new Color(normal.r, normal.g, normal.b, 0.55f),
                colorMultiplier = 1f,
                fadeDuration = 0.08f
            };
            btn.onClick.AddListener(() => onClick());
            var le = img.gameObject.AddComponent<LayoutElement>();
            if (width > 0) { le.minWidth = width; le.preferredWidth = width; le.flexibleWidth = 0f; }
            if (height > 0) { le.minHeight = height; le.preferredHeight = height; le.flexibleHeight = 0f; }
            var txt = CreateText("Label", img.transform, label, size, textCol, TextAlignmentOptions.Center, FontStyles.Bold);
            Stretch(txt.rectTransform, 6, 2, 6, 2);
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

        private static Sprite CreateInkCardSprite(int size, int radius, float borderWidth, Color fill, Color border, Color? outerInk = null)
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

        private static Sprite CreateFallbackD12Sprite(int size, Color fill, Color border)
        {
            // Decagon silhouette approximating a D12 outline if native asset wasn't loaded yet
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            float c = (size - 1) * 0.5f;
            float r = c - 4f;
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x - c;
                    float py = y - c;
                    float ang = Mathf.Atan2(py, px);
                    float sector = Mathf.PI * 2f / 10f;
                    float a = Mathf.Repeat(ang + sector * 0.5f, sector) - sector * 0.5f;
                    float dist = Mathf.Sqrt(px * px + py * py) * Mathf.Cos(a);
                    float sd = dist - r * Mathf.Cos(sector * 0.5f);
                    if (sd > 1.0f) { pixels[y * size + x] = Color.clear; continue; }
                    float alpha = Mathf.Clamp01(0.6f - sd);
                    Color col = -sd < 3.5f ? border : fill;
                    col.a *= alpha;
                    pixels[y * size + x] = col;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
