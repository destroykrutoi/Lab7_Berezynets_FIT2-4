using System.Collections;
using System.Collections.Specialized;
using System.Globalization;
using System.Text.Json;
using RailwayErp.MvvmDemo.Models;

namespace RailwayErp.MvvmDemo.Controls;

// Карта з маркерами на основі Leaflet + OpenStreetMap у WebView.
// Працює і на Windows, і на Android; маркери задаються прив'язкою ItemsSource (як у maps:Map).
public class OsmMapView : ContentView
{
    public static readonly BindableProperty ItemsSourceProperty = BindableProperty.Create(
        nameof(ItemsSource), typeof(IEnumerable), typeof(OsmMapView),
        propertyChanged: (b, o, n) => ((OsmMapView)b).OnItemsSourceChanged(o as IEnumerable, n as IEnumerable));

    private readonly WebView _web;
    private bool _loaded;

    public OsmMapView()
    {
        _web = new WebView { Source = "map/index.html" };
        _web.Navigated += async (_, e) =>
        {
            _loaded = e.Result == WebNavigationResult.Success;
            await RenderAsync();
        };
        Content = _web;
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    // кількість маркерів, відображених на карті (для перевірки та тестів)
    public int RenderedCount { get; private set; }

    private void OnItemsSourceChanged(IEnumerable? oldValue, IEnumerable? newValue)
    {
        if (oldValue is INotifyCollectionChanged oldCollection) oldCollection.CollectionChanged -= OnCollectionChanged;
        if (newValue is INotifyCollectionChanged newCollection) newCollection.CollectionChanged += OnCollectionChanged;
        _ = RenderAsync();
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) =>
        Dispatcher.Dispatch(async () => await RenderAsync());

    private async Task RenderAsync()
    {
        if (!_loaded) return;
        var pins = (ItemsSource?.OfType<InspectionPinItem>() ?? Enumerable.Empty<InspectionPinItem>())
            .Select(p => new { lat = p.Latitude, lon = p.Longitude, wagon = p.WagonNumber, text = p.Description, kind = p.Kind })
            .ToList();
        var json = JsonSerializer.Serialize(pins);
        var result = await _web.EvaluateJavaScriptAsync($"setPins({json})");
        RenderedCount = int.TryParse(result, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
    }
}
