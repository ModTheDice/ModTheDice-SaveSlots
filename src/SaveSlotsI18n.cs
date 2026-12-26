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
                    ["modal_title"] = "选择存档",
                    ["btn_close"] = "关闭",
                    ["btn_switch"] = "切换存档",
                    ["btn_active"] = "当前使用",
                    ["btn_rename"] = "重命名",
                    ["btn_save_name"] = "保存",
                    ["btn_delete"] = "删除",
                    ["btn_confirm"] = "确认",
                    ["btn_cancel"] = "取消",
                    ["badge_empty"] = "空存档",
                    ["slot_meta_progress"] = "最近游玩: {0}  ·  卡牌 {1} · 遗物 {2}",
                    ["delete_confirm_prompt"] = "确定要删除「{0}」的存档吗？\n此操作无法撤销。"
                },
                ["en"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["default_slot"] = "Slot {0}",
                    ["modal_title"] = "Select Save Slot",
                    ["btn_close"] = "Close",
                    ["btn_switch"] = "Select",
                    ["btn_active"] = "Active",
                    ["btn_rename"] = "Rename",
                    ["btn_save_name"] = "Save",
                    ["btn_delete"] = "Delete",
                    ["btn_confirm"] = "Confirm",
                    ["btn_cancel"] = "Cancel",
                    ["badge_empty"] = "Empty",
                    ["slot_meta_progress"] = "Last played: {0}  ·  Cards {1} · Relics {2}",
                    ["delete_confirm_prompt"] = "Delete all save data in '{0}'?\nThis action cannot be undone."
                },
                ["ja"] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["default_slot"] = "スロット {0}",
                    ["modal_title"] = "セーブスロット選択",
                    ["btn_close"] = "閉じる",
                    ["btn_switch"] = "切替",
                    ["btn_active"] = "使用中",
                    ["btn_rename"] = "名前変更",
                    ["btn_save_name"] = "保存",
                    ["btn_delete"] = "削除",
                    ["btn_confirm"] = "確認",
                    ["btn_cancel"] = "キャンセル",
                    ["badge_empty"] = "空",
                    ["slot_meta_progress"] = "最終プレイ: {0}  ·  カード {1} · レリック {2}",
                    ["delete_confirm_prompt"] = "「{0}」のセーブデータをすべて削除しますか？\nこの操作は取り消せません。"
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
