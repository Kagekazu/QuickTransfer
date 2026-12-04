using ECommons.Interop;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static QuickTransfer.QuickTransferConstants;
namespace QuickTransfer;

public sealed unsafe partial class QuickTransferPlugin
{
    private void ProcessMiddleClick(long now)
    {
        var input = UIInputData.Instance();
        if (input == null ||
            !ModifierBindings.IsSortClick(Configuration, input->CursorInputs.MouseButtonPressedFlags) ||
            !WindowFunctions.ApplicationIsActivated() ||
            now - lastMiddleClickSortMs < 250)
        {
            return;
        }

        var window = GetHoveredWindow();
        if (window == null)
        {
            return;
        }

        lastMiddleClickSortMs = now;
        if (window->NameString == FreeCompanyChestAddonName)
        {
            if (Configuration is { EnableCompanyChest: true, EnableCompanyChestMiddleClickOrganize: true } && TryGetOpenCompanyChestPage(out var page))
            {
                StartCompanyChestOrganize(now, page);
            }

            return;
        }

        if (InventoryHelpers.TryFindFirstOccupiedSlot(GetSortableContainers(window), out var type, out var slot))
        {
            OpenSortContextMenu(now, type, slot, window->Id);
        }
    }

    // Item grids are windows of their own, hosted by the inventory or retainer window.
    private static AtkUnitBase* GetHoveredWindow()
    {
        var stage = AtkStage.Instance();
        if (stage == null || stage->AtkCollisionManager == null)
        {
            return null;
        }

        var hit = stage->AtkCollisionManager->IntersectingAddon;
        return hit == null || hit->HostId == 0 ? hit : InventoryHelpers.GetAddonById(hit->HostId);
    }

    private static InventoryType[] GetSortableContainers(AtkUnitBase* window)
    {
        switch (window->NameString)
        {
            case "Inventory" or "InventoryLarge" or "InventoryExpansion":
                return InventoryHelpers.PlayerInventoryTypes;
            case SaddlebagAddonName or Saddlebag2AddonName:
                return ((AddonInventoryBuddy*)window)->TabIndex == 0
                    ? [InventoryType.SaddleBag1, InventoryType.SaddleBag2]
                    : [InventoryType.PremiumSaddleBag1, InventoryType.PremiumSaddleBag2];
            case "InventoryRetainer" or "InventoryRetainerLarge" or RetainerSellListAddonName:
                return InventoryHelpers.RetainerInventoryTypes;
            case "ArmouryBoard":
                var order = ItemOrderModule.Instance();
                var tab = ((AddonArmouryBoard*)window)->TabIndex;
                if (order == null || tab < 0 || tab >= order->ArmourySorter.Length || order->ArmourySorter[tab].Value == null)
                {
                    return [];
                }

                return [order->ArmourySorter[tab].Value->InventoryType];
            default:
                return [];
        }
    }

    private void OpenSortContextMenu(long now, InventoryType type, int slot, uint addonId)
    {
        var agent = AgentInventoryContext.Instance();
        if (agent == null)
        {
            return;
        }

        DebugLog($"(MMB) Opening sort menu: type={type} slot={slot} addonId={addonId}");
        pendingMiddleClickSortUntilMs = now + DeferredRequestTimeoutMs;
        ArmSuppressContextMenu(now);
        agent->OpenForItemSlot(type, slot, 0, addonId);
        pendingDeferredSortMenuClick = ((nint)agent, (nint)InventoryHelpers.GetAddonByName(ContextMenuAddonName), now);
    }

    private void ProcessDeferredSortMenuClick(long now)
    {
        var pendingSort = pendingDeferredSortMenuClick;
        if (pendingSort == null)
        {
            return;
        }

        var age = now - pendingSort.Value.EnqueuedAtMs;
        if (age < 50)
        {
            return;
        }

        var agent = (AgentInventoryContext*)pendingSort.Value.AgentPtr;
        if (age > DeferredRequestTimeoutMs)
        {
            DebugLog($"(MMB) Deferred sort timed out (ContextItemCount={(agent != null ? agent->ContextItemCount : -1)}).");

            pendingDeferredSortMenuClick = null;
            pendingMiddleClickSortUntilMs = 0;
            return;
        }

        try
        {
            var addon = (AtkUnitBase*)pendingSort.Value.AddonPtr;
            if (addon == null)
            {
                addon = InventoryHelpers.GetAddonByName(ContextMenuAddonName);
                if (addon != null)
                {
                    pendingDeferredSortMenuClick = (pendingSort.Value.AgentPtr, (nint)addon, pendingSort.Value.EnqueuedAtMs);
                }
            }

            // ContextItemCount stays 0 for a frame or two after OpenForItemSlot.
            if (agent == null || agent->ContextItemCount <= 0 || addon == null)
            {
                return;
            }

            if (ContextMenuHandler.TrySelectSortAndClose(agent, addon, out var chosen))
            {
                pendingDeferredSortMenuClick = null;
                pendingMiddleClickSortUntilMs = 0;
                lastActionTickMs = now;
                ArmSuppressContextMenu(now, 500);
                DebugLog(chosen == ContextMenuHandler.AutoContextAction.Sort ? "(MMB) Sorted." : "(MMB) Already sorted; no action taken.");
                return;
            }

            // The menu may still be populating; after ~300ms give up and close it so no hidden menu is left behind.
            if (age < 300)
            {
                return;
            }

            DebugLog($"(MMB) No 'Sort' in the context menu: {ContextMenuHandler.DescribeMenu(agent)}");
            pendingDeferredSortMenuClick = null;
            pendingMiddleClickSortUntilMs = 0;
            ContextMenuHandler.CloseContextMenuAddon(agent, addon);
        }
        catch (Exception ex)
        {
            pendingDeferredSortMenuClick = null;
            pendingMiddleClickSortUntilMs = 0;
            Svc.Log.Warning(ex, "[QuickTransfer] Deferred sort select failed.");
        }
    }
}
