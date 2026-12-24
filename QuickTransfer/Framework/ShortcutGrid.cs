using Action = QuickTransfer.Framework.ContextMenuHandler.AutoContextAction;
using Mode = QuickTransfer.Framework.ContextMenuHandler.ModifierMode;
namespace QuickTransfer.Framework;

internal enum Shortcut
{
    QuickTransfer,
    Armoury,
    Split,
    Sort
}

// What each shortcut does with each window open. Rows are in the order in which quick transfer picks them.
internal static class ShortcutGrid
{
    public static readonly OpenWindows[] Rows =
    [
        default(OpenWindows) with { Vendor = true },
        default(OpenWindows) with { Trade = true },
        default(OpenWindows) with { CompanyChest = true },
        default(OpenWindows) with { Retainer = true, Saddlebag = true },
        default(OpenWindows) with { Retainer = true },
        default(OpenWindows) with { Saddlebag = true },
        default
    ];

    public static string[] RowNames =>
    [
        QuickTransferStrings.TargetVendor,
        QuickTransferStrings.TargetTrade,
        QuickTransferStrings.FcChest,
        QuickTransferStrings.TargetRetainerSaddlebag,
        QuickTransferStrings.TargetRetainer,
        QuickTransferStrings.TargetSaddlebag,
        QuickTransferStrings.TargetNothing
    ];

    public static int RowOf(OpenWindows open) => open switch
    {
        { Vendor: true } => 0,
        { Trade: true } => 1,
        { CompanyChest: true } => 2,
        { Retainer: true, Saddlebag: true } => 3,
        { Retainer: true } => 4,
        { Saddlebag: true } => 5,
        _ => 6
    };

    public static bool IsOn(Shortcut shortcut, Configuration config) => shortcut switch
    {
        Shortcut.QuickTransfer => config.EnableShiftQuickTransfer,
        Shortcut.Armoury => config.EnableCtrlArmoury,
        Shortcut.Split => config.EnableAltSplit,
        _ => config.EnableMiddleClickSort && (config.MiddleClickUseMButton || config.MiddleClickUseXButton1 || config.MiddleClickUseXButton2)
    };

    // Empty when the shortcut does nothing there.
    public static string Describe(Shortcut shortcut, Configuration config, OpenWindows open)
    {
        if (!IsOn(shortcut, config))
        {
            return string.Empty;
        }

        var chest = config.EnableCompanyChest && open.CompanyChest;
        return shortcut switch
        {
            Shortcut.QuickTransfer => DescribeQuickTransfer(config, open),
            Shortcut.Armoury => ContextMenuHandler.IsArmouryShortcutActive(open) ? QuickTransferStrings.CellArmoury : string.Empty,
            Shortcut.Split => chest ? QuickTransferStrings.CellTakeHalf : QuickTransferStrings.Split,
            _ => chest && config.EnableCompanyChestMiddleClickOrganize ? QuickTransferStrings.CellTidy : QuickTransferStrings.CellSort
        };
    }

    private static string DescribeQuickTransfer(Configuration config, OpenWindows open)
    {
        if (config.YieldQuickTransferOnRetainerSellList && open.RetainerSellList)
        {
            return QuickTransferStrings.CellPaused;
        }

        return ContextMenuHandler.GetActionPreference(Mode.Shift, config, open)[0] switch
        {
            Action.Sell => QuickTransferStrings.CellSell,
            Action.Trade => QuickTransferStrings.CellTrade,
            Action.RemoveFromCompanyChest => QuickTransferStrings.CellDeposit,
            Action.AddAllToSaddlebag or Action.RemoveAllFromSaddlebag => QuickTransferStrings.CellSaddlebag,
            Action.RetrieveFromRetainer => QuickTransferStrings.CellRetainer,
            _ => QuickTransferStrings.CellArmoury
        };
    }
}
