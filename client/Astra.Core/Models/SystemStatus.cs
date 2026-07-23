namespace Astra.Core.Models;

public class SystemStatus
{
    public double CpuUsage { get; set; }
    public double MemoryUsage { get; set; }
    public double MemoryTotalMb { get; set; }
    public double MemoryUsedMb { get; set; }
    public double? GpuUsage { get; set; }
    public double? BatteryPercent { get; set; }
    public bool IsOnline { get; set; }
    public int ProcessCount { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.Now;
}
