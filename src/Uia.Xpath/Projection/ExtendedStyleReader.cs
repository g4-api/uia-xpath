using System.Runtime.InteropServices;
using System.Text.Json;

using UIAutomationClient;

namespace Uia.Xpath.Projection
{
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
            var slot = Marshal.AllocCoTaskMem(IntPtr.Size);

            try
            {
                // Initialize the output before the provider can report an empty collection.
                Marshal.WriteIntPtr(slot, IntPtr.Zero);
                pattern.GetCurrentExtendedPropertiesAsArray(slot, out var count);
                var data = Marshal.ReadIntPtr(slot);

                try
                {
                    // Copy while the provider-owned BSTR values are still valid.
                    return GetEntries(data, count, options, checkLimits);
                }
                finally
                {
                    // Cancellation and conversion failures still release every returned BSTR.
                    ReleaseEntries(data, count);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(slot);
            }
        }

        private static string GetEntries(
            IntPtr data,
            int count,
            XPathResolverOptions options,
            Action checkLimits
        )
        {
            // Reject inconsistent output before attempting to dereference the array.
            if (count < 0 || count > options.MaximumPatternItems || count > 0 && data == IntPtr.Zero)
            {
                throw new InvalidOperationException("Invalid UIA style count or MaximumPatternItems exceeded.");
            }

            // Each ExtendedProperty is a pair of BSTR pointers. Preserve duplicate names in provider order.
            var values = new object[count];
            var remaining = options.MaximumTextLength;

            for (var index = 0; index < count; index++)
            {
                checkLimits();
                var offset = checked(index * 2 * IntPtr.Size);
                var name = ReadString(Marshal.ReadIntPtr(data, offset), ref remaining);
                var address = Marshal.ReadIntPtr(data, offset + IntPtr.Size);
                var value = ReadString(address, ref remaining);
                values[index] = new { Name = name, Value = value };
            }

            return JsonSerializer.Serialize(values);
        }

        private static string? ReadString(IntPtr address, ref int remaining)
        {
            if (address == IntPtr.Zero)
            {
                return null;
            }

            // A BSTR stores its byte count immediately before the first UTF-16 character.
            var length = Marshal.ReadInt32(address, -sizeof(int)) / sizeof(char);

            if (length < 0 || length > remaining)
            {
                throw new InvalidOperationException("UIA styles exceeded MaximumTextLength.");
            }

            remaining -= length;

            return Marshal.PtrToStringBSTR(address);
        }

        private static void ReleaseEntries(IntPtr data, int count)
        {
            if (data == IntPtr.Zero)
            {
                return;
            }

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

        #endregion
    }
}
