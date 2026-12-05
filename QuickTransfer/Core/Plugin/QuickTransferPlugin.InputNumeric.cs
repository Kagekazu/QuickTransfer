using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;

namespace QuickTransfer;

public sealed unsafe partial class QuickTransferPlugin
{
    private static bool PromptMatchesKind(PendingNumericKind kind, string prompt) => kind switch
    {
        PendingNumericKind.Store => prompt == RaptureTextModule.Instance()->GetAddonText(2897).ToString(), // Select quantity to store.
        PendingNumericKind.Remove => prompt == RaptureTextModule.Instance()->GetAddonText(2898).ToString(), // Select quantity to remove.
        PendingNumericKind.Trade => prompt == RaptureTextModule.Instance()->GetAddonText(206).ToString(), // Specify quantity.
        _ => false
    };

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
