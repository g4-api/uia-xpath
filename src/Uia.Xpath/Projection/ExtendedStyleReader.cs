using System.Runtime.InteropServices;
using System.Text.Json;

using UIAutomationClient;

namespace Uia.Xpath.Projection;

/// <summary>
/// Copies the UIA ExtendedProperty array into ordered JSON entries and releases its COM allocations.
/// </summary>
internal static class ExtendedStyleReader
{
    #region *** Methods      ***

    // The interop assembly exposes ExtendedProperty** as IntPtr, so provide a pointer-sized output slot.
    internal static string Read(
        IUIAutomationStylesPattern pattern,
        XPathResolverOptions options,
        Action checkLimits
    )
    {
        // The native method writes the address of its array into this slot.
        var slot = Marshal.AllocCoTaskMem(IntPtr.Size);

        // Free the output slot even when the provider call fails.
        try
        {
            // Initialize the output before the provider can report an empty collection.
            Marshal.WriteIntPtr(slot, IntPtr.Zero);
            pattern.GetCurrentExtendedPropertiesAsArray(slot, out var count);
            var styles = new StyleArray(Data: Marshal.ReadIntPtr(slot), count);

            // The provider transfers ownership of the array, so release it on every path.
            try
            {
                // Copy while the provider-owned BSTR values are still valid.
                return GetEntries(styles, options, checkLimits);
            }
            finally
            {
                // Cancellation and conversion failures still release every returned BSTR.
                ClearEntries(styles);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(slot);
        }
    }

    private static void ClearEntries(StyleArray styles)
    {
        // Read both values once because the pointer is invalid after the last call.
        var (data, count) = styles;

        // An empty result has no outer array to free.
        if (data == IntPtr.Zero)
        {
            return;
        }

        // Free the outer array even when an entry offset overflows.
        try
        {
            // Release both strings in every entry, including those beyond the configured read budget.
            for (var index = 0; index < count; index++)
            {
                var offset = checked(index * 2 * IntPtr.Size);
                Marshal.FreeBSTR(Marshal.ReadIntPtr(data, offset));
                Marshal.FreeBSTR(Marshal.ReadIntPtr(data, offset + IntPtr.Size));
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(data);
        }
    }

    private static string GetEntries(
        StyleArray styles,
        XPathResolverOptions options,
        Action checkLimits
    )
    {
        // Reject inconsistent output before attempting to dereference the array.
        var (data, count) = styles;
        var isCountInvalid = count < 0 || count > options.MaximumPatternItems;
        var isArrayMissing = count > 0 && data == IntPtr.Zero;

        // Report both faults alike because neither leaves a readable array.
        if (isCountInvalid || isArrayMissing)
        {
            throw new InvalidOperationException("Invalid UIA style count or MaximumPatternItems exceeded.");
        }

        // Each ExtendedProperty is a pair of BSTR pointers. Preserve duplicate names in provider order.
        var values = new object[count];
        var remaining = options.MaximumTextLength;

        // Copy entries in provider order and charge each string against one shared budget.
        for (var index = 0; index < count; index++)
        {
            checkLimits();
            var offset = checked(index * 2 * IntPtr.Size);
            var name = ReadString(Marshal.ReadIntPtr(data, offset), ref remaining);
            var address = Marshal.ReadIntPtr(data, offset + IntPtr.Size);
            var value = ReadString(address, ref remaining);
            values[index] = new
            {
                Name = name,
                Value = value
            };
        }

        // The JSON text no longer depends on native memory.
        return JsonSerializer.Serialize(values);
    }

    private static string? ReadString(IntPtr address, ref int remaining)
    {
        // A null pointer is an absent string, which JSON reports as null.
        if (address == IntPtr.Zero)
        {
            return null;
        }

        // A BSTR stores its byte count immediately before the first UTF-16 character.
        var length = Marshal.ReadInt32(address, -sizeof(int)) / sizeof(char);

        // Check the length before copying so a damaged header cannot trigger a huge read.
        if (length < 0 || length > remaining)
        {
            throw new InvalidOperationException("UIA styles exceeded MaximumTextLength.");
        }

        // Charge the string before the copy so later entries see the reduced budget.
        remaining -= length;

        // Copy the characters while the provider's allocation is still alive.
        return Marshal.PtrToStringBSTR(address);
    }

    #endregion

    #region *** Nested Types ***

    // Keeps the native array address together with the number of entries the provider reported.
    private readonly record struct StyleArray(IntPtr Data, int Count);

    #endregion
}
