using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Models;
using RailwayErp.MvvmDemo.Services;

namespace RailwayErp.MvvmDemo.ViewModels;

// Карта актів огляду: колекція маркерів прив'язується до ItemsSource карти
public partial class InspectionMapViewModel : ObservableObject
{
    private readonly IInspectionRepository _repository;
    private readonly IMapLauncher _maps;
    private readonly ILogger<InspectionMapViewModel> _logger;

    public InspectionMapViewModel(IInspectionRepository repository, IMapLauncher maps,
        ILogger<InspectionMapViewModel> logger)
    {
        _repository = repository;
        _maps = maps;
        _logger = logger;
    }

    public ObservableCollection<InspectionPinItem> InspectionPins { get; } = new();

    [ObservableProperty] private string _summary = string.Empty;

    [RelayCommand]
    private async Task LoadAsync()
    {
        var all = await _repository.GetAllAsync();
        InspectionPins.Clear();
        foreach (var i in all.Where(i => i.HasLocation))
            InspectionPins.Add(new InspectionPinItem(i.Id, i.WagonNumber,
                $"{i.InspectedAt:dd.MM.yyyy HH:mm} — {i.DefectDescription}", i.Latitude!.Value, i.Longitude!.Value, i.Kind));
        Summary = $"На карті: {InspectionPins.Count} з {all.Count} актів (без координат: {all.Count - InspectionPins.Count})";
        _logger.LogDebug("Карта актів: {Count} маркерів", InspectionPins.Count);
    }

    // альтернатива для Windows: координати відкриваються в зовнішньому застосунку карт
    [RelayCommand]
    private async Task OpenInMapsAsync(InspectionPinItem? pin)
    {
        if (pin is null) return;
        await _maps.OpenAsync(pin.Latitude, pin.Longitude, $"Вагон {pin.WagonNumber}");
    }

    [RelayCommand]
    private Task BackAsync() => Shell.Current.GoToAsync("..");
}
