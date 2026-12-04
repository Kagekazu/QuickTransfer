using FFXIVClientStructs.FFXIV.Component.GUI;
using System.Runtime.InteropServices;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;

namespace QuickTransfer.Framework;

internal static unsafe class AtkValueHelpers
{
    public static bool IsString(AtkValueType type)
        => type is AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString;

    public static string ReadAtkValueString(AtkValue v)
    {
        if ((byte*)v.String == null)
        {
            return string.Empty;
        }

        try
        {
            return Marshal.PtrToStringUTF8(new(v.String)) ?? string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    // Returns an empty string for non-string values.
    public static string ReadStringOrEmpty(AtkValue* v)
        => v != null && IsString(v->Type) ? ReadAtkValueString(*v) : string.Empty;

    // Hides an addon without closing it, so it can still be driven via callbacks.
    public static void SetAddonAlpha(AtkUnitBase* addon, byte alpha)
    {
        if (addon == null || addon->RootNode == null)
        {
            return;
        }

        addon->RootNode->Color.A = alpha;
        addon->RootNode->Alpha_2 = alpha;
    }
}
