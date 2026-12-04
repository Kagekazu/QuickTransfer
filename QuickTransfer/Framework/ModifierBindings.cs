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

    public static string FormatRightClickBinding(VirtualKey modifier) => $"{GetDisplayName(modifier)} + Right-click";

    public static string FormatMiddleClickBinding(Configuration configuration)
    {
        var parts = new List<string>(3);
        if (configuration.MiddleClickUseMButton)
        {
            parts.Add("Middle-click");
        }

        if (configuration.MiddleClickUseXButton1)
        {
            parts.Add("Mouse 4");
        }

        if (configuration.MiddleClickUseXButton2)
        {
            parts.Add("Mouse 5");
        }

        return parts.Count == 0 ? "(disabled)" : string.Join(" / ", parts);
    }

    public static bool HasModifierConflict(Configuration configuration, out string conflict)
    {
        conflict = string.Empty;
        var bindings = new List<(string Label, VirtualKey Key)>(3);
        if (configuration.EnableShiftQuickTransfer)
        {
            bindings.Add(("Quick transfer", configuration.ShiftActionModifier));
        }

        if (configuration.EnableCtrlArmoury)
        {
            bindings.Add(("Armoury actions", configuration.CtrlActionModifier));
        }

        if (configuration.EnableAltSplit)
        {
            bindings.Add(("Split", configuration.AltActionModifier));
        }

        for (var i = 0; i < bindings.Count; i++)
        {
            for (var j = i + 1; j < bindings.Count; j++)
            {
                if (bindings[i].Key == bindings[j].Key)
                {
                    conflict = $"{bindings[i].Label} and {bindings[j].Label} both use {GetDisplayName(bindings[i].Key)}.";
                    return true;
                }
            }
        }

        return false;
    }
}
