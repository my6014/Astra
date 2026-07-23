using CommunityToolkit.Mvvm.ComponentModel;

namespace Astra.Core.ViewModels;

public partial class MainViewModel : ObservableObject
{
    [ObservableProperty]
    private string _title = "ASTRA CORE";

    [ObservableProperty]
    private bool _isOnline;

    [ObservableProperty]
    private string _statusText = "Waiting...";

    [ObservableProperty]
    private double _cpuUsage;

    [ObservableProperty]
    private double _memoryUsage;
}
