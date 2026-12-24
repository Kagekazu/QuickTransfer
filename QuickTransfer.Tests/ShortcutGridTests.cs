using QuickTransfer.Framework;
using Xunit;

namespace QuickTransfer.Tests;

public class ShortcutGridTests
{
    private static string Cell(Shortcut shortcut, int row, Configuration? config = null)
        => ShortcutGrid.Describe(shortcut, config ?? new Configuration(), ShortcutGrid.Rows[row]);

    [Fact]
    public void EveryRowIsFoundByItsOwnWindows()
    {
        Assert.Equal(ShortcutGrid.Rows.Length, ShortcutGrid.RowNames.Length);
        for (var row = 0; row < ShortcutGrid.Rows.Length; row++)
        {
            Assert.Equal(row, ShortcutGrid.RowOf(ShortcutGrid.Rows[row]));
        }
    }

    [Fact]
    public void QuickTransferColumn()
        => Assert.Equal(
            ["Sell", "Add to trade", "Deposit", "To saddlebag", "To retainer", "To saddlebag", "To armoury"],
            Enumerable.Range(0, 7).Select(row => Cell(Shortcut.QuickTransfer, row)));

    [Fact]
    public void ArmouryColumn_IsEmptyWithoutAStorageWindow()
        => Assert.Equal(
            ["", "", "To armoury", "To armoury", "To armoury", "To armoury", ""],
            Enumerable.Range(0, 7).Select(row => Cell(Shortcut.Armoury, row)));

    [Fact]
    public void CompanyChestRow_FollowsItsSettings()
    {
        Assert.Equal("Take half", Cell(Shortcut.Split, 2));
        Assert.Equal("Tidy tab", Cell(Shortcut.Sort, 2));

        var off = new Configuration { EnableCompanyChest = false };
        Assert.Equal("To armoury", Cell(Shortcut.QuickTransfer, 2, off));
        Assert.Equal("Split", Cell(Shortcut.Split, 2, off));
        Assert.Equal("Sort", Cell(Shortcut.Sort, 2, off));
    }

    [Fact]
    public void TurnedOffShortcutsAreEmpty()
    {
        var off = new Configuration { EnableShiftQuickTransfer = false, EnableCtrlArmoury = false, EnableAltSplit = false, MiddleClickUseMButton = false };
        foreach (var shortcut in Enum.GetValues<Shortcut>())
        {
            Assert.Equal("", Cell(shortcut, 2, off));
        }
    }

    [Fact]
    public void QuickTransferIsPausedOnTheRetainerMarketList()
        => Assert.Equal("Paused", ShortcutGrid.Describe(Shortcut.QuickTransfer, new Configuration(), ShortcutGrid.Rows[4] with { RetainerSellList = true }));
}
