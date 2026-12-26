using System;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using Career;
using HarmonyLib;
using ModTheDice;
using ModTheDice.Modding;
using ModTheDice.Patches;
using SaveLoad;
using UnityEngine;

namespace SaveSlots
{
    public sealed class SlotSnapshot
    {
        public int SlotIndex { get; set; }
        public string Name { get; set; } = "";
        public string FolderPath { get; set; } = "";
        public bool IsActive { get; set; }
        public bool IsModdedIsolated { get; set; }
        public bool HasActiveRun { get; set; }
        public bool HasCareerProgress { get; set; }
        public string LastPlayedText { get; set; } = "";
        public int UnlockedCards { get; set; }
        public int UnlockedRelics { get; set; }
    }

    /// <summary>
    /// Coordinates 3 independent save slots with ModTheDice.Core's SaveIsolationPatches,
    /// SaveLoadManager, CareerManager, and live MainMenu refresh without restarting the game.
    /// </summary>
    public static class SaveSlotService
    {
        private static readonly FieldInfo? HaveValidGameField = AccessTools.Field(typeof(MainMenu), "_haveValidGameForContinue");
        private static readonly FieldInfo? ContinueButtonField = AccessTools.Field(typeof(MainMenu), "continueButton");
        private static readonly MethodInfo? ResetContinueMethod = AccessTools.Method(typeof(MainMenu), "ResetContinueButtonBySave");
        private static readonly MethodInfo? ResetAllButtonsMethod = AccessTools.Method(typeof(MainMenu), "ResetAllButtons");
        private static readonly MethodInfo? RefreshButtonsMethod = AccessTools.Method(typeof(MainMenu), "GetAndInitializeMenuButtons");

        private static readonly string[] SaveFilesToClear =
        {
            "CampaignSave.xml",
            "WorldSave.xml",
            "CareerSave.xml",
            "BackUpCareerSave.xml",
            "CareerStatisticsSave.xml",
            "BackUpCareerStatisticsSave.xml",
            "ModCampaignData.json"
        };

        private static ModContext? _ctx;
        private static SaveSlotsConfig? _config;

        public static event Action<int>? OnActiveSlotChanged;

        public static void Initialize(ModContext ctx, SaveSlotsConfig config)
        {
            _ctx = ctx;
            _config = config;

            // Hook into ModTheDice.Core's SaveIsolationPatches BEFORE SaveLoadManager.Awake runs
            SaveIsolationPatches.SaveFolderResolver = ResolveSlotFolder;

            // If SaveLoadManager already woke up, apply active slot immediately
            if (SaveLoadManager.Instance != null)
            {
                var target = GetFolderForSlot(config.ActiveSlot);
                SaveIsolationPatches.ApplySaveFolder(SaveLoadManager.Instance, target);
            }
        }

        public static bool IsModdedIsolated()
        {
            return ModTheDicePlugin.LoaderConfig.IsolateModdedSaves.Value && ModManager.HasGameplayAffectingMods;
        }

        public static string GetBaseFolder()
        {
            if (!string.IsNullOrWhiteSpace(SaveIsolationPatches.BaseSaveFolder))
                return SaveIsolationPatches.BaseSaveFolder;

            return IsModdedIsolated()
                ? Application.persistentDataPath + "/MODDED_FULLVERSAVE/"
                : Application.persistentDataPath + "/FULLVERSAVE/";
        }

        public static string GetFolderForSlot(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, 3);
            string baseDir = GetBaseFolder().TrimEnd('/', '\\');
            return clamped == 1 ? baseDir + "/" : $"{baseDir}_SLOT{clamped}/";
        }

        private static string ResolveSlotFolder(string baseFolder, bool isIsolated)
        {
            int slot = Mathf.Clamp(_config?.ActiveSlot ?? 1, 1, 3);
            string trimmed = baseFolder.TrimEnd('/', '\\');
            return slot == 1 ? trimmed + "/" : $"{trimmed}_SLOT{slot}/";
        }

        public static SlotSnapshot InspectSlot(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, 3);
            string folder = GetFolderForSlot(clamped);
            bool isolated = IsModdedIsolated();

            var snap = new SlotSnapshot
            {
                SlotIndex = clamped,
                Name = _config?.GetSlotName(clamped) ?? SaveSlotsI18n.T("default_slot", clamped),
                FolderPath = folder,
                IsActive = (_config?.ActiveSlot ?? 1) == clamped,
                IsModdedIsolated = isolated
            };

            if (!Directory.Exists(folder))
            {
                return snap;
            }

            string campaignPath = Path.Combine(folder, "CampaignSave.xml");
            string careerPath = Path.Combine(folder, "CareerSave.xml");

            bool campaignExists = File.Exists(campaignPath) && new FileInfo(campaignPath).Length > 128;
            bool careerExists = File.Exists(careerPath) && new FileInfo(careerPath).Length > 128;

            snap.HasActiveRun = campaignExists && CheckCampaignHasActiveRun(campaignPath);
            snap.HasCareerProgress = careerExists || campaignExists;

            DateTime latest = DateTime.MinValue;
            if (File.Exists(campaignPath)) latest = File.GetLastWriteTime(campaignPath);
            if (File.Exists(careerPath))
            {
                var t = File.GetLastWriteTime(careerPath);
                if (t > latest) latest = t;
            }
            if (latest > DateTime.MinValue)
            {
                snap.LastPlayedText = latest.ToString("yyyy-MM-dd HH:mm");
            }

            if (careerExists)
            {
                ParseCareerSummary(careerPath, out int cards, out int relics);
                snap.UnlockedCards = cards;
                snap.UnlockedRelics = relics;
            }

            return snap;
        }

        public static bool SwitchSlot(int slotIndex, MainMenu? mainMenu = null)
        {
            if (_config == null) return false;
            int targetSlot = Mathf.Clamp(slotIndex, 1, 3);
            _config.ActiveSlot = targetSlot;
            _config.Save();

            string targetFolder = GetFolderForSlot(targetSlot);
            SaveIsolationPatches.ApplySaveFolder(SaveLoadManager.Instance, targetFolder);
            ReloadCareerAndMainMenu(mainMenu);

            _ctx?.Log.Info($"Switched active save slot -> Slot {targetSlot} ('{_config.GetSlotName(targetSlot)}') -> {targetFolder}");
            OnActiveSlotChanged?.Invoke(targetSlot);
            return true;
        }

        public static bool ClearSlot(int slotIndex, MainMenu? mainMenu = null)
        {
            int targetSlot = Mathf.Clamp(slotIndex, 1, 3);
            string folder = GetFolderForSlot(targetSlot);

            try
            {
                if (Directory.Exists(folder))
                {
                    foreach (var file in SaveFilesToClear)
                    {
                        var path = Path.Combine(folder, file);
                        if (File.Exists(path))
                        {
                            File.Delete(path);
                        }
                    }
                }

                int activeSlot = _config?.ActiveSlot ?? 1;
                if (activeSlot == targetSlot)
                {
                    // Auto-switch back to another existing non-empty save slot;
                    // if this was the last remaining save, stay on the current slot without switching.
                    int fallbackSlot = -1;
                    for (int s = 1; s <= 3; s++)
                    {
                        if (s == targetSlot) continue;
                        if (InspectSlot(s).HasCareerProgress)
                        {
                            fallbackSlot = s;
                            break;
                        }
                    }

                    if (fallbackSlot != -1)
                    {
                        _ctx?.Log.Info($"Cleared active slot {targetSlot}; auto-switching to existing save in Slot {fallbackSlot}.");
                        return SwitchSlot(fallbackSlot, mainMenu);
                    }

                    ReloadCareerAndMainMenu(mainMenu);
                }

                _ctx?.Log.Info($"Cleared save slot {targetSlot} ({folder}).");
                OnActiveSlotChanged?.Invoke(_config?.ActiveSlot ?? 1);
                return true;
            }
            catch (Exception ex)
            {
                _ctx?.Log.Error(ex, $"Failed to clear save slot {targetSlot}");
                return false;
            }
        }

        public static void ReloadCareerAndMainMenu(MainMenu? mainMenu = null)
        {
            var slm = SaveLoadManager.Instance;
            var cm = CareerManager.Instance;

            // 1. Reload CareerManager data safely (guarding against RelicManager being absent/destroyed in Main Menu)
            if (slm != null && cm != null)
            {
                try
                {
                    var careerInfo = slm.LoadCareerInfo();
                    if (careerInfo != null)
                    {
                        cm.currentCareerInformation = careerInfo;
                        try { cm.DeserializeCareerInformation(careerInfo); } catch { }
                    }
                    else
                    {
                        try { cm.DeleteCurrentCareerSaveAndCreateNew(); } catch { }
                    }

                    var stats = slm.LoadCareerStatistics();
                    if (stats != null)
                    {
                        cm.careerStatisticsPackage = stats;
                        try { cm.DeserializeCareerStatisticsPackage(stats); } catch { }
                    }

                    try { cm.RefreshCareerInformationForInitialize(); } catch { }
                }
                catch (Exception ex)
                {
                    _ctx?.Log.Warn($"Non-fatal CareerManager refresh warning in Main Menu: {ex.Message}");
                }
            }

            // 2. Always refresh MainMenu buttons so 'Continue' accurately reflects the newly selected slot
            try
            {
                var menu = mainMenu ?? UnityEngine.Object.FindObjectOfType<MainMenu>();
                if (menu != null)
                {
                    bool hasValidCampaign = false;
                    if (slm != null)
                    {
                        try
                        {
                            var loaded = slm.LoadCampaignInfo();
                            hasValidCampaign = loaded.Item1 && loaded.Item2 != null;
                        }
                        catch { hasValidCampaign = false; }
                    }

                    HaveValidGameField?.SetValue(menu, hasValidCampaign);
                    if (ContinueButtonField?.GetValue(menu) is Component contComp)
                    {
                        contComp.gameObject.SetActive(hasValidCampaign);
                    }

                    ResetContinueMethod?.Invoke(menu, null);
                    ResetAllButtonsMethod?.Invoke(menu, null);
                    RefreshButtonsMethod?.Invoke(menu, null);
                }
            }
            catch (Exception ex)
            {
                _ctx?.Log.Error(ex, "Error refreshing MainMenu after save slot switch");
            }
        }

        private static bool CheckCampaignHasActiveRun(string campaignPath)
        {
            try
            {
                var content = File.ReadAllText(campaignPath);
                // DICEOMANCER marks finished/empty campaign with <isHaveValidGame>false</isHaveValidGame> or similar
                if (content.IndexOf(">false<", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    content.IndexOf("isHaveValidGame", StringComparison.OrdinalIgnoreCase) >= 0 &&
                    Regex.IsMatch(content, @"<isHaveValidGame>\s*false\s*</isHaveValidGame>", RegexOptions.IgnoreCase))
                {
                    return false;
                }
                return content.Length > 400;
            }
            catch
            {
                return false;
            }
        }

        private static void ParseCareerSummary(string careerPath, out int unlockedCards, out int unlockedRelics)
        {
            unlockedCards = 0;
            unlockedRelics = 0;
            try
            {
                var xml = File.ReadAllText(careerPath);
                var cardBlock = Regex.Match(xml, @"<unlockedCards>(.*?)</unlockedCards>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (cardBlock.Success)
                {
                    unlockedCards = Regex.Matches(cardBlock.Groups[1].Value, @"<string>", RegexOptions.IgnoreCase).Count;
                }
                var relicBlock = Regex.Match(xml, @"<unlockedRelics>(.*?)</unlockedRelics>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
                if (relicBlock.Success)
                {
                    unlockedRelics = Regex.Matches(relicBlock.Groups[1].Value, @"<string>", RegexOptions.IgnoreCase).Count;
                }
            }
            catch { }
        }
    }
}
