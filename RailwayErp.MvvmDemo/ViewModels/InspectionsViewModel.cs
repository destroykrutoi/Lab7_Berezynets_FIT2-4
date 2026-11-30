using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Models;
using RailwayErp.MvvmDemo.Services;

namespace RailwayErp.MvvmDemo.ViewModels;

// Список актів огляду: індикатор мережі, реакція на струшування, перехід до карти
public partial class InspectionsViewModel : ObservableObject
{
    private readonly IInspectionRepository _repository;
    private readonly INetworkService _network;
    private readonly ISyncService _sync;
    private readonly IShakeDetector _shake;
    private readonly ILogger<InspectionsViewModel> _logger;

    public InspectionsViewModel(IInspectionRepository repository, INetworkService network, ISyncService sync,
        IShakeDetector shake, ILogger<InspectionsViewModel> logger)
    {
        _repository = repository;
        _network = network;
        _sync = sync;
        _shake = shake;
        _logger = logger;

        // події мережі приходять не з UI-потоку
        _network.StatusChanged += (_, online) => MainThread.BeginInvokeOnMainThread(() =>
        {
            UpdateNetwork();
            SyncMessage = online ? "З'єднання відновлено — запущено синхронізацію черги" : "Немає мережі — зміни чекають у черзі";
        });
        UpdateNetwork();
    }

    public ObservableCollection<WagonInspection> Inspections { get; } = new();

    [ObservableProperty] private string _networkText = string.Empty;
    [ObservableProperty] private bool _isOnline;
    [ObservableProperty] private string _syncMessage = string.Empty;
    [ObservableProperty] private string _shakeText = string.Empty;
    [ObservableProperty] private bool _isEmpty;

    [RelayCommand]
    private async Task LoadAsync()
    {
        try
        {
            Inspections.Clear();
            foreach (var i in await _repository.GetAllAsync())
                Inspections.Add(i);
            IsEmpty = Inspections.Count == 0;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка завантаження актів огляду");
            SyncMessage = "Не вдалося завантажити акти — деталі в журналі";
        }
    }

    [RelayCommand]
    private Task AddAsync() => Shell.Current.GoToAsync("inspectionedit");

    [RelayCommand]
    private Task OpenAsync(WagonInspection? item) =>
        item is null ? Task.CompletedTask : Shell.Current.GoToAsync($"inspectiondetail?id={item.Id}");

    [RelayCommand]
    private Task MapAsync() => Shell.Current.GoToAsync("inspectionmap");

    [RelayCommand]
    private async Task SyncAsync() => SyncMessage = (await _sync.SyncAsync()).Message;

    // сенсор працює лише поки сторінка на екрані (OnAppearing / OnDisappearing)
    public void StartSensors()
    {
        if (!_shake.IsSupported)
        {
            ShakeText = "Акселерометр недоступний на цьому пристрої — швидке повідомлення через кнопку";
            return;
        }
        _shake.Shaken += OnShaken;
        _shake.Start();
        ShakeText = "Струсніть пристрій, щоб швидко повідомити про інцидент";
    }

    public void StopSensors()
    {
        _shake.Shaken -= OnShaken;
        _shake.Stop();
    }

    private void OnShaken(object? sender, EventArgs e) =>
        // подія акселерометра надходить у фоновому потоці — навігація лише в UI-потоці
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            StopSensors();
            await Shell.Current.GoToAsync("inspectionedit?incident=1");
        });

    [RelayCommand]
    private Task IncidentAsync() => Shell.Current.GoToAsync("inspectionedit?incident=1");

    private void UpdateNetwork()
    {
        IsOnline = _network.IsOnline;
        NetworkText = _network.ConnectionText;
    }
}
