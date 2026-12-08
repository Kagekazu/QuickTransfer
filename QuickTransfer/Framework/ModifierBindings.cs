using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.FFXIV.Client.System.Input;
namespace QuickTransfer.Framework;

public static class ModifierBindings
{
    public static readonly VirtualKey[] AllowedModifiers =
    [
        VirtualKey.SHIFT,
        VirtualKey.CONTROL,
        VirtualKey.MENU
    ];

    public static string GetDisplayName(VirtualKey key) => key switch
    {
        VirtualKey.SHIFT => "Shift",
        VirtualKey.CONTROL => "Ctrl",
        VirtualKey.MENU => "Alt",
        _ => key.ToString()
    };

    public static VirtualKey SanitizeModifier(VirtualKey key) =>
        Array.IndexOf(AllowedModifiers, key) >= 0 ? key : VirtualKey.SHIFT;

    public static bool IsSortClick(Configuration configuration, MouseButtonFlags pressed) =>
        configuration.EnableMiddleClickSort &&
        (configuration.MiddleClickUseMButton && pressed.HasFlag(MouseButtonFlags.MBUTTON) ||
         configuration.MiddleClickUseXButton1 && pressed.HasFlag(MouseButtonFlags.XBUTTON1) ||
         configuration.MiddleClickUseXButton2 && pressed.HasFlag(MouseButtonFlags.XBUTTON2));

    public static bool HasModifierConflict(Configuration configuration, out string conflict)
    {
        conflict = string.Empty;
        var bindings = new List<(string Label, VirtualKey Key)>(3);
        if (configuration.EnableShiftQuickTransfer)
        {
            bindings.Add((QuickTransferStrings.QuickTransfer, configuration.ShiftActionModifier));
        }

        if (configuration.EnableCtrlArmoury)
        {
            bindings.Add((QuickTransferStrings.ArmouryActions, configuration.CtrlActionModifier));
        }

        if (configuration.EnableAltSplit)
        {
            bindings.Add((QuickTransferStrings.Split, configuration.AltActionModifier));
        }

        for (var i = 0; i < bindings.Count; i++)
        {
            for (var j = i + 1; j < bindings.Count; j++)
            {
                if (bindings[i].Key == bindings[j].Key)
                {
                    conflict = string.Format(QuickTransferStrings.Culture, QuickTransferStrings.ModifierConflict, bindings[i].Label, bindings[j].Label, GetDisplayName(bindings[i].Key));
                    return true;
                }
            }
        }

        return false;
    }
}
