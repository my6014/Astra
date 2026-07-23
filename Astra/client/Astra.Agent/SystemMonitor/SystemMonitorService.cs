using System.Diagnostics;
using Astra.Core.Models;

namespace Astra.Agent.SystemMonitor;

public class SystemMonitorService
{
    private readonly PerformanceCounter _cpuCounter;
    private readonly PerformanceCounter _memCounter;
    private readonly object _lock = new();

    public SystemMonitorService()
    {
        _cpuCounter = new PerformanceCounter("Processor", "% Processor Time", "_Total");
        _memCounter = new PerformanceCounter("Memory", "Available MBytes");
        _cpuCounter.NextValue();
        _memCounter.NextValue();
    }

    public SystemStatus GetStatus()
    {
        lock (_lock)
        {
            var cpu = _cpuCounter.NextValue();
            var availableMb = _memCounter.NextValue();
            var totalMb = GetTotalMemoryMb();
            var usedMb = totalMb - availableMb;
            var memPercent = totalMb > 0 ? (usedMb / totalMb) * 100 : 0;

            return new SystemStatus
            {
                CpuUsage = Math.Round(cpu, 1),
                MemoryUsage = Math.Round(memPercent, 1),
                MemoryTotalMb = Math.Round(totalMb, 0),
                MemoryUsedMb = Math.Round(usedMb, 0),
                IsOnline = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable(),
                ProcessCount = Process.GetProcesses().Length,
                BatteryPercent = GetBatteryPercent(),
                GpuUsage = null,
                Timestamp = DateTime.Now
            };
        }
    }

    private static double GetTotalMemoryMb()
    {
        try
        {
            var info = new Microsoft.VisualBasic.Devices.ComputerInfo();
            return info.TotalPhysicalMemory / (1024 * 1024);
        }
        catch
        {
            return 8192;
        }
    }

    private static double? GetBatteryPercent()
    {
        try
        {
            var power = System.Windows.SystemParameters.PowerLineStatus;
            return null;
        }
        catch
        {
            return null;
        }
    }
}
