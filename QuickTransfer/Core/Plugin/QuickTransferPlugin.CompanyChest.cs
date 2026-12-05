using Dalamud.Game.Chat;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace QuickTransfer;

public sealed unsafe partial class QuickTransferPlugin
{
    private const int CompanyChestSlotCap = 80;
    private const int CompanyChestCrystalSlotCap = 64;

    private readonly record struct OrganizeTimings(
        int StepDelayMs,
        int StabilizeMs,
        int ApplyTimeoutMs,
        int NoApplyBackoffMs,
        int PageRetryMs,
        int MergeStepDelayMs,
        int MergeApplyTimeoutMs);

    private static void TryGetSlotSnapshot(
        InventoryManager* inv,
        InventoryType type,
        uint slot,
        out uint itemId,
        out int qty)
    {
        itemId = 0;
        qty = 0;
        try
        {
            if (inv == null)
            {
                return;
            }

            var it = inv->GetInventorySlot(type, (int)slot);
            if (it == null)
            {
                return;
            }

            itemId = it->ItemId;
            qty = it->Quantity;
        }
        catch
        {
        }
    }

    // Busy/rollback responses back off exponentially: 5s, 10s, 20s, 40s, capped at 60s.
    private long RegisterCompanyChestBusyHit(long now)
    {
        companyChestBusyHits = Math.Min(companyChestBusyHits + 1, 10);
        long backoffMs = Math.Min(60000, 5000 * (1 << Math.Min(companyChestBusyHits - 1, 4)));
        companyChestBusyUntilMs = Math.Max(companyChestBusyUntilMs, now + backoffMs);
        return backoffMs;
    }

    private static bool TryGetOpenCompanyChestPage(out InventoryType page)
    {
        page = default;
        // 0x50 = open section, 0x51 = open tab; not in ClientStructs, so a game patch can move them.
        var agent = AgentFreeCompanyChest.Instance();
        if (agent == null ||
            !agent->IsAgentActive() ||
            CompanyChestPlanner.GetOpenPage(((byte*)agent)[0x50], ((byte*)agent)[0x51]) is not { } open)
        {
            return false;
        }

        page = open;
        return true;
    }

    // The game refuses a chest move while the previous one waits for the server.
    private static bool IsCompanyChestReady()
    {
        var inventory = (byte*)InventoryManager.Instance();
        return inventory != null && inventory[0x36B8] == 0;
    }

    private void OnLogMessage(ILogMessage message)
    {
        if (Configuration.EnableCompanyChest &&
            (companyChestOrganize.Active || companyChestDeposit.Active) &&
            CompanyChestPlanner.IsBusyLogMessage(message.LogMessageId))
        {
            OnCompanyChestBusyMessage($"LogMessage {message.LogMessageId}");
        }
    }

    private void OnCompanyChestBusyMessage(string text)
    {
        try
        {
            var now = Environment.TickCount64;
            var backoffMs = RegisterCompanyChestBusyHit(now);

            if (companyChestOrganize.Active && companyChestBusyHits >= 3)
            {
                companyChestOrganize.Active = false;
                DebugLog($"(MMB) FC Chest busy hit {companyChestBusyHits}; stopping organize run. msg='{text}'");
            }
            else if (companyChestOrganize.Active)
            {
                companyChestOrganize.WaitingForApply = false;
                companyChestOrganize.WaitObservedChangeAtMs = 0;
                companyChestOrganize.NextAttemptAtMs = Math.Max(companyChestOrganize.NextAttemptAtMs, companyChestBusyUntilMs + 750);
                companyChestOrganize.ExpiresAtMs = Math.Max(companyChestOrganize.ExpiresAtMs, companyChestBusyUntilMs + 20000);
                companyChestOrganize.WaitStuckCount = 0;
            }

            // Deposits are user-initiated; stop outright rather than retrying later.
            companyChestDeposit.Active = false;
            companyChestDeposits.Clear();
            ClearPendingNumeric();

            DebugLog($"(MMB) FC Chest busy detected from chat; backoff={backoffMs}ms (hit {companyChestBusyHits}). msg='{text}'");
        }
        catch
        {
        }
    }

    private bool StartCompanyChestDeposit(InventoryType sourceType, uint sourceSlot)
    {
        if (!Configuration.EnableCompanyChest ||
            !InventoryHelpers.IsCompanyChestOpen() ||
            !InventoryHelpers.IsCompanyChestDepositSourceType(sourceType) ||
            !InventoryHelpers.TryGetItemInfo(sourceType, (int)sourceSlot, out var itemId, out var isHq, out var qty))
        {
            return false;
        }

        if (!TryGetOpenCompanyChestPage(out var destPage))
        {
            DebugLog("(Shift+RClick) Company Chest deposit skipped: no item or crystal tab open.");
            return false;
        }

        var now = Environment.TickCount64;
        companyChestDeposits.Enqueue(new()
        {
            Active = true,
            SourceType = sourceType,
            SourceSlot = sourceSlot,
            ItemId = itemId,
            IsHq = isHq,
            DestPage = destPage,
            NextAttemptAtMs = now,
            ExpiresAtMs = now + 30000,
            LastQty = qty
        });
        return true;
    }

    private void ProcessCompanyChestDeposit(long now)
    {
        if (!companyChestDeposit.Active && !companyChestDeposits.TryDequeue(out companyChestDeposit))
        {
            return;
        }

        if (!InventoryHelpers.IsCompanyChestOpen() ||
            !TryGetOpenCompanyChestPage(out var page) ||
            page != companyChestDeposit.DestPage ||
            now >= companyChestDeposit.ExpiresAtMs ||
            companyChestDeposit.Steps >= 40)
        {
            companyChestDeposit.Active = false;
            return;
        }

        if (!IsCompanyChestReady() ||
            page != InventoryType.FreeCompanyCrystals && InventoryHelpers.GetLoadedContainer(page) == null ||
            InventoryHelpers.TryGetVisibleAddon(QuickTransferConstants.InputNumericAddonName, out var _))
        {
            if (companyChestDeposit.WaitForQtyChangeUntilMs > 0)
            {
                companyChestDeposit.WaitForQtyChangeUntilMs = Math.Max(companyChestDeposit.WaitForQtyChangeUntilMs, now + 1200);
            }

            return;
        }

        if (companyChestDeposit.WaitForQtyChangeUntilMs > 0)
        {
            if (!InventoryHelpers.TryGetItemInfo(companyChestDeposit.SourceType, (int)companyChestDeposit.SourceSlot, out var _, out var _, out var qNow))
            {
                companyChestDeposit.Active = false;
                return;
            }

            if (qNow == companyChestDeposit.LastQty)
            {
                // No change means the game refused the move; asking again would only repeat its error.
                companyChestDeposit.Active = now <= companyChestDeposit.WaitForQtyChangeUntilMs;
                return;
            }

            companyChestDeposit.LastQty = qNow;
            companyChestDeposit.WaitForQtyChangeUntilMs = 0;
        }

        if (now < companyChestDeposit.NextAttemptAtMs)
        {
            return;
        }

        // Stop if the slot emptied or now holds a different item (the user moved or split it).
        if (!InventoryHelpers.TryGetItemInfo(companyChestDeposit.SourceType, (int)companyChestDeposit.SourceSlot, out var itemId, out var isHq, out var qty) ||
            qty == 0 ||
            itemId != companyChestDeposit.ItemId ||
            isHq != companyChestDeposit.IsHq)
        {
            companyChestDeposit.Active = false;
            return;
        }

        var maxStack = InventoryHelpers.GetItemStackSize(itemId);
        var needsQuantityConfirm = qty > 1 && maxStack > 1;

        InventoryType destType;
        uint destSlot;
        if (page == InventoryType.FreeCompanyCrystals)
        {
            destType = InventoryType.FreeCompanyCrystals;
            if (!TryResolveCompanyChestCrystalDepositDestination(companyChestDeposit.SourceType, companyChestDeposit.SourceSlot, itemId, isHq, maxStack, out destSlot))
            {
                companyChestDeposit.Active = false;
                return;
            }
        }
        else if (!TryResolveCompanyChestDepositDestination([page], itemId, isHq, maxStack, out destType, out destSlot))
        {
            companyChestDeposit.Active = false;
            return;
        }

        if (!TryCompanyChestMoveItem(companyChestDeposit.SourceType, companyChestDeposit.SourceSlot, destType, destSlot))
        {
            companyChestDeposit.Active = false;
            return;
        }

        companyChestDeposit.Steps++;
        companyChestDeposit.NextAttemptAtMs = now + (needsQuantityConfirm ? 600 : 350);
        companyChestDeposit.LastQty = qty;
        companyChestDeposit.WaitForQtyChangeUntilMs = now + (needsQuantityConfirm ? 2000 : 1200);

        if (Configuration.AutoConfirmCompanyChestQuantity && needsQuantityConfirm)
        {
            ArmPendingNumeric(now, PendingNumericKind.Store, 1500);
        }

        DebugLog($"(Shift+RClick) Company Chest deposit step {companyChestDeposit.Steps}: {companyChestDeposit.SourceType} slot={companyChestDeposit.SourceSlot} -> {destType} slot={destSlot} (page={page}, qty={qty}, stackMax={maxStack}).");
    }

    private void StartCompanyChestOrganize(long now, InventoryType selectedPage)
    {
        if (!InventoryHelpers.IsCompanyChestType(selectedPage) ||
            !Configuration.EnableCompanyChest ||
            !InventoryHelpers.IsCompanyChestOpen() ||
            now <= companyChestBusyUntilMs)
        {
            return;
        }

        if (companyChestOrganize.Active && now < companyChestOrganize.ExpiresAtMs)
        {
            if (companyChestOrganize.Pages is { Length: 1 } && companyChestOrganize.Pages[0] != selectedPage)
            {
                companyChestOrganize.Active = false;
            }
            else
            {
                // Same tab: keep progress, just extend the deadline.
                companyChestOrganize.ExpiresAtMs = Math.Max(companyChestOrganize.ExpiresAtMs, now + 20000);
                DebugLog("(MMB) Company Chest organize already running; ignoring restart.");

                return;
            }
        }

        companyChestBusyHits = 0;

        companyChestOrganize = new()
        {
            Active = true,
            NextAttemptAtMs = now,
            ExpiresAtMs = now + 60000,
            Phase = CompanyChestOrganizePhase.Stack,
            Pages = [selectedPage]
        };

        DebugLog($"(MMB) Company Chest organize started (selectedPage={selectedPage}).");
    }

    // Slows down automatically once the server starts rejecting actions.
    private OrganizeTimings GetOrganizeTimings() => Math.Clamp(companyChestBusyHits, 0, 2) switch
    {
        0 => new(750, 300, 1300, 650, 350, 1500, 3200),
        1 => new(1000, 450, 1800, 900, 500, 2200, 4500),
        var _ => new(1300, 650, 2500, 1200, 750, 3000, 6000)
    };

    // Organize runs as a state machine, one move per step: stack partial stacks, compact into the
    // leading slots, then selection-sort. Each move waits until the inventory reflects it.
    private void ProcessCompanyChestOrganize(long now)
    {
        void LogSkip(string reason)
        {
            if (!Configuration.DebugMode)
            {
                return;
            }

            if (!string.Equals(lastCompanyChestOrganizeSkipReason, reason, StringComparison.Ordinal) ||
                now - lastCompanyChestOrganizeSkipLogMs >= 2000)
            {
                lastCompanyChestOrganizeSkipReason = reason;
                lastCompanyChestOrganizeSkipLogMs = now;
                Svc.Log.Information($"[QuickTransfer] (MMB) Company Chest organize waiting: {reason}");
            }
        }

        if (!companyChestOrganize.Active)
        {
            return;
        }

        if (now <= companyChestBusyUntilMs)
        {
            LogSkip("busy backoff");
            return;
        }

        if (!Configuration.EnableCompanyChest ||
            !InventoryHelpers.IsCompanyChestOpen() ||
            !TryGetOpenCompanyChestPage(out var openPage) ||
            !companyChestOrganize.Pages.Contains(openPage) ||
            now >= companyChestOrganize.ExpiresAtMs ||
            companyChestOrganize.Steps >= 140)
        {
            companyChestOrganize.Active = false;
            return;
        }

        if (InventoryHelpers.TryGetVisibleAddon(QuickTransferConstants.InputNumericAddonName, out var _))
        {
            LogSkip("InputNumeric visible");
            return;
        }

        if (!IsCompanyChestReady())
        {
            LogSkip("waiting for the server");
            return;
        }

        var pages = companyChestOrganize.Pages;
        if (!ArePagesReady(pages))
        {
            companyChestOrganize.NextAttemptAtMs = now + GetOrganizeTimings().PageRetryMs;
            LogSkip($"pages not ready yet; waiting. pages=[{string.Join(", ", pages)}]");
            return;
        }

        if (companyChestOrganize.WaitingForApply && !CheckOrganizeMoveApplied(now, LogSkip))
        {
            return;
        }

        if (now < companyChestOrganize.NextAttemptAtMs)
        {
            LogSkip("cooldown");
            return;
        }

        if (pages.Length == 0)
        {
            companyChestOrganize.Active = false;
            return;
        }

        if (companyChestOrganize.Phase == CompanyChestOrganizePhase.Stack)
        {
            if (TryFindCompanyChestMergeMove(pages, out var srcType, out var srcSlot, out var dstType, out var dstSlot))
            {
                IssueOrganizeMove(now, srcType, srcSlot, dstType, dstSlot, merge: true, "stack");
                return;
            }

            companyChestOrganize.Phase = CompanyChestOrganizePhase.Compact;
        }

        if (TryFindCompanyChestCompactionMove(pages, out var cSrcType, out var cSrcSlot, out var cDstType, out var cDstSlot))
        {
            IssueOrganizeMove(now, cSrcType, cSrcSlot, cDstType, cDstSlot, merge: false, "compact");
            return;
        }

        companyChestOrganize.Phase = CompanyChestOrganizePhase.Sort;

        if (TryFindCompanyChestSortMove(pages, out var sSrcType, out var sSrcSlot, out var sDstType, out var sDstSlot))
        {
            IssueOrganizeMove(now, sSrcType, sSrcSlot, sDstType, sDstSlot, merge: false, "sort");
            return;
        }

        DebugLog($"(MMB) Company Chest organize done; no moves found. pages=[{string.Join(", ", pages)}]");

        companyChestOrganize.Active = false;
    }

    // Containers can report loaded while slot pointers are still null; treating that as "no moves" would end the run early.
    private static bool ArePagesReady(InventoryType[] pages)
    {
        try
        {
            var inv = InventoryManager.Instance();
            if (inv == null)
            {
                return true;
            }

            foreach (var p in pages)
            {
                if (InventoryHelpers.GetLoadedContainer(p) == null || inv->GetInventorySlot(p, 0) == null)
                {
                    return false;
                }
            }
        }
        catch
        {
        }

        return true;
    }

    // Returns true once the previous move has applied and stabilized (or waiting gave up), false to keep waiting.
    private bool CheckOrganizeMoveApplied(long now, Action<string> logSkip)
    {
        try
        {
            var inv = InventoryManager.Instance();
            if (inv == null)
            {
                return true;
            }

            ref var o = ref companyChestOrganize;
            TryGetSlotSnapshot(inv, o.WaitSrcType, o.WaitSrcSlot, out var sId, out var sQty);
            TryGetSlotSnapshot(inv, o.WaitDstType, o.WaitDstSlot, out var dId, out var dQty);

            var applied = sId != o.WaitSrcItemId || sQty != o.WaitSrcQty || dId != o.WaitDstItemId || dQty != o.WaitDstQty;
            var t = GetOrganizeTimings();

            if (applied)
            {
                // Wait a short stabilization window in case the server rejects and rolls back.
                if (o.WaitObservedChangeAtMs == 0)
                {
                    o.WaitObservedChangeAtMs = now;
                }

                if (now - o.WaitObservedChangeAtMs < t.StabilizeMs)
                {
                    logSkip("waiting for apply (stabilize)");
                    return false;
                }

                o.WaitingForApply = false;
                o.WaitUntilMs = 0;
                o.WaitStuckCount = 0;
                o.WaitObservedChangeAtMs = 0;
                o.ExpiresAtMs = Math.Max(o.ExpiresAtMs, now + 20000);
                return true;
            }

            if (o.WaitObservedChangeAtMs != 0)
            {
                // A change was seen but the slots are back to the snapshot: the server rolled the move back.
                var backoffMs = RegisterCompanyChestBusyHit(now);
                o.WaitingForApply = false;
                o.WaitObservedChangeAtMs = 0;

                DebugLog($"(MMB) Company Chest move rolled back; treating as busy. backoff={backoffMs}ms (hit {companyChestBusyHits}).");

                if (companyChestBusyHits >= 3)
                {
                    o.Active = false;
                }

                return false;
            }

            if (now <= o.WaitUntilMs)
            {
                logSkip("waiting for apply");
                return false;
            }

            o.WaitStuckCount++;
            o.WaitingForApply = false;
            o.WaitObservedChangeAtMs = 0;
            if (o.WaitStuckCount >= 3)
            {
                o.Active = false;
                if (Configuration.DebugMode)
                {
                    Svc.Log.Information("[QuickTransfer] (MMB) Company Chest organize stalled (no inventory change observed); stopping to avoid spam.");
                    Svc.Log.Information(
                        $"[QuickTransfer] (MMB) Stall snapshot: src={o.WaitSrcType} slot={o.WaitSrcSlot} " +
                        $"was(id={o.WaitSrcItemId},qty={o.WaitSrcQty}) now(id={sId},qty={sQty}); " +
                        $"dst={o.WaitDstType} slot={o.WaitDstSlot} " +
                        $"was(id={o.WaitDstItemId},qty={o.WaitDstQty}) now(id={dId},qty={dQty});");
                }

                return false;
            }

            o.NextAttemptAtMs = now + t.NoApplyBackoffMs;
            logSkip("no apply observed; backoff");
            return false;
        }
        catch
        {
            return true;
        }
    }

    private void IssueOrganizeMove(
        long now,
        InventoryType srcType,
        uint srcSlot,
        InventoryType dstType,
        uint dstSlot,
        bool merge,
        string phaseName)
    {
        var inv = InventoryManager.Instance();
        TryGetSlotSnapshot(inv, srcType, srcSlot, out var preSrcId, out var preSrcQty);
        TryGetSlotSnapshot(inv, dstType, dstSlot, out var preDstId, out var preDstQty);

        if (!TryCompanyChestMoveItem(srcType, srcSlot, dstType, dstSlot))
        {
            companyChestOrganize.Active = false;
            return;
        }

        var t = GetOrganizeTimings();
        ref var o = ref companyChestOrganize;
        o.WaitingForApply = true;
        o.WaitSrcType = srcType;
        o.WaitSrcSlot = srcSlot;
        o.WaitSrcItemId = preSrcId;
        o.WaitSrcQty = preSrcQty;
        o.WaitDstType = dstType;
        o.WaitDstSlot = dstSlot;
        o.WaitDstItemId = preDstId;
        o.WaitDstQty = preDstQty;
        o.WaitUntilMs = now + (merge ? t.MergeApplyTimeoutMs : t.ApplyTimeoutMs);
        o.WaitObservedChangeAtMs = 0;
        o.Steps++;
        o.NextAttemptAtMs = now + (merge ? t.MergeStepDelayMs : t.StepDelayMs);

        DebugLog($"(MMB) Company Chest organize step {o.Steps}: {srcType} slot={srcSlot} -> {dstType} slot={dstSlot} (phase={phaseName}).");
    }

    private static ChestSlot[] SnapshotPage(InventoryManager* inv, InventoryType type, int cap)
    {
        List<ChestSlot> slots = [];
        for (var i = 0; i < cap; i++)
        {
            var it = inv->GetInventorySlot(type, i);
            if (it == null)
            {
                break;
            }

            slots.Add(new(it->ItemId, it->Quantity, it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality)));
        }

        return [.. slots];
    }

    private static List<ChestSlot[]>? SnapshotPages(InventoryType[] pages, int cap = CompanyChestSlotCap)
    {
        var inv = InventoryManager.Instance();
        return inv == null ? null : [.. pages.Select(p => SnapshotPage(inv, p, cap))];
    }

    private static bool TryFindCompanyChestMergeMove(
        InventoryType[] pages,
        out InventoryType srcType,
        out uint srcSlot,
        out InventoryType dstType,
        out uint dstSlot)
        => ToMove(pages, SnapshotPages(pages) is { } snap ? CompanyChestPlanner.FindMergeMove(snap, InventoryHelpers.GetItemStackSize) : null,
            out srcType, out srcSlot, out dstType, out dstSlot);

    private static bool TryFindCompanyChestCompactionMove(
        InventoryType[] pages,
        out InventoryType srcType,
        out uint srcSlot,
        out InventoryType dstType,
        out uint dstSlot)
        => ToMove(pages, SnapshotPages(pages) is { } snap ? CompanyChestPlanner.FindCompactionMove(snap) : null,
            out srcType, out srcSlot, out dstType, out dstSlot);

    private static bool ToMove(
        InventoryType[] pages,
        ChestMove? move,
        out InventoryType srcType,
        out uint srcSlot,
        out InventoryType dstType,
        out uint dstSlot)
    {
        if (move is not { } m)
        {
            (srcType, srcSlot, dstType, dstSlot) = (default, 0, default, 0);
            return false;
        }

        (srcType, srcSlot, dstType, dstSlot) = (pages[m.SrcPage], (uint)m.SrcSlot, pages[m.DstPage], (uint)m.DstSlot);
        return true;
    }

    // HandleItemMove swaps when the destination is occupied.
    private static bool TryFindCompanyChestSortMove(
        InventoryType[] pages,
        out InventoryType srcType,
        out uint srcSlot,
        out InventoryType dstType,
        out uint dstSlot)
    {
        srcType = default;
        srcSlot = 0;
        dstType = default;
        dstSlot = 0;

        if (pages.Length != 1)
        {
            return false;
        }

        var page = pages[0];
        var c = InventoryHelpers.GetLoadedContainer(page);
        if (c == null || c->Size <= 1)
        {
            return false;
        }

        var size = c->Size;
        var keys = new ChestSortKey[size];
        var empty = new bool[size];
        for (var i = 0; i < size; i++)
        {
            var it = c->GetInventorySlot(i);
            if (it == null || it->ItemId == 0 || it->Quantity <= 0)
            {
                empty[i] = true;
                continue;
            }

            keys[i] = InventoryHelpers.GetChestSortKey(it->ItemId, it->Flags.HasFlag(InventoryItem.ItemFlags.HighQuality));
        }

        if (CompanyChestPlanner.FindSortMove(keys, empty) is not { } move)
        {
            return false;
        }

        (srcType, srcSlot, dstType, dstSlot) = (page, (uint)move.Src, page, (uint)move.Dst);
        return true;
    }

    private static bool TryCompanyChestMoveItem(InventoryType sourceType, uint sourceSlot, InventoryType destType, uint destSlot)
    {
        var agent = AgentFreeCompanyChest.Instance();
        if (agent == null)
        {
            return false;
        }

        agent->MoveItemInChest(sourceType, sourceSlot, destType, destSlot);
        return true;
    }

    private static bool TryResolveCompanyChestCrystalDepositDestination(
        InventoryType sourceType,
        uint sourceSlot,
        uint itemId,
        bool isHq,
        uint maxStack,
        out uint destSlot)
    {
        // Player and FC crystal pouches share the same fixed slot indices.
        if (InventoryHelpers.IsPlayerCrystalsType(sourceType))
        {
            destSlot = sourceSlot;
            return true;
        }

        destSlot = 0;
        if (SnapshotPages([InventoryType.FreeCompanyCrystals], CompanyChestCrystalSlotCap) is not { } snap)
        {
            return false;
        }

        if (CompanyChestPlanner.FindBestStackSlot(snap, itemId, isHq, maxStack) is { } best)
        {
            destSlot = (uint)best.Slot;
            return true;
        }

        var i = Array.FindIndex(snap[0], s => s.ItemId == itemId);
        destSlot = i >= 0 ? (uint)i : 0;
        return i >= 0;
    }

    private bool TryResolveCompanyChestDepositDestination(
        InventoryType[] pages,
        uint itemId,
        bool isHq,
        uint maxStack,
        out InventoryType destType,
        out uint destSlot)
    {
        destType = default;
        destSlot = 0;
        if (SnapshotPages(pages) is not { } snap)
        {
            return false;
        }

        var emptySlot = CompanyChestPlanner.FindFirstEmptySlot(snap);
        var stackSlot = CompanyChestPlanner.FindBestStackSlot(snap, itemId, isHq, maxStack);
        if ((Configuration.CompanyChestDepositEmptySlotsFirst ? emptySlot ?? stackSlot : stackSlot ?? emptySlot) is not { } hit)
        {
            return false;
        }

        (destType, destSlot) = (pages[hit.Page], (uint)hit.Slot);
        return true;
    }

    private static bool TryRemoveFromCompanyChest()
    {
        var agent = AgentFreeCompanyChest.Instance();
        if (agent == null)
        {
            return false;
        }

        AtkValue result = default;
        agent->ReceiveEvent(&result, null, 0, 5); // "Remove" in the chest's item menu
        return true;
    }
}
