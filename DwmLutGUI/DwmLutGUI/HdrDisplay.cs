using System.Runtime.InteropServices;
using WindowsDisplayAPI.DisplayConfig;

namespace DwmLutGUI
{
    /// <summary>
    /// Asks Windows whether HDR is on for a monitor. The hook cannot tell from a frame alone:
    /// depending on the PC, HDR reaches it as 10-bit frames, the same as 10-bit SDR.
    /// </summary>
    internal static class HdrDisplay
    {
        private const uint GetAdvancedColorInfo = 9;
        private const uint AdvancedColorEnabled = 2;
        private const uint WideColorEnforced = 4;

        [StructLayout(LayoutKind.Sequential)]
        private struct AdvancedColorInfo
        {
            public uint Type;
            public int Size;
            public uint AdapterLow;
            public int AdapterHigh;
            public uint TargetId;
            public uint Flags;
            public uint ColorEncoding;
            public uint BitsPerColorChannel;
        }

        [DllImport("user32.dll")]
        private static extern int DisplayConfigGetDeviceInfo(ref AdvancedColorInfo info);

        /// <summary>
        /// Null if Windows cannot say, for example while the display mode is changing.
        /// Automatic colour management for SDR also counts as "advanced colour", but it is
        /// not HDR; Windows then reports wide colour as enforced.
        /// </summary>
        public static bool? IsOn(PathDisplayTarget target)
        {
            var info = new AdvancedColorInfo
            {
                Type = GetAdvancedColorInfo,
                Size = Marshal.SizeOf(typeof(AdvancedColorInfo)),
                AdapterLow = target.Adapter.AdapterId.LowPart,
                AdapterHigh = target.Adapter.AdapterId.HighPart,
                TargetId = target.TargetId,
            };
            if (DisplayConfigGetDeviceInfo(ref info) != 0) return null;

            return (info.Flags & (AdvancedColorEnabled | WideColorEnforced)) == AdvancedColorEnabled;
        }
    }
}
