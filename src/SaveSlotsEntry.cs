using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ModTheDice.Config;
using ModTheDice.Modding;
using ModTheDice.UI;
using UnityEngine;

namespace SaveSlots
{
    [ModInitializer("Initialize")]
    public static class SaveSlotsEntry
    {
        public static SaveSlotsConfig? Config { get; private set; }
        public static SaveSlotsUI? UI { get; private set; }

        public static void Initialize(ModContext ctx)
        {
            Config = ModConfigRegistry.Get<SaveSlotsConfig>(ctx.ModId)
                     ?? ModConfigRegistry.Register<SaveSlotsConfig>(ctx.ModId);

            SaveSlotService.Initialize(ctx, Config);

            var host = new GameObject("ModTheDice_SaveSlotsHost");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            UI = host.AddComponent<SaveSlotsUI>();
            UI.Initialize(ctx, Config);

            ConsoleCommands.RegisterCommand(
                "saveslot",
                "saveslot [open|close|list|switch <1|2|3>|rename <1|2|3> <name>|confirm_delete <1|2|3>]",
                "Manage and switch between the 3 independent save slots.",
                HandleCommand,
                CompleteCommand);

            ctx.Log.Info($"SaveSlots ready (active slot: {Config.ActiveSlot} '{Config.GetSlotName(Config.ActiveSlot)}').");
        }

        private static string HandleCommand(string[] args)
        {
            if (Config == null || UI == null) return "SaveSlots not initialized.";
            if (args.Length == 0 || string.Equals(args[0], "list", StringComparison.OrdinalIgnoreCase))
            {
                var sb = new StringBuilder();
                for (int i = 1; i <= 3; i++)
                {
                    var s = SaveSlotService.InspectSlot(i);
                    var mark = s.IsActive ? "*" : " ";
                    var state = s.HasActiveRun ? "RunActive" : (s.HasCareerProgress ? "Saved" : "Empty");
                    sb.AppendLine($"[{mark}] Slot {i}: {s.Name} ({state}) -> {s.FolderPath}");
                }
                return sb.ToString().TrimEnd();
            }

            switch (args[0].ToLowerInvariant())
            {
                case "open":
                    UI.OpenModal();
                    return "SaveSlots modal -> OPEN";
                case "close":
                    UI.CloseModal();
                    return "SaveSlots modal -> CLOSED";
                case "switch":
                    if (args.Length < 2 || !int.TryParse(args[1], out int slot) || slot < 1 || slot > 3)
                        return "Usage: saveslot switch <1|2|3>";
                    SaveSlotService.SwitchSlot(slot);
                    return $"Switched active save slot -> Slot {slot} ('{Config.GetSlotName(slot)}')";
                case "rename":
                    if (args.Length < 3 || !int.TryParse(args[1], out int rSlot) || rSlot < 1 || rSlot > 3)
                        return "Usage: saveslot rename <1|2|3> <newName>";
                    var newName = string.Join(" ", args.Skip(2));
                    Config.SetSlotName(rSlot, newName);
                    Config.Save();
                    Config.NotifyChanged();
                    return $"Renamed Slot {rSlot} -> '{Config.GetSlotName(rSlot)}'";
                case "confirm_delete":
                    if (args.Length < 2 || !int.TryParse(args[1], out int dSlot) || dSlot < 1 || dSlot > 3)
                        return "Usage: saveslot confirm_delete <1|2|3>";
                    UI.OpenDeleteConfirm(dSlot);
                    return $"Opened delete confirmation modal for Slot {dSlot}";
                default:
                    return "Usage: saveslot [open|close|list|switch <1|2|3>|rename <1|2|3> <name>|confirm_delete <1|2|3>]";
            }
        }

        private static IEnumerable<CompletionItem> CompleteCommand(string[] argsSoFar, int argIndex)
        {
            if (argIndex == 0)
            {
                return new[]
                {
                    new CompletionItem("list", "List all 3 save slots"),
                    new CompletionItem("open", "Open save slot switcher UI"),
                    new CompletionItem("close", "Close save slot switcher UI"),
                    new CompletionItem("switch", "Switch active slot (1-3)"),
                    new CompletionItem("rename", "Rename a slot")
                };
            }

            if (argIndex == 1 && argsSoFar.Length > 0 &&
                (argsSoFar[0].Equals("switch", StringComparison.OrdinalIgnoreCase) ||
                 argsSoFar[0].Equals("rename", StringComparison.OrdinalIgnoreCase)))
            {
                return new[]
                {
                    new CompletionItem("1", Config?.GetSlotName(1) ?? "Slot 1"),
                    new CompletionItem("2", Config?.GetSlotName(2) ?? "Slot 2"),
                    new CompletionItem("3", Config?.GetSlotName(3) ?? "Slot 3")
                };
            }

            return Enumerable.Empty<CompletionItem>();
        }
    }
}
