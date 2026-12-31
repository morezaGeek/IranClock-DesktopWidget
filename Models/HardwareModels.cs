using System;

namespace TehranWidget.Models
{
    public sealed class HardwareSnapshot
    {
        public string CpuName { get; init; } = "CPU";
        public double? CpuClockMhz { get; init; }
        public double? CpuLoadPercent { get; init; }
        public double? CpuTempC { get; init; }
        public double? CpuPowerWatts { get; init; }

        public string GpuName { get; init; } = "GPU";
        public double? GpuTempC { get; init; }
        public double? GpuPowerWatts { get; init; }
        public double? GpuClockMhz { get; init; }
        public double? GpuLoadPercent { get; init; }

        public double? DramPowerWatts { get; init; }
        public double? PlatformPowerWatts { get; init; }

        public bool IsElevated { get; init; }
        public bool NeedsAdminForCpuTemp { get; init; }
        public string CpuClockSource { get; init; } = "None";
        public string CpuTempSource { get; init; } = "None";
        public string CpuPowerSource { get; init; } = "None";
        public string GpuSource { get; init; } = "None";

        public double? TotalPowerWatts =>
            CpuPowerWatts.HasValue && GpuPowerWatts.HasValue
                ? CpuPowerWatts.Value + GpuPowerWatts.Value
                : CpuPowerWatts ?? GpuPowerWatts;
    }
}
