using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Models;
using RailwayErp.MvvmDemo.Services;

namespace RailwayErp.MvvmDemo.ViewModels;

// Деталі акта: фото, координати, відкриття в застосунку карт, видалення (лише адміністратор)
public partial class InspectionDetailViewModel : ObservableObject, IQueryAttributable
{
    private readonly IInspectionRepository _repository;
    private readonly IMapLauncher _maps;
    private readonly ISessionService _session;
    private readonly ILogger<InspectionDetailViewModel> _logger;

    public InspectionDetailViewModel(IInspectionRepository repository, IMapLauncher maps, ISessionService session,
        ILogger<InspectionDetailViewModel> logger)
    {
        _repository = repository;
        _maps = maps;
        _session = session;
        _logger = logger;
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenInMapsCommand))]
    private WagonInspection? _inspection;

    [ObservableProperty] private string _message = string.Empty;

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("id", out var value) || !int.TryParse(value?.ToString(), out var id)) return;
        try
        {
            Inspection = await _repository.GetByIdAsync(id);
            if (Inspection is null) Message = $"Акт з Id = {id} не знайдено";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Помилка відкриття акта Id = {InspectionId}", id);
            Message = "Не вдалося відкрити акт — деталі в журналі";
        }
    }

    private bool HasLocation() => Inspection?.HasLocation == true;

    [RelayCommand(CanExecute = nameof(HasLocation))]
    private async Task OpenInMapsAsync()
    {
        var i = Inspection!;
        if (!await _maps.OpenAsync(i.Latitude!.Value, i.Longitude!.Value, $"Вагон {i.WagonNumber}"))
            Message = "Не вдалося відкрити застосунок карт";
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (Inspection is null) return;
        if (!_session.IsInRole(UserRole.Administrator))
        {
            _logger.LogWarning("Відмова в доступі: {Login} намагався видалити акт Id = {InspectionId}",
                _session.Current?.Login, Inspection.Id);
            await Shell.Current.DisplayAlert("Доступ заборонено", "Видалення акта огляду доступне лише адміністратору", "OK");
            return;
        }
        await _repository.DeleteAsync(Inspection);
        await Shell.Current.GoToAsync("..");
    }

    [RelayCommand]
    private Task BackAsync() => Shell.Current.GoToAsync("..");
}
