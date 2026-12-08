using Dalamud.Game.ClientState.Keys;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Windowing;
using System.Diagnostics;
using System.Numerics;
namespace QuickTransfer;

public class PluginUI : Window
{
    private const string WindowId = "QuickTransfer";
    private const float MinControlColumn = 230f;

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
    private float controlColumn = MinControlColumn;

    public PluginUI(Configuration config)
        : base($"QuickTransfer v{Svc.PluginInterface.Manifest.AssemblyVersion}###{WindowId}", ImGuiWindowFlags.AlwaysAutoResize)
    {
        this.config = config;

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

    public override void PreDraw() => QuickTransferTheme.Push();

    public override void PostDraw()
    {
        QuickTransferTheme.Pop();
        base.PostDraw();
    }

    public override void Draw()
    {
        controlColumn = ControlColumnFor();
        Toggle(QuickTransferStrings.Enabled, config.Enabled, v => config.Enabled = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.EnabledHelp);

        ImGui.TextUnformatted(QuickTransferStrings.Language);
        ImGui.SameLine(controlColumn);
        DrawLanguageCombo();

        if (ModifierBindings.HasModifierConflict(config, out var conflict))
        {
            ImGui.TextColored(WarningColor, $"{conflict} {QuickTransferStrings.ConflictPriority}");
        }

        ImGui.Spacing();
        DrawShortcuts();
        DrawCompanyChest();
        DrawAdvanced();
    }

    private void DrawShortcuts()
    {
        if (!ImGui.CollapsingHeader($"{QuickTransferStrings.Shortcuts}###Shortcuts", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        var open = OpenWindows.Current();

        DrawModifierRow(
            QuickTransferStrings.QuickTransfer,
            config.EnableShiftQuickTransfer,
            config.ShiftActionModifier,
            v => config.EnableShiftQuickTransfer = v,
            v => config.ShiftActionModifier = v);
        QuickTransferHelp();
        Indent(config.EnableShiftQuickTransfer, () =>
        {
            LiveLine(ContextMenuHandler.DescribeQuickTransfer(config, open));

            Toggle(QuickTransferStrings.SellToVendors, config.EnableVendorQuickSell, v => config.EnableVendorQuickSell = v);
            Toggle(QuickTransferStrings.LeaveRetainerMarketAlone, config.YieldQuickTransferOnRetainerSellList, v => config.YieldQuickTransferOnRetainerSellList = v);
            ImGuiComponents.HelpMarker(QuickTransferStrings.LeaveRetainerMarketAloneHelp);
        });

        DrawModifierRow(
            QuickTransferStrings.ArmouryInOut,
            config.EnableCtrlArmoury,
            config.CtrlActionModifier,
            v => config.EnableCtrlArmoury = v,
            v => config.CtrlActionModifier = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.ArmouryHelp);
        Indent(config.EnableCtrlArmoury, () => LiveLine(ContextMenuHandler.DescribeArmoury(open)));

        DrawModifierRow(
            QuickTransferStrings.SplitStack,
            config.EnableAltSplit,
            config.AltActionModifier,
            v => config.EnableAltSplit = v,
            v => config.AltActionModifier = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.SplitHelp);

        Toggle(QuickTransferStrings.SortUnderCursor, config.EnableMiddleClickSort, v => config.EnableMiddleClickSort = v);
        ImGui.SameLine(controlColumn);
        using (ImRaii.Disabled(!config.EnableMiddleClickSort))
        {
            Toggle(QuickTransferStrings.MiddleButton, config.MiddleClickUseMButton, v => config.MiddleClickUseMButton = v);
            ImGui.SameLine();
            Toggle(QuickTransferStrings.Mouse4, config.MiddleClickUseXButton1, v => config.MiddleClickUseXButton1 = v);
            ImGui.SameLine();
            Toggle(QuickTransferStrings.Mouse5, config.MiddleClickUseXButton2, v => config.MiddleClickUseXButton2 = v);
        }

        ImGuiComponents.HelpMarker(QuickTransferStrings.SortHelp);
        Indent(config.EnableMiddleClickSort, () =>
        {
            using (ImRaii.Disabled(!config.EnableCompanyChest))
            {
                Toggle(QuickTransferStrings.FcTidy, config.EnableCompanyChestMiddleClickOrganize, v => config.EnableCompanyChestMiddleClickOrganize = v);
            }

            ImGuiComponents.HelpMarker(QuickTransferStrings.FcTidyHelp);
        });

        ImGui.Spacing();
        ImGui.Spacing();
        Toggle(QuickTransferStrings.FillQuantity, config.AutoConfirmCompanyChestQuantity, v => config.AutoConfirmCompanyChestQuantity = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.FillQuantityHelp);
        ImGui.Spacing();
    }

    private void DrawCompanyChest()
    {
        if (!ImGui.CollapsingHeader($"{QuickTransferStrings.FcChest}###FcChest", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        Toggle(QuickTransferStrings.EnableFcHelpers, config.EnableCompanyChest, v => config.EnableCompanyChest = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.EnableFcHelpersHelp);

        using (ImRaii.Disabled(!config.EnableCompanyChest))
        {
            Toggle(QuickTransferStrings.DepositEmptyFirst, config.CompanyChestDepositEmptySlotsFirst, v => config.CompanyChestDepositEmptySlotsFirst = v);
            ImGuiComponents.HelpMarker(QuickTransferStrings.DepositEmptyFirstHelp);
        }

        ImGui.Spacing();
    }

    private void DrawAdvanced()
    {
        if (!ImGui.CollapsingHeader($"{QuickTransferStrings.Advanced}###Advanced"))
        {
            return;
        }

        Slider(QuickTransferStrings.ModifierLatch, "##ModifierLatchMs", config.ModifierLatchMs, 0, 500, v => config.ModifierLatchMs = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.ModifierLatchHelp);

        Slider(QuickTransferStrings.TransferCooldown, "##TransferCooldownMs", config.TransferCooldownMs, 0, 1000, v => config.TransferCooldownMs = v);
        ImGuiComponents.HelpMarker(QuickTransferStrings.TransferCooldownHelp);

        Toggle(QuickTransferStrings.DebugLog, config.DebugMode, v => config.DebugMode = v);
        if (config.DebugMode)
        {
            ImGui.SameLine();
            ImGui.TextColored(WarningColor, QuickTransferStrings.DebugLogWarning);
        }

        if (ImGui.Button(QuickTransferStrings.ResetShortcuts))
        {
            config.ResetKeybindingsToDefaults();
            config.OnSettingChanged();
        }

        ImGuiComponents.HelpMarker(QuickTransferStrings.ResetShortcutsHelp);
    }

    private void DrawModifierRow(
        string label,
        bool enabled,
        VirtualKey modifier,
        Action<bool> setEnabled,
        Action<VirtualKey> setModifier)
    {
        Toggle(label, enabled, setEnabled);
        ImGui.SameLine(controlColumn);
        using (ImRaii.Disabled(!enabled))
        {
            ImGui.SetNextItemWidth(100);
            if (DrawModifierCombo($"##{label}Modifier", modifier, setModifier))
            {
                config.OnSettingChanged();
            }

            ImGui.SameLine();
            ImGui.TextUnformatted(QuickTransferStrings.PlusRightClick);
        }
    }

    private bool DrawModifierCombo(string id, VirtualKey modifier, Action<VirtualKey> setModifier)
    {
        var rowModifier = ModifierBindings.SanitizeModifier(modifier);
        if (rowModifier != modifier)
        {
            setModifier(rowModifier);
            config.OnSettingChanged();
        }

        var changed = false;
        using var combo = ImRaii.Combo(id, ModifierBindings.GetDisplayName(rowModifier));
        if (!combo)
        {
            return false;
        }

        foreach (var option in ModifierBindings.AllowedModifiers)
        {
            var selected = option == rowModifier;
            if (ImGui.Selectable(ModifierBindings.GetDisplayName(option), selected))
            {
                setModifier(option);
                changed = true;
            }

            if (selected)
            {
                ImGui.SetItemDefaultFocus();
            }
        }

        return changed;
    }

    private void DrawLanguageCombo()
    {
        var languages = Localization.SupportedLanguages;
        var current = Array.FindIndex(languages, language => language.Code == config.Language);
        ImGui.SetNextItemWidth(180);
        using var combo = ImRaii.Combo("##Language", current < 0 ? QuickTransferStrings.Automatic : LanguageLabel(languages[current]));
        if (!combo)
        {
            return;
        }

        if (ImGui.Selectable(QuickTransferStrings.Automatic, current < 0))
        {
            SetLanguage(string.Empty);
        }

        foreach (var language in languages)
        {
            // Dalamud only loads Korean / Chinese glyphs when Dalamud itself uses that language; without them the window is boxes.
            var drawable = CanDrawLanguage(language.Code, language.Name);
            if (ImGui.Selectable(LanguageLabel(language), language.Code == config.Language, drawable ? ImGuiSelectableFlags.None : ImGuiSelectableFlags.Disabled))
            {
                SetLanguage(language.Code);
            }

            if (!drawable && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            {
                ImGui.SetTooltip(string.Format(QuickTransferStrings.Culture, QuickTransferStrings.SetDalamudLanguageTo, language.EnglishName));
            }
        }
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

    private static float ControlColumnFor()
    {
        var style = ImGui.GetStyle();
        var checkbox = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X;
        var widest = Math.Max(
            new[] { QuickTransferStrings.QuickTransfer, QuickTransferStrings.ArmouryInOut, QuickTransferStrings.SplitStack, QuickTransferStrings.SortUnderCursor }.Max(l => ImGui.CalcTextSize(l).X) + checkbox,
            new[] { QuickTransferStrings.ModifierLatch, QuickTransferStrings.TransferCooldown, QuickTransferStrings.Language }.Max(l => ImGui.CalcTextSize(l).X));
        return Math.Max(MinControlColumn, widest + (style.ItemSpacing.X * 2));
    }

    private static void QuickTransferHelp()
    {
        ImGui.SameLine();
        using (ImRaii.PushFont(UiBuilder.IconFont))
        {
            ImGui.TextDisabled(FontAwesomeIcon.InfoCircle.ToIconString());
        }

        if (!ImGui.IsItemHovered())
        {
            return;
        }

        using var tooltip = ImRaii.Tooltip();
        ImGui.TextUnformatted(QuickTransferStrings.QuickTransferIntro);
        using var table = ImRaii.Table("QuickTransferTargets", 2, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg);
        if (!table)
        {
            return;
        }

        ImGui.TableSetupColumn(QuickTransferStrings.TableOpen);
        ImGui.TableSetupColumn(QuickTransferStrings.QuickTransfer);
        ImGui.TableHeadersRow();
        foreach (var (window, result) in QuickTransferTargets)
        {
            ImGui.TableNextRow();
            ImGui.TableSetColumnIndex(0);
            ImGui.TextColored(QuickTransferTheme.Heading, window);
            ImGui.TableSetColumnIndex(1);
            ImGui.TextUnformatted(result);
        }
    }

    private void LiveLine(string text)
    {
        if (config.Enabled)
        {
            ImGui.TextColored(QuickTransferTheme.Slate, string.Format(QuickTransferStrings.Culture, QuickTransferStrings.RightNow, text));
        }
    }

    private void Toggle(string label, bool value, Action<bool> set)
    {
        if (ImGui.Checkbox(label, ref value))
        {
            set(value);
            config.OnSettingChanged();
        }
    }

    private void Slider(string label, string id, int value, int min, int max, Action<int> set)
    {
        ImGui.TextUnformatted(label);
        ImGui.SameLine(controlColumn);
        ImGui.SetNextItemWidth(180);
        if (ImGui.SliderInt(id, ref value, min, max, "%d ms"))
        {
            set(value);
            config.OnSettingChanged();
        }
    }

    private static void Indent(bool enabled, Action draw)
    {
        ImGui.Indent(20);
        using (ImRaii.Disabled(!enabled))
        {
            draw();
        }

        ImGui.Unindent(20);
    }
}
