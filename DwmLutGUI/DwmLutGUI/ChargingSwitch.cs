using System.Windows.Forms;

namespace DwmLutGUI
{
    /// <summary>
    /// Decides when plugging in or unplugging should turn the LUT on or off.
    ///
    /// It reports changes only. Between two changes the Apply and Disable buttons work as
    /// usual, so the LUT can still be turned on by hand while on battery.
    /// </summary>
    internal sealed class ChargingSwitch
    {
        // Feeding a loose plug or a dock that is waking up straight through would reload
        // the hook on every flicker.
        private const int ReadingsToConfirm = 2;

        private bool? _pluggedIn;
        private int _differentReadings;

        /// <summary>
        /// Takes one power reading. Returns true or false once the plug has really changed
        /// (and for the first usable reading), otherwise null.
        /// </summary>
        public bool? Read(PowerLineStatus status)
        {
            if (status == PowerLineStatus.Unknown) return null;

            var pluggedIn = status == PowerLineStatus.Online;
            if (pluggedIn == _pluggedIn)
            {
                _differentReadings = 0;
                return null;
            }

            if (_pluggedIn != null && ++_differentReadings < ReadingsToConfirm) return null;

            _pluggedIn = pluggedIn;
            _differentReadings = 0;
            return pluggedIn;
        }

        /// <summary>Forgets the last state, so the next reading is reported again.</summary>
        public void Reset()
        {
            _pluggedIn = null;
            _differentReadings = 0;
        }
    }
}
