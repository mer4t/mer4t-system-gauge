using LibreHardwareMonitor.Hardware;
using SystemGauge.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace SystemGauge
{
    public partial class MainWindow : Window
    {
        private const double CpuClockCeilingHeadroomMultiplier = 1.2;
        private const double FallbackCpuNominalClockMhz = 3000.0;

        private readonly DispatcherTimer timer;
        private readonly Computer hardwareComputer;

        private bool hardwareMonitorOpened;
        private bool hardwareErrorShown;
        private float? cachedBoardTemperature;

        private IHardware? cpuHardware;
        private IHardware? gpuHardware;
        private IHardware? boardHardware;

        private double cpuNominalMaxClockMhz;
        private double? cpuClockCeilingMhz;
        private double? cpuFanCeilingRpm;
        private double? gpuClockCeilingMhz;
        private double? gpuFanCeilingRpm;

        private string ramDisplayName = "RAM";
        private string ssdDisplayName = "Depolama";

        private ulong previousIdleTime;
        private ulong previousKernelTime;
        private ulong previousUserTime;

        private NetworkInterface? activeNetworkInterface;
        private long previousBytesReceived;
        private long previousBytesSent;
        private DateTime previousNetworkSampleTime = DateTime.UtcNow;

        public MainWindow()
        {
            InitializeComponent();
            LoadApplicationSettingsIntoControls();

            ReadCpuTimes();

            hardwareComputer = new Computer
            {
                IsCpuEnabled = true,
                IsGpuEnabled = true,
                IsMotherboardEnabled = true,
                IsControllerEnabled = true
            };

            try
            {
                hardwareComputer.Open();
                hardwareMonitorOpened = true;
                CacheHardwareReferences();
            }
            catch (Exception exception)
            {
                hardwareMonitorOpened = false;
                ShowHardwareError(
                    "Donanım sensörleri açılamadı. Libre Hardware Monitor açıksa tamamen kapatıp programı yönetici olarak yeniden çalıştır.",
                    exception);
            }

            cpuNominalMaxClockMhz = DetectCpuNominalMaxClockMhz();
            DetectComponentDisplayNames();
            InitializeNetworkSample();

            timer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };

            timer.Tick += Timer_Tick;
            timer.Start();

            Closed += MainWindow_Closed;
        }

        private void LoadApplicationSettingsIntoControls()
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            StartWithWindowsToggle.IsChecked = app.StartWithWindows;
            CloseToTrayToggle.IsChecked = app.CloseToTrayOnClose;

            AutoNetworkCapacityToggle.IsChecked = !app.UseManualNetworkCapacity;
            ManualDownloadCapacityTextBox.Text = app.ManualDownloadCapacityMbps.ToString("0.#");
            ManualUploadCapacityTextBox.Text = app.ManualUploadCapacityMbps.ToString("0.#");
            ManualNetworkCapacityPanel.Visibility =
                app.UseManualNetworkCapacity ? Visibility.Visible : Visibility.Collapsed;

            RadioButton themeRadio = app.ThemePreference switch
            {
                ThemePreference.Light => ThemeLightRadio,
                ThemePreference.Dark => ThemeDarkRadio,
                _ => ThemeSystemRadio
            };

            themeRadio.IsChecked = true;
        }

        private void StartWithWindowsToggle_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            bool requestedValue =
                StartWithWindowsToggle.IsChecked == true;

            if (app.SetStartWithWindows(requestedValue))
            {
                return;
            }

            StartWithWindowsToggle.IsChecked =
                app.StartWithWindows;

            MessageBox.Show(
                "Windows ile başlatma ayarı kaydedilemedi.",
                "System Gauge",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private void CloseToTrayToggle_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            app.SetCloseToTrayOnClose(
                CloseToTrayToggle.IsChecked == true);
        }

        private void AutoNetworkCapacityToggle_Click(
            object sender,
            RoutedEventArgs e)
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            bool useAuto = AutoNetworkCapacityToggle.IsChecked == true;

            ManualNetworkCapacityPanel.Visibility =
                useAuto ? Visibility.Collapsed : Visibility.Visible;

            app.SetNetworkCapacitySettings(
                !useAuto,
                app.ManualDownloadCapacityMbps,
                app.ManualUploadCapacityMbps);
        }

        private void ManualDownloadCapacityTextBox_KeyDown(
            object sender,
            System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter)
            {
                return;
            }

            CommitManualDownloadCapacity();
            System.Windows.Input.Keyboard.ClearFocus();
        }

        private void ManualDownloadCapacityTextBox_LostFocus(
            object sender,
            RoutedEventArgs e)
        {
            CommitManualDownloadCapacity();
        }

        private void ManualUploadCapacityTextBox_KeyDown(
            object sender,
            System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key != System.Windows.Input.Key.Enter)
            {
                return;
            }

            CommitManualUploadCapacity();
            System.Windows.Input.Keyboard.ClearFocus();
        }

        private void ManualUploadCapacityTextBox_LostFocus(
            object sender,
            RoutedEventArgs e)
        {
            CommitManualUploadCapacity();
        }

        private void CommitManualDownloadCapacity()
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            double download = double.TryParse(ManualDownloadCapacityTextBox.Text, out double parsed) && parsed > 0
                ? parsed
                : app.ManualDownloadCapacityMbps;

            app.SetNetworkCapacitySettings(true, download, app.ManualUploadCapacityMbps);
            ManualDownloadCapacityTextBox.Text = app.ManualDownloadCapacityMbps.ToString("0.#");
        }

        private void CommitManualUploadCapacity()
        {
            if (System.Windows.Application.Current is not App app)
            {
                return;
            }

            double upload = double.TryParse(ManualUploadCapacityTextBox.Text, out double parsed) && parsed > 0
                ? parsed
                : app.ManualUploadCapacityMbps;

            app.SetNetworkCapacitySettings(true, app.ManualDownloadCapacityMbps, upload);
            ManualUploadCapacityTextBox.Text = app.ManualUploadCapacityMbps.ToString("0.#");
        }

        private void ThemeRadio_Checked(
            object sender,
            RoutedEventArgs e)
        {
            if (System.Windows.Application.Current is not App app ||
                sender is not RadioButton radio ||
                radio.IsChecked != true)
            {
                return;
            }

            ThemePreference preference = radio.Name switch
            {
                nameof(ThemeLightRadio) => ThemePreference.Light,
                nameof(ThemeDarkRadio) => ThemePreference.Dark,
                _ => ThemePreference.System
            };

            app.SetThemePreference(preference);
        }

        private void MainWindow_PreviewKeyDown(
            object sender,
            System.Windows.Input.KeyEventArgs e)
        {
            if (e.Key == System.Windows.Input.Key.Escape &&
                SettingsButton.IsChecked == true)
            {
                SettingsButton.IsChecked = false;
            }
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            double cpuUsage = GetCpuUsage();
            double gpuUsage = UpdateHardwareValues();

            CpuUsageText.Text = $"{cpuUsage:0}%";
            GpuUsageText.Text = $"{gpuUsage:0}%";

            AnimateGauge(CpuRing, cpuUsage);
            AnimateGauge(GpuRing, gpuUsage);

            UpdateMotherboardCard();
            UpdateRamCard();
            UpdateSsdCard();
            UpdateInternetCard();
        }

        private void CacheHardwareReferences()
        {
            cpuHardware = hardwareComputer.Hardware
                .FirstOrDefault(hardware => hardware.HardwareType == HardwareType.Cpu);

            gpuHardware = hardwareComputer.Hardware
                .Where(hardware =>
                    hardware.HardwareType == HardwareType.GpuNvidia ||
                    hardware.HardwareType == HardwareType.GpuAmd ||
                    hardware.HardwareType == HardwareType.GpuIntel)
                .OrderBy(hardware => hardware.HardwareType == HardwareType.GpuIntel ? 1 : 0)
                .FirstOrDefault();

            boardHardware = hardwareComputer.Hardware
                .FirstOrDefault(hardware => hardware.HardwareType == HardwareType.Motherboard);

            CpuNameText.Text = cpuHardware?.Name ?? "CPU";
            GpuNameText.Text = gpuHardware?.Name ?? "GPU";
            BoardTitleText.Text = boardHardware?.Name ?? "ANAKART";
        }

        private void DetectComponentDisplayNames()
        {
            ramDisplayName = DetectRamDisplayName();
            ssdDisplayName = DetectSsdDisplayName();

            RamTitleText.Text = ramDisplayName;
            SsdTitleText.Text = ssdDisplayName;
        }

        private static double DetectCpuNominalMaxClockMhz()
        {
            try
            {
                using ManagementObjectSearcher searcher =
                    new("SELECT MaxClockSpeed FROM Win32_Processor");

                foreach (ManagementBaseObject item in searcher.Get())
                {
                    uint? maxClock = TryGetUInt32(item, "MaxClockSpeed");

                    if (maxClock.HasValue && maxClock.Value > 0)
                    {
                        return maxClock.Value;
                    }
                }
            }
            catch
            {
            }

            return FallbackCpuNominalClockMhz;
        }

        private static string DetectRamDisplayName()
        {
            try
            {
                using ManagementObjectSearcher searcher =
                    new("SELECT Capacity, Speed, SMBIOSMemoryType, PartNumber FROM Win32_PhysicalMemory");

                List<ManagementBaseObject> modules =
                    searcher.Get().Cast<ManagementBaseObject>().ToList();

                if (modules.Count == 0)
                {
                    return "RAM";
                }

                ulong totalBytes = modules
                    .Select(module => TryGetUInt64(module, "Capacity") ?? 0)
                    .Aggregate(0UL, (sum, value) => sum + value);

                double totalGb = totalBytes / 1024.0 / 1024.0 / 1024.0;

                uint? speed = modules
                    .Select(module => TryGetUInt32(module, "Speed"))
                    .FirstOrDefault(value => value.HasValue && value.Value > 0);

                ushort? memoryTypeCode = modules
                    .Select(module => TryGetUInt16(module, "SMBIOSMemoryType"))
                    .FirstOrDefault(value => value.HasValue && value.Value > 0);

                string memoryType = MapMemoryType(memoryTypeCode);

                string? partNumber = modules
                    .Select(module => module["PartNumber"]?.ToString()?.Trim())
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));

                string speedSuffix = speed.HasValue ? $"-{speed.Value}" : string.Empty;

                string headline = totalGb > 0
                    ? $"{totalGb:0.#} GB {memoryType}{speedSuffix}"
                    : $"{memoryType}{speedSuffix}";

                return string.IsNullOrWhiteSpace(partNumber)
                    ? headline
                    : $"{partNumber} · {headline}";
            }
            catch
            {
                return "RAM";
            }
        }

        private static string MapMemoryType(ushort? code)
        {
            return code switch
            {
                20 => "DDR",
                21 => "DDR2",
                24 => "DDR3",
                26 => "DDR4",
                34 => "DDR5",
                _ => "RAM"
            };
        }

        private static string DetectSsdDisplayName()
        {
            try
            {
                string systemRoot =
                    (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\")
                    .TrimEnd('\\');

                using ManagementObjectSearcher diskSearcher =
                    new("SELECT * FROM Win32_DiskDrive");

                foreach (ManagementObject disk in diskSearcher.Get().Cast<ManagementObject>())
                {
                    foreach (ManagementObject partition in disk.GetRelated("Win32_DiskPartition").Cast<ManagementObject>())
                    {
                        foreach (ManagementObject logicalDisk in partition.GetRelated("Win32_LogicalDisk").Cast<ManagementObject>())
                        {
                            string? deviceId = logicalDisk["DeviceID"]?.ToString();

                            if (string.Equals(deviceId, systemRoot, StringComparison.OrdinalIgnoreCase))
                            {
                                string? model = disk["Model"]?.ToString()?.Trim();

                                if (!string.IsNullOrWhiteSpace(model))
                                {
                                    return model;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return "Depolama";
        }

        private static uint? TryGetUInt32(ManagementBaseObject item, string property)
        {
            try
            {
                object? value = item[property];
                return value is null ? null : Convert.ToUInt32(value);
            }
            catch
            {
                return null;
            }
        }

        private static ulong? TryGetUInt64(ManagementBaseObject item, string property)
        {
            try
            {
                object? value = item[property];
                return value is null ? null : Convert.ToUInt64(value);
            }
            catch
            {
                return null;
            }
        }

        private static ushort? TryGetUInt16(ManagementBaseObject item, string property)
        {
            try
            {
                object? value = item[property];
                return value is null ? null : Convert.ToUInt16(value);
            }
            catch
            {
                return null;
            }
        }

        private double UpdateHardwareValues()
        {
            if (!hardwareMonitorOpened)
            {
                ShowUnavailableHardwareValues();
                return 0;
            }

            try
            {
                foreach (IHardware hardware in hardwareComputer.Hardware)
                {
                    UpdateRecursively(hardware);
                }

                List<ISensor> cpuSensors = cpuHardware is null
                    ? new List<ISensor>()
                    : CollectSensors(cpuHardware);

                List<ISensor> gpuSensors = gpuHardware is null
                    ? new List<ISensor>()
                    : CollectSensors(gpuHardware);

                List<ISensor> boardSensors = boardHardware is null
                    ? new List<ISensor>()
                    : CollectSensors(boardHardware);

                ISensor? cpuTemperatureSensor = FindSensor(
                    cpuSensors, SensorType.Temperature, false,
                    "Core (Tctl/Tdie)", "CPU Package", "Package", "Core Max", "Core Average");

                ISensor? cpuClockSensor = FindSensor(
                    cpuSensors, SensorType.Clock, false,
                    "Cores (Average)", "Core Average", "CPU Core #1", "Bus Speed");

                ISensor? cpuFanSensor = FindSensor(
                    boardSensors, SensorType.Fan, false,
                    "CPU Fan", "CPU", "Fan #1", "Fan 1");

                ISensor? gpuLoadSensor = FindSensor(
                    gpuSensors, SensorType.Load, true,
                    "GPU Core", "D3D 3D");

                ISensor? gpuTemperatureSensor = FindSensor(
                    gpuSensors, SensorType.Temperature, false,
                    "GPU Core", "GPU Hot Spot");

                ISensor? gpuClockSensor = FindSensor(
                    gpuSensors, SensorType.Clock, true,
                    "GPU Core");

                ISensor? gpuFanSensor = FindSensor(
                    gpuSensors, SensorType.Fan, true,
                    "GPU Fan", "Fan 1");

                cachedBoardTemperature = FindSensor(
                    boardSensors, SensorType.Temperature, false,
                    "System", "Motherboard", "Mainboard", "Chipset")?.Value;

                UpdateCpuValues(cpuTemperatureSensor, cpuClockSensor, cpuFanSensor);
                UpdateGpuValues(gpuTemperatureSensor, gpuClockSensor, gpuFanSensor);

                return Math.Clamp(gpuLoadSensor?.Value ?? 0, 0, 100);
            }
            catch (Exception exception)
            {
                ShowUnavailableHardwareValues();

                ShowHardwareError(
                    "Donanım sensörleri okunurken hata oluştu. Libre Hardware Monitor açıksa tamamen kapatıp programı yönetici olarak yeniden çalıştır.",
                    exception);

                return 0;
            }
        }

        private static void UpdateRecursively(IHardware hardware)
        {
            hardware.Update();

            foreach (IHardware subHardware in hardware.SubHardware)
            {
                UpdateRecursively(subHardware);
            }
        }

        private static List<ISensor> CollectSensors(IHardware hardware)
        {
            List<ISensor> sensors = new();

            void Recurse(IHardware current)
            {
                sensors.AddRange(current.Sensors);

                foreach (IHardware subHardware in current.SubHardware)
                {
                    Recurse(subHardware);
                }
            }

            Recurse(hardware);
            return sensors;
        }

        private static ISensor? FindSensor(
            IEnumerable<ISensor> sensors,
            SensorType sensorType,
            bool allowZero,
            params string[] preferredNames)
        {
            List<ISensor> matchingSensors = sensors
                .Where(item =>
                    item.SensorType == sensorType &&
                    IsUsableSensorValue(item.Value, allowZero))
                .ToList();

            foreach (string preferredName in preferredNames)
            {
                ISensor? exactNameSensor = matchingSensors.FirstOrDefault(item =>
                    string.Equals(item.Name, preferredName, StringComparison.OrdinalIgnoreCase));

                if (exactNameSensor is not null)
                {
                    return exactNameSensor;
                }
            }

            foreach (string preferredName in preferredNames)
            {
                ISensor? partialNameSensor = matchingSensors.FirstOrDefault(item =>
                    item.Name.Contains(preferredName, StringComparison.OrdinalIgnoreCase));

                if (partialNameSensor is not null)
                {
                    return partialNameSensor;
                }
            }

            return matchingSensors.FirstOrDefault();
        }

        private static bool IsUsableSensorValue(
            float? value,
            bool allowZero)
        {
            if (!value.HasValue ||
                float.IsNaN(value.Value) ||
                float.IsInfinity(value.Value))
            {
                return false;
            }

            return allowZero
                ? value.Value >= 0
                : value.Value > 0;
        }

        private double UpdateCeiling(
            ref double? ceilingField,
            float currentValue,
            float? sensorMax,
            double minimumSeed)
        {
            double candidateFromMax = sensorMax.HasValue && sensorMax.Value > 0
                ? sensorMax.Value * 1.03
                : 0;

            double candidateFromCurrent = currentValue > 0
                ? currentValue * 1.1
                : 0;

            double candidate = Math.Max(Math.Max(candidateFromMax, candidateFromCurrent), minimumSeed);

            if (!ceilingField.HasValue || candidate > ceilingField.Value)
            {
                ceilingField = candidate;
            }

            return ceilingField.Value;
        }

        private void UpdateCpuValues(
            ISensor? temperatureSensor,
            ISensor? clockSensor,
            ISensor? fanSensor)
        {
            if (temperatureSensor?.Value is float temperature)
            {
                CpuTemperatureText.Text = $"{temperature:0} °C";
                AnimateLinearBar(CpuTemperatureBar, CpuTemperatureBrush, temperature);
            }
            else
            {
                CpuTemperatureText.Text = "-- °C";
                AnimateLinearBar(CpuTemperatureBar, CpuTemperatureBrush, 0);
            }

            if (clockSensor?.Value is float clock)
            {
                double ceiling = UpdateCeiling(
                    ref cpuClockCeilingMhz,
                    clock,
                    clockSensor.Max,
                    cpuNominalMaxClockMhz * CpuClockCeilingHeadroomMultiplier);

                CpuClockText.Text = $"{clock / 1000.0:0.00} GHz";
                AnimateLinearBar(CpuClockBar, CpuClockBrush, clock / ceiling * 100.0);
            }
            else
            {
                CpuClockText.Text = "-- GHz";
                AnimateLinearBar(CpuClockBar, CpuClockBrush, 0);
            }

            if (fanSensor?.Value is float fan)
            {
                double ceiling = UpdateCeiling(ref cpuFanCeilingRpm, fan, fanSensor.Max, 800);

                CpuFanText.Text = $"{fan:0} RPM";
                AnimateLinearBar(CpuFanBar, CpuFanBrush, fan / ceiling * 100.0);
            }
            else
            {
                CpuFanText.Text = "-- RPM";
                AnimateLinearBar(CpuFanBar, CpuFanBrush, 0);
            }
        }

        private void UpdateGpuValues(
            ISensor? temperatureSensor,
            ISensor? clockSensor,
            ISensor? fanSensor)
        {
            if (temperatureSensor?.Value is float temperature)
            {
                GpuTemperatureText.Text = $"{temperature:0} °C";
                AnimateLinearBar(GpuTemperatureBar, GpuTemperatureBrush, temperature);
            }
            else
            {
                GpuTemperatureText.Text = "-- °C";
                AnimateLinearBar(GpuTemperatureBar, GpuTemperatureBrush, 0);
            }

            if (clockSensor?.Value is float clock)
            {
                double ceiling = UpdateCeiling(ref gpuClockCeilingMhz, clock, clockSensor.Max, 300);

                GpuClockText.Text = $"{clock / 1000.0:0.00} GHz";
                AnimateLinearBar(GpuClockBar, GpuClockBrush, clock / ceiling * 100.0);
            }
            else
            {
                GpuClockText.Text = "-- GHz";
                AnimateLinearBar(GpuClockBar, GpuClockBrush, 0);
            }

            if (fanSensor?.Value is float fan)
            {
                double ceiling = UpdateCeiling(ref gpuFanCeilingRpm, fan, fanSensor.Max, 500);

                GpuFanText.Text = $"{fan:0} RPM";
                AnimateLinearBar(GpuFanBar, GpuFanBrush, fan / ceiling * 100.0);
            }
            else
            {
                GpuFanText.Text = "-- RPM";
                AnimateLinearBar(GpuFanBar, GpuFanBrush, 0);
            }
        }

        private void UpdateMotherboardCard()
        {
            if (cachedBoardTemperature.HasValue)
            {
                BoardValueText.Text = $"{cachedBoardTemperature.Value:0} °C";
                AnimateLinearBar(BoardBar, BoardBrush, cachedBoardTemperature.Value);
            }
            else
            {
                BoardValueText.Text = "-- °C";
                AnimateLinearBar(BoardBar, BoardBrush, 0);
            }
        }

        private void UpdateRamCard()
        {
            MemoryStatusEx memoryStatus = new();

            if (!GlobalMemoryStatusEx(memoryStatus))
            {
                RamValueText.Text = "-- / -- GB";
                AnimateLinearBar(RamBar, RamBrush, 0);
                return;
            }

            double totalGb = memoryStatus.TotalPhysicalMemory / 1024.0 / 1024.0 / 1024.0;
            double availableGb = memoryStatus.AvailablePhysicalMemory / 1024.0 / 1024.0 / 1024.0;
            double usedGb = totalGb - availableGb;
            double percentage = totalGb <= 0 ? 0 : usedGb / totalGb * 100.0;

            RamValueText.Text = $"{usedGb:0.0} / {totalGb:0.0} GB";
            AnimateLinearBar(RamBar, RamBrush, percentage);
        }

        private void UpdateSsdCard()
        {
            try
            {
                string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                DriveInfo drive = new(systemRoot);

                if (!drive.IsReady)
                {
                    SsdValueText.Text = "-- / -- GB";
                    AnimateLinearBar(SsdBar, SsdBrush, 0);
                    return;
                }

                double totalGb = drive.TotalSize / 1024.0 / 1024.0 / 1024.0;
                double freeGb = drive.TotalFreeSpace / 1024.0 / 1024.0 / 1024.0;
                double usedGb = totalGb - freeGb;
                double percentage = totalGb <= 0 ? 0 : usedGb / totalGb * 100.0;

                SsdValueText.Text = $"{usedGb:0.0} / {totalGb:0.0} GB";
                AnimateLinearBar(SsdBar, SsdBrush, percentage);
            }
            catch
            {
                SsdValueText.Text = "-- / -- GB";
                AnimateLinearBar(SsdBar, SsdBrush, 0);
            }
        }

        private void InitializeNetworkSample()
        {
            activeNetworkInterface = FindActiveNetworkInterface();
            (long received, long sent) = GetCurrentNetworkBytes();

            previousBytesReceived = received;
            previousBytesSent = sent;
            previousNetworkSampleTime = DateTime.UtcNow;
        }

        private static NetworkInterface? FindActiveNetworkInterface()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(networkInterface =>
                    networkInterface.OperationalStatus == OperationalStatus.Up &&
                    networkInterface.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    networkInterface.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .Where(networkInterface =>
                {
                    try
                    {
                        return networkInterface.GetIPProperties().GatewayAddresses.Count > 0;
                    }
                    catch
                    {
                        return false;
                    }
                })
                .OrderByDescending(networkInterface =>
                {
                    try
                    {
                        return networkInterface.Speed;
                    }
                    catch
                    {
                        return 0;
                    }
                })
                .FirstOrDefault();
        }

        private (long received, long sent) GetCurrentNetworkBytes()
        {
            try
            {
                if (activeNetworkInterface is null ||
                    activeNetworkInterface.OperationalStatus != OperationalStatus.Up)
                {
                    activeNetworkInterface = FindActiveNetworkInterface();
                }

                if (activeNetworkInterface is null)
                {
                    return (0, 0);
                }

                IPv4InterfaceStatistics statistics =
                    activeNetworkInterface.GetIPv4Statistics();

                return (statistics.BytesReceived, statistics.BytesSent);
            }
            catch
            {
                activeNetworkInterface = FindActiveNetworkInterface();
                return (0, 0);
            }
        }

        private double GetNetworkCapacityMbPerSecond(bool isDownload)
        {
            if (System.Windows.Application.Current is App app &&
                app.UseManualNetworkCapacity)
            {
                double manualMbps = isDownload
                    ? app.ManualDownloadCapacityMbps
                    : app.ManualUploadCapacityMbps;

                return Math.Max(manualMbps / 8.0, 0.1);
            }

            try
            {
                if (activeNetworkInterface is null || activeNetworkInterface.Speed <= 0)
                {
                    return 100;
                }

                double capacity = activeNetworkInterface.Speed / 8.0 / 1024.0 / 1024.0;
                return Math.Max(capacity, 1);
            }
            catch
            {
                return 100;
            }
        }

        private void UpdateInternetCard()
        {
            (long currentReceived, long currentSent) = GetCurrentNetworkBytes();
            DateTime now = DateTime.UtcNow;

            double elapsedSeconds = (now - previousNetworkSampleTime).TotalSeconds;

            if (elapsedSeconds <= 0)
            {
                return;
            }

            long receivedDifference = Math.Max(0, currentReceived - previousBytesReceived);
            long sentDifference = Math.Max(0, currentSent - previousBytesSent);

            double downloadMb = receivedDifference / elapsedSeconds / 1024.0 / 1024.0;
            double uploadMb = sentDifference / elapsedSeconds / 1024.0 / 1024.0;

            DownloadValueText.Text = $"{downloadMb:0.00} MB/s";
            UploadValueText.Text = $"{uploadMb:0.00} MB/s";

            double downloadCapacity = GetNetworkCapacityMbPerSecond(isDownload: true);
            double uploadCapacity = GetNetworkCapacityMbPerSecond(isDownload: false);

            AnimateLinearBar(
                DownloadBar,
                DownloadBrush,
                downloadMb / downloadCapacity * 100.0);

            AnimateLinearBar(
                UploadBar,
                UploadBrush,
                uploadMb / uploadCapacity * 100.0);

            previousBytesReceived = currentReceived;
            previousBytesSent = currentSent;
            previousNetworkSampleTime = now;
        }

        private static void AnimateGauge(
            RingGauge ring,
            double usage)
        {
            usage = Math.Clamp(usage, 0, 100);

            double currentValue = ring.Value;

            ring.BeginAnimation(RingGauge.ValueProperty, null);
            ring.Value = currentValue;

            DoubleAnimation animation = new()
            {
                From = currentValue,
                To = usage,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            };

            ring.BeginAnimation(
                RingGauge.ValueProperty,
                animation,
                HandoffBehavior.SnapshotAndReplace);

            AnimateColor(ring.ArcBrush, usage);
        }

        private static void AnimateLinearBar(
            ProgressBar progressBar,
            SolidColorBrush brush,
            double percentage)
        {
            percentage = Math.Clamp(percentage, 0, 100);

            double currentValue = progressBar.Value;

            progressBar.BeginAnimation(ProgressBar.ValueProperty, null);
            progressBar.Value = currentValue;

            DoubleAnimation animation = new()
            {
                From = currentValue,
                To = percentage,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            };

            progressBar.BeginAnimation(
                ProgressBar.ValueProperty,
                animation,
                HandoffBehavior.SnapshotAndReplace);

            AnimateColor(brush, percentage);
        }

        private static void AnimateColor(
            SolidColorBrush brush,
            double percentage)
        {
            Color currentColor = brush.Color;
            Color targetColor = GetGaugeColor(percentage);

            brush.BeginAnimation(SolidColorBrush.ColorProperty, null);
            brush.Color = currentColor;

            ColorAnimation animation = new()
            {
                From = currentColor,
                To = targetColor,
                Duration = TimeSpan.FromMilliseconds(450),
                EasingFunction = new CubicEase
                {
                    EasingMode = EasingMode.EaseOut
                }
            };

            brush.BeginAnimation(
                SolidColorBrush.ColorProperty,
                animation,
                HandoffBehavior.SnapshotAndReplace);
        }

        private static Color GetGaugeColor(double percentage)
        {
            Color low = System.Windows.Application.Current.TryFindResource("MutedColor") is Color mutedColor
                ? mutedColor
                : Colors.Gray;

            Color high = System.Windows.Application.Current.TryFindResource("AccentColor") is Color accentColor
                ? accentColor
                : Colors.OrangeRed;

            double amount = Math.Clamp(percentage / 100.0, 0, 1);

            byte redValue = (byte)(low.R + ((high.R - low.R) * amount));
            byte greenValue = (byte)(low.G + ((high.G - low.G) * amount));
            byte blueValue = (byte)(low.B + ((high.B - low.B) * amount));

            return Color.FromRgb(redValue, greenValue, blueValue);
        }

        private void ShowUnavailableHardwareValues()
        {
            CpuTemperatureText.Text = "-- °C";
            CpuClockText.Text = "-- GHz";
            CpuFanText.Text = "-- RPM";

            GpuTemperatureText.Text = "-- °C";
            GpuClockText.Text = "-- GHz";
            GpuFanText.Text = "-- RPM";

            AnimateLinearBar(CpuTemperatureBar, CpuTemperatureBrush, 0);
            AnimateLinearBar(CpuClockBar, CpuClockBrush, 0);
            AnimateLinearBar(CpuFanBar, CpuFanBrush, 0);

            AnimateLinearBar(GpuTemperatureBar, GpuTemperatureBrush, 0);
            AnimateLinearBar(GpuClockBar, GpuClockBrush, 0);
            AnimateLinearBar(GpuFanBar, GpuFanBrush, 0);
        }

        private void ShowHardwareError(
            string message,
            Exception exception)
        {
            if (hardwareErrorShown)
            {
                return;
            }

            hardwareErrorShown = true;

            MessageBox.Show(
                $"{message}\n\n{exception.Message}",
                "System Gauge",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private double GetCpuUsage()
        {
            if (!GetSystemTimes(
                    out FileTime idleTime,
                    out FileTime kernelTime,
                    out FileTime userTime))
            {
                return 0;
            }

            ulong idle = ConvertToUInt64(idleTime);
            ulong kernel = ConvertToUInt64(kernelTime);
            ulong user = ConvertToUInt64(userTime);

            ulong idleDifference = idle - previousIdleTime;
            ulong kernelDifference = kernel - previousKernelTime;
            ulong userDifference = user - previousUserTime;
            ulong totalDifference = kernelDifference + userDifference;

            previousIdleTime = idle;
            previousKernelTime = kernel;
            previousUserTime = user;

            if (totalDifference == 0)
            {
                return 0;
            }

            return Math.Clamp(
                (totalDifference - idleDifference) * 100.0 / totalDifference,
                0,
                100);
        }

        private void ReadCpuTimes()
        {
            if (!GetSystemTimes(
                    out FileTime idleTime,
                    out FileTime kernelTime,
                    out FileTime userTime))
            {
                return;
            }

            previousIdleTime = ConvertToUInt64(idleTime);
            previousKernelTime = ConvertToUInt64(kernelTime);
            previousUserTime = ConvertToUInt64(userTime);
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {
            timer.Stop();

            if (hardwareMonitorOpened)
            {
                hardwareComputer.Close();
            }
        }

        private static ulong ConvertToUInt64(FileTime fileTime)
        {
            return ((ulong)fileTime.HighDateTime << 32) | fileTime.LowDateTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(
            out FileTime idleTime,
            out FileTime kernelTime,
            out FileTime userTime);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(
            [In, Out] MemoryStatusEx memoryStatus);

        [StructLayout(LayoutKind.Sequential)]
        private struct FileTime
        {
            public uint LowDateTime;
            public uint HighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private sealed class MemoryStatusEx
        {
            public uint Length = (uint)Marshal.SizeOf<MemoryStatusEx>();
            public uint MemoryLoad;
            public ulong TotalPhysicalMemory;
            public ulong AvailablePhysicalMemory;
            public ulong TotalPageFile;
            public ulong AvailablePageFile;
            public ulong TotalVirtual;
            public ulong AvailableVirtual;
            public ulong AvailableExtendedVirtual;
        }
    }
}
