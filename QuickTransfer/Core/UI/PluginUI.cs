using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using Genesis;
using System.Diagnostics;
using System.Numerics;
namespace QuickTransfer;

public class PluginUI : ThemedWindow
{
    private const string WindowId = "QuickTransferSettings";

    private static readonly Vector4 WarningColor = new(0.95f, 0.75f, 0.35f, 1f);

    private static (string Open, string Result)[] QuickTransferTargets =>
    [
        (QuickTransferStrings.TargetVendor, QuickTransferStrings.TargetVendorResult),
        (QuickTransferStrings.TargetTrade, QuickTransferStrings.DescribeTrade),
        (QuickTransferStrings.FcChest, QuickTransferStrings.TargetFcChestResult),
        (QuickTransferStrings.TargetRetainerSaddlebag, QuickTransferStrings.DescribeRetainerSaddlebag),
        (QuickTransferStrings.TargetRetainer, QuickTransferStrings.DescribeRetainer),
        (QuickTransferStrings.TargetSaddlebag, QuickTransferStrings.DescribeSaddlebag),
        (QuickTransferStrings.TargetNothing, QuickTransferStrings.DescribeArmouryChest)
    ];

    private readonly Configuration config;

    public PluginUI(Configuration config)
        : base($"QuickTransfer v{Svc.PluginInterface.Manifest.AssemblyVersion}###{WindowId}")
    {
        this.config = config;
        Theme.UseDalamudTheme = config.UseDalamudTheme;

        SizeCondition = ImGuiCond.FirstUseEver;
        Size = new Vector2(700, 620);
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(380, 300),
            MaximumSize = new Vector2(4000, 3000)
        };

        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Heart,
            ShowTooltip = () => ImGui.SetTooltip(QuickTransferStrings.KofiTooltip),
            Click = _ => Process.Start(new ProcessStartInfo
            {
                FileName = "https://ko-fi.com/kagekazu",
                UseShellExecute = true
            })
        });
    }

    public override void OnClose()
    {
        config.PersistIfDirty();
        base.OnClose();
    }

    protected override void DrawContent()
    {
        DrawMaster();
        CardPair("##Transfer", DrawQuickTransfer, DrawArmoury);
        CardPair("##SplitSort", DrawSplit, DrawSort);
        CardPair("##Other", DrawCompanyChest, DrawGeneral);
        DrawAdvanced();
    }

    private void DrawMaster()
    {
        using var card = Widgets.Card();
        Toggle(QuickTransferStrings.Enabled, config.Enabled, v => config.Enabled = v, QuickTransferStrings.EnabledHelp);
        if (ModifierBindings.HasModifierConflict(config, out var conflict))
        {
            ImGui.TextColored(WarningColor, $"{conflict} {QuickTransferStrings.ConflictPriority}");
        }
    }

    private void DrawQuickTransfer()
    {
        ShortcutHeader(FontAwesomeIcon.ExchangeAlt, QuickTransferStrings.QuickTransfer, config.EnableShiftQuickTransfer, v => config.EnableShiftQuickTransfer = v, QuickTransferHelp());
        using var disabled = ImRaii.Disabled(!config.EnableShiftQuickTransfer);
        DrawModifierCombo("##QuickTransferModifier", config.ShiftActionModifier, v => config.ShiftActionModifier = v);
        LiveLine(config.EnableShiftQuickTransfer, ContextMenuHandler.DescribeQuickTransfer(config, OpenWindows.Current()));
        Toggle(QuickTransferStrings.SellToVendors, config.EnableVendorQuickSell, v => config.EnableVendorQuickSell = v);
        Toggle(
            QuickTransferStrings.LeaveRetainerMarketAlone,
            config.YieldQuickTransferOnRetainerSellList,
            v => config.YieldQuickTransferOnRetainerSellList = v,
            QuickTransferStrings.LeaveRetainerMarketAloneHelp);
    }

    private void DrawArmoury()
    {
        ShortcutHeader(FontAwesomeIcon.ShieldAlt, QuickTransferStrings.ArmouryInOut, config.EnableCtrlArmoury, v => config.EnableCtrlArmoury = v, QuickTransferStrings.ArmouryHelp);
        using var disabled = ImRaii.Disabled(!config.EnableCtrlArmoury);
        DrawModifierCombo("##ArmouryModifier", config.CtrlActionModifier, v => config.CtrlActionModifier = v);
        LiveLine(config.EnableCtrlArmoury, ContextMenuHandler.DescribeArmoury(OpenWindows.Current()));
    }

    private void DrawSplit()
    {
        ShortcutHeader(FontAwesomeIcon.Cut, QuickTransferStrings.SplitStack, config.EnableAltSplit, v => config.EnableAltSplit = v, QuickTransferStrings.SplitHelp);
        using (ImRaii.Disabled(!config.EnableAltSplit))
        {
            DrawModifierCombo("##SplitModifier", config.AltActionModifier, v => config.AltActionModifier = v);
        }

        Toggle(
            QuickTransferStrings.FillQuantity,
            config.AutoConfirmCompanyChestQuantity,
            v => config.AutoConfirmCompanyChestQuantity = v,
            QuickTransferStrings.FillQuantityHelp);
    }

    private void DrawSort()
    {
        ShortcutHeader(FontAwesomeIcon.SortAlphaDown, QuickTransferStrings.SortUnderCursor, config.EnableMiddleClickSort, v => config.EnableMiddleClickSort = v, QuickTransferStrings.SortHelp);
        using var disabled = ImRaii.Disabled(!config.EnableMiddleClickSort);
        MouseButton(QuickTransferStrings.MiddleButton, config.MiddleClickUseMButton, v => config.MiddleClickUseMButton = v);
        SameLineIfFits(QuickTransferStrings.Mouse4);
        MouseButton(QuickTransferStrings.Mouse4, config.MiddleClickUseXButton1, v => config.MiddleClickUseXButton1 = v);
        SameLineIfFits(QuickTransferStrings.Mouse5);
        MouseButton(QuickTransferStrings.Mouse5, config.MiddleClickUseXButton2, v => config.MiddleClickUseXButton2 = v);

        using var chestDisabled = ImRaii.Disabled(!config.EnableCompanyChest);
        Toggle(
            QuickTransferStrings.FcTidy,
            config.EnableCompanyChestMiddleClickOrganize,
            v => config.EnableCompanyChestMiddleClickOrganize = v,
            QuickTransferStrings.FcTidyHelp);
    }

    private void DrawCompanyChest()
    {
        CardTitle(QuickTransferStrings.FcChest);
        Toggle(QuickTransferStrings.EnableFcHelpers, config.EnableCompanyChest, v => config.EnableCompanyChest = v, QuickTransferStrings.EnableFcHelpersHelp);

        using var disabled = ImRaii.Disabled(!config.EnableCompanyChest);
        Toggle(
            QuickTransferStrings.DepositEmptyFirst,
            config.CompanyChestDepositEmptySlotsFirst,
            v => config.CompanyChestDepositEmptySlotsFirst = v,
            QuickTransferStrings.DepositEmptyFirstHelp);
    }

    private void DrawGeneral()
    {
        CardTitle(QuickTransferStrings.General);
        DrawLanguageCombo();
        Toggle(
            QuickTransferStrings.UseDalamudTheme,
            config.UseDalamudTheme,
            v => Theme.UseDalamudTheme = config.UseDalamudTheme = v,
            QuickTransferStrings.UseDalamudThemeTooltip);
    }

    private void DrawAdvanced()
    {
        if (!ImGui.CollapsingHeader($"{QuickTransferStrings.Advanced}###Advanced"))
        {
            return;
        }

        using var card = Widgets.Card();
        Milliseconds(QuickTransferStrings.ModifierLatch, config.ModifierLatchMs, 500, 10, v => config.ModifierLatchMs = v, QuickTransferStrings.ModifierLatchHelp);
        Milliseconds(QuickTransferStrings.TransferCooldown, config.TransferCooldownMs, 1000, 50, v => config.TransferCooldownMs = v, QuickTransferStrings.TransferCooldownHelp);

        Toggle(QuickTransferStrings.DebugLog, config.DebugMode, v => config.DebugMode = v);
        if (config.DebugMode)
        {
            ImGui.TextColored(WarningColor, QuickTransferStrings.DebugLogWarning);
        }

        if (ImGui.Button(QuickTransferStrings.ResetShortcuts))
        {
            config.ResetKeybindingsToDefaults();
            config.OnSettingChanged();
        }

        Widgets.HelpMarker(QuickTransferStrings.ResetShortcutsHelp);
    }

    private void DrawModifierCombo(string id, VirtualKey modifier, Action<VirtualKey> setModifier)
    {
        var rowModifier = ModifierBindings.SanitizeModifier(modifier);
        if (rowModifier != modifier)
        {
            setModifier(rowModifier);
            config.OnSettingChanged();
        }

        ImGui.SetNextItemWidth(100 * ImGuiHelpers.GlobalScale);
        using (var combo = ImRaii.Combo(id, ModifierBindings.GetDisplayName(rowModifier)))
        {
            if (combo)
            {
                foreach (var option in ModifierBindings.AllowedModifiers)
                {
                    var selected = option == rowModifier;
                    if (ImGui.Selectable(ModifierBindings.GetDisplayName(option), selected))
                    {
                        setModifier(option);
                        config.OnSettingChanged();
                    }

                    if (selected)
                    {
                        ImGui.SetItemDefaultFocus();
                    }
                }
            }
        }

        ImGui.SameLine();
        ImGui.TextUnformatted(QuickTransferStrings.PlusRightClick);
    }

    private void DrawLanguageCombo()
    {
        var languages = Localization.SupportedLanguages;
        var current = Array.FindIndex(languages, language => language.Code == config.Language);
        var preview = current < 0 ? QuickTransferStrings.Automatic : LanguageLabel(languages[current]);
        Widgets.ComboRow(QuickTransferStrings.Language, preview, () =>
        {
            if (ImGui.Selectable(QuickTransferStrings.Automatic, current < 0))
            {
                SetLanguage(string.Empty);
            }

            foreach (var language in languages)
            {
                // Dalamud only loads Korean / Chinese glyphs when Dalamud itself uses that language; without them the window is boxes.
                if (!CanDrawLanguage(language.Code, language.Name))
                {
                    continue;
                }

                if (ImGui.Selectable(language.Name, language.Code == config.Language))
                {
                    SetLanguage(language.Code);
                }
            }
        }, QuickTransferStrings.LanguageHelp);
    }

    private void SetLanguage(string code)
    {
        config.Language = code;
        Localization.Apply();
        config.OnSettingChanged();
    }

    private static string LanguageLabel((string Code, string Name, string EnglishName) language) =>
        CanDraw(language.Name) ? language.Name : language.EnglishName;

    private static bool CanDrawLanguage(string code, string name)
    {
        if (!CanDraw(name))
        {
            return false;
        }

        var culture = Localization.CultureFor(code);
        foreach (var key in new[] { nameof(QuickTransferStrings.Language), nameof(QuickTransferStrings.Automatic), nameof(QuickTransferStrings.Shortcuts), nameof(QuickTransferStrings.QuickTransferIntro) })
        {
            if (!CanDraw(QuickTransferStrings.ResourceManager.GetString(key, culture) ?? string.Empty))
            {
                return false;
            }
        }

        return true;
    }

    private static unsafe bool CanDraw(string text)
    {
        var font = ImGui.GetFont();
        foreach (var character in text)
        {
            if (character > 0x7F && font.FindGlyphNoFallback(character) == null)
            {
                return false;
            }
        }

        return true;
    }

    private static string QuickTransferHelp() =>
        $"{QuickTransferStrings.QuickTransferIntro}\n\n{string.Join('\n', QuickTransferTargets.Select(target => $"{target.Open}: {target.Result}"))}";

    private static void CardPair(string id, Action left, Action right)
    {
        var width = (Widgets.Available - Widgets.CardGap) / 2f;
        if (width >= 290f * ImGuiHelpers.GlobalScale)
        {
            Widgets.CardRow(id, (width, false, left), (width, false, right));
            return;
        }

        using (Widgets.Card())
        {
            left();
        }

        using (Widgets.Card())
        {
            right();
        }
    }

    private static void CardTitle(string title)
    {
        ImGui.TextColored(Theme.Colors.Accent.Heading, title);
        ImGui.Spacing();
    }

    private void ShortcutHeader(FontAwesomeIcon icon, string name, bool value, Action<bool> set, string help)
    {
        var tile = 30f * ImGuiHelpers.GlobalScale;
        var switchSize = ImGuiHelpers.ScaledVector2(34f, 20f);
        var start = ImGui.GetCursorPos();
        var right = start.X + Widgets.Available;

        Widgets.IconTile(icon, tile);
        ImGui.SetCursorPos(start + new Vector2(tile + (10f * ImGuiHelpers.GlobalScale), (tile - ImGui.GetTextLineHeight()) / 2f));
        ImGui.TextColored(Theme.Colors.Accent.Heading, name);
        var changed = ImGui.IsItemClicked();
        value ^= changed;
        Widgets.HelpMarker(help);

        ImGui.SetCursorPos(new Vector2(right - switchSize.X, start.Y + ((tile - switchSize.Y) / 2f)));
        changed |= Widgets.Switch(name, ref value);
        if (changed)
        {
            set(value);
            config.OnSettingChanged();
        }

        ImGui.SetCursorPos(start with { Y = start.Y + tile });
        ImGui.Dummy(Vector2.Zero);
    }

    private void LiveLine(bool shortcutEnabled, string text)
    {
        if (config.Enabled && shortcutEnabled)
        {
            Widgets.Highlight(string.Format(QuickTransferStrings.Culture, QuickTransferStrings.RightNow, text), Widgets.Available);
        }
    }

    private void Toggle(string label, bool value, Action<bool> set, string? help = null)
    {
        if (Widgets.SwitchRow(label, ref value, help))
        {
            set(value);
            config.OnSettingChanged();
        }
    }

    private void MouseButton(string label, bool value, Action<bool> set)
    {
        if (Widgets.ChoiceButton(label, value, value ? Theme.Colors.Accent.Bright : Theme.Colors.Muted))
        {
            set(!value);
            config.OnSettingChanged();
        }
    }

    private static void SameLineIfFits(string label)
    {
        ImGui.SameLine();
        if (Widgets.Available < ImGui.CalcTextSize(label).X + (ImGui.GetStyle().FramePadding.X * 2f))
        {
            ImGui.NewLine();
        }
    }

    private void Milliseconds(string label, int value, int max, int step, Action<int> set, string help)
    {
        if (Widgets.NumberRow($"{label} (ms)", ref value, 0, max, step, help: help))
        {
            set(value);
            config.OnSettingChanged();
        }
    }
}
