using System;
using System.IO;
using System.Runtime.InteropServices;

namespace DwmLutGUI
{
    /// <summary>
    /// The log-on task created by <c>MainWindow.SetAutostart</c>.
    ///
    /// schtasks gives a new task the Windows defaults and has no switches to change them:
    /// run at below normal priority, do not start on battery, end the program when the
    /// charger is unplugged, and end it after three days. The first makes the LUT wait for
    /// every other program that loads at log-on. The others would kill the program without
    /// turning the LUT off, and then nothing is left to notice the charger again.
    /// </summary>
    internal static class AutostartTask
    {
        public const string Name = "DwmLutGUI_Autostart";

        private const int UpdateExisting = 4;
        private const int AboveNormalPriority = 3;
        private const string NoTimeLimit = "PT0S";

        /// <summary>
        /// Raises the task's priority and, if asked to, lets it run on battery. Does nothing
        /// if there is no task.
        /// </summary>
        public static void Update(bool runOnBattery)
        {
            Update(Name, runOnBattery);
        }

        internal static void Update(string name, bool runOnBattery)
        {
            dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", true));
            try
            {
                service.Connect();
                dynamic folder = service.GetFolder("\\");

                dynamic task;
                try
                {
                    task = folder.GetTask(name);
                }
                catch (FileNotFoundException)
                {
                    return;
                }

                dynamic definition = task.Definition;
                dynamic settings = definition.Settings;
                var batteryReady = !runOnBattery ||
                                   !settings.DisallowStartIfOnBatteries && !settings.StopIfGoingOnBatteries;
                if (batteryReady && settings.Priority == AboveNormalPriority &&
                    settings.ExecutionTimeLimit == NoTimeLimit)
                {
                    return;
                }

                settings.Priority = AboveNormalPriority;
                settings.ExecutionTimeLimit = NoTimeLimit;
                if (runOnBattery)
                {
                    settings.DisallowStartIfOnBatteries = false;
                    settings.StopIfGoingOnBatteries = false;
                }

                folder.RegisterTaskDefinition(name, definition, UpdateExisting, null, null,
                    definition.Principal.LogonType);
            }
            finally
            {
                Marshal.FinalReleaseComObject(service);
            }
        }
    }
}
