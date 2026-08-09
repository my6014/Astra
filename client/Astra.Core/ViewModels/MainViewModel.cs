using CommunityToolkit.Mvvm.ComponentModel;

namespace Astra.Core.ViewModels;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _title = "ASTRA CORE";

    [ObservableProperty]
    private bool _isOnline;

    [ObservableProperty]
    private string _statusText = "Initializing...";

    [ObservableProperty]
    private double _cpuUsage;

    [ObservableProperty]
    private double _memoryUsage;

    [ObservableProperty]
    private double _memoryUsedGb;

    [ObservableProperty]
    private double _memoryTotalGb;

    [ObservableProperty]
    private int _processCount;

    [ObservableProperty]
    private string _uptime = "00:00:00";

    [ObservableProperty]
    private bool _networkOnline;
}
