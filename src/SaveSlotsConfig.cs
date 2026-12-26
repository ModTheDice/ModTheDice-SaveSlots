using System;
using ModTheDice.Config;

namespace SaveSlots
{
    public sealed class SaveSlotsConfig : ModConfig
    {
        public event Action? OnSettingsUpdated;

        [ConfigInt(
            "当前激活存档槽位",
            1,
            3,
            Description = "当前使用的存档槽位（1 ~ 3）。存档 1 直接对应原默认存档位置，保留原有进度。",
            Order = 1)]
        public int ActiveSlot { get; set; } = 1;

        [ConfigText(
            "存档 1 名称",
            Description = "显示在主菜单与存档切换界面中的存档 1 自定义名称。",
            Order = 2)]
        public string Slot1Name { get; set; } = "存档 1";

        [ConfigText(
            "存档 2 名称",
            Description = "显示在主菜单与存档切换界面中的存档 2 自定义名称。",
            Order = 3)]
        public string Slot2Name { get; set; } = "存档 2";

        [ConfigText(
            "存档 3 名称",
            Description = "显示在主菜单与存档切换界面中的存档 3 自定义名称。",
            Order = 4)]
        public string Slot3Name { get; set; } = "存档 3";

        [ConfigToggle(
            "主菜单左上角显示存档切换横幅",
            Description = "仿照《杀戮尖塔》在主菜单左上角显示当前存档名片，点击即可快速切换 3 个存档槽位。",
            Order = 5)]
        public bool ShowMainMenuBanner { get; set; } = true;

        public string GetSlotName(int slot) => slot switch
        {
            2 => string.IsNullOrWhiteSpace(Slot2Name) ? SaveSlotsI18n.T("default_slot", 2) : Slot2Name.Trim(),
            3 => string.IsNullOrWhiteSpace(Slot3Name) ? SaveSlotsI18n.T("default_slot", 3) : Slot3Name.Trim(),
            _ => string.IsNullOrWhiteSpace(Slot1Name) ? SaveSlotsI18n.T("default_slot", 1) : Slot1Name.Trim()
        };

        public void SetSlotName(int slot, string name)
        {
            var clean = string.IsNullOrWhiteSpace(name) ? SaveSlotsI18n.T("default_slot", slot) : name.Trim();
            switch (slot)
            {
                case 2: Slot2Name = clean; break;
                case 3: Slot3Name = clean; break;
                default: Slot1Name = clean; break;
            }
        }

        public override void OnConfigChanged()
        {
            ActiveSlot = Math.Max(1, Math.Min(3, ActiveSlot));
            OnSettingsUpdated?.Invoke();
        }
    }
}
