using System.Collections.Concurrent;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Локальний заглушковий REST API: автентифікація (JWT), ролі та синхронізація маршрутів.
// Працює лише по HTTPS із власним (самопідписаним) сертифікатом, відбиток ключа якого «зашитий» у клієнт.
Console.OutputEncoding = Encoding.UTF8;

const string CertPassword = "lab6-stub";
const int TrustedPort = 7085;   // справжній сервер
const int MitmPort = 7086;      // модель «людини посередині»: той самий API, але інший сертифікат
var tokenLifetime = TimeSpan.FromHours(8);

var certDir = Path.Combine(AppContext.BaseDirectory, "certs");
var serverCert = new X509Certificate2(Path.Combine(certDir, "stubapi.pfx"), CertPassword);
var mitmCert = new X509Certificate2(Path.Combine(certDir, "mitm.pfx"), CertPassword);

// секрет підпису токенів створюється один раз і лежить поруч зі збіркою (не потрапляє в репозиторій)
var secretPath = Path.Combine(certDir, "jwt.key");
if (!File.Exists(secretPath))
    File.WriteAllBytes(secretPath, RandomNumberGenerator.GetBytes(32));
var jwtSecret = File.ReadAllBytes(secretPath);

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(k =>
{
    k.ListenLocalhost(TrustedPort, o => o.UseHttps(serverCert));
    k.ListenLocalhost(MitmPort, o => o.UseHttps(mitmCert));
});
var app = builder.Build();

void Log(string text) => Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {text}");

// ---------- облікові записи (паролі зберігаються лише як PBKDF2-хеші) ----------
var users = new Dictionary<string, UserAccount>(StringComparer.OrdinalIgnoreCase)
{
    ["berezynets.admin"] = UserAccount.Create("berezynets.admin", "Березинець Дмитро Дмитрович", "Administrator", "Admin#2026"),
    ["berezynets.dispatcher"] = UserAccount.Create("berezynets.dispatcher", "Березинець Дмитро Дмитрович", "Dispatcher", "Disp#2026"),
};

// ---------- JWT (HS256) без сторонніх бібліотек ----------
string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
byte[] FromB64(string s)
{
    s = s.Replace('-', '+').Replace('_', '/');
    return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
}

string IssueToken(UserAccount u, DateTimeOffset expires)
{
    var header = B64(JsonSerializer.SerializeToUtf8Bytes(new { alg = "HS256", typ = "JWT" }));
    var payload = B64(JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object>
    {
        ["sub"] = u.Login,
        ["name"] = u.DisplayName,
        ["role"] = u.Role,
        ["iat"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        ["exp"] = expires.ToUnixTimeSeconds(),
        ["iss"] = "RailwayErp.StubApi"
    }));
    var signature = B64(HMACSHA256.HashData(jwtSecret, Encoding.ASCII.GetBytes($"{header}.{payload}")));
    return $"{header}.{payload}.{signature}";
}

// перевірка підпису й терміну дії; роль береться з claim «role» токена
ClaimsPrincipal? ValidateToken(HttpRequest request)
{
    var auth = request.Headers.Authorization.ToString();
    if (!auth.StartsWith("Bearer ")) return null;
    var parts = auth["Bearer ".Length..].Split('.');
    if (parts.Length != 3) return null;
    try
    {
        var expected = HMACSHA256.HashData(jwtSecret, Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"));
        if (!CryptographicOperations.FixedTimeEquals(expected, FromB64(parts[2]))) return null;

        var claims = JsonNode.Parse(FromB64(parts[1]))!;
        if (DateTimeOffset.FromUnixTimeSeconds((long)claims["exp"]!) < DateTimeOffset.UtcNow) return null;
        return new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Name, claims["sub"]!.ToString()),
            new Claim(ClaimTypes.Role, claims["role"]!.ToString())
        }, "Bearer"));
    }
    catch (FormatException)
    {
        return null;
    }
}

string Port(HttpContext ctx) => ctx.Connection.LocalPort == MitmPort ? " [порт 7086, підмінений сертифікат]" : "";

// ---------- автентифікація ----------
app.MapPost("/api/auth/login", (LoginRequest body, HttpContext ctx) =>
{
    if (!users.TryGetValue(body.Login ?? "", out var user) || !user.Verify(body.Password ?? ""))
    {
        Log($"POST   /api/auth/login  «{body.Login}» → 401 Unauthorized{Port(ctx)}");
        return Results.Unauthorized();
    }
    var expires = DateTimeOffset.UtcNow.Add(tokenLifetime);
    user.LastLogin = DateTime.Now;
    Log($"POST   /api/auth/login  «{user.Login}» роль {user.Role} → 200 OK, токен до {expires.ToLocalTime():HH:mm}{Port(ctx)}");
    return Results.Ok(new { accessToken = IssueToken(user, expires), expiresAt = expires, role = user.Role, displayName = user.DisplayName });
});

app.MapGet("/api/auth/me", (HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null)
    {
        Log("GET    /api/auth/me → 401 (токен недійсний або прострочений)");
        return Results.Unauthorized();
    }
    var user = users[principal.Identity!.Name!];
    user.LastLogin = DateTime.Now;
    Log($"GET    /api/auth/me «{user.Login}» роль {user.Role} → 200 OK (токен дійсний)");
    return Results.Ok(new { login = user.Login, displayName = user.DisplayName, role = user.Role });
});

// ---------- керування користувачами — лише для ролі Administrator ----------
app.MapGet("/api/users", (HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    if (!principal.IsInRole("Administrator"))
    {
        Log($"GET    /api/users «{principal.Identity!.Name}» → 403 Forbidden (потрібна роль Administrator)");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    Log($"GET    /api/users «{principal.Identity!.Name}» → 200 OK, облікових записів: {users.Count}");
    return Results.Ok(users.Values.Select(u => new { u.Login, u.DisplayName, u.Role, u.LastLogin }));
});

// ---------- маршрути (синхронізація з лабораторної роботи № 4) ----------
var routes = new ConcurrentDictionary<int, JsonObject>();

// Стратегія вирішення конфліктів: перемагає останній запис (last write wins) за полем UpdatedAt
bool IsNewer(JsonObject incoming, JsonObject? stored) =>
    stored is null ||
    DateTime.Parse(incoming["UpdatedAt"]!.ToString()) >= DateTime.Parse(stored["UpdatedAt"]!.ToString());

app.MapGet("/api/routes", (HttpContext ctx) =>
{
    if (ValidateToken(ctx.Request) is null) return Results.Unauthorized();
    Log($"GET    /api/routes → {routes.Count} записів");
    return Results.Ok(routes.Values.OrderBy(r => (int)r["Id"]!));
});

app.MapPost("/api/routes", (JsonObject route, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    var id = (int)route["Id"]!;
    routes[id] = route;
    Log($"POST   /api/routes  Id={id} «{route["Name"]}» ({principal.Identity!.Name}) → 201 Created");
    return Results.Created($"/api/routes/{id}", route);
});

app.MapPut("/api/routes/{id:int}", (int id, JsonObject route, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    routes.TryGetValue(id, out var stored);
    if (!IsNewer(route, stored))
    {
        Log($"PUT    /api/routes/{id} → застаріла версія, залишено серверну (last write wins)");
        return Results.Ok(new { applied = false });
    }
    routes[id] = route;
    Log($"PUT    /api/routes/{id} «{route["Name"]}» ({principal.Identity!.Name}) → 200 OK");
    return Results.Ok(new { applied = true });
});

// видалення — критична дія: роль перевіряється і на сервері, незалежно від клієнта
app.MapDelete("/api/routes/{id:int}", (int id, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    if (!principal.IsInRole("Administrator"))
    {
        Log($"DELETE /api/routes/{id} «{principal.Identity!.Name}» → 403 Forbidden (потрібна роль Administrator)");
        return Results.StatusCode(StatusCodes.Status403Forbidden);
    }
    var removed = routes.TryRemove(id, out _);
    Log($"DELETE /api/routes/{id} ({principal.Identity!.Name}) → {(removed ? "204 No Content" : "404 Not Found")}");
    return removed ? Results.NoContent() : Results.NotFound();
});

// ---------- акти огляду вагонів (лабораторна робота № 7) ----------
var inspections = new ConcurrentDictionary<int, JsonObject>();

app.MapPost("/api/inspections", (JsonObject item, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    var id = (int)item["Id"]!;
    inspections[id] = item;
    var coords = item["Latitude"] is null ? "без координат" : $"{item["Latitude"]}, {item["Longitude"]}";
    Log($"POST   /api/inspections Id={id} вагон {item["WagonNumber"]} ({coords}) ({principal.Identity!.Name}) → 201 Created");
    return Results.Created($"/api/inspections/{id}", item);
});

app.MapPut("/api/inspections/{id:int}", (int id, JsonObject item, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    inspections[id] = item;
    Log($"PUT    /api/inspections/{id} ({principal.Identity!.Name}) → 200 OK");
    return Results.Ok();
});

app.MapDelete("/api/inspections/{id:int}", (int id, HttpContext ctx) =>
{
    var principal = ValidateToken(ctx.Request);
    if (principal is null) return Results.Unauthorized();
    if (!principal.IsInRole("Administrator")) return Results.StatusCode(StatusCodes.Status403Forbidden);
    var removed = inspections.TryRemove(id, out _);
    Log($"DELETE /api/inspections/{id} ({principal.Identity!.Name}) → {(removed ? "204" : "404")}");
    return removed ? Results.NoContent() : Results.NotFound();
});

static string Pin(X509Certificate2 c) =>
    Convert.ToBase64String(SHA256.HashData(c.PublicKey.ExportSubjectPublicKeyInfo()));

Log($"RailwayErp.StubApi запущено: https://localhost:{TrustedPort}");
Log($"  сертифікат {serverCert.GetNameInfo(X509NameType.SimpleName, false)}, самопідписаний, діє до {serverCert.NotAfter:dd.MM.yyyy}");
Log($"  pin (SHA-256 публічного ключа): {Pin(serverCert)}");
Log($"Модель MITM: https://localhost:{MitmPort}, pin підміненого сертифіката: {Pin(mitmCert)}");
app.Run();

record LoginRequest(string? Login, string? Password);

class UserAccount
{
    public string Login { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public string Role { get; init; } = "";
    public DateTime? LastLogin { get; set; }
    private byte[] _salt = [];
    private byte[] _hash = [];

    public static UserAccount Create(string login, string name, string role, string password)
    {
        var u = new UserAccount { Login = login, DisplayName = name, Role = role };
        u._salt = RandomNumberGenerator.GetBytes(16);
        u._hash = Rfc2898DeriveBytes.Pbkdf2(password, u._salt, 100_000, HashAlgorithmName.SHA256, 32);
        return u;
    }

    public bool Verify(string password) =>
        CryptographicOperations.FixedTimeEquals(_hash,
            Rfc2898DeriveBytes.Pbkdf2(password, _salt, 100_000, HashAlgorithmName.SHA256, 32));
}
