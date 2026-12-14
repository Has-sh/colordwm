using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using System.Windows.Input;
using System.Xml;
using System.Xml.Linq;

namespace DwmLutGUI
{
    internal class MainViewModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        /// <summary>Asks for the LUT to be turned on (true) or off because of the charger.</summary>
        public event Action<bool> ChargingChanged;

        private string _activeText;
        private MonitorData _selectedMonitor;
        private bool _isActive;
        private Key _toggleKey;
        private bool _autostartAsked;
        private bool _fullscreenGames;
        private List<string> _fullscreenPrograms = new List<string>();
        private bool _onlyWhileCharging;
        private readonly ChargingSwitch _chargingSwitch = new ChargingSwitch();

        private readonly string _configPath;
        private bool _loadingMonitors;

        // Which monitors had HDR on when the LUTs were last set up, and whether a LUT is only
        // waiting for HDR to be turned off.
        private string _hdrMonitors = "";
        private bool _waitingForHdrOff;

        private bool _configChanged;
        private XElement _lastConfig;
        private XElement _activeConfig;

        public MainViewModel()
        {
            UpdateActiveStatus();
            var dispatcherTimer = new System.Windows.Threading.DispatcherTimer();
            dispatcherTimer.Tick += DispatcherTimer_Tick;
            dispatcherTimer.Interval = new TimeSpan(0, 0, 1);
            dispatcherTimer.Start();

            _configPath = AppDomain.CurrentDomain.BaseDirectory + "config.xml";

            _allMonitors = new List<MonitorData>();
            Monitors = new ObservableCollection<MonitorData>();
            UpdateMonitors();

            CanApply = !Injector.NoDebug;
            MonitorData.StaticPropertyChanged += MonitorDataOnStaticPropertyChanged;

            // The LUT may still be active from an earlier run, with no Apply to follow.
            if (IsActive) RouteFullscreenGames();
        }

        private void MonitorDataOnStaticPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            // Creating a monitor with a LUT ends up here too. Saving at that point would write
            // a half-filled list and erase the LUTs of monitors that are not connected.
            if (_loadingMonitors) return;

            OnPropertyChanged(nameof(SdrLutPath));
            OnPropertyChanged(nameof(HdrLutPath));
            SaveConfig();
        }

        public string ActiveText
        {
            private set
            {
                if (value == _activeText) return;
                _activeText = value;
                OnPropertyChanged();
            }
            get => _activeText;
        }

        public MonitorData SelectedMonitor
        {
            set
            {
                if (value == _selectedMonitor) return;
                _selectedMonitor = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(SdrLutPath));
                OnPropertyChanged(nameof(HdrLutPath));
            }
            get => _selectedMonitor;
        }

        private void UpdateConfigChanged()
        {
            _configChanged = _lastConfig != _activeConfig && !XNode.DeepEquals(_lastConfig, _activeConfig);
        }

        private void SaveConfig()
        {
            if (_allMonitors.Count == 0)
                return;

            var xElem = new XElement("monitors",
                new XAttribute("lut_toggle", _toggleKey),
                new XAttribute("autostart_asked", _autostartAsked),
                new XAttribute("fullscreen_games", _fullscreenGames),
                new XAttribute("only_while_charging", _onlyWhileCharging),
                _allMonitors.Select(x =>
                    new XElement("monitor", new XAttribute("path", x.DevicePath),
                        x.Name != null ? new XAttribute("name", x.Name) : null,
                        x.SdrLutPath != null ? new XAttribute("sdr_lut", x.SdrLutPath) : null,
                        x.HdrLutPath != null ? new XAttribute("hdr_lut", x.HdrLutPath) : null,
                        x.SdrLuts != null ? new XElement("sdr_luts", x.SdrLuts.Select(s => new XElement("sdr_lut", s))) : null)),
                new XElement("fullscreen_programs",
                    _fullscreenPrograms.Select(x => new XElement("program", x))));

            xElem.Save(_configPath);

            _lastConfig = xElem;
            UpdateConfigChanged();
            UpdateActiveStatus();
        }

        public string SdrLutPath
        {
            set
            {
                if (SelectedMonitor == null || SelectedMonitor.SdrLutPath == value) return;
                SelectedMonitor.SdrLutPath = value;
                OnPropertyChanged();

                SaveConfig();
            }
            get => SelectedMonitor?.SdrLutPath;
        }

        public string HdrLutPath
        {
            set
            {
                if (SelectedMonitor == null || SelectedMonitor.HdrLutPath == value) return;
                SelectedMonitor.HdrLutPath = value;
                OnPropertyChanged();

                SaveConfig();
            }
            get => SelectedMonitor?.HdrLutPath;
        }

        public Key ToggleKey
        {
            set
            {
                if (value == _toggleKey) return;
                _toggleKey = value;
                OnPropertyChanged();
                SaveConfig();
            }
            get => _toggleKey;
        }

        public bool AutostartAsked
        {
            set
            {
                if (value == _autostartAsked) return;
                _autostartAsked = value;
                OnPropertyChanged();
                SaveConfig();
            }
            get => _autostartAsked;
        }

        /// <summary>
        /// Applies the LUT to games in exclusive fullscreen too. A game reads the Windows
        /// setting behind this when it starts, so a running game has to be restarted.
        /// </summary>
        public bool FullscreenGamesEnabled
        {
            set
            {
                if (value == _fullscreenGames) return;
                _fullscreenGames = value;

                if (value)
                {
                    RouteFullscreenGames();
                }
                else
                {
                    FullscreenGames.Restore(_fullscreenPrograms);
                    _fullscreenPrograms.Clear();
                }

                OnPropertyChanged();
                SaveProgramSettings();
            }
            get => _fullscreenGames;
        }

        /// <summary>Turns the LUT on when the charger is plugged in and off on battery.</summary>
        public bool OnlyWhileCharging
        {
            set
            {
                if (value == _onlyWhileCharging) return;
                _onlyWhileCharging = value;
                _chargingSwitch.Reset();
                OnPropertyChanged();
                SaveProgramSettings();
            }
            get => _onlyWhileCharging;
        }

        public void CheckCharging()
        {
            if (!_onlyWhileCharging || !CanApply) return;

            var pluggedIn = _chargingSwitch.Read(SystemInformation.PowerStatus.PowerLineStatus);
            if (pluggedIn == false) _waitingForHdrOff = false;
            if (pluggedIn != null) ChargingChanged?.Invoke((bool)pluggedIn);
        }

        private void RouteFullscreenGames()
        {
            if (!_fullscreenGames) return;

            var changed = FullscreenGames.RouteThroughDwm();
            if (changed.Count == 0) return;

            _fullscreenPrograms = _fullscreenPrograms.Union(changed, StringComparer.OrdinalIgnoreCase).ToList();
            SaveProgramSettings();
        }

        // These settings take effect at once, so saving them must not leave the LUT setup
        // marked as "(changed)" and waiting for Apply.
        private void SaveProgramSettings()
        {
            var lutsChanged = _configChanged;
            SaveConfig();
            if (lutsChanged) return;

            _activeConfig = _lastConfig;
            UpdateConfigChanged();
            UpdateActiveStatus();
        }

        public bool IsActive
        {
            set
            {
                if (value == _isActive) return;
                _isActive = value;
                OnPropertyChanged();
            }
            get => _isActive;
        }

        public bool CanApply { get; }

        private List<MonitorData> _allMonitors { get; }
        public ObservableCollection<MonitorData> Monitors { get; }

        public void UpdateMonitors()
        {
            _loadingMonitors = true;
            try
            {
                LoadMonitors();
            }
            finally
            {
                _loadingMonitors = false;
            }
        }

        private void LoadMonitors()
        {
            var selectedPath = SelectedMonitor?.DevicePath;
            _allMonitors.Clear();
            Monitors.Clear();
            List<XElement> config = null;
            _fullscreenGames = true;
            _fullscreenPrograms.Clear();
            _onlyWhileCharging = false;
            if (File.Exists(_configPath))
            {
                var root = XElement.Load(_configPath);
                config = root.Descendants("monitor").ToList();
                _fullscreenGames = (string)root.Attribute("fullscreen_games") != "false";
                _fullscreenPrograms = root.Descendants("program").Select(x => x.Value).ToList();
                _onlyWhileCharging = (string)root.Attribute("only_while_charging") == "true";
                try
                {
                    _toggleKey = (Key)Enum.Parse(typeof(Key), (string)XElement.Load(_configPath).Attribute("lut_toggle"));
                    _autostartAsked = (bool?)XElement.Load(_configPath).Attribute("autostart_asked") ?? false;
                }
                catch
                {
                    _toggleKey = Key.Pause;
                    _autostartAsked = false;
                }
            }
            else
            {
                _toggleKey = Key.Pause;
                _autostartAsked = false;
            }

            var paths = WindowsDisplayAPI.DisplayConfig.PathInfo.GetActivePaths();
            foreach (var path in paths)
            {
                if (path.IsCloneMember) continue;
                var targetInfo = path.TargetsInfo[0];
                var deviceId = targetInfo.DisplayTarget.TargetId;
                var devicePath = targetInfo.DisplayTarget.DevicePath;
                var name = targetInfo.DisplayTarget.FriendlyName;
                if (string.IsNullOrEmpty(name))
                {
                    name = "???";
                }

                var connector = targetInfo.OutputTechnology.ToString();
                if (connector == "DisplayPortExternal")
                {
                    connector = "DisplayPort";
                }

                var position = path.Position.X + "," + path.Position.Y;

                string sdrLutPath = null;
                string hdrLutPath = null;

                var settings = config?.FirstOrDefault(x => (uint?)x.Attribute("id") == deviceId) ??
                               config?.FirstOrDefault(x => (string)x.Attribute("path") == devicePath) ??
                               config?.FirstOrDefault(x => (string)x.Attribute("name") == name);

                if (settings != null)
                {
                    sdrLutPath = (string)settings.Attribute("sdr_lut");
                    hdrLutPath = (string)settings.Attribute("hdr_lut");
                }
                var sdrLutPaths = settings?.Element("sdr_luts")?.Elements("sdr_lut").Select(x => (string)x).ToList();
                var hdrLutPaths = settings?.Element("hdr_luts")?.Elements("hdr_lut").Select(x => (string)x).ToList();
                var monitor = new MonitorData(devicePath, path.DisplaySource.SourceId + 1, name, connector, position,
                    sdrLutPath, hdrLutPath) { Target = targetInfo.DisplayTarget };
                if (sdrLutPaths != null) monitor.SdrLuts = new ObservableCollection<string>(sdrLutPaths);
                if (hdrLutPaths != null) monitor.HdrLuts = new ObservableCollection<string>(hdrLutPaths);
                _allMonitors.Add(monitor);
                Monitors.Add(monitor);
            }

            if (config != null)
            {
                foreach (var monitor in config)
                {
                    var path = (string)monitor.Attribute("path");
                    if (path == null || Monitors.Any(x => x.DevicePath == path)) continue;

                    var sdrLutPath = (string)monitor.Attribute("sdr_lut");
                    var hdrLutPath = (string)monitor.Attribute("hdr_lut");

                    var sdrLutPaths = monitor.Element("sdr_luts")?.Elements("sdr_lut").Select(x => (string)x).ToList();
                    var hdrLutPaths = monitor.Element("hdr_luts")?.Elements("hdr_lut").Select(x => (string)x).ToList();
                    var newMonitorData = new MonitorData(path, (string)monitor.Attribute("name"), sdrLutPath,
                        hdrLutPath);
                    if (sdrLutPaths != null) newMonitorData.SdrLuts = new ObservableCollection<string>(sdrLutPaths);
                    if (hdrLutPaths != null) newMonitorData.HdrLuts = new ObservableCollection<string>(hdrLutPaths);
                    _allMonitors.Add(newMonitorData);
                }
            }

            if (selectedPath == null) return;

            var previous = Monitors.FirstOrDefault(monitor => monitor.DevicePath == selectedPath);
            if (previous != null)
            {
                SelectedMonitor = previous;
            }
        }

        public void ReInject()
        {
            ReadHdr();
            _waitingForHdrOff = false;
            Injector.Uninject();
            if (Monitors.Any(monitor => monitor.HasLutToApply))
            {
                Injector.Inject(Monitors);
                RouteFullscreenGames();
            }
            else
            {
                _waitingForHdrOff = Monitors.Any(monitor => !string.IsNullOrEmpty(monitor.SdrLutPath));
            }

            _activeConfig = _lastConfig;
            UpdateConfigChanged();

            UpdateActiveStatus();
        }

        private bool ReadHdr()
        {
            foreach (var monitor in Monitors)
            {
                monitor.IsHdr = HdrDisplay.IsOn(monitor.Target) ?? monitor.IsHdr;
            }

            var before = _hdrMonitors;
            _hdrMonitors = string.Join(";", Monitors.Where(x => x.IsHdr).Select(x => x.DevicePath));
            return _hdrMonitors != before;
        }

        /// <summary>Takes the SDR LUT off when HDR is turned on, and puts it back after.</summary>
        private void FollowHdr()
        {
            if (ReadHdr() && (IsActive || _waitingForHdrOff)) ReInject();
        }

        public void Uninject()
        {
            _waitingForHdrOff = false;
            Injector.Uninject();
            UpdateActiveStatus();
        }

        private void UpdateActiveStatus()
        {
            var status = Injector.GetStatus();
            if (status != null)
            {
                IsActive = (bool)status;
                if (status == true)
                {
                    ActiveText = "Active" + (_configChanged ? " (changed)" : "");
                }
                else
                {
                    ActiveText = _waitingForHdrOff ? "Paused while HDR is on" : "Inactive";
                }
            }
            else
            {
                IsActive = false;
                ActiveText = "???";
            }
        }

        public void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            var oldState = string.Join(";", Monitors.Select(m => m.Position + "|" + m.SdrLutPath + "|" + m.HdrLutPath));
            
            UpdateMonitors();
            
            var newState = string.Join(";", Monitors.Select(m => m.Position + "|" + m.SdrLutPath + "|" + m.HdrLutPath));

            if (oldState == newState)
            {
                FollowHdr();
                return;
            }

            // Unplugging a dock takes away a monitor and the charger together. That must not
            // turn the LUT back on after the charger turned it off.
            var offOnBattery = _onlyWhileCharging && !IsActive &&
                               SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
            if (!_configChanged && !offOnBattery)
            {
                ReInject();
            }
        }

        private void DispatcherTimer_Tick(object sender, EventArgs e)
        {
            UpdateActiveStatus();
            CheckCharging();
            FollowHdr();
        }

        private void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}