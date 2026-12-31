using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace TehranWidget.Services
{
    public sealed class LaptopPowerSnapshot
    {
        public bool HasBattery { get; init; }
        public bool IsAcOnline { get; init; }
        public bool IsCharging { get; init; }
        public bool IsDischarging { get; init; }
        public int? BatteryPercent { get; init; }
        /// <summary>Signed battery power rate in Watts: positive = charging input, negative = discharging drain.</summary>
        public double? RateWatts { get; init; }
        public double? VoltageVolts { get; init; }
        public double? RemainingWh { get; init; }
        public double? FullChargedWh { get; init; }
        public string Source { get; init; } = "None";
    }

    /// <summary>
    /// Ultra-low-CPU, zero-admin native Windows battery &amp; power-input reader using
    /// SetupAPI + IOCTL_BATTERY_QUERY_STATUS (with GetSystemPowerStatus fallback).
    /// </summary>
    public static class LaptopPowerService
    {
        private static readonly Guid GuidDevClassBattery = new Guid("72631e54-78a4-11d0-bcf7-00aa00b7b32a");

        private const uint DIGCF_PRESENT = 0x00000002;
        private const uint DIGCF_DEVICEINTERFACE = 0x00000010;
        private const uint GENERIC_READ = 0x80000000;
        private const uint GENERIC_WRITE = 0x40000000;
        private const uint FILE_SHARE_READ = 0x00000001;
        private const uint FILE_SHARE_WRITE = 0x00000002;
        private const uint OPEN_EXISTING = 3;
        private const uint FILE_ATTRIBUTE_NORMAL = 0x80;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        private const uint IOCTL_BATTERY_QUERY_TAG = 0x00294040;
        private const uint IOCTL_BATTERY_QUERY_INFORMATION = 0x00294044;
        private const uint IOCTL_BATTERY_QUERY_STATUS = 0x0029404C;

        private const uint BATTERY_POWER_ON_LINE = 0x00000001;
        private const uint BATTERY_DISCHARGING = 0x00000002;
        private const uint BATTERY_CHARGING = 0x00000004;
        private const uint BATTERY_UNKNOWN_CAPACITY = 0xFFFFFFFF;
        private const uint BATTERY_UNKNOWN_VOLTAGE = 0xFFFFFFFF;
        private const int BATTERY_UNKNOWN_RATE = unchecked((int)0x80000000);

        private static List<string>? _cachedPaths;
        private static DateTime _lastEnumUtc = DateTime.MinValue;

        public static LaptopPowerSnapshot Sample()
        {
            try
            {
                List<string> paths = GetBatteryDevicePaths();
                if (paths.Count > 0)
                {
                    bool anyBattery = false;
                    bool acOnline = false;
                    bool charging = false;
                    bool discharging = false;
                    double totalRateW = 0.0;
                    bool hasRate = false;
                    double totalRemainMwh = 0.0;
                    double totalFullMwh = 0.0;
                    double? voltageV = null;

                    foreach (string path in paths)
                    {
                        if (TryQuerySingleBattery(path, out var info, out var status))
                        {
                            anyBattery = true;
                            if ((status.PowerState & BATTERY_POWER_ON_LINE) != 0) acOnline = true;
                            if ((status.PowerState & BATTERY_CHARGING) != 0) charging = true;
                            if ((status.PowerState & BATTERY_DISCHARGING) != 0) discharging = true;

                            if (status.Rate != BATTERY_UNKNOWN_RATE)
                            {
                                totalRateW += status.Rate / 1000.0;
                                hasRate = true;
                            }

                            if (status.Capacity != BATTERY_UNKNOWN_CAPACITY && info.FullChargedCapacity > 0 && info.FullChargedCapacity != BATTERY_UNKNOWN_CAPACITY)
                            {
                                totalRemainMwh += status.Capacity;
                                totalFullMwh += info.FullChargedCapacity;
                            }

                            if (!voltageV.HasValue && status.Voltage != BATTERY_UNKNOWN_VOLTAGE && status.Voltage > 0)
                            {
                                voltageV = status.Voltage / 1000.0;
                            }
                        }
                    }

                    if (anyBattery)
                    {
                        int? pct = null;
                        if (totalFullMwh > 0)
                        {
                            pct = Math.Clamp((int)Math.Round((totalRemainMwh * 100.0) / totalFullMwh), 0, 100);
                        }
                        else if (GetSystemPowerStatus(out SYSTEM_POWER_STATUS sps) && sps.BatteryLifePercent <= 100)
                        {
                            pct = sps.BatteryLifePercent;
                        }

                        // Normalize sign: if discharging and rate is reported positive, negate it.
                        if (hasRate && discharging && !charging && totalRateW > 0)
                        {
                            totalRateW = -totalRateW;
                        }

                        return new LaptopPowerSnapshot
                        {
                            HasBattery = true,
                            IsAcOnline = acOnline,
                            IsCharging = charging,
                            IsDischarging = discharging,
                            BatteryPercent = pct,
                            RateWatts = hasRate ? totalRateW : null,
                            VoltageVolts = voltageV,
                            RemainingWh = totalFullMwh > 0 ? totalRemainMwh / 1000.0 : null,
                            FullChargedWh = totalFullMwh > 0 ? totalFullMwh / 1000.0 : null,
                            Source = "Battery-IOCTL"
                        };
                    }
                }
            }
            catch
            {
                // Fall back to GetSystemPowerStatus below.
            }

            if (GetSystemPowerStatus(out SYSTEM_POWER_STATUS fallback))
            {
                bool hasBattery = (fallback.BatteryFlag & 128) == 0 && fallback.BatteryFlag != 255;
                bool acOnline = fallback.ACLineStatus == 1;
                bool charging = (fallback.BatteryFlag & 8) != 0;
                int? pct = fallback.BatteryLifePercent <= 100 ? fallback.BatteryLifePercent : null;

                return new LaptopPowerSnapshot
                {
                    HasBattery = hasBattery,
                    IsAcOnline = acOnline,
                    IsCharging = charging,
                    IsDischarging = hasBattery && !acOnline,
                    BatteryPercent = hasBattery ? pct : null,
                    RateWatts = null,
                    Source = hasBattery ? "SystemPowerStatus" : "DesktopAC"
                };
            }

            return new LaptopPowerSnapshot
            {
                HasBattery = false,
                IsAcOnline = true,
                Source = "DesktopAC"
            };
        }

        private static List<string> GetBatteryDevicePaths()
        {
            if (_cachedPaths != null && (DateTime.UtcNow - _lastEnumUtc) < TimeSpan.FromSeconds(30))
            {
                return _cachedPaths;
            }

            var result = new List<string>();
            Guid guid = GuidDevClassBattery;
            IntPtr hDevInfo = SetupDiGetClassDevs(ref guid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (hDevInfo != INVALID_HANDLE_VALUE && hDevInfo != IntPtr.Zero)
            {
                try
                {
                    for (uint idx = 0; idx < 8; idx++)
                    {
                        var iface = new SP_DEVICE_INTERFACE_DATA
                        {
                            cbSize = Marshal.SizeOf<SP_DEVICE_INTERFACE_DATA>()
                        };
                        if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, idx, ref iface))
                        {
                            break;
                        }

                        uint reqSize = 0;
                        SetupDiGetDeviceInterfaceDetail(hDevInfo, ref iface, IntPtr.Zero, 0, out reqSize, IntPtr.Zero);
                        if (reqSize <= 4 || reqSize > 4096) continue;

                        IntPtr detailBuf = Marshal.AllocHGlobal((int)reqSize);
                        try
                        {
                            // cbSize of SP_DEVICE_INTERFACE_DETAIL_DATA_W is 8 on x64, 6 on x86
                            Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                            if (SetupDiGetDeviceInterfaceDetail(hDevInfo, ref iface, detailBuf, reqSize, out _, IntPtr.Zero))
                            {
                                string? devPath = Marshal.PtrToStringUni(IntPtr.Add(detailBuf, 4));
                                if (!string.IsNullOrWhiteSpace(devPath))
                                {
                                    result.Add(devPath);
                                }
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(detailBuf);
                        }
                    }
                }
                finally
                {
                    SetupDiDestroyDeviceInfoList(hDevInfo);
                }
            }

            _cachedPaths = result;
            _lastEnumUtc = DateTime.UtcNow;
            return result;
        }

        private static bool TryQuerySingleBattery(string devicePath, out BATTERY_INFORMATION info, out BATTERY_STATUS status)
        {
            info = default;
            status = default;

            IntPtr hBat = CreateFile(
                devicePath,
                GENERIC_READ | GENERIC_WRITE,
                FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero,
                OPEN_EXISTING,
                FILE_ATTRIBUTE_NORMAL,
                IntPtr.Zero);

            if (hBat == INVALID_HANDLE_VALUE || hBat == IntPtr.Zero)
            {
                return false;
            }

            try
            {
                uint wait = 0;
                uint tag = 0;
                if (!DeviceIoControl(hBat, IOCTL_BATTERY_QUERY_TAG, ref wait, 4, out tag, 4, out _, IntPtr.Zero) || tag == 0)
                {
                    return false;
                }

                var bqi = new BATTERY_QUERY_INFORMATION
                {
                    BatteryTag = tag,
                    InformationLevel = 0, // BatteryInformation
                    AtRate = 0
                };
                DeviceIoControl(
                    hBat,
                    IOCTL_BATTERY_QUERY_INFORMATION,
                    ref bqi,
                    Marshal.SizeOf<BATTERY_QUERY_INFORMATION>(),
                    out info,
                    Marshal.SizeOf<BATTERY_INFORMATION>(),
                    out _,
                    IntPtr.Zero);

                var bws = new BATTERY_WAIT_STATUS
                {
                    BatteryTag = tag,
                    Timeout = 0,
                    PowerState = 0,
                    LowCapacity = 0,
                    HighCapacity = 0
                };
                return DeviceIoControl(
                    hBat,
                    IOCTL_BATTERY_QUERY_STATUS,
                    ref bws,
                    Marshal.SizeOf<BATTERY_WAIT_STATUS>(),
                    out status,
                    Marshal.SizeOf<BATTERY_STATUS>(),
                    out _,
                    IntPtr.Zero);
            }
            finally
            {
                CloseHandle(hBat);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SP_DEVICE_INTERFACE_DATA
        {
            public int cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_QUERY_INFORMATION
        {
            public uint BatteryTag;
            public int InformationLevel;
            public int AtRate;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_INFORMATION
        {
            public uint Capabilities;
            public byte Technology;
            public byte Reserved0;
            public byte Reserved1;
            public byte Reserved2;
            public uint Chemistry;
            public uint DesignedCapacity;
            public uint FullChargedCapacity;
            public uint DefaultAlert1;
            public uint DefaultAlert2;
            public uint CriticalBias;
            public uint CycleCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_WAIT_STATUS
        {
            public uint BatteryTag;
            public uint Timeout;
            public uint PowerState;
            public uint LowCapacity;
            public uint HighCapacity;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BATTERY_STATUS
        {
            public uint PowerState;
            public uint Capacity;
            public uint Voltage;
            public int Rate;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SYSTEM_POWER_STATUS
        {
            public byte ACLineStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiEnumDeviceInterfaces(
            IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetupDiGetDeviceInterfaceDetail(
            IntPtr deviceInfoSet, ref SP_DEVICE_INTERFACE_DATA deviceInterfaceData,
            IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

        [DllImport("setupapi.dll", SetLastError = true)]
        private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFile(
            string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
            uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice, uint dwIoControlCode, ref uint lpInBuffer, int nInBufferSize,
            out uint lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice, uint dwIoControlCode, ref BATTERY_QUERY_INFORMATION lpInBuffer, int nInBufferSize,
            out BATTERY_INFORMATION lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(
            IntPtr hDevice, uint dwIoControlCode, ref BATTERY_WAIT_STATUS lpInBuffer, int nInBufferSize,
            out BATTERY_STATUS lpOutBuffer, int nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);
    }
}
