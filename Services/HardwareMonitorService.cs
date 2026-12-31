using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using LibreHardwareMonitor.Hardware;
using Microsoft.Win32;
using TehranWidget.Models;

namespace TehranWidget.Services
{
    public sealed class HardwareMonitorService : IDisposable
    {
        private readonly object _lock = new object();
        private readonly bool _isElevated;
        private readonly string _cpuShortName;
        private readonly string _cpuFullName;

        // Native PDH state (CPU Clock, Load, RAPL Power — zero admin!)
        private IntPtr _pdhQuery = IntPtr.Zero;
        private IntPtr _cCpuFreq = IntPtr.Zero;
        private IntPtr _cCpuPerf = IntPtr.Zero;
        private IntPtr _cCpuUtil = IntPtr.Zero;
        private IntPtr _cRaplPkg = IntPtr.Zero;
        private IntPtr _cRaplPp0 = IntPtr.Zero;
        private IntPtr _cRaplDram = IntPtr.Zero;
        private IntPtr _cRaplPsys = IntPtr.Zero;
        private bool _pdhPrimed;

        // Native NVML state (NVIDIA GPU Temp, Power, Clock, Load — zero admin!)
        private bool _nvmlAvailable;
        private IntPtr _nvmlDevice = IntPtr.Zero;
        private string _gpuFullName = "GPU";
        private string _gpuShortName = "GPU";

        // LibreHardwareMonitorLib (PawnIO when Admin for CPU Temp, or AMD/Intel GPU fallback)
        private Computer? _lhmComputer;
        private bool _lhmOpened;

        private DateTime _lastExternalWmiProbeUtc = DateTime.MinValue;
        private bool _externalWmiAvailable;
        private bool _disposed;

        public bool IsElevated => _isElevated;
        public string CpuFullName => _cpuFullName;
        public string GpuFullName => _gpuFullName;

        public HardwareMonitorService()
        {
            _isElevated = CheckIsElevated();
            _cpuFullName = ReadCpuNameFromRegistry();
            _cpuShortName = ShortenCpuName(_cpuFullName);

            InitPdh();
            InitNvml();
            InitLibreHardwareMonitor();
        }

        public static bool CheckIsElevated()
        {
            try
            {
                using WindowsIdentity identity = WindowsIdentity.GetCurrent();
                var principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        public static bool TryRestartElevated(string? extraArgs = null)
        {
            try
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return false;

                string args = string.IsNullOrWhiteSpace(extraArgs)
                    ? "--elevated-relaunch"
                    : $"--elevated-relaunch {extraArgs.Trim()}";

                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = args,
                    UseShellExecute = true,
                    Verb = "runas"
                });
                return true;
            }
            catch
            {
                // User cancelled UAC prompt (error 1223) or launch blocked.
                return false;
            }
        }

        private void InitPdh()
        {
            try
            {
                if (PdhOpenQuery(null, IntPtr.Zero, out _pdhQuery) != 0)
                {
                    _pdhQuery = IntPtr.Zero;
                    return;
                }

                PdhAddEnglishCounter(_pdhQuery, @"\Processor Information(_Total)\Processor Frequency", IntPtr.Zero, out _cCpuFreq);
                PdhAddEnglishCounter(_pdhQuery, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out _cCpuPerf);
                PdhAddEnglishCounter(_pdhQuery, @"\Processor Information(_Total)\% Processor Utility", IntPtr.Zero, out _cCpuUtil);
                PdhAddEnglishCounter(_pdhQuery, @"\Energy Meter(RAPL_Package0_PKG)\Power", IntPtr.Zero, out _cRaplPkg);
                PdhAddEnglishCounter(_pdhQuery, @"\Energy Meter(RAPL_Package0_PP0)\Power", IntPtr.Zero, out _cRaplPp0);
                PdhAddEnglishCounter(_pdhQuery, @"\Energy Meter(RAPL_Package0_DRAM)\Power", IntPtr.Zero, out _cRaplDram);
                PdhAddEnglishCounter(_pdhQuery, @"\Energy Meter(RAPL_Package0_PSYS)\Power", IntPtr.Zero, out _cRaplPsys);

                // First priming collect so rate counters are ready on the next Sample()
                if (PdhCollectQueryData(_pdhQuery) == 0)
                {
                    _pdhPrimed = true;
                }
            }
            catch
            {
                ClosePdh();
            }
        }

        private void InitNvml()
        {
            try
            {
                // Ensure nvml.dll can be found even if located in NVIDIA NVSMI folder
                if (!NativeLibrary.TryLoad("nvml.dll", out _))
                {
                    string fallback = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                        @"NVIDIA Corporation\NVSMI\nvml.dll");
                    if (!File.Exists(fallback) || !NativeLibrary.TryLoad(fallback, out _))
                    {
                        return;
                    }
                }

                if (nvmlInit_v2() != 0) return;

                if (nvmlDeviceGetCount_v2(out uint count) == 0 && count > 0)
                {
                    if (nvmlDeviceGetHandleByIndex_v2(0, out IntPtr dev) == 0 && dev != IntPtr.Zero)
                    {
                        _nvmlDevice = dev;
                        _nvmlAvailable = true;

                        var nameBuf = new StringBuilder(96);
                        if (nvmlDeviceGetName(dev, nameBuf, (uint)nameBuf.Capacity) == 0 && nameBuf.Length > 0)
                        {
                            _gpuFullName = nameBuf.ToString().Trim();
                            _gpuShortName = ShortenGpuName(_gpuFullName);
                        }
                    }
                }

                if (!_nvmlAvailable)
                {
                    nvmlShutdown();
                }
            }
            catch
            {
                _nvmlAvailable = false;
            }
        }

        private void InitLibreHardwareMonitor()
        {
            // Enable LHM CPU when elevated (PawnIO gives live CPU die temp & MSR clocks/power),
            // and enable LHM GPU only when NVML didn't detect an NVIDIA GPU (for AMD / Intel Arc).
            bool wantCpu = _isElevated;
            bool wantGpu = !_nvmlAvailable;
            if (!wantCpu && !wantGpu) return;

            try
            {
                _lhmComputer = new Computer
                {
                    IsCpuEnabled = wantCpu,
                    IsGpuEnabled = wantGpu,
                    IsMotherboardEnabled = false,
                    IsMemoryEnabled = false,
                    IsStorageEnabled = false,
                    IsNetworkEnabled = false,
                    IsControllerEnabled = false,
                    IsBatteryEnabled = false,
                    IsPsuEnabled = false
                };
                _lhmComputer.Open();
                _lhmOpened = true;
            }
            catch
            {
                _lhmOpened = false;
                try { _lhmComputer?.Close(); } catch { }
                _lhmComputer = null;
            }
        }

        public HardwareSnapshot Sample()
        {
            lock (_lock)
            {
                if (_disposed)
                {
                    return new HardwareSnapshot { CpuName = _cpuShortName, GpuName = _gpuShortName, IsElevated = _isElevated };
                }

                double? cpuClockMhz = null;
                double? cpuLoadPct = null;
                double? cpuTempC = null;
                double? cpuPowerW = null;

                double? gpuTempC = null;
                double? gpuPowerW = null;
                double? gpuClockMhz = null;
                double? gpuLoadPct = null;

                double? dramPowerW = null;
                double? platformPowerW = null;

                string cpuClockSource = "None";
                string cpuTempSource = "None";
                string cpuPowerSource = "None";
                string gpuSource = "None";

                // 1. Native Windows PDH (CPU Clock, Load, RAPL Power, DRAM, PSYS — zero admin)
                SamplePdh(ref cpuClockMhz, ref cpuLoadPct, ref cpuPowerW, ref dramPowerW, ref platformPowerW, ref cpuClockSource, ref cpuPowerSource);

                // 2. Native NVIDIA NVML (GPU Temp, Power, Clock, Load — zero admin)
                SampleNvml(ref gpuTempC, ref gpuPowerW, ref gpuClockMhz, ref gpuLoadPct, ref gpuSource);

                // 3. LibreHardwareMonitorLib (PawnIO CPU Temp/Power/Clock when Admin, or AMD/Intel GPU)
                SampleLibreHardwareMonitor(
                    ref cpuClockMhz, ref cpuLoadPct, ref cpuTempC, ref cpuPowerW,
                    ref gpuTempC, ref gpuPowerW, ref gpuClockMhz, ref gpuLoadPct,
                    ref cpuClockSource, ref cpuTempSource, ref cpuPowerSource, ref gpuSource);

                // 4. Optional zero-admin external bridges if CPU temp is still missing
                if (!cpuTempC.HasValue)
                {
                    if (TrySampleHwInfoSharedMemory(ref cpuTempC, ref cpuPowerW, ref cpuClockMhz, ref gpuTempC, ref gpuPowerW))
                    {
                        if (cpuTempC.HasValue) cpuTempSource = "HWiNFO";
                        if (cpuPowerW.HasValue && cpuPowerSource == "None") cpuPowerSource = "HWiNFO";
                        if (cpuClockMhz.HasValue && cpuClockSource == "None") cpuClockSource = "HWiNFO";
                        if (gpuTempC.HasValue && gpuSource == "None") gpuSource = "HWiNFO";
                    }
                }

                if (!cpuTempC.HasValue)
                {
                    if (TrySampleExternalLhmWmiThrottled(ref cpuTempC, ref cpuPowerW))
                    {
                        if (cpuTempC.HasValue) cpuTempSource = "LHM-WMI";
                        if (cpuPowerW.HasValue && cpuPowerSource == "None") cpuPowerSource = "LHM-WMI";
                    }
                }

                bool needsAdminForCpuTemp = !cpuTempC.HasValue && !_isElevated;

                return new HardwareSnapshot
                {
                    CpuName = _cpuShortName,
                    CpuClockMhz = cpuClockMhz,
                    CpuLoadPercent = cpuLoadPct,
                    CpuTempC = cpuTempC,
                    CpuPowerWatts = cpuPowerW,

                    GpuName = _gpuShortName,
                    GpuTempC = gpuTempC,
                    GpuPowerWatts = gpuPowerW,
                    GpuClockMhz = gpuClockMhz,
                    GpuLoadPercent = gpuLoadPct,

                    DramPowerWatts = dramPowerW,
                    PlatformPowerWatts = platformPowerW,

                    IsElevated = _isElevated,
                    NeedsAdminForCpuTemp = needsAdminForCpuTemp,
                    CpuClockSource = cpuClockSource,
                    CpuTempSource = cpuTempSource,
                    CpuPowerSource = cpuPowerSource,
                    GpuSource = gpuSource
                };
            }
        }

        private void SamplePdh(
            ref double? cpuClockMhz,
            ref double? cpuLoadPct,
            ref double? cpuPowerW,
            ref double? dramPowerW,
            ref double? platformPowerW,
            ref string cpuClockSource,
            ref string cpuPowerSource)
        {
            if (_pdhQuery == IntPtr.Zero) return;

            try
            {
                if (PdhCollectQueryData(_pdhQuery) != 0) return;

                if (!_pdhPrimed)
                {
                    _pdhPrimed = true;
                    return;
                }

                double? baseFreq = ReadPdhDouble(_cCpuFreq);
                double? perfPct = ReadPdhDouble(_cCpuPerf);
                double? utilPct = ReadPdhDouble(_cCpuUtil);

                if (baseFreq.HasValue && baseFreq.Value > 100)
                {
                    double effMhz = perfPct.HasValue && perfPct.Value > 1.0
                        ? baseFreq.Value * (perfPct.Value / 100.0)
                        : baseFreq.Value;
                    if (effMhz >= 200 && effMhz <= 10000)
                    {
                        cpuClockMhz = effMhz;
                        cpuClockSource = "PDH";
                    }
                }

                if (utilPct.HasValue && utilPct.Value >= 0)
                {
                    cpuLoadPct = Math.Min(100.0, utilPct.Value);
                }

                double? raplPkgMw = ReadPdhDouble(_cRaplPkg);
                if (raplPkgMw.HasValue && raplPkgMw.Value > 50.0 && raplPkgMw.Value < 600000.0)
                {
                    cpuPowerW = raplPkgMw.Value / 1000.0;
                    cpuPowerSource = "PDH-RAPL";
                }
                else
                {
                    double? raplPp0Mw = ReadPdhDouble(_cRaplPp0);
                    if (raplPp0Mw.HasValue && raplPp0Mw.Value > 50.0 && raplPp0Mw.Value < 600000.0)
                    {
                        cpuPowerW = raplPp0Mw.Value / 1000.0;
                        cpuPowerSource = "PDH-RAPL-PP0";
                    }
                }

                double? raplDramMw = ReadPdhDouble(_cRaplDram);
                if (raplDramMw.HasValue && raplDramMw.Value > 50.0 && raplDramMw.Value < 150000.0)
                {
                    dramPowerW = raplDramMw.Value / 1000.0;
                }

                double? raplPsysMw = ReadPdhDouble(_cRaplPsys);
                if (raplPsysMw.HasValue && raplPsysMw.Value > 500.0 && raplPsysMw.Value < 600000.0)
                {
                    platformPowerW = raplPsysMw.Value / 1000.0;
                }
            }
            catch
            {
                // Ignore transient PDH glitches.
            }
        }

        private void SampleNvml(
            ref double? gpuTempC,
            ref double? gpuPowerW,
            ref double? gpuClockMhz,
            ref double? gpuLoadPct,
            ref string gpuSource)
        {
            if (!_nvmlAvailable || _nvmlDevice == IntPtr.Zero) return;

            try
            {
                if (nvmlDeviceGetTemperature(_nvmlDevice, 0, out uint temp) == 0 && temp > 0 && temp < 130)
                {
                    gpuTempC = temp;
                    gpuSource = "NVML";
                }

                if (nvmlDeviceGetPowerUsage(_nvmlDevice, out uint powerMw) == 0 && powerMw > 0 && powerMw < 1500000)
                {
                    gpuPowerW = powerMw / 1000.0;
                    gpuSource = "NVML";
                }

                if (nvmlDeviceGetClockInfo(_nvmlDevice, 0, out uint clkMhz) == 0 && clkMhz > 0 && clkMhz < 6000)
                {
                    gpuClockMhz = clkMhz;
                    gpuSource = "NVML";
                }

                if (nvmlDeviceGetUtilizationRates(_nvmlDevice, out NvmlUtilization util) == 0 && util.gpu <= 100)
                {
                    gpuLoadPct = util.gpu;
                    gpuSource = "NVML";
                }
            }
            catch
            {
                // Ignore transient NVML driver call errors.
            }
        }

        private void SampleLibreHardwareMonitor(
            ref double? cpuClockMhz,
            ref double? cpuLoadPct,
            ref double? cpuTempC,
            ref double? cpuPowerW,
            ref double? gpuTempC,
            ref double? gpuPowerW,
            ref double? gpuClockMhz,
            ref double? gpuLoadPct,
            ref string cpuClockSource,
            ref string cpuTempSource,
            ref string cpuPowerSource,
            ref string gpuSource)
        {
            if (!_lhmOpened || _lhmComputer == null) return;

            try
            {
                foreach (IHardware hw in _lhmComputer.Hardware)
                {
                    hw.Update();

                    if (hw.HardwareType == HardwareType.Cpu)
                    {
                        double? pkgTemp = null;
                        double? coreMaxTemp = null;
                        double? maxClock = null;
                        double? pkgPower = null;
                        double? totalLoad = null;

                        foreach (ISensor s in hw.Sensors)
                        {
                            if (!s.Value.HasValue) continue;
                            double val = s.Value.Value;
                            string name = s.Name ?? "";

                            if (s.SensorType == SensorType.Temperature && val > 5 && val < 125)
                            {
                                if (name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                                    name.Equals("Core Package", StringComparison.OrdinalIgnoreCase) ||
                                    name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.IndexOf("Tdie", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                    name.Equals("Package", StringComparison.OrdinalIgnoreCase))
                                {
                                    pkgTemp = val;
                                }
                                else if (name.Equals("Core Max", StringComparison.OrdinalIgnoreCase) ||
                                         name.Equals("Core Average", StringComparison.OrdinalIgnoreCase))
                                {
                                    coreMaxTemp ??= val;
                                }
                                else if (name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 &&
                                         name.IndexOf("Distance", StringComparison.OrdinalIgnoreCase) < 0)
                                {
                                    if (!coreMaxTemp.HasValue || val > coreMaxTemp.Value)
                                    {
                                        coreMaxTemp = val;
                                    }
                                }
                            }
                            else if (s.SensorType == SensorType.Power && val > 0.1 && val < 600)
                            {
                                if (name.Equals("CPU Package", StringComparison.OrdinalIgnoreCase) ||
                                    name.Equals("Package", StringComparison.OrdinalIgnoreCase))
                                {
                                    pkgPower = val;
                                }
                                else if (!pkgPower.HasValue && name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    pkgPower = val;
                                }
                            }
                            else if (s.SensorType == SensorType.Clock && val >= 200 && val <= 10000)
                            {
                                if (name.IndexOf("Bus", StringComparison.OrdinalIgnoreCase) < 0 &&
                                    (!maxClock.HasValue || val > maxClock.Value))
                                {
                                    maxClock = val;
                                }
                            }
                            else if (s.SensorType == SensorType.Load &&
                                     name.Equals("CPU Total", StringComparison.OrdinalIgnoreCase) &&
                                     val >= 0 && val <= 100)
                            {
                                totalLoad = val;
                            }
                        }

                        double? resolvedTemp = pkgTemp ?? coreMaxTemp;
                        if (resolvedTemp.HasValue)
                        {
                            cpuTempC = resolvedTemp;
                            cpuTempSource = "LHM-PawnIO";
                        }

                        if (!cpuPowerW.HasValue && pkgPower.HasValue)
                        {
                            cpuPowerW = pkgPower;
                            cpuPowerSource = "LHM-PawnIO";
                        }

                        if (!cpuClockMhz.HasValue && maxClock.HasValue)
                        {
                            cpuClockMhz = maxClock;
                            cpuClockSource = "LHM-PawnIO";
                        }

                        if (!cpuLoadPct.HasValue && totalLoad.HasValue)
                        {
                            cpuLoadPct = totalLoad;
                        }
                    }
                    else if (!_nvmlAvailable &&
                             (hw.HardwareType == HardwareType.GpuNvidia ||
                              hw.HardwareType == HardwareType.GpuAmd ||
                              hw.HardwareType == HardwareType.GpuIntel))
                    {
                        if (_gpuFullName == "GPU" && !string.IsNullOrWhiteSpace(hw.Name))
                        {
                            _gpuFullName = hw.Name.Trim();
                            _gpuShortName = ShortenGpuName(_gpuFullName);
                        }

                        foreach (ISensor s in hw.Sensors)
                        {
                            if (!s.Value.HasValue) continue;
                            double val = s.Value.Value;
                            string name = s.Name ?? "";

                            if (s.SensorType == SensorType.Temperature && val > 5 && val < 130 &&
                                (name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 || !gpuTempC.HasValue))
                            {
                                gpuTempC = val;
                                gpuSource = "LHM";
                            }
                            else if (s.SensorType == SensorType.Power && val > 0.1 && val < 1000 &&
                                     (name.IndexOf("Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      name.IndexOf("Total", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                      !gpuPowerW.HasValue))
                            {
                                gpuPowerW = val;
                                gpuSource = "LHM";
                            }
                            else if (s.SensorType == SensorType.Clock && val > 50 && val < 6000 &&
                                     name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                gpuClockMhz = val;
                                gpuSource = "LHM";
                            }
                            else if (s.SensorType == SensorType.Load && val >= 0 && val <= 100 &&
                                     name.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                gpuLoadPct = val;
                                gpuSource = "LHM";
                            }
                        }
                    }
                }
            }
            catch
            {
                // Keep widget resilient if hardware provider throws.
            }
        }

        private static bool TrySampleHwInfoSharedMemory(
            ref double? cpuTempC,
            ref double? cpuPowerW,
            ref double? cpuClockMhz,
            ref double? gpuTempC,
            ref double? gpuPowerW)
        {
            // Ultra-fast zero-exception existence check before opening MemoryMappedFile
            IntPtr probe = OpenFileMapping(0x0004 /* FILE_MAP_READ */, false, @"Global\HWiNFO_SENS_SM2");
            if (probe == IntPtr.Zero) return false;
            CloseHandle(probe);

            try
            {
                using MemoryMappedFile mmf = MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2", MemoryMappedFileRights.Read);
                using MemoryMappedViewAccessor view = mmf.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);

                uint sig = view.ReadUInt32(0);
                if (sig != 0x53695748) return false; // 'HWiS'

                uint readingOffset = view.ReadUInt32(28);
                uint readingSize = view.ReadUInt32(32);
                uint readingCount = view.ReadUInt32(36);
                if (readingSize < 312 || readingCount == 0 || readingCount > 4096) return false;

                bool foundAny = false;
                byte[] labelBuf = new byte[128];

                for (uint i = 0; i < readingCount; i++)
                {
                    long pos = readingOffset + (long)i * readingSize;
                    int rType = view.ReadInt32(pos); // 1=Temp, 2=Volt, 3=Fan, 4=Current, 5=Power, 6=Clock
                    if (rType != 1 && rType != 5 && rType != 6) continue;

                    view.ReadArray(pos + 12, labelBuf, 0, 128);
                    string label = ReadNullTerminatedAscii(labelBuf);
                    double value = view.ReadDouble(pos + 284);

                    if (rType == 1 && value > 5 && value < 125)
                    {
                        if (!cpuTempC.HasValue &&
                            (label.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             label.IndexOf("CPU (Tctl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                             label.IndexOf("Core Max", StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            cpuTempC = value;
                            foundAny = true;
                        }
                        else if (!gpuTempC.HasValue && label.Equals("GPU Temperature", StringComparison.OrdinalIgnoreCase))
                        {
                            gpuTempC = value;
                            foundAny = true;
                        }
                    }
                    else if (rType == 5 && value > 0.1 && value < 1000)
                    {
                        if (!cpuPowerW.HasValue && label.IndexOf("CPU Package Power", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            cpuPowerW = value;
                            foundAny = true;
                        }
                        else if (!gpuPowerW.HasValue && label.IndexOf("GPU Power", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            gpuPowerW = value;
                            foundAny = true;
                        }
                    }
                    else if (rType == 6 && !cpuClockMhz.HasValue && value >= 200 && value <= 10000 &&
                             label.IndexOf("Core", StringComparison.OrdinalIgnoreCase) >= 0 &&
                             label.IndexOf("Clock", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cpuClockMhz = value;
                        foundAny = true;
                    }
                }

                return foundAny;
            }
            catch
            {
                return false;
            }
        }

        private bool TrySampleExternalLhmWmiThrottled(ref double? cpuTempC, ref double? cpuPowerW)
        {
            // Probe for external LibreHardwareMonitor / OpenHardwareMonitor at most once per 60s
            // so we never pay Process enumeration cost on every 2-second tick.
            DateTime now = DateTime.UtcNow;
            if (!_externalWmiAvailable && (now - _lastExternalWmiProbeUtc) < TimeSpan.FromSeconds(60))
            {
                return false;
            }
            _lastExternalWmiProbeUtc = now;

            bool hasLhm = Process.GetProcessesByName("LibreHardwareMonitor").Length > 0;
            bool hasOhm = !hasLhm && Process.GetProcessesByName("OpenHardwareMonitor").Length > 0;
            if (!hasLhm && !hasOhm)
            {
                _externalWmiAvailable = false;
                return false;
            }

            _externalWmiAvailable = true;
            string ns = hasLhm ? @"root\LibreHardwareMonitor" : @"root\OpenHardwareMonitor";
            try
            {
                using var searcher = new ManagementObjectSearcher(
                    ns,
                    "SELECT Name, SensorType, Value FROM Sensor WHERE SensorType='Temperature' OR SensorType='Power'");
                bool found = false;
                foreach (ManagementObject obj in searcher.Get())
                {
                    string name = obj["Name"]?.ToString() ?? "";
                    string type = obj["SensorType"]?.ToString() ?? "";
                    if (obj["Value"] == null) continue;
                    double val = Convert.ToDouble(obj["Value"]);

                    if (type == "Temperature" && !cpuTempC.HasValue && val > 5 && val < 125 &&
                        (name.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         name.IndexOf("Tctl", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         name.IndexOf("Core Max", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        cpuTempC = val;
                        found = true;
                    }
                    else if (type == "Power" && !cpuPowerW.HasValue && val > 0.1 && val < 600 &&
                             name.IndexOf("CPU Package", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        cpuPowerW = val;
                        found = true;
                    }
                }
                return found;
            }
            catch
            {
                return false;
            }
        }

        private static double? ReadPdhDouble(IntPtr counter)
        {
            if (counter == IntPtr.Zero) return null;
            if (PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE, IntPtr.Zero, out PDH_FMT_COUNTERVALUE val) == 0 &&
                (val.CStatus == 0 || val.CStatus == 1))
            {
                if (!double.IsNaN(val.doubleValue) && !double.IsInfinity(val.doubleValue))
                {
                    return val.doubleValue;
                }
            }
            return null;
        }

        private static string ReadNullTerminatedAscii(byte[] buffer)
        {
            int len = Array.IndexOf(buffer, (byte)0);
            if (len < 0) len = buffer.Length;
            return Encoding.ASCII.GetString(buffer, 0, len).Trim();
        }

        private static string ReadCpuNameFromRegistry()
        {
            try
            {
                using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                    @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", writable: false);
                if (key?.GetValue("ProcessorNameString") is string raw && !string.IsNullOrWhiteSpace(raw))
                {
                    return raw.Trim();
                }
            }
            catch { }
            return "CPU";
        }

        private static string ShortenCpuName(string fullName)
        {
            string s = fullName
                .Replace("Intel(R) ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Core(TM) ", "Core ", StringComparison.OrdinalIgnoreCase)
                .Replace("AMD ", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" Processor", "", StringComparison.OrdinalIgnoreCase);

            int atIdx = s.IndexOf(" @", StringComparison.Ordinal);
            if (atIdx > 0) s = s.Substring(0, atIdx);

            while (s.Contains("  ", StringComparison.Ordinal))
            {
                s = s.Replace("  ", " ", StringComparison.Ordinal);
            }
            return s.Trim();
        }

        private static string ShortenGpuName(string fullName)
        {
            string s = fullName
                .Replace("NVIDIA GeForce ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("NVIDIA ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("AMD Radeon(TM) ", "Radeon ", StringComparison.OrdinalIgnoreCase)
                .Replace("AMD ", "", StringComparison.OrdinalIgnoreCase)
                .Replace("Intel(R) ", "Intel ", StringComparison.OrdinalIgnoreCase);
            return s.Trim();
        }

        private void ClosePdh()
        {
            if (_pdhQuery != IntPtr.Zero)
            {
                try { PdhCloseQuery(_pdhQuery); } catch { }
                _pdhQuery = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;

                ClosePdh();

                if (_nvmlAvailable)
                {
                    try { nvmlShutdown(); } catch { }
                    _nvmlAvailable = false;
                }

                if (_lhmOpened && _lhmComputer != null)
                {
                    try { _lhmComputer.Close(); } catch { }
                    _lhmOpened = false;
                    _lhmComputer = null;
                }
            }
        }

        // --- PDH Interop ---
        private const uint PDH_FMT_DOUBLE = 0x00000200;

        [StructLayout(LayoutKind.Explicit)]
        private struct PDH_FMT_COUNTERVALUE
        {
            [FieldOffset(0)] public uint CStatus;
            [FieldOffset(8)] public double doubleValue;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr hQuery);

        [DllImport("pdh.dll")]
        private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, IntPtr lpdwType, out PDH_FMT_COUNTERVALUE pValue);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr hQuery);

        // --- NVML Interop ---
        [StructLayout(LayoutKind.Sequential)]
        private struct NvmlUtilization
        {
            public uint gpu;
            public uint memory;
        }

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlInit_v2();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlShutdown();

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out IntPtr device);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
        private static extern int nvmlDeviceGetName(IntPtr device, StringBuilder name, uint length);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetTemperature(IntPtr device, int sensorType, out uint temp);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetPowerUsage(IntPtr device, out uint powerMilliwatts);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetClockInfo(IntPtr device, int clockType, out uint clockMhz);

        [DllImport("nvml.dll", CallingConvention = CallingConvention.Cdecl)]
        private static extern int nvmlDeviceGetUtilizationRates(IntPtr device, out NvmlUtilization utilization);

        // --- Zero-Exception Shared Memory Probe ---
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr OpenFileMapping(uint dwDesiredAccess, bool bInheritHandle, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
