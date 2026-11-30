using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RailwayErp.MvvmDemo.Data;
using RailwayErp.MvvmDemo.Models;

namespace RailwayErp.MvvmDemo.Services;

public interface ISyncQueue
{
    Task EnqueueAsync(string operation, TrainRoute route);
    Task EnqueueAsync(string operation, WagonInspection inspection);
    Task<List<SyncQueueItem>> GetPendingAsync();
    event EventHandler? QueueChanged;
}

public interface ISyncService
{
    Task<SyncResult> SyncAsync();
}

public record SyncResult(int Sent, int Left, string Message);

// Черга офлайн-змін у таблиці SyncQueue
public class SyncQueue : ISyncQueue
{
    private readonly AppDatabase _database;
    private readonly IAppStateService _state;

    public SyncQueue(AppDatabase database, IAppStateService state)
    {
        _database = database;
        _state = state;
    }

    public event EventHandler? QueueChanged;

    public Task EnqueueAsync(string operation, TrainRoute route) =>
        AddAsync(operation, nameof(TrainRoute), route.Id, JsonSerializer.Serialize(route));

    public Task EnqueueAsync(string operation, WagonInspection inspection) =>
        AddAsync(operation, nameof(WagonInspection), inspection.Id, JsonSerializer.Serialize(inspection));

    private async Task AddAsync(string operation, string entityType, int id, string payload)
    {
        var db = await _database.GetConnectionAsync();
        await db.InsertAsync(new SyncQueueItem
        {
            EntityType = entityType,
            EntityId = id,
            Operation = operation,
            PayloadJson = payload,
            CreatedAt = DateTime.Now
        });
        _state.Log($"SyncQueue: додано {operation} для {entityType} Id = {id}", LogLevel.Debug);
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    public async Task<List<SyncQueueItem>> GetPendingAsync()
    {
        var db = await _database.GetConnectionAsync();
        return await db.Table<SyncQueueItem>().OrderBy(i => i.Id).ToListAsync();
    }

    internal async Task RemoveAsync(SyncQueueItem item)
    {
        var db = await _database.GetConnectionAsync();
        await db.DeleteAsync(item);
        QueueChanged?.Invoke(this, EventArgs.Empty);
    }

    internal async Task MarkFailedAsync(SyncQueueItem item)
    {
        var db = await _database.GetConnectionAsync();
        item.Attempts++;
        await db.UpdateAsync(item);
    }
}

// Сервіс синхронізації: послідовно відправляє чергу на REST API
public class SyncService : ISyncService
{
    public const string ServerUrl = ServerConfig.TrustedUrl;

    private readonly SyncQueue _queue;
    private readonly INetworkService _network;
    private readonly ISessionService _session;
    private readonly IAuthService _auth;
    private readonly ILogger<SyncService> _logger;
    private readonly HttpClient _http; // той самий HttpClient із перевіркою сертифіката сервера
    private readonly SemaphoreSlim _lock = new(1, 1);

    public SyncService(ISyncQueue queue, INetworkService network, ISessionService session, IAuthService auth,
        IPinnedHttpClientFactory httpFactory, ILogger<SyncService> logger)
    {
        _queue = (SyncQueue)queue;
        _network = network;
        _session = session;
        _auth = auth;
        _http = httpFactory.Client;
        _logger = logger;
        // синхронізація запускається автоматично при появі з'єднання
        _network.StatusChanged += async (_, online) => { if (online) await SyncAsync(); };
    }

    public async Task<SyncResult> SyncAsync()
    {
        if (!_network.IsOnline)
        {
            var waiting = (await _queue.GetPendingAsync()).Count;
            _logger.LogWarning("Синхронізацію пропущено: немає з'єднання, у черзі {Pending} змін", waiting);
        }

        // зміни відправляються від імені користувача: без активної сесії токена немає
        if (!_session.IsAuthenticated)
        {
            var waiting = (await _queue.GetPendingAsync()).Count;
            _logger.LogWarning("Синхронізацію пропущено: користувач не автентифікований, у черзі {Pending} змін", waiting);
            return new SyncResult(0, waiting, "Синхронізація можлива лише після входу");
        }
        var token = await _auth.GetTokenAsync() ?? string.Empty;

        await _lock.WaitAsync();
        try
        {
            var sent = 0;
            foreach (var item in await _queue.GetPendingAsync())
            {
                try
                {
                    using var response = await _http.SendAsync(CreateRequest(item, token));
                    // 404 при видаленні вже відсутнього запису вважаємо успіхом
                    if (response.IsSuccessStatusCode || (item.Operation == "Delete" && response.StatusCode == HttpStatusCode.NotFound))
                    {
                        await _queue.RemoveAsync(item);
                        sent++;
                        _logger.LogInformation("Sync: {Operation} {EntityType} Id = {EntityId} → {StatusCode}", item.Operation, item.EntityType, item.EntityId, (int)response.StatusCode);
                    }
                    else
                    {
                        await _queue.MarkFailedAsync(item);
                        _logger.LogWarning("Sync: сервер відповів {StatusCode} на {Operation} Id = {RouteId}, синхронізацію зупинено", (int)response.StatusCode, item.Operation, item.EntityId);
                        break;
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
                {
                    await _queue.MarkFailedAsync(item);
                    _logger.LogError(ex, "Sync: сервер {ServerUrl} недоступний, зміни залишаються в черзі (спроба {Attempt})", ServerUrl, item.Attempts);
                    break;
                }
            }

            var left = (await _queue.GetPendingAsync()).Count;
            return new SyncResult(sent, left, $"Відправлено: {sent}, у черзі: {left}");
        }
        finally
        {
            _lock.Release();
        }
    }

    private static HttpRequestMessage CreateRequest(SyncQueueItem item, string token)
    {
        var resource = item.EntityType == nameof(WagonInspection) ? "api/inspections" : "api/routes";
        var (method, path) = item.Operation switch
        {
            "Insert" => (HttpMethod.Post, resource),
            "Update" => (HttpMethod.Put, $"{resource}/{item.EntityId}"),
            "Delete" => (HttpMethod.Delete, $"{resource}/{item.EntityId}"),
            _ => throw new InvalidOperationException(item.Operation)
        };
        var request = new HttpRequestMessage(method, ServerUrl + path);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        if (method != HttpMethod.Delete)
            request.Content = new StringContent(item.PayloadJson, Encoding.UTF8, "application/json");
        return request;
    }
}