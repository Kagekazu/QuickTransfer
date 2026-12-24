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

    private static readonly Shortcut[] Shortcuts = Enum.GetValues<Shortcut>();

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
    private Shortcut selected = Shortcut.QuickTransfer;

    // Follows the open window until a block is clicked.
    private int? selectedRow;

    public PluginUI(Configuration config)
        : base($"QuickTransfer v{Svc.PluginInterface.Manifest.AssemblyVersion}###{WindowId}")
    {
        this.config = config;
        Theme.Choice = config.SelectedTheme;

        SizeCondition = ImGuiCond.FirstUseEver;
        Size = new Vector2(700, 660);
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
        selectedRow = null;
        config.PersistIfDirty();
        base.OnClose();
    }

    protected override void DrawContent() => DrawWindow(OpenWindows.Current());

    private void DrawWindow(OpenWindows open)
    {
        DrawStatus(open);
        ImGui.Spacing();
        DrawGrid(open);
        ImGui.Spacing();
        DrawDetails(open);
        ImGui.Spacing();
        DrawGeneral();
        DrawAdvanced();
    }

    private void DrawStatus(OpenWindows open)
    {
        var start = ImGui.GetCursorPos();
        var switchWidth = ImGui.CalcTextSize(QuickTransferStrings.Enabled).X + ImGui.GetStyle().ItemSpacing.X + (34f * ImGuiHelpers.GlobalScale);
        var dots = start.X + Widgets.Available - Widgets.ThemeDotsWidth;
        ImGui.SetCursorPos(new Vector2(dots, start.Y + (5f * ImGuiHelpers.GlobalScale)));
        if (Widgets.ThemeDots(choice => choice == ThemeChoice.Dalamud ? QuickTransferStrings.DalamudThemeTooltip : string.Format(QuickTransferStrings.ThemeTooltip, choice)))
        {
            config.SelectedTheme = Theme.Choice;
            config.OnSettingChanged();
        }

        var right = dots - (ImGui.GetStyle().ItemSpacing.X * 2f) - switchWidth;
        ImGui.SetCursorPos(new Vector2(right, start.Y + (4f * ImGuiHelpers.GlobalScale)));
        ImGui.TextUnformatted(QuickTransferStrings.Enabled);
        var toggled = ImGui.IsItemClicked();
        ImGui.SameLine();
        ImGui.SetCursorPosY(start.Y + (2f * ImGuiHelpers.GlobalScale));
        var enabled = config.Enabled;
        toggled |= Widgets.Switch("##enabled", ref enabled);
        if (toggled)
        {
            config.Enabled = !config.Enabled;
            config.OnSettingChanged();
        }

        var bottom = ImGui.GetCursorPos();

        ImGui.SetCursorPos(start with { Y = start.Y + (4f * ImGuiHelpers.GlobalScale) });
        ImGui.PushTextWrapPos(right - ImGui.GetStyle().ItemSpacing.X);
        if (config.Enabled)
        {
            var row = ShortcutGrid.RowOf(open);
            ImGui.TextColored(Theme.Colors.Muted, QuickTransferStrings.OpenNow);
            ImGui.SameLine();
            ImGui.TextUnformatted(row == ShortcutGrid.Rows.Length - 1 ? QuickTransferStrings.NothingOpen : ShortcutGrid.RowNames[row]);
        }
        else
        {
            ImGui.TextColored(Theme.Warning, QuickTransferStrings.EnabledHelp);
        }

        ImGui.PopTextWrapPos();
        ImGui.SetCursorPos(bottom with { Y = Math.Max(bottom.Y, ImGui.GetCursorPosY()) });

        if (ModifierBindings.HasModifierConflict(config, out var conflict))
        {
            ImGui.PushTextWrapPos();
            ImGui.TextColored(Theme.Warning, $"{conflict} {QuickTransferStrings.ConflictPriority}");
            ImGui.PopTextWrapPos();
        }
    }

    private void DrawGrid(OpenWindows open)
    {
        var current = ShortcutGrid.RowOf(open);
        var shown = selectedRow ?? current;
        var names = ShortcutGrid.RowNames;

        // The open row shows what a click does right now, also when more than one of these windows is open.
        var cells = ShortcutGrid.Rows
            .Select((row, index) => Shortcuts.Select(shortcut => ShortcutGrid.Describe(shortcut, config, index == current ? open : row)).ToArray())
            .ToArray();
        var cellWidth = cells.SelectMany(row => row).Max(text => ImGui.CalcTextSize(text).X) + (16f * ImGuiHelpers.GlobalScale);

        Widgets.BlockGrid("##shortcuts", names.Max(name => ImGui.CalcTextSize(name).X), [.. Shortcuts.Select(KeyName)], names.Length, (row, height) =>
        {
            var active = config.Enabled && row == current;
            ImGui.SetCursorPosY(ImGui.GetCursorPosY() + ((height - ImGui.GetTextLineHeight()) / 2f));
            ImGui.TextColored(active || row == shown ? Theme.Colors.Accent.Main : Theme.Colors.Muted, names[row]);
            for (var column = 0; column < Shortcuts.Length; column++)
            {
                ImGui.TableNextColumn();
                var text = cells[row][column];
                Vector4? color = active && text.Length > 0 ? Theme.Colors.Accent.Main : null;
                if (Widgets.Block($"##{column}", text, height, color, selected: row == shown && Shortcuts[column] == selected))
                {
                    selectedRow = row;
                    selected = Shortcuts[column];
                }
            }
        }, selectedColumn: Array.IndexOf(Shortcuts, selected), minColumnWidth: cellWidth);
    }

    private string KeyName(Shortcut shortcut)
    {
        if (shortcut != Shortcut.Sort)
        {
            return $"{ModifierBindings.GetDisplayName(KeyOf(shortcut))}\n{QuickTransferStrings.PlusRightClick}";
        }

        List<string> buttons = [];
        if (config.MiddleClickUseMButton)
        {
            buttons.Add(QuickTransferStrings.MiddleButton);
        }

        if (config.MiddleClickUseXButton1)
        {
            buttons.Add(QuickTransferStrings.Mouse4);
        }

        if (config.MiddleClickUseXButton2)
        {
            buttons.Add(QuickTransferStrings.Mouse5);
        }

        return string.Join('\n', buttons);
    }

    private VirtualKey KeyOf(Shortcut shortcut) => shortcut switch
    {
        Shortcut.QuickTransfer => config.ShiftActionModifier,
        Shortcut.Armoury => config.CtrlActionModifier,
        _ => config.AltActionModifier
    };

    private void SetKey(Shortcut shortcut, VirtualKey key)
    {
        switch (shortcut)
        {
            case Shortcut.QuickTransfer:
                config.ShiftActionModifier = key;
                break;
            case Shortcut.Armoury:
                config.CtrlActionModifier = key;
                break;
            default:
                config.AltActionModifier = key;
                break;
        }

        config.OnSettingChanged();
    }

    private void DrawDetails(OpenWindows open)
    {
        var current = ShortcutGrid.RowOf(open);
        var row = selectedRow ?? current;
        var windows = row == current ? open : ShortcutGrid.Rows[row];

        using var card = Widgets.Card();
        switch (selected)
        {
            case Shortcut.QuickTransfer:
                DetailsHeader(QuickTransferStrings.QuickTransfer, ContextMenuHandler.DescribeQuickTransfer(config, windows), QuickTransferHelp());
                Check(QuickTransferStrings.Enabled, config.EnableShiftQuickTransfer, v => config.EnableShiftQuickTransfer = v);
                using (ImRaii.Disabled(!config.EnableShiftQuickTransfer))
                {
                    Check(QuickTransferStrings.SellToVendors, config.EnableVendorQuickSell, v => config.EnableVendorQuickSell = v);
                    Check(
                        QuickTransferStrings.LeaveRetainerMarketAlone,
                        config.YieldQuickTransferOnRetainerSellList,
                        v => config.YieldQuickTransferOnRetainerSellList = v,
                        QuickTransferStrings.LeaveRetainerMarketAloneHelp);
                }

                DrawChestOption(QuickTransferStrings.DepositEmptyFirst, config.CompanyChestDepositEmptySlotsFirst, v => config.CompanyChestDepositEmptySlotsFirst = v, QuickTransferStrings.DepositEmptyFirstHelp);
                break;
            case Shortcut.Armoury:
                DetailsHeader(QuickTransferStrings.ArmouryInOut, ContextMenuHandler.DescribeArmoury(windows), QuickTransferStrings.ArmouryHelp);
                Check(QuickTransferStrings.Enabled, config.EnableCtrlArmoury, v => config.EnableCtrlArmoury = v);
                break;
            case Shortcut.Split:
                DetailsHeader(QuickTransferStrings.SplitStack, QuickTransferStrings.SplitHelp);
                Check(QuickTransferStrings.Enabled, config.EnableAltSplit, v => config.EnableAltSplit = v);

                // Also fills the prompts of FC chest moves, so it stays available with splitting off.
                Check(QuickTransferStrings.FillQuantity, config.AutoConfirmCompanyChestQuantity, v => config.AutoConfirmCompanyChestQuantity = v, QuickTransferStrings.FillQuantityHelp);
                break;
            default:
                DetailsHeader(QuickTransferStrings.SortUnderCursor, QuickTransferStrings.SortHelp);
                Check(QuickTransferStrings.Enabled, config.EnableMiddleClickSort, v => config.EnableMiddleClickSort = v);
                using (ImRaii.Disabled(!config.EnableMiddleClickSort))
                {
                    Check(QuickTransferStrings.MiddleButton, config.MiddleClickUseMButton, v => config.MiddleClickUseMButton = v);
                    Check(QuickTransferStrings.Mouse4, config.MiddleClickUseXButton1, v => config.MiddleClickUseXButton1 = v);
                    Check(QuickTransferStrings.Mouse5, config.MiddleClickUseXButton2, v => config.MiddleClickUseXButton2 = v);
                    DrawChestOption(QuickTransferStrings.FcTidy, config.EnableCompanyChestMiddleClickOrganize, v => config.EnableCompanyChestMiddleClickOrganize = v, QuickTransferStrings.FcTidyHelp);
                }

                break;
        }
    }

    private void DetailsHeader(string title, string description, string? help = null)
    {
        var start = ImGui.GetCursorPos();
        var right = start.X + Widgets.Available;
        if (selected != Shortcut.Sort)
        {
            var width = ImGui.CalcTextSize(QuickTransferStrings.ChangeKey).X + (ImGui.GetStyle().FramePadding.X * 2f);
            right -= width;
            ImGui.SetCursorPosX(right);
            if (ImGui.Button(QuickTransferStrings.ChangeKey))
            {
                ImGui.OpenPopup("##keys");
            }

            DrawKeyPopup();
            ImGui.SetCursorPos(start);
        }

        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(Theme.Colors.Accent.Heading, title);
        Widgets.HelpMarker(help);
        ImGui.PushTextWrapPos(right - ImGui.GetStyle().ItemSpacing.X);
        ImGui.TextColored(Theme.Colors.Muted, description);
        ImGui.PopTextWrapPos();
        ImGui.Spacing();
    }

    private void DrawKeyPopup()
    {
        using var popup = ImRaii.Popup("##keys");
        if (!popup)
        {
            return;
        }

        foreach (var key in ModifierBindings.AllowedModifiers)
        {
            if (ImGui.Selectable(ModifierBindings.GetDisplayName(key), key == KeyOf(selected)))
            {
                SetKey(selected, key);
            }
        }
    }

    private void DrawChestOption(string label, bool value, Action<bool> set, string help)
    {
        Check(QuickTransferStrings.EnableFcHelpers, config.EnableCompanyChest, v => config.EnableCompanyChest = v, QuickTransferStrings.EnableFcHelpersHelp);
        using var indent = ImRaii.PushIndent(26f * ImGuiHelpers.GlobalScale, false);
        using var disabled = ImRaii.Disabled(!config.EnableCompanyChest);
        Check(label, value, set, help);
    }

    private void DrawGeneral()
    {
        if (!ImGui.CollapsingHeader($"{QuickTransferStrings.General}###General"))
        {
            return;
        }

        using var card = Widgets.Card();
        DrawLanguageCombo();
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

        var debug = config.DebugMode;
        if (Widgets.SwitchRow(QuickTransferStrings.DebugLog, ref debug))
        {
            config.DebugMode = debug;
            config.OnSettingChanged();
        }

        if (debug)
        {
            ImGui.TextColored(Theme.Warning, QuickTransferStrings.DebugLogWarning);
        }

        if (ImGui.Button(QuickTransferStrings.ResetShortcuts))
        {
            config.ResetKeybindingsToDefaults();
            config.OnSettingChanged();
        }

        Widgets.HelpMarker(QuickTransferStrings.ResetShortcutsHelp);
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

    private void Check(string label, bool value, Action<bool> set, string? help = null)
    {
        if (Widgets.Check(label, ref value, help))
        {
            set(value);
            config.OnSettingChanged();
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
