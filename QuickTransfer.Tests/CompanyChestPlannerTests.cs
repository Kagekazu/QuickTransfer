using FFXIVClientStructs.FFXIV.Client.Game;
using QuickTransfer.Framework;
using Xunit;

namespace QuickTransfer.Tests;

public class CompanyChestPlannerTests
{
    private static readonly ChestSlot Empty = default;

    private static ChestSlot Item(uint id, int qty = 1, bool hq = false) => new(id, qty, hq);

    private static uint StackOf99(uint _) => 99;

    [Fact]
    public void Merge_MovesALaterPartialStackOntoTheFirstPartialStack()
    {
        ChestSlot[][] pages = [[Item(5, 10), Item(7, 3), Item(5, 20)]];

        Assert.Equal(new ChestMove(0, 2, 0, 0), CompanyChestPlanner.FindMergeMove(pages, StackOf99));
    }

    [Fact]
    public void Merge_NeverMixesHqAndNq()
    {
        ChestSlot[][] pages = [[Item(5, 10), Item(5, 20, hq: true)]];

        Assert.Null(CompanyChestPlanner.FindMergeMove(pages, StackOf99));
    }

    [Fact]
    public void Merge_SkipsUnstackableItems()
    {
        ChestSlot[][] gear = [[Item(9), Item(9)]];

        Assert.Null(CompanyChestPlanner.FindMergeMove(gear, _ => 1));
    }

    [Fact]
    public void Merge_NeverMovesAStackOntoAFullOneOrBackwards()
    {
        ChestSlot[][] pages = [[Item(5, 99), Item(5, 20)]];

        Assert.Null(CompanyChestPlanner.FindMergeMove(pages, StackOf99));
    }

    [Fact]
    public void Merge_WorksAcrossPages()
    {
        ChestSlot[][] pages = [[Item(5, 10)], [Item(5, 20)]];

        Assert.Equal(new ChestMove(1, 0, 0, 0), CompanyChestPlanner.FindMergeMove(pages, StackOf99));
    }

    [Fact]
    public void Compaction_FillsTheFirstGapWithTheNextItem()
    {
        ChestSlot[][] pages = [[Item(1), Empty, Empty, Item(2), Item(3)]];

        Assert.Equal(new ChestMove(0, 3, 0, 1), CompanyChestPlanner.FindCompactionMove(pages));
    }

    [Fact]
    public void Compaction_DoneWhenOnlyTrailingGapsRemain()
    {
        ChestSlot[][] pages = [[Item(1), Item(2), Empty, Empty]];

        Assert.Null(CompanyChestPlanner.FindCompactionMove(pages));
    }

    [Fact]
    public void Sort_SwapsTheSmallestKeyIntoTheFirstOutOfOrderSlot()
    {
        ChestSortKey[] keys = [Key(30), Key(10), Key(20)];

        Assert.Equal((1, 0), CompanyChestPlanner.FindSortMove(keys, [false, false, false]));
    }

    [Fact]
    public void Sort_RepeatedStepsEndSortedAndStop()
    {
        ChestSortKey[] keys = [Key(4), Key(2), Key(3), Key(1), Key(2)];
        var empty = new bool[keys.Length];

        var steps = 0;
        while (CompanyChestPlanner.FindSortMove(keys, empty) is { } move)
        {
            (keys[move.Src], keys[move.Dst]) = (keys[move.Dst], keys[move.Src]);
            Assert.True(++steps < 20, "sort did not converge");
        }

        Assert.Equal([.. keys.OrderBy(k => k)], keys);
    }

    [Fact]
    public void Sort_EqualKeysNeedNoMove()
        => Assert.Null(CompanyChestPlanner.FindSortMove([Key(5), Key(5)], [false, false]));

    [Fact]
    public void Sort_ClosesAGapBeforeOrdering()
        => Assert.Equal((2, 1), CompanyChestPlanner.FindSortMove([Key(2), default, Key(1)], [false, true, false]));

    [Fact]
    public void SortKey_FollowsTheGamesPriority()
    {
        ChestSortKey[] expected =
        [
            new(0, 1, 50, 60, 9, 900, true),
            new(0, 1, 50, 60, 9, 900, false),
            new(0, 1, 50, 70, 1, 100, false),
            new(0, 1, 60, 10, 1, 100, false),
            new(0, 2, 1, 1, 1, 1, false),
            new(1, 0, 0, 0, 0, 1, false)
        ];

        Assert.Equal(expected, expected.Reverse().Order());
    }

    [Theory]
    [InlineData(0, 5)]
    [InlineData(1, -5)]
    [InlineData(2, 0)]
    public void SortSetting_CanReverseOrTurnOffAStep(uint setting, int expected)
        => Assert.Equal(expected, CompanyChestPlanner.ApplySortSetting(setting, 5));

    [Fact]
    public void FirstEmptySlot_LooksAcrossPagesInOrder()
    {
        ChestSlot[][] pages = [[Item(1), Item(2)], [Item(3), Empty]];

        Assert.Equal((1, 1), CompanyChestPlanner.FindFirstEmptySlot(pages));
    }

    [Fact]
    public void BestStackSlot_PicksTheStackWithMostRoom()
    {
        ChestSlot[][] pages = [[Item(5, 90), Item(5, 40), Item(5, 40, hq: true), Item(5, 99)]];

        Assert.Equal((0, 1), CompanyChestPlanner.FindBestStackSlot(pages, 5, false, 99));
        Assert.Null(CompanyChestPlanner.FindBestStackSlot([[Item(5, 99)]], 5, false, 99));
        Assert.Null(CompanyChestPlanner.FindBestStackSlot(pages, 5, false, 1));
    }

    [Theory]
    [InlineData(1873, true)]
    [InlineData(1874, true)]
    [InlineData(1861, true)]
    [InlineData(1866, false)] // bound item
    [InlineData(1869, false)] // stack in the chest is full
    public void BusyLogMessage_IgnoresRefusedItems(uint id, bool expected)
        => Assert.Equal(expected, CompanyChestPlanner.IsBusyLogMessage(id));

    [Theory]
    [InlineData(0, 0, InventoryType.FreeCompanyPage1)]
    [InlineData(0, 4, InventoryType.FreeCompanyPage5)]
    [InlineData(1, 3, InventoryType.FreeCompanyCrystals)]
    [InlineData(2, 0, null)]
    [InlineData(0, 5, null)]
    public void OpenPage_FollowsTheSectionAndTab(byte section, byte tab, InventoryType? expected)
        => Assert.Equal(expected, CompanyChestPlanner.GetOpenPage(section, tab));

    private static ChestSortKey Key(uint id) => new(0, 0, 0, 0, 0, id, false);
}
