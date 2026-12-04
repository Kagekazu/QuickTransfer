using Dalamud.Game;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;

namespace QuickTransfer;

public sealed unsafe partial class QuickTransferPlugin
{
    private static bool PromptMatchesKind(PendingNumericKind kind, string prompt)
    {
        // The chest prompt keywords are English; other clients only check that the chest is open.
        bool ChestPrompt(string keyword) => InventoryHelpers.IsCompanyChestOpen() &&
                                            (Svc.Data.Language != ClientLanguage.English || prompt.Contains(keyword, StringComparison.OrdinalIgnoreCase));

        return kind switch
        {
            PendingNumericKind.Store => ChestPrompt("store"),
            PendingNumericKind.Remove => ChestPrompt("remove"),
            PendingNumericKind.Trade => InventoryHelpers.IsTradeOpen(),
            PendingNumericKind.Sell => InventoryHelpers.IsVendorOpen(),
            _ => false
        };
    }

    private bool TryGetPromptQuantity(AtkUnitBase* inputNumeric, out int quantity)
    {
        quantity = 0;
        if (inputNumeric->AtkValues == null || inputNumeric->AtkValuesCount < 7)
        {
            return false;
        }

        var values = (AddonInputNumeric.InputNumericAtkValues*)inputNumeric->AtkValues;
        var prompt = AtkValueHelpers.ReadStringOrEmpty(&values->PromptText);
        if (values->MinValue.Type != AtkValueType.UInt ||
            values->MaxValue.Type != AtkValueType.UInt ||
            !PromptMatchesKind(pendingNumericKind, prompt))
        {
            DebugLog($"InputNumeric left to the player (kind={pendingNumericKind}, prompt='{prompt}').");
            return false;
        }

        var max = values->MaxValue.UInt;
        quantity = (int)Math.Max(values->MinValue.UInt, pendingNumericHalf ? max / 2 : max);
        return true;
    }

    // The game ignores a confirm sent on the frame the prompt appears.
    private bool ConfirmInputNumeric(long now, AtkUnitBase* inputNumeric)
    {
        if (!TryGetPromptQuantity(inputNumeric, out var quantity))
        {
            ClearPendingNumeric(restoreInputNumericAlpha: true);
            return true;
        }

        ArmSuppressInputNumeric(now);
        if (pendingNumericSeenAtMs == 0)
        {
            pendingNumericSeenAtMs = now;
        }

        if (now - pendingNumericSeenAtMs < 50)
        {
            return true;
        }

        inputNumeric->FireCallbackInt(quantity);
        DebugLog($"Auto-confirmed InputNumeric (kind={pendingNumericKind}, quantity={quantity}).");
        ClearPendingNumeric(restoreInputNumericAlpha: true);
        return false;
    }
}
