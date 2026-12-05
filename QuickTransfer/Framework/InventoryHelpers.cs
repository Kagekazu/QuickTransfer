using Dalamud.Game.Config;
using ECommons;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Lumina.Excel.Sheets;
namespace QuickTransfer.Framework;

internal readonly record struct OpenWindows(
    bool Vendor,
    bool Trade,
    bool CompanyChest,
    bool Retainer,
    bool RetainerSellList,
    bool Saddlebag)
{
    public static OpenWindows Current() => new(
        InventoryHelpers.IsVendorOpen(),
        InventoryHelpers.IsTradeOpen(),
        InventoryHelpers.IsCompanyChestOpen(),
        InventoryHelpers.IsRetainerOpen(),
        InventoryHelpers.IsRetainerSellListOpen(),
        InventoryHelpers.IsSaddlebagOpen());
}

internal static unsafe class InventoryHelpers
{
    public static readonly InventoryType[] PlayerInventoryTypes =
    [
        InventoryType.Inventory1,
        InventoryType.Inventory2,
        InventoryType.Inventory3,
        InventoryType.Inventory4
    ];

    public static readonly InventoryType[] RetainerInventoryTypes =
    [
        InventoryType.RetainerPage1,
        InventoryType.RetainerPage2,
        InventoryType.RetainerPage3,
        InventoryType.RetainerPage4,
        InventoryType.RetainerPage5,
        InventoryType.RetainerPage6,
        InventoryType.RetainerPage7
    ];

    private static readonly HashSet<InventoryType> CompanyChestTypes =
    [
        .. Enum.GetValues<InventoryType>()
            .Where(t => Enum.GetName(t)?.StartsWith("FreeCompanyPage", StringComparison.OrdinalIgnoreCase) == true)
    ];

    public static bool IsPlayerInventoryType(InventoryType inventoryType)
        => inventoryType is
            InventoryType.Inventory1 or
            InventoryType.Inventory2 or
            InventoryType.Inventory3 or
            InventoryType.Inventory4;

    public static bool IsPlayerCrystalsType(InventoryType inventoryType)
        => inventoryType == InventoryType.Crystals;

    public static bool IsCompanyChestDepositSourceType(InventoryType inventoryType)
        => IsPlayerInventoryType(inventoryType) || IsArmouryType(inventoryType) || IsPlayerCrystalsType(inventoryType);

    public static bool IsArmouryType(InventoryType inventoryType)
        => inventoryType is
            InventoryType.ArmoryMainHand or
            InventoryType.ArmoryOffHand or
            InventoryType.ArmoryHead or
            InventoryType.ArmoryBody or
            InventoryType.ArmoryHands or
            InventoryType.ArmoryWaist or
            InventoryType.ArmoryLegs or
            InventoryType.ArmoryFeets or
            InventoryType.ArmoryEar or
            InventoryType.ArmoryNeck or
            InventoryType.ArmoryWrist or
            InventoryType.ArmoryRings or
            InventoryType.ArmorySoulCrystal;

    public static bool IsSaddlebagType(InventoryType inventoryType)
        => inventoryType is
            InventoryType.SaddleBag1 or
            InventoryType.SaddleBag2 or
            InventoryType.PremiumSaddleBag1 or
            InventoryType.PremiumSaddleBag2;

    public static bool IsRetainerType(InventoryType inventoryType)
        => inventoryType is
            InventoryType.RetainerPage1 or
            InventoryType.RetainerPage2 or
            InventoryType.RetainerPage3 or
            InventoryType.RetainerPage4 or
            InventoryType.RetainerPage5 or
            InventoryType.RetainerPage6 or
            InventoryType.RetainerPage7;

    public static bool IsCompanyChestType(InventoryType inventoryType)
        => CompanyChestTypes.Contains(inventoryType);

    private static AtkUnitManager* UnitManager
    {
        get
        {
            try
            {
                var stage = AtkStage.Instance();
                return stage == null ? null : &stage->RaptureAtkUnitManager->AtkUnitManager;
            }
            catch
            {
                return null;
            }
        }
    }

    public static AtkUnitBase* GetAddonById(uint id)
    {
        try
        {
            if (id is 0 or > ushort.MaxValue)
            {
                return null;
            }

            var mgr = UnitManager;
            if (mgr == null)
            {
                return null;
            }

            var addon = mgr->GetAddonById((ushort)id);
            return addon != null && addon->Id == id ? addon : null;
        }
        catch
        {
            return null;
        }
    }

    public static AtkUnitBase* GetAddonByName(string addonName, int index = 1)
    {
        try
        {
            if (string.IsNullOrEmpty(addonName) || index < 1)
            {
                return null;
            }

            var mgr = UnitManager;
            return mgr == null ? null : mgr->GetAddonByName(addonName, index);
        }
        catch
        {
            return null;
        }
    }

    public static bool TryGetVisibleAddon(string addonName, out AtkUnitBase* addon)
    {
        addon = null;
        if (string.IsNullOrEmpty(addonName))
        {
            return false;
        }

        for (var i = 1; i <= 6; i++)
        {
            var candidate = GetAddonByName(addonName, i);
            if (candidate == null || !candidate->IsVisible)
            {
                continue;
            }

            addon = candidate;
            return true;
        }

        return false;
    }

    public static bool IsSaddlebagOpen()
        => IsAnyAddonVisible(QuickTransferConstants.SaddlebagAddonName, QuickTransferConstants.Saddlebag2AddonName, QuickTransferConstants.AetherBagsSaddleBagAddonName);

    public static bool IsRetainerSellListOpen()
        => IsAnyAddonVisible(QuickTransferConstants.RetainerSellListAddonName);

    public static bool IsRetainerOpen()
        => IsAnyAddonVisible(
               QuickTransferConstants.RetainerGrid0AddonName,
               QuickTransferConstants.RetainerSellListAddonName,
               QuickTransferConstants.RetainerGridAddonName,
               QuickTransferConstants.AetherBagsRetainerAddonName) ||
           IsRetainerAgentActive();

    private static bool IsRetainerAgentActive()
    {
        try
        {
            var agent = AgentModule.Instance()->GetAgentByInternalId(AgentId.Retainer);
            return agent != null && agent->IsAgentActive();
        }
        catch
        {
            return false;
        }
    }

    // While the retainer market list is open, right-clicks on owned items are for listing, not transferring.
    public static bool ShouldYieldQuickTransferForRetainerMarket(
        Configuration configuration,
        ContextMenuHandler.ModifierMode mode,
        InventoryType inventoryType)
        => configuration is { YieldQuickTransferOnRetainerSellList: true, EnableShiftQuickTransfer: true } &&
           mode == ContextMenuHandler.ModifierMode.Shift &&
           IsRetainerSellListOpen() &&
           (IsPlayerInventoryType(inventoryType) ||
            IsArmouryType(inventoryType) ||
            IsPlayerCrystalsType(inventoryType) ||
            IsSaddlebagType(inventoryType) ||
            IsRetainerType(inventoryType));

    public static bool IsCompanyChestOpen()
        => IsAnyAddonVisible(QuickTransferConstants.FreeCompanyChestAddonName);

    public static bool IsTradeOpen()
        => IsAnyAddonVisible("Trade");

    public static bool IsVendorOpen()
        => IsAnyAddonVisible("Shop");

    private static bool IsAnyAddonVisible(params ReadOnlySpan<string> addonNames)
    {
        foreach (var name in addonNames)
        {
            if (TryGetVisibleAddon(name, out var _))
            {
                return true;
            }
        }

        return false;
    }

    public static bool TryGetItemInfo(
        InventoryType type,
        int slot,
        out uint itemId,
        out bool isHq,
        out uint quantity)
    {
        itemId = 0;
        isHq = false;
        quantity = 0;

        var inv = InventoryManager.Instance();
        if (inv == null)
        {
            return false;
        }

        var it = inv->GetInventorySlot(type, slot);
        if (it == null)
        {
            return false;
        }

        itemId = it->ItemId;
        isHq = it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality);
        quantity = (uint)it->Quantity;
        return itemId != 0;
    }

    // Returns null when the container is missing or not loaded yet.
    public static InventoryContainer* GetLoadedContainer(InventoryType type)
    {
        try
        {
            var inv = InventoryManager.Instance();
            if (inv == null)
            {
                return null;
            }

            var c = inv->GetInventoryContainer(type);
            return c != null && c->IsLoaded && c->Size > 0 ? c : null;
        }
        catch
        {
            return null;
        }
    }

    public static bool TryFindFirstOccupiedSlot(
        ReadOnlySpan<InventoryType> containers,
        out InventoryType type,
        out int slot)
    {
        type = default;
        slot = -1;

        try
        {
            foreach (var t in containers)
            {
                var c = GetLoadedContainer(t);
                if (c == null)
                {
                    continue;
                }

                for (var i = 0; i < c->Size; i++)
                {
                    var it = c->GetInventorySlot(i);
                    if (it != null && it->ItemId != 0)
                    {
                        type = t;
                        slot = i;
                        return true;
                    }
                }
            }
        }
        catch
        {
        }

        return false;
    }

    public static uint GetItemStackSize(uint itemId)
        => GenericHelpers.TryGetRow(itemId, out Item row) ? Math.Max(1, row.StackSize) : 999;

    // Same order as the game's own inventory sort, including the player's item sort settings.
    public static ChestSortKey GetChestSortKey(uint itemId, bool isHq)
    {
        if (!GenericHelpers.TryGetRow(itemId, out Item row))
        {
            return new(0, 0, 0, 0, 0, itemId, isHq);
        }

        var isGear = row.EquipSlotCategory.RowId != 0;
        var hasEquipLevel = isGear || row.FilterGroup == 17;
        var hasItemLevel = hasEquipLevel || row is { FilterGroup: 5, ItemUICategory.RowId: 46 };
        var category = row.ItemUICategory.ValueNullable;
        var group = row.ItemAction.RowId != 0 ? 1 : isGear ? 0 : 2;

        return new(
            GetSortSetting(UiConfigOption.ItemSortTidyingType) != 0 ? group : 0,
            CompanyChestPlanner.ApplySortSetting(
                GetSortSetting(UiConfigOption.ItemSortItemCategory),
                (row.ItemSortCategory.ValueNullable?.Param ?? 0) << 16 | (category?.OrderMajor ?? 0) << 8 | (category?.OrderMinor ?? 0)),
            CompanyChestPlanner.ApplySortSetting(GetSortSetting(UiConfigOption.ItemSortEquipLevel), hasEquipLevel ? row.LevelEquip : 0),
            CompanyChestPlanner.ApplySortSetting(GetSortSetting(UiConfigOption.ItemSortItemLevel), hasItemLevel ? (int)row.LevelItem.RowId : 0),
            row.Unknown4,
            itemId,
            isHq);
    }

    private static uint GetSortSetting(UiConfigOption option)
        => Svc.GameConfig.TryGet(option, out uint value) ? value : 0;
}
