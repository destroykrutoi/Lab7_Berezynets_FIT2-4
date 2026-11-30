using System.Globalization;
using SQLite;

namespace RailwayErp.MvvmDemo.Models;

// Акт огляду вагона (або швидке повідомлення про інцидент)
[Table("WagonInspection")]
public class WagonInspection
{
    public const string KindInspection = "Огляд";
    public const string KindIncident = "Інцидент";

    [PrimaryKey, AutoIncrement]
    public int Id { get; set; }

    // восьмизначний номер вагона
    [NotNull, MaxLength(8)]
    public string WagonNumber { get; set; } = string.Empty;

    public DateTime InspectedAt { get; set; }

    [NotNull, MaxLength(20)]
    public string Kind { get; set; } = KindInspection;

    [MaxLength(500)]
    public string DefectDescription { get; set; } = string.Empty;

    // у БД зберігається лише шлях до файлу фото в AppDataDirectory/photos
    public string? PhotoPath { get; set; }

    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public double? AccuracyMeters { get; set; }

    [MaxLength(50)]
    public string CreatedBy { get; set; } = string.Empty;

    public DateTime UpdatedAt { get; set; }

    [Ignore] public bool HasPhoto => !string.IsNullOrEmpty(PhotoPath) && File.Exists(PhotoPath);
    [Ignore] public bool HasLocation => Latitude is not null && Longitude is not null;

    [Ignore]
    public string CoordinatesText => HasLocation
        ? string.Create(CultureInfo.InvariantCulture, $"{Latitude:F5}, {Longitude:F5}") +
          (AccuracyMeters is { } a ? $" (±{a:F0} м)" : string.Empty)
        : "координати не визначено";

    [Ignore] public string Title => $"{Kind}: вагон № {WagonNumber}";
}

// Елемент карти: маркер акта огляду
public record InspectionPinItem(int Id, string WagonNumber, string Description, double Latitude, double Longitude, string Kind);
