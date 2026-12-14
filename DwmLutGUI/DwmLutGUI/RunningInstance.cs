using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace DwmLutGUI
{
    /// <summary>
    /// Keeps the running program reachable. At log-on it can start before the taskbar, and
    /// its icon is then added only when Windows announces the taskbar. Windows does not
    /// deliver that message to a program that runs as administrator unless it is allowed, and
    /// allows it by itself only once the icon has been added.
    /// </summary>
    internal static class RunningInstance
    {
        private const string ShowEventName = @"Local\DwmLutGUI.ShowWindow";
        private const uint AddToFilter = 1;
        private const int AnyProcess = -1;

        private static EventWaitHandle _showEvent;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ChangeWindowMessageFilter(uint message, uint action);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(int processId);

        /// <summary>Lets NotifyIcon add its icon again when the taskbar appears.</summary>
        public static bool AllowTaskbarMessage()
        {
            return ChangeWindowMessageFilter(RegisterWindowMessage("TaskbarCreated"), AddToFilter);
        }

        /// <summary>Calls back on a background thread when the program is started again.</summary>
        public static void WhenStartedAgain(Action show)
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
            ThreadPool.RegisterWaitForSingleObject(_showEvent, (state, timedOut) => show(), null,
                Timeout.Infinite, false);
        }

        /// <summary>Asks the running program to show its window. False if it cannot.</summary>
        public static bool ShowWindow()
        {
            if (!EventWaitHandle.TryOpenExisting(ShowEventName, out var showEvent)) return false;

            using (showEvent)
            {
                AllowSetForegroundWindow(AnyProcess);
                return showEvent.Set();
            }
        }
    }
}
