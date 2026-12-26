using System;
using System.Collections.Generic;
using UnityEngine.Localization.Settings;

namespace SaveSlots
{
    public static class SaveSlotsI18n
    {
        private static string _lang = "zh-Hans";

        private static readonly Dictionary<string, Dictionary<string, string>> Dict =
            new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["zh-Hans"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["default_slot"] = "存档 {0}",
                    ["banner_switch_hint"] = "切换存档",
                    ["profile_modded"] = "模组档",
                    ["profile_vanilla"] = "原版档",
                    ["modal_title"] = "选择存档",
                    ["btn_close"] = "关闭",
                    ["btn_switch"] = "切换存档",
                    ["btn_active"] = "当前使用",
                    ["btn_rename"] = "重命名",
                    ["btn_save_name"] = "保存",
                    ["btn_clear"] = "清空",
                    ["btn_clear_confirm"] = "确认清空?",
                    ["badge_active"] = "当前",
                    ["badge_in_run"] = "冒险中",
                    ["badge_progress"] = "已有进度",
                    ["badge_empty"] = "空存档",
                    ["slot_meta_progress"] = "最近游玩: {0}   ·   已解锁卡牌 {1} · 遗物 {2}",
                    ["slot_meta_empty"] = "全新空白存档，点击即可开启一段独立旅程",
                    ["footer_note"] = "系统设置（画面/音量/语言）在 3 个存档间共享  ·  存档 1 自动保留原有进度",
                    ["switched_toast"] = "已切换至「{0}」（槽位 {1}）",
                    ["cleared_toast"] = "已清空槽位 {0} 的存档数据"
                },
                ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["default_slot"] = "Slot {0}",
                    ["banner_switch_hint"] = "Switch Slot",
                    ["profile_modded"] = "Modded",
                    ["profile_vanilla"] = "Vanilla",
                    ["modal_title"] = "Select Save Slot",
                    ["btn_close"] = "Close",
                    ["btn_switch"] = "Select",
                    ["btn_active"] = "Active",
                    ["btn_rename"] = "Rename",
                    ["btn_save_name"] = "Save",
                    ["btn_clear"] = "Delete",
                    ["btn_clear_confirm"] = "Confirm?",
                    ["badge_active"] = "Active",
                    ["badge_in_run"] = "Run Active",
                    ["badge_progress"] = "Saved",
                    ["badge_empty"] = "Empty",
                    ["slot_meta_progress"] = "Last played: {0}   ·   Cards {1} · Relics {2}",
                    ["slot_meta_empty"] = "Empty profile — start a fresh independent journey",
                    ["footer_note"] = "System settings (Video/Audio/Language) are shared across slots  ·  Slot 1 preserves your existing save",
                    ["switched_toast"] = "Switched to '{0}' (Slot {1})",
                    ["cleared_toast"] = "Cleared save data for Slot {0}"
                },
                ["ja"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["default_slot"] = "スロット {0}",
                    ["banner_switch_hint"] = "セーブ切替",
                    ["profile_modded"] = "MOD",
                    ["profile_vanilla"] = "バニラ",
                    ["modal_title"] = "セーブスロット選択",
                    ["btn_close"] = "閉じる",
                    ["btn_switch"] = "切替",
                    ["btn_active"] = "使用中",
                    ["btn_rename"] = "名前変更",
                    ["btn_save_name"] = "保存",
                    ["btn_clear"] = "削除",
                    ["btn_clear_confirm"] = "本当に削除?",
                    ["badge_active"] = "使用中",
                    ["badge_in_run"] = "冒険中",
                    ["badge_progress"] = "データあり",
                    ["badge_empty"] = "空き",
                    ["slot_meta_progress"] = "最終プレイ: {0}   ·   カード {1} · レリック {2}",
                    ["slot_meta_empty"] = "空のスロット — 新しい冒険を始められます",
                    ["footer_note"] = "システム設定（映像/音量/言語）は全スロット共通 · スロット1は既存セーブを保持します",
                    ["switched_toast"] = "「{0}」（スロット {1}）に切り替えました",
                    ["cleared_toast"] = "スロット {0} のセーブを削除しました"
                }
            };

        public static void RefreshFromGameLocale()
        {
            try
            {
                var locale = LocalizationSettings.SelectedLocale;
                var code = locale != null ? locale.Identifier.Code : "";
                if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) _lang = "zh-Hans";
                else if (code.StartsWith("ja", StringComparison.OrdinalIgnoreCase)) _lang = "ja";
                else if (!string.IsNullOrEmpty(code)) _lang = "en";
            }
            catch { }
        }

        public static string T(string key)
        {
            if (Dict.TryGetValue(_lang, out var table) && table.TryGetValue(key, out var val))
                return val;
            if (Dict["en"].TryGetValue(key, out var fallback))
                return fallback;
            return key;
        }

        public static string T(string key, params object[] args)
        {
            var fmt = T(key);
            try { return string.Format(fmt, args); }
            catch { return fmt; }
        }
    }
}
