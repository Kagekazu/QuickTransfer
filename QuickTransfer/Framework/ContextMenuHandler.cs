using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Callback = ECommons.Automation.Callback;

namespace QuickTransfer.Framework;

internal static unsafe class ContextMenuHandler
{
    // Values are the game's row ids in AgentInventoryContext.EventIds; chest items use another menu.
    public enum AutoContextAction : byte
    {
        Sell = 1,
        Trade = 3,
        EntrustToRetainer = 18,
        RetrieveFromRetainer = 19,
        Split = 28,
        PlaceInArmouryChest = 37,
        ReturnToInventory = 38,
        Sort = 40,
        AddAllToSaddlebag = 56,
        RemoveAllFromSaddlebag = 58,
        UndoSort = 61,
        RemoveFromCompanyChest = 255
    }

    public enum ModifierMode
    {
        Shift,
        Ctrl,
        Alt
    }

    public static bool TryAutoSelectFromAgent(
        AgentInventoryContext* agent,
        ModifierMode mode,
        Configuration configuration,
        out AutoContextAction chosen,
        ref long pendingCloseContextMenuAtMs)
    {
        chosen = default;

        AtkUnitBase* addon = null;
        try
        {
            var agentAddonId = agent->AgentInterface.GetAddonId();
            if (agentAddonId != 0)
            {
                addon = InventoryHelpers.GetAddonById(agentAddonId);
            }
        }
        catch
        {
        }

        if (addon is null)
        {
            addon = InventoryHelpers.GetAddonByName(QuickTransferConstants.ContextMenuAddonName);
        }

        return addon is not null && TryAutoSelectAndClose(agent, addon, mode, configuration, out chosen, ref pendingCloseContextMenuAtMs);
    }

    public static void TryCloseCurrentContextMenu(AgentInventoryContext* agent)
    {
        try
        {
            var agentAddonId = agent->AgentInterface.GetAddonId();
            if (agentAddonId != 0)
            {
                var addon = InventoryHelpers.GetAddonById(agentAddonId);
                if (addon is not null)
                {
                    CloseContextMenuAddon(agent, addon);
                    return;
                }
            }
        }
        catch
        {
        }

        try
        {
            var cm = InventoryHelpers.GetAddonByName(QuickTransferConstants.ContextMenuAddonName);
            if (cm is not null)
            {
                CloseContextMenuAddon(agent, cm);
            }
        }
        catch
        {
        }
    }

    public static void CloseContextMenuAddon(AgentInventoryContext* agent, AtkUnitBase* contextMenuAddon)
    {
        try { agent->AgentInterface.Hide(); }
        catch { }

        try { contextMenuAddon->Hide(false, true, 0); }
        catch { }
    }

    public static bool TryAutoSelectAndClose(
        AgentInventoryContext* agent,
        AtkUnitBase* contextMenuAddon,
        ModifierMode mode,
        Configuration configuration,
        out AutoContextAction chosen,
        ref long pendingCloseContextMenuAtMs)
    {
        var rows = ReadMenuRows(agent);
        chosen = PickAction(rows, mode, configuration, OpenWindows.Current());
        if (chosen == default)
        {
            return false;
        }

        if (chosen == AutoContextAction.Split && configuration.AutoConfirmCompanyChestQuantity)
        {
            SplitInHalf(agent);
            CloseContextMenuAddon(agent, contextMenuAddon);
            return true;
        }

        Callback.Fire(contextMenuAddon, false, 0, rows.IndexOf(chosen), 0U, 0, 0);

        // Split and Trade open a follow-up dialog; closing the menu immediately can cancel it.
        if (chosen is AutoContextAction.Split or AutoContextAction.Trade)
        {
            pendingCloseContextMenuAtMs = Environment.TickCount64 + 3000;
        }
        else
        {
            CloseContextMenuAddon(agent, contextMenuAddon);
        }

        return true;
    }

    public static AutoContextAction PickAction(List<AutoContextAction> rows, ModifierMode mode, Configuration configuration, OpenWindows open)
    {
        var menuHasRetainerRows = rows.Contains(AutoContextAction.EntrustToRetainer) || rows.Contains(AutoContextAction.RetrieveFromRetainer);
        return GetActionPreference(mode, configuration, open, menuHasRetainerRows).FirstOrDefault(rows.Contains);
    }

    private static void SplitInHalf(AgentInventoryContext* agent)
    {
        var item = agent->TargetInventorySlot;
        if (item != null && item->GetQuantity() > 1)
        {
            InventoryManager.Instance()->SplitItem(agent->TargetInventoryId, (ushort)agent->TargetInventorySlotId, (int)item->GetQuantity() / 2);
        }
    }

    // The settings window's live "right now" lines read this too, so they always match what a click does.
    public static AutoContextAction[] GetActionPreference(
        ModifierMode mode,
        Configuration configuration,
        OpenWindows open,
        bool menuHasRetainerRows = false)
    {
        if (mode == ModifierMode.Alt)
        {
            return [AutoContextAction.Split];
        }

        if (mode == ModifierMode.Shift && configuration.EnableVendorQuickSell && open.Vendor)
        {
            return [AutoContextAction.Sell];
        }

        if (mode == ModifierMode.Shift && open.Trade)
        {
            return [AutoContextAction.Trade];
        }

        if (mode == ModifierMode.Shift && configuration.EnableCompanyChest && open.CompanyChest)
        {
            return [AutoContextAction.RemoveFromCompanyChest];
        }

        if (mode == ModifierMode.Ctrl)
        {
            return [AutoContextAction.ReturnToInventory, AutoContextAction.PlaceInArmouryChest];
        }

        if (open.Retainer || menuHasRetainerRows)
        {
            return open.Saddlebag
                ? [AutoContextAction.AddAllToSaddlebag, AutoContextAction.EntrustToRetainer, AutoContextAction.RemoveAllFromSaddlebag]
                : [AutoContextAction.RetrieveFromRetainer, AutoContextAction.EntrustToRetainer];
        }

        return open.Saddlebag
            ? [AutoContextAction.RemoveAllFromSaddlebag, AutoContextAction.AddAllToSaddlebag]
            : [AutoContextAction.PlaceInArmouryChest, AutoContextAction.ReturnToInventory];
    }

    // Ctrl only acts while one of these is open (see OpenForItemSlotDetour).
    public static bool IsArmouryShortcutActive(OpenWindows open) => open.Saddlebag || open.Retainer || open.CompanyChest;

    public static string DescribeQuickTransfer(Configuration configuration, OpenWindows open)
    {
        if (configuration.YieldQuickTransferOnRetainerSellList && open.RetainerSellList)
        {
            return "Paused while the retainer market list is open";
        }

        return GetActionPreference(ModifierMode.Shift, configuration, open)[0] switch
        {
            AutoContextAction.Sell => "Sells the item to the vendor",
            AutoContextAction.Trade => "Adds the item to the trade",
            AutoContextAction.RemoveFromCompanyChest => "Between inventory and the FC chest (current tab)",
            AutoContextAction.AddAllToSaddlebag => "Inventory and retainer items to the saddlebag, saddlebag items to the retainer",
            AutoContextAction.RetrieveFromRetainer => "Between inventory and retainer",
            AutoContextAction.RemoveAllFromSaddlebag => "Between inventory and saddlebag",
            var _ => "Between inventory and Armoury Chest"
        };
    }

    public static string DescribeArmoury(OpenWindows open)
        => IsArmouryShortcutActive(open)
            ? "Between inventory and Armoury Chest"
            : "Off until a saddlebag, retainer or FC chest is open";

    public static bool TrySelectSortAndClose(AgentInventoryContext* agent, AtkUnitBase* contextMenuAddon, out AutoContextAction chosen)
    {
        var rows = ReadMenuRows(agent);
        var sortRow = rows.IndexOf(AutoContextAction.Sort);

        // Only "Undo Sort" is offered when the container is already sorted.
        chosen = sortRow >= 0 ? AutoContextAction.Sort : AutoContextAction.UndoSort;
        if (sortRow < 0 && !rows.Contains(AutoContextAction.UndoSort))
        {
            return false;
        }

        if (sortRow >= 0)
        {
            Callback.Fire(contextMenuAddon, false, 0, sortRow, 0U, 0, 0);
        }

        CloseContextMenuAddon(agent, contextMenuAddon);
        return true;
    }

    public static string DescribeMenu(AgentInventoryContext* agent) => string.Join(", ", ReadMenuRows(agent));

    private static List<AutoContextAction> ReadMenuRows(AgentInventoryContext* agent)
    {
        List<AutoContextAction> rows = [];
        for (var i = 0; i < agent->ContextItemCount && agent->ContexItemStartIndex + i < agent->EventIds.Length; i++)
        {
            rows.Add((AutoContextAction)agent->EventIds[agent->ContexItemStartIndex + i]);
        }

        return rows;
    }
}
