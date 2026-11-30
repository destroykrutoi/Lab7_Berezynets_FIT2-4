using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Data;
using RailwayErp.MvvmDemo.Models;

namespace RailwayErp.MvvmDemo.Services;

public interface IInspectionRepository
{
    Task<List<WagonInspection>> GetAllAsync();
    Task<WagonInspection?> GetByIdAsync(int id);
    Task<int> SaveAsync(WagonInspection inspection);
    Task<int> DeleteAsync(WagonInspection inspection);
    event EventHandler? Changed;
}

// Акти огляду вагонів у SQLite; кожна зміна потрапляє в чергу синхронізації
public class InspectionRepository : IInspectionRepository
{
    private readonly AppDatabase _database;
    private readonly ISyncQueue _queue;
    private readonly ILogger<InspectionRepository> _logger;

    public InspectionRepository(AppDatabase database, ISyncQueue queue, ILogger<InspectionRepository> logger)
    {
        _database = database;
        _queue = queue;
        _logger = logger;
    }

    public event EventHandler? Changed;

    public async Task<List<WagonInspection>> GetAllAsync()
    {
        var db = await _database.GetConnectionAsync();
        return await db.Table<WagonInspection>().OrderByDescending(i => i.InspectedAt).ToListAsync();
    }

    public async Task<WagonInspection?> GetByIdAsync(int id)
    {
        var db = await _database.GetConnectionAsync();
        return await db.FindAsync<WagonInspection>(id);
    }

    public async Task<int> SaveAsync(WagonInspection inspection)
    {
        var db = await _database.GetConnectionAsync();
        var isNew = inspection.Id == 0;
        inspection.UpdatedAt = DateTime.UtcNow;
        var result = isNew ? await db.InsertAsync(inspection) : await db.UpdateAsync(inspection);
        await _queue.EnqueueAsync(isNew ? "Insert" : "Update", inspection);
        _logger.LogInformation("Акт огляду Id = {InspectionId} (вагон {WagonNumber}) збережено, координати: {HasLocation}, фото: {HasPhoto}",
            inspection.Id, inspection.WagonNumber, inspection.HasLocation, inspection.PhotoPath is not null);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public async Task<int> DeleteAsync(WagonInspection inspection)
    {
        var db = await _database.GetConnectionAsync();
        var result = await db.DeleteAsync<WagonInspection>(inspection.Id);
        await _queue.EnqueueAsync("Delete", new WagonInspection { Id = inspection.Id, UpdatedAt = DateTime.UtcNow });
        if (inspection.PhotoPath is { } path && File.Exists(path))
            File.Delete(path);
        _logger.LogInformation("Акт огляду Id = {InspectionId} видалено", inspection.Id);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }
}
