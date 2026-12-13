using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Win32;

namespace DwmLutGUI
{
    /// <summary>
    /// Keeps fullscreen games on the DWM path, which is the only place the LUT exists.
    ///
    /// Windows normally runs an "exclusive fullscreen" game through DWM (fullscreen
    /// optimizations). The per-program "Disable fullscreen optimizations" checkbox turns
    /// that off: the game then owns the display, DWM stops drawing and the LUT is skipped.
    /// This clears that checkbox and can put it back. It only edits the current user's
    /// compatibility settings. It never opens or changes the game itself.
    /// </summary>
    internal static class FullscreenGames
    {
        private const string LayersKeyPath =
            @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

        private const string DisableOptimizationsFlag = "DISABLEDXMAXIMIZEDWINDOWEDMODE";

        // A value that starts with this marker was written by the Compatibility tab. On
        // its own it means "no settings", so the value can be removed.
        private const string UserSetMarker = "~";

        /// <summary>Returns the programs that were changed, so they can be restored.</summary>
        public static List<string> RouteThroughDwm()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(LayersKeyPath, true))
            {
                return key == null ? new List<string>() : RouteThroughDwm(key);
            }
        }

        public static void Restore(IEnumerable<string> programs)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(LayersKeyPath))
            {
                Restore(key, programs);
            }
        }

        internal static List<string> RouteThroughDwm(RegistryKey layers)
        {
            var changed = new List<string>();

            foreach (var program in layers.GetValueNames())
            {
                var flags = ReadFlags(layers, program);
                if (flags.RemoveAll(IsDisableOptimizations) == 0) continue;

                if (flags.All(x => x == UserSetMarker))
                {
                    layers.DeleteValue(program);
                }
                else
                {
                    layers.SetValue(program, string.Join(" ", flags), RegistryValueKind.String);
                }

                changed.Add(program);
            }

            return changed;
        }

        internal static void Restore(RegistryKey layers, IEnumerable<string> programs)
        {
            foreach (var program in programs)
            {
                var flags = ReadFlags(layers, program);
                if (flags.Any(IsDisableOptimizations)) continue;

                if (flags.Count == 0) flags.Add(UserSetMarker);
                flags.Insert(flags[0] == UserSetMarker ? 1 : 0, DisableOptimizationsFlag);
                layers.SetValue(program, string.Join(" ", flags), RegistryValueKind.String);
            }
        }

        private static List<string> ReadFlags(RegistryKey layers, string program)
        {
            var value = layers.GetValue(program) as string ?? "";
            return value.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        private static bool IsDisableOptimizations(string flag)
        {
            return flag.Equals(DisableOptimizationsFlag, StringComparison.OrdinalIgnoreCase);
        }
    }
}
