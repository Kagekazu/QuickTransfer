using QuickTransfer.Framework;
using Xunit;
using Action = QuickTransfer.Framework.ContextMenuHandler.AutoContextAction;
using Mode = QuickTransfer.Framework.ContextMenuHandler.ModifierMode;

namespace QuickTransfer.Tests;

public class ContextMenuPickTests
{
    private static Action Pick(Mode mode, OpenWindows open, params int[] rowIds)
        => ContextMenuHandler.PickAction([.. rowIds.Select(id => (Action)id)], mode, new(), open);

    [Fact]
    public void Saddlebag_TakesRemoveAllEvenWhenRemoveQuantityComesFirst()
        => Assert.Equal((Action)58, Pick(Mode.Shift, new() { Saddlebag = true }, 59, 58));

    [Fact]
    public void Saddlebag_NeverTakesAQuantityRow()
        => Assert.Equal(default, Pick(Mode.Shift, new() { Saddlebag = true }, 57, 59));

    [Fact]
    public void Retainer_IsRecognisedFromTheMenuRows()
        => Assert.Equal((Action)18, Pick(Mode.Shift, default, 37, 18));

    [Theory]
    [InlineData(nameof(Mode.Alt), 28)]
    [InlineData(nameof(Mode.Ctrl), 37)]
    [InlineData(nameof(Mode.Shift), 37)]
    public void InventoryMenu_PicksTheRowForTheModifier(string mode, int expected)
        => Assert.Equal((Action)expected, Pick(Enum.Parse<Mode>(mode), default, 29, 28, 37, 40));

    [Fact]
    public void VendorAndTrade_TakeOnlyTheirOwnRow()
    {
        Assert.Equal((Action)1, Pick(Mode.Shift, new() { Vendor = true }, 37, 1));
        Assert.Equal((Action)3, Pick(Mode.Shift, new() { Trade = true }, 37, 3));
        Assert.Equal(default, Pick(Mode.Shift, new() { Trade = true }, 37, 4));
    }
}
