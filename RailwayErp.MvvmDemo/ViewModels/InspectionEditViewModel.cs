using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Models;
using RailwayErp.MvvmDemo.Services;

namespace RailwayErp.MvvmDemo.ViewModels;

// Створення акта огляду вагона: фото дефекту, координати, збереження в SQLite
public partial class InspectionEditViewModel : ObservableObject, IQueryAttributable
{
    private readonly IInspectionRepository _repository;
    private readonly IPhotoService _photos;
    private readonly IDeviceLocationService _location;
    private readonly IPermissionService _permissions;
    private readonly ISessionService _session;
    private readonly ILogger<InspectionEditViewModel> _logger;
    private string _kind = WagonInspection.KindInspection;

    public InspectionEditViewModel(IInspectionRepository repository, IPhotoService photos,
        IDeviceLocationService location, IPermissionService permissions, ISessionService session,
        ILogger<InspectionEditViewModel> logger)
    {
        _repository = repository;
        _photos = photos;
        _location = location;
        _permissions = permissions;
        _session = session;
        _logger = logger;
    }

    [ObservableProperty] private string _header = "Новий акт огляду вагона";
    [ObservableProperty] private string _wagonNumber = string.Empty;
    [ObservableProperty] private string _defectDescription = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPhoto))]
    private string? _photoPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CoordinatesText))]
    private double? _latitude;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CoordinatesText))]
    private double? _longitude;

    private double? _accuracy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TakePhotoCommand), nameof(PickPhotoCommand), nameof(LocateCommand), nameof(SaveCommand))]
    private bool _isBusy;

    [ObservableProperty] private string _message = string.Empty;
    [ObservableProperty] private bool _isError;
    [ObservableProperty] private bool _canOpenSettings;

    public bool HasPhoto => !string.IsNullOrEmpty(PhotoPath);

    public string CoordinatesText => new WagonInspection
    {
        Latitude = Latitude, Longitude = Longitude, AccuracyMeters = _accuracy
    }.CoordinatesText;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.ContainsKey("incident"))
        {
            _kind = WagonInspection.KindIncident;
            Header = "Повідомлення про інцидент";
            DefectDescription = "Інцидент: ";
            _logger.LogInformation("Відкрито швидке повідомлення про інцидент");
        }
    }

    private bool NotBusy() => !IsBusy;

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task TakePhotoAsync() => RunPhotoAsync(() => _photos.CaptureAsync(WagonNumber));

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private Task PickPhotoAsync() => RunPhotoAsync(() => _photos.PickAsync(WagonNumber));

    private async Task RunPhotoAsync(Func<Task<PhotoResult>> action)
    {
        IsBusy = true;
        try
        {
            var result = await action();
            if (result.Success)
            {
                PhotoPath = result.Path;
                Show("Фото дефекту додано до акта", false);
            }
            else if (result.Cancelled)
                Show("Зйомку скасовано — фото не додано", false);
            else
                Show(result.Error!, true, result.Error!.Contains("дозв"));
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task LocateAsync()
    {
        IsBusy = true;
        Show("Визначення місцеперебування…", false);
        try
        {
            var result = await _location.GetCurrentAsync();
            if (result.Success)
            {
                _accuracy = result.Location!.Accuracy;
                Latitude = result.Location.Latitude;
                Longitude = result.Location.Longitude;
                Show("Координати визначено", false);
            }
            else
            {
                Show(result.Error!, true, result.Error!.Contains("дозв"));
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void OpenSettings() => _permissions.OpenAppSettings();

    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task SaveAsync()
    {
        if (!Regex.IsMatch(WagonNumber.Trim(), @"^\d{8}$"))
        {
            Show("Номер вагона має складатися з 8 цифр", true);
            _logger.LogWarning("Акт не збережено: некоректний номер вагона «{WagonNumber}»", WagonNumber);
            return;
        }
        if (string.IsNullOrWhiteSpace(DefectDescription))
        {
            Show("Опишіть дефект", true);
            return;
        }

        var inspection = new WagonInspection
        {
            WagonNumber = WagonNumber.Trim(),
            InspectedAt = DateTime.Now,
            Kind = _kind,
            DefectDescription = DefectDescription.Trim(),
            PhotoPath = PhotoPath,
            Latitude = Latitude,
            Longitude = Longitude,
            AccuracyMeters = _accuracy,
            CreatedBy = _session.Current?.Login ?? string.Empty
        };
        try
        {
            await _repository.SaveAsync(inspection);
            await Shell.Current.GoToAsync($"../inspectiondetail?id={inspection.Id}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Не вдалося зберегти акт огляду вагона {WagonNumber}", inspection.WagonNumber);
            Show("Не вдалося зберегти акт — деталі в журналі", true);
        }
    }

    [RelayCommand]
    private Task CancelAsync() => Shell.Current.GoToAsync("..");

    private void Show(string text, bool error, bool settings = false)
    {
        Message = text;
        IsError = error;
        CanOpenSettings = settings;
    }
}
