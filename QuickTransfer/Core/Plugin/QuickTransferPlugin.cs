using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using ECommons;
using ECommons.EzHookManager;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AutoContextAction = QuickTransfer.Framework.ContextMenuHandler.AutoContextAction;
using ModifierMode = QuickTransfer.Framework.ContextMenuHandler.ModifierMode;

namespace QuickTransfer;

public sealed unsafe partial class QuickTransferPlugin(IDalamudPluginInterface pluginInterface) : IAsyncDalamudPlugin
{
    private const long DeferredRequestTimeoutMs = 1500;

    private readonly IDalamudPluginInterface pluginInterface = pluginInterface;
    private readonly WindowSystem windowSystem = new("QuickTransfer");
    private EzHook<AgentInventoryContext.Delegates.OpenForItemSlot>? openForItemSlotHook;
    private PluginUI pluginUi = null!;
    private bool ecommonsInitialized;

    private CompanyChestDepositState companyChestDeposit;
    private CompanyChestOrganizeState companyChestOrganize;
    private int companyChestBusyHits;
    private long companyChestBusyUntilMs;

    private long lastActionTickMs;
    private long lastShiftSeenMs;
    private long lastCtrlSeenMs;
    private long lastAltSeenMs;
    private long lastMiddleClickSortMs;

    private long lastCompanyChestOrganizeSkipLogMs;
    private string lastCompanyChestOrganizeSkipReason = string.Empty;

    private (string AddonName, long EnqueuedAtMs, ModifierMode Mode)? pendingDeferredDefaultMenu;
    private (nint AgentPtr, nint AddonPtr, long EnqueuedAtMs, ModifierMode Mode)? pendingDeferredMenuClick;
    private (nint AgentPtr, nint AddonPtr, long EnqueuedAtMs)? pendingDeferredSortMenuClick;
    private long pendingMiddleClickSortUntilMs;
    private long pendingCloseContextMenuAtMs;
    private long suppressContextMenuUntilMs;
    private long suppressInputNumericUntilMs;

    private PendingNumericKind pendingNumericKind;
    private long pendingNumericConfirmUntilMs;
    private bool pendingNumericHalf;
    private long pendingNumericSeenAtMs;

    public Configuration Configuration { get; private set; } = null!;

    public Task LoadAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        ECommonsMain.Init(pluginInterface, this);
        ecommonsInitialized = true;

        Configuration = Svc.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        Configuration.Initialize(Svc.PluginInterface);
        MigrateConfiguration();
        Configuration.SanitizeKeybindings();

        pluginUi = new(Configuration);
        windowSystem.AddWindow(pluginUi);

        Svc.Commands.AddHandler(QuickTransferConstants.CommandName, new(OnCommand)
        {
            HelpMessage = "Open QuickTransfer settings"
        });

        Svc.PluginInterface.UiBuilder.Draw += windowSystem.Draw;
        Svc.PluginInterface.UiBuilder.OpenConfigUi += OpenConfigUi;
        Svc.PluginInterface.UiBuilder.OpenMainUi += OpenConfigUi;

        CreateOpenForItemSlotHook();

        Svc.ContextMenu.OnMenuOpened += OnContextMenuOpened;
        Svc.Framework.Update += OnFrameworkUpdate;

        Svc.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, QuickTransferConstants.ContextMenuAddonName, OnAddonPreDraw);
        Svc.AddonLifecycle.RegisterListener(AddonEvent.PreDraw, QuickTransferConstants.InputNumericAddonName, OnAddonPreDraw);
        Svc.Chat.LogMessage += OnLogMessage;

        Svc.Log.Information($"Loaded {Svc.PluginInterface.Manifest.Name}.");
        Svc.Log.Information(
            $"[QuickTransfer] DebugMode={Configuration.DebugMode}, Enabled={Configuration.Enabled}, " +
            $"EnableMiddleClickSort={Configuration.EnableMiddleClickSort}, " +
            $"EnableCompanyChest={Configuration.EnableCompanyChest}, " +
            $"EnableCompanyChestMiddleClickOrganize={Configuration.EnableCompanyChestMiddleClickOrganize}");

        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        if (!ecommonsInitialized)
        {
            return ValueTask.CompletedTask;
        }

        try
        {
            Configuration?.PersistIfDirty();
        }
        catch (Exception ex)
        {
            Svc.Log.Warning(ex, "[QuickTransfer] Failed to save configuration during dispose.");
        }

        try
        {
            Svc.Framework.Update -= OnFrameworkUpdate;
            Svc.ContextMenu.OnMenuOpened -= OnContextMenuOpened;
            Svc.Chat.LogMessage -= OnLogMessage;
            Svc.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, QuickTransferConstants.ContextMenuAddonName, OnAddonPreDraw);
            Svc.AddonLifecycle.UnregisterListener(AddonEvent.PreDraw, QuickTransferConstants.InputNumericAddonName, OnAddonPreDraw);

            Svc.PluginInterface.UiBuilder.Draw -= windowSystem.Draw;
            Svc.PluginInterface.UiBuilder.OpenConfigUi -= OpenConfigUi;
            Svc.PluginInterface.UiBuilder.OpenMainUi -= OpenConfigUi;

            windowSystem.RemoveAllWindows();
            Svc.Commands.RemoveHandler(QuickTransferConstants.CommandName);
        }
        catch (Exception ex)
        {
            Svc.Log.Warning(ex, "[QuickTransfer] Error while unregistering during dispose.");
        }

        ECommonsMain.Dispose();
        return ValueTask.CompletedTask;
    }

    private void CreateOpenForItemSlotHook()
    {
        try
        {
            var funcPtr = AgentInventoryContext.MemberFunctionPointers.OpenForItemSlot;
            if (funcPtr != null)
            {
                openForItemSlotHook = new((nint)funcPtr, OpenForItemSlotDetour);
                return;
            }

            Svc.Log.Warning("[QuickTransfer] AgentInventoryContext.MemberFunctionPointers.OpenForItemSlot is null - falling back to manual signature");
        }
        catch (Exception ex)
        {
            Svc.Log.Warning(ex, "[QuickTransfer] Failed to hook OpenForItemSlot using ClientStructs delegate - falling back to manual signature");
        }

        try
        {
            openForItemSlotHook = new("83 B9 ?? ?? ?? ?? ?? 7E ?? 39 91", OpenForItemSlotDetour);
        }
        catch (Exception ex)
        {
            Svc.Log.Error(ex, "[QuickTransfer] Failed to hook OpenForItemSlot with fallback signature");
        }
    }

    private void MigrateConfiguration()
    {
        if (Configuration.Version >= Configuration.CurrentVersion)
        {
            return;
        }

        if (Configuration.Version < 3)
        {
            Configuration.DebugMode = false;
        }

        // Mouse 5 was too easy to enable accidentally and steals Back/Forward; reset on upgrade.
        if (Configuration.Version < 6)
        {
            Configuration.MiddleClickUseXButton2 = false;
        }

        Configuration.Version = Configuration.CurrentVersion;
        try
        {
            Configuration.Save();
        }
        catch (Exception ex)
        {
            Svc.Log.Warning(ex, "[QuickTransfer] Failed to save migrated configuration.");
        }
    }

    private void ArmSuppressContextMenu(long now, int durationMs = 250)
        => suppressContextMenuUntilMs = Math.Max(suppressContextMenuUntilMs, now + durationMs);

    private void ArmSuppressInputNumeric(long now, int durationMs = 1500)
        => suppressInputNumericUntilMs = Math.Max(suppressInputNumericUntilMs, now + durationMs);

    private void ArmPendingNumeric(long now, PendingNumericKind kind, int windowMs, bool half = false, int suppressMs = 0)
    {
        // Without auto-confirm nothing fills the prompt, so it must stay visible and unarmed.
        if (windowMs <= 0)
        {
            return;
        }

        pendingNumericConfirmUntilMs = now + windowMs;
        pendingNumericKind = kind;
        pendingNumericSeenAtMs = 0;
        pendingNumericHalf = half;
        if (suppressMs > 0)
        {
            ArmSuppressInputNumeric(now, suppressMs);
        }
    }

    private void ClearPendingNumeric(bool restoreInputNumericAlpha = false)
    {
        pendingNumericConfirmUntilMs = 0;
        pendingNumericKind = PendingNumericKind.None;
        pendingNumericSeenAtMs = 0;
        pendingNumericHalf = false;
        if (restoreInputNumericAlpha)
        {
            suppressInputNumericUntilMs = 0;
        }
    }

    private void DebugLog(string message)
    {
        if (Configuration.DebugMode)
        {
            Svc.Log.Information($"[QuickTransfer] {message}");
        }
    }

    private void OnCommand(string command, string args) => OpenConfigUi();

    private void OpenConfigUi() => pluginUi.IsOpen = true;

    private void OpenForItemSlotDetour(
        AgentInventoryContext* agent,
        InventoryType inventoryType,
        int slot,
        int a4,
        uint addonId)
    {
        openForItemSlotHook?.Original(agent, inventoryType, slot, a4, addonId);

        if (!Configuration.Enabled)
        {
            return;
        }

        // Middle-click sort replays OpenForItemSlot on a slot the user did not click; a held modifier must not act on it.
        if (pendingMiddleClickSortUntilMs > 0 && Environment.TickCount64 <= pendingMiddleClickSortUntilMs)
        {
            return;
        }

        var mode = GetModifierModeLatched(Environment.TickCount64);
        if (mode == null)
        {
            return;
        }

        if (InventoryHelpers.ShouldYieldQuickTransferForRetainerMarket(Configuration, mode.Value, inventoryType))
        {
            DebugLog("Yielding quick transfer - retainer sell list open.");

            return;
        }

        var companyChestOpen = InventoryHelpers.IsCompanyChestOpen();
        if (mode == ModifierMode.Ctrl &&
            (!(InventoryHelpers.IsSaddlebagOpen() || InventoryHelpers.IsRetainerOpen() || companyChestOpen) ||
             InventoryHelpers.IsSaddlebagType(inventoryType) ||
             InventoryHelpers.IsRetainerType(inventoryType) ||
             InventoryHelpers.IsCompanyChestType(inventoryType)))
        {
            return;
        }

        var now = Environment.TickCount64;
        if (mode == ModifierMode.Alt || now - lastActionTickMs < Configuration.TransferCooldownMs)
        {
            return;
        }

        if (mode == ModifierMode.Shift && companyChestOpen && Configuration.EnableCompanyChest)
        {
            if (InventoryHelpers.TryGetVisibleAddon(QuickTransferConstants.InputNumericAddonName, out var _))
            {
                return;
            }

            if (InventoryHelpers.IsCompanyChestDepositSourceType(inventoryType) && StartCompanyChestDeposit(inventoryType, (uint)slot))
            {
                lastActionTickMs = now;
                pendingDeferredMenuClick = null;
                ContextMenuHandler.TryCloseCurrentContextMenu(agent);
                return;
            }
        }

        if (ContextMenuHandler.TryAutoSelectFromAgent(agent, mode.Value, Configuration, out var chosen, ref pendingCloseContextMenuAtMs))
        {
            lastActionTickMs = now;
            // Dalamud queues the deferred click from inside Original above; it must not act on this menu again.
            pendingDeferredMenuClick = null;
            DebugLog($"({mode} + RClick) Selected {chosen} via OpenForItemSlot.");

            ArmTradeOrSellConfirm(now, chosen);
        }
        else
        {
            DebugLog($"({mode} + RClick) No matching action in the context menu: {ContextMenuHandler.DescribeMenu(agent)}");
        }
    }

    private void OnContextMenuOpened(IMenuOpenedArgs args)
    {
        if (!Configuration.Enabled)
        {
            return;
        }

        var now = Environment.TickCount64;
        var middleSortActive = pendingMiddleClickSortUntilMs > 0 && now <= pendingMiddleClickSortUntilMs;
        var mode = middleSortActive ? null : GetModifierModeLatched(now);

        if (!middleSortActive && mode == null)
        {
            // A plain right-click after an auto-select must not open an invisible menu.
            suppressContextMenuUntilMs = 0;
            pendingCloseContextMenuAtMs = 0;
            return;
        }

        if (!middleSortActive &&
            mode == ModifierMode.Ctrl &&
            !(InventoryHelpers.IsSaddlebagOpen() || InventoryHelpers.IsRetainerOpen() || InventoryHelpers.IsCompanyChestOpen()))
        {
            return;
        }

        DebugLog($"OnMenuOpened: AddonName='{args.AddonName}', MenuType={args.MenuType}, AgentPtr=0x{args.AgentPtr.ToInt64():X}, AddonPtr=0x{args.AddonPtr.ToInt64():X}");

        if (middleSortActive &&
            args.MenuType == ContextMenuType.Inventory &&
            args.AgentPtr != nint.Zero &&
            args.AddonPtr != nint.Zero)
        {
            pendingDeferredSortMenuClick = (args.AgentPtr, args.AddonPtr, now);
            return;
        }

        if (args.MenuType == ContextMenuType.Default &&
            mode is ModifierMode.Shift or ModifierMode.Alt &&
            Configuration.EnableCompanyChest &&
            string.Equals(args.AddonName, QuickTransferConstants.FreeCompanyChestAddonName, StringComparison.OrdinalIgnoreCase))
        {
            pendingDeferredDefaultMenu = (args.AddonName ?? string.Empty, now, mode.Value);
            return;
        }

        if (args.MenuType != ContextMenuType.Inventory ||
            args.AgentPtr == nint.Zero ||
            args.AddonPtr == nint.Zero ||
            mode == null)
        {
            return;
        }

        try
        {
            var agent = (AgentInventoryContext*)args.AgentPtr;
            if (InventoryHelpers.ShouldYieldQuickTransferForRetainerMarket(Configuration, mode.Value, agent->TargetInventoryId))
            {
                DebugLog("Yielding deferred quick transfer - retainer sell list open.");

                return;
            }
        }
        catch
        {
        }

        // The menu entries are not populated yet; select on a later frame.
        pendingDeferredMenuClick = (args.AgentPtr, args.AddonPtr, now, mode.Value);
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        if (!Configuration.Enabled)
        {
            return;
        }

        var now = Environment.TickCount64;

        TrackModifierKeys(now);

        if (ProcessPendingNumeric(now))
        {
            return;
        }

        if (Configuration.EnableCompanyChest)
        {
            ProcessCompanyChestDeposit(now);
        }

        if (Configuration is { EnableCompanyChest: true, EnableCompanyChestMiddleClickOrganize: true })
        {
            ProcessCompanyChestOrganize(now);
        }

        ProcessMiddleClick(now);
        ProcessPendingContextMenuClose(now);
        ProcessDeferredDefaultMenu(now);
        ProcessDeferredMenuClick(now);
    }

    private void TrackModifierKeys(long now)
    {
        if (Svc.KeyState[VirtualKey.SHIFT])
        {
            lastShiftSeenMs = now;
        }

        if (Svc.KeyState[VirtualKey.CONTROL])
        {
            lastCtrlSeenMs = now;
        }

        if (Svc.KeyState[VirtualKey.MENU])
        {
            lastAltSeenMs = now;
        }
    }

    // Returns true when the rest of this frame's processing should be skipped.
    private bool ProcessPendingNumeric(long now)
    {
        var shouldAutoConfirm = pendingNumericKind == PendingNumericKind.Trade ||
                                Configuration.AutoConfirmVendorSell && pendingNumericKind == PendingNumericKind.Sell ||
                                Configuration.AutoConfirmCompanyChestQuantity && pendingNumericKind != PendingNumericKind.None;

        var armed = pendingNumericKind != PendingNumericKind.None &&
                    pendingNumericConfirmUntilMs > 0 &&
                    now <= pendingNumericConfirmUntilMs;

        if (!shouldAutoConfirm || !armed)
        {
            if (pendingNumericConfirmUntilMs > 0 && now > pendingNumericConfirmUntilMs)
            {
                ClearPendingNumeric(restoreInputNumericAlpha: true);
            }

            return false;
        }

        if (InventoryHelpers.TryGetVisibleAddon(QuickTransferConstants.InputNumericAddonName, out var inputNumeric))
        {
            return ConfirmInputNumeric(now, inputNumeric);
        }

        if (Configuration.AutoConfirmVendorSell &&
            pendingNumericKind == PendingNumericKind.Sell &&
            InventoryHelpers.IsVendorOpen() &&
            GenericHelpers.TryGetAddonMaster(QuickTransferConstants.SelectYesnoAddonName, out AddonMaster.SelectYesno selectYesno))
        {
            try
            {
                selectYesno.Yes();
                DebugLog("Auto-confirmed vendor sell Yes/No dialog (SelectYesno).");
            }
            catch (Exception ex)
            {
                if (Configuration.DebugMode)
                {
                    Svc.Log.Warning(ex, "[QuickTransfer] Failed to auto-confirm SelectYesno.");
                }
            }

            ClearPendingNumeric();
        }

        return false;
    }

    private void ProcessPendingContextMenuClose(long now)
    {
        if (pendingCloseContextMenuAtMs <= 0 || now < pendingCloseContextMenuAtMs)
        {
            return;
        }

        pendingCloseContextMenuAtMs = 0;
        try
        {
            var cm = InventoryHelpers.GetAddonByName(QuickTransferConstants.ContextMenuAddonName);
            if (cm != null)
            {
                cm->Hide(false, true, 0);
            }
        }
        catch
        {
        }
    }

    private void ProcessDeferredDefaultMenu(long now)
    {
        var pending = pendingDeferredDefaultMenu;
        if (pending == null)
        {
            return;
        }

        pendingDeferredDefaultMenu = null;

        var (addonName, enqueuedAtMs, mode) = pending.Value;
        if (now - enqueuedAtMs > DeferredRequestTimeoutMs ||
            mode is not (ModifierMode.Shift or ModifierMode.Alt) ||
            !addonName.Equals(QuickTransferConstants.FreeCompanyChestAddonName, StringComparison.OrdinalIgnoreCase) ||
            !Configuration.EnableCompanyChest)
        {
            return;
        }

        ArmSuppressContextMenu(now, 1500);
        if (TryRemoveFromCompanyChest())
        {
            lastActionTickMs = now;
            pendingCloseContextMenuAtMs = now + 50;
            ArmPendingNumeric(
                now,
                PendingNumericKind.Remove,
                Configuration.AutoConfirmCompanyChestQuantity ? 1500 : 0,
                half: mode == ModifierMode.Alt,
                suppressMs: 1500);
        }
    }

    private void ProcessDeferredMenuClick(long now)
    {
        var pending = pendingDeferredMenuClick;
        if (pending == null)
        {
            ProcessDeferredSortMenuClick(now);
            return;
        }

        if (now - pending.Value.EnqueuedAtMs > DeferredRequestTimeoutMs)
        {
            pendingDeferredMenuClick = null;
            return;
        }

        if (now - pending.Value.EnqueuedAtMs < 50)
        {
            return;
        }

        pendingDeferredMenuClick = null;

        if (now - lastActionTickMs < Configuration.TransferCooldownMs)
        {
            return;
        }

        var mode = pending.Value.Mode;
        try
        {
            var agent = (AgentInventoryContext*)pending.Value.AgentPtr;
            if (InventoryHelpers.ShouldYieldQuickTransferForRetainerMarket(Configuration, mode, agent->TargetInventoryId))
            {
                DebugLog("Skipping deferred quick transfer - retainer sell list open.");

                ProcessDeferredSortMenuClick(now);
                return;
            }

            var addon = InventoryHelpers.GetAddonByName(QuickTransferConstants.ContextMenuAddonName);
            if (addon == null)
            {
                addon = (AtkUnitBase*)pending.Value.AddonPtr;
            }

            if (ContextMenuHandler.TryAutoSelectAndClose(
                agent,
                addon,
                mode,
                Configuration,
                out var chosen,
                ref pendingCloseContextMenuAtMs))
            {
                lastActionTickMs = now;
                ArmSuppressContextMenu(now, chosen == AutoContextAction.Split ? 3000 : 1500);
                ArmTradeOrSellConfirm(now, chosen);
                DebugLog($"({mode} + RClick) Selected {chosen} via deferred OnMenuOpened.");
            }
            else
            {
                DebugLog($"({mode} + RClick) No matching action in the deferred context menu: {ContextMenuHandler.DescribeMenu(agent)}");
            }
        }
        catch (Exception ex)
        {
            Svc.Log.Warning(ex, "[QuickTransfer] Deferred menu select failed.");
        }

        ProcessDeferredSortMenuClick(now);
    }

    private void ArmTradeOrSellConfirm(long now, AutoContextAction chosen)
    {
        if (chosen == AutoContextAction.Trade)
        {
            ArmPendingNumeric(now, PendingNumericKind.Trade, 1500, suppressMs: 1500);
        }
        else if (chosen == AutoContextAction.Sell && Configuration.AutoConfirmVendorSell)
        {
            ArmPendingNumeric(now, PendingNumericKind.Sell, 1500, suppressMs: 1500);
        }
    }

    private void OnAddonPreDraw(AddonEvent type, AddonArgs args)
    {
        try
        {
            var now = Environment.TickCount64;
            long suppressUntilMs;
            if (string.Equals(args.AddonName, QuickTransferConstants.ContextMenuAddonName, StringComparison.OrdinalIgnoreCase))
            {
                suppressUntilMs = suppressContextMenuUntilMs;
            }
            else if (string.Equals(args.AddonName, QuickTransferConstants.InputNumericAddonName, StringComparison.OrdinalIgnoreCase))
            {
                suppressUntilMs = suppressInputNumericUntilMs;
            }
            else
            {
                return;
            }

            AtkValueHelpers.SetAddonAlpha((AtkUnitBase*)args.Addon.Address, now <= suppressUntilMs ? (byte)0 : (byte)255);
        }
        catch
        {
        }
    }

    private ModifierMode? GetModifierModeLatched(long nowMs)
    {
        if (Configuration.EnableAltSplit && IsModifierActive(Configuration.AltActionModifier, nowMs))
        {
            return ModifierMode.Alt;
        }

        if (Configuration.EnableCtrlArmoury && IsModifierActive(Configuration.CtrlActionModifier, nowMs))
        {
            return ModifierMode.Ctrl;
        }

        return Configuration.EnableShiftQuickTransfer && IsModifierActive(Configuration.ShiftActionModifier, nowMs)
            ? ModifierMode.Shift
            : null;
    }

    private bool IsModifierActive(VirtualKey key, long nowMs)
    {
        if (Svc.KeyState[key])
        {
            return true;
        }

        var latchWindowMs = Configuration.ModifierLatchMs;
        return key switch
        {
            VirtualKey.SHIFT => nowMs - lastShiftSeenMs <= latchWindowMs,
            VirtualKey.CONTROL => nowMs - lastCtrlSeenMs <= latchWindowMs,
            VirtualKey.MENU => nowMs - lastAltSeenMs <= latchWindowMs,
            _ => false
        };
    }
}
