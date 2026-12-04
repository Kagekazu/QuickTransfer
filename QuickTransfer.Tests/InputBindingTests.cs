using Dalamud.Game.ClientState.Keys;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using QuickTransfer.Framework;
using Xunit;

namespace QuickTransfer.Tests;

public class InputBindingTests
{
    private static Configuration Config(bool m = true, bool x1 = false, bool x2 = false)
        => new() { MiddleClickUseMButton = m, MiddleClickUseXButton1 = x1, MiddleClickUseXButton2 = x2 };

    [Fact]
    public void SortClick_NeedsAnEnabledButtonPressedThisFrame()
    {
        Assert.True(ModifierBindings.IsSortClick(Config(), MouseButtonFlags.MBUTTON));
        Assert.True(ModifierBindings.IsSortClick(Config(x1: true), MouseButtonFlags.LBUTTON | MouseButtonFlags.XBUTTON1));
        Assert.False(ModifierBindings.IsSortClick(Config(), MouseButtonFlags.XBUTTON1 | MouseButtonFlags.XBUTTON2));
        Assert.False(ModifierBindings.IsSortClick(Config(x1: true), MouseButtonFlags.LBUTTON));
    }

    [Fact]
    public void SortClick_OffWhenSortingIsDisabled()
        => Assert.False(ModifierBindings.IsSortClick(new() { EnableMiddleClickSort = false }, MouseButtonFlags.MBUTTON));

    [Fact]
    public void ModifierConflict_IsReportedOnlyForEnabledActions()
    {
        var config = new Configuration { CtrlActionModifier = VirtualKey.SHIFT };
        Assert.True(ModifierBindings.HasModifierConflict(config, out var conflict));
        Assert.Contains("Shift", conflict);

        config.EnableCtrlArmoury = false;
        Assert.False(ModifierBindings.HasModifierConflict(config, out _));
    }

    [Fact]
    public void Sanitize_FixesUnknownModifiersAndClampsTimings()
    {
        var config = new Configuration
        {
            AltActionModifier = VirtualKey.F1,
            ModifierLatchMs = 9000
        };

        config.SanitizeKeybindings();

        Assert.Equal(VirtualKey.SHIFT, config.AltActionModifier);
        Assert.Equal(500, config.ModifierLatchMs);
    }

    [Fact]
    public void NewConfiguration_IsAtCurrentVersion()
        => Assert.Equal(Configuration.CurrentVersion, new Configuration().Version);
}
