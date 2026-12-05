using FFXIVClientStructs.FFXIV.Client.Game;
namespace QuickTransfer;

internal enum PendingNumericKind
{
    None,
    Store,
    Remove,
    Trade
}

internal struct CompanyChestDepositState
{
    public bool Active;
    public InventoryType SourceType;
    public uint SourceSlot;
    public InventoryType DestPage;
    public uint ItemId;
    public bool IsHq;
    public long NextAttemptAtMs;
    public long ExpiresAtMs;
    public int Steps;
    public uint LastQty;
    public long WaitForQtyChangeUntilMs;
}

internal struct CompanyChestOrganizeState
{
    public bool Active;
    public long NextAttemptAtMs;
    public long ExpiresAtMs;
    public int Steps;
    public CompanyChestOrganizePhase Phase;
    public InventoryType[] Pages;

    public bool WaitingForApply;
    public InventoryType WaitSrcType;
    public uint WaitSrcSlot;
    public uint WaitSrcItemId;
    public int WaitSrcQty;
    public InventoryType WaitDstType;
    public uint WaitDstSlot;
    public uint WaitDstItemId;
    public int WaitDstQty;
    public long WaitUntilMs;
    public int WaitStuckCount;
    public long WaitObservedChangeAtMs;
}

internal enum CompanyChestOrganizePhase
{
    Stack,
    Compact,
    Sort
}

internal readonly record struct ChestSortKey(
    int Group,
    int Category,
    int EquipLevel,
    int ItemLevel,
    int SortOrder,
    uint ItemId,
    bool IsHq) : IComparable<ChestSortKey>
{
    public int CompareTo(ChestSortKey other)
        => (Group, Category, EquipLevel, ItemLevel, SortOrder, ItemId, !IsHq)
            .CompareTo((other.Group, other.Category, other.EquipLevel, other.ItemLevel, other.SortOrder, other.ItemId, !other.IsHq));
}
