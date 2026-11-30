# Лаб7

Апаратні можливості: дозволи під час виконання, фото дефекту (камера/галерея), геолокація акта огляду вагона, карта актів (Leaflet + OpenStreetMap), струшування — повідомлення про інцидент, індикатор мережі з автосинхронізацією.

Запуск (Windows 10/11, .NET 8 SDK з робочим навантаженням maui-windows):

```
cd RailwayErp.MvvmDemo
dotnet build -c Debug
dotnet run -f net8.0-windows10.0.19041.0
```

Android (потрібне робоче навантаження maui-android):

```
dotnet build -f net8.0-android -c Release
```

Заглушковий сервер (HTTPS): `dotnet run --project RailwayErp.StubApi`, телефон звертається до нього через `adb reverse tcp:7085 tcp:7085`.

Тестові облікові записи: berezynets.admin / Admin#2026, berezynets.dispatcher / Disp#2026.

Дозволи Android (Platforms/Android/AndroidManifest.xml): CAMERA, ACCESS_FINE_LOCATION, ACCESS_COARSE_LOCATION, INTERNET, ACCESS_NETWORK_STATE.
