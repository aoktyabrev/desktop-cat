using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Forms = System.Windows.Forms;

namespace DesktopCat;

/// <summary>A town chosen by the user.</summary>
public sealed record Town(string Name, double Latitude, double Longitude);

/// <summary>Weather outside. Fall: strength of rain or snow, 0..1.</summary>
public sealed record WeatherReport(double Cloud, double Fall, bool Snow, double Wind, double Degrees)
{
    public string Words => $"{Math.Round(Degrees, MidpointRounding.AwayFromZero).ToString("+0;−0;0", CultureInfo.InvariantCulture)}°, "
        + (Fall > 0 ? Snow ? "снег" : Fall < 0.4 ? "морось" : "дождь" : Cloud > 0.7 ? "пасмурно" : Cloud > 0.3 ? "облачно" : "ясно");
}

/// <summary>Asks open-meteo.com for the weather every quarter of an hour, only while it is wanted.
/// Nothing but the coordinates of the town is sent.</summary>
public sealed class RealWeather : IDisposable
{
    static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(20) };
    static readonly TimeSpan Fresh = TimeSpan.FromMinutes(15), Retry = TimeSpan.FromMinutes(2), Stale = TimeSpan.FromHours(3);

    sealed record Answer(Town Town, WeatherReport Report, DateTime At);

    volatile Answer? _last;
    volatile bool _stopped;
    Town? _asked;
    DateTime _next;
    int _busy;

    /// <summary>The last known weather in the town, null when there is none or it is too old.</summary>
    public WeatherReport? For(Town? town) => _last is Answer a && a.Town == town && DateTime.UtcNow - a.At < Stale ? a.Report : null;

    /// <summary>Starts a request when it is time for one. Call it as often as you like.</summary>
    public void Refresh(Town? town)
    {
        if (town is null || _stopped || (town == _asked && DateTime.UtcNow < _next) || Interlocked.Exchange(ref _busy, 1) == 1) return;
        _asked = town;
        _next = DateTime.UtcNow + Retry;
        Task.Run(async () =>
        {
            try
            {
                string json = await Web.GetStringAsync(string.Create(CultureInfo.InvariantCulture,
                    $"https://api.open-meteo.com/v1/forecast?latitude={town.Latitude:F2}&longitude={town.Longitude:F2}&current=temperature_2m,weather_code,cloud_cover,wind_speed_10m"));
                _last = new Answer(town, Parse(json), DateTime.UtcNow);
                _next = DateTime.UtcNow + Fresh;
            }
            catch (Exception e) when (IsTrouble(e)) { }     // no connection: the invented weather goes on
            finally { Interlocked.Exchange(ref _busy, 0); }
        });
    }

    public void Dispose() => _stopped = true;

    internal static bool IsTrouble(Exception e) => e is HttpRequestException or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or FormatException;

    internal static WeatherReport Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var now = doc.RootElement.GetProperty("current");
        int code = now.GetProperty("weather_code").GetInt32();      // WMO code
        double fall = code switch
        {
            51 or 56 => 0.2, 53 => 0.3, 77 => 0.3, 71 => 0.4, 55 or 57 or 61 or 66 => 0.45, 80 or 85 => 0.5,
            63 or 73 or 81 => 0.7, 67 or 95 => 0.9, 65 or 75 or 82 or 86 or 96 or 99 => 1, _ => 0
        };
        return new WeatherReport(Math.Clamp(now.GetProperty("cloud_cover").GetDouble() / 100, 0, 1), fall, code is >= 71 and <= 77 or 85 or 86,
            Math.Max(0, now.GetProperty("wind_speed_10m").GetDouble()), now.GetProperty("temperature_2m").GetDouble());
    }

    /// <summary>Towns with this name, with the region to tell them apart.</summary>
    public static async Task<List<(string Label, Town Town)>> Find(string name)
    {
        string json = await Web.GetStringAsync($"https://geocoding-api.open-meteo.com/v1/search?count=8&language=ru&name={Uri.EscapeDataString(name)}");
        using var doc = JsonDocument.Parse(json);
        var list = new List<(string, Town)>();
        if (!doc.RootElement.TryGetProperty("results", out var found)) return list;
        foreach (var r in found.EnumerateArray())
        {
            string Part(string key) => r.TryGetProperty(key, out var v) && v.GetString() is { Length: > 0 } s ? ", " + s : "";
            string title = r.GetProperty("name").GetString() ?? name;
            list.Add((title + Part("admin1") + Part("country"), new Town(title, Math.Round(r.GetProperty("latitude").GetDouble(), 2), Math.Round(r.GetProperty("longitude").GetDouble(), 2))));
        }
        return list;
    }
}

/// <summary>Small window for choosing the town.</summary>
static class TownDialog
{
    static bool _open;

    public static Town? Ask()
    {
        if (_open) return null;
        _open = true;
        try { return Show(); } finally { _open = false; }
    }

    static Town? Show()
    {
        using var form = new Forms.Form
        {
            Text = "Город для погоды", Font = new System.Drawing.Font("Segoe UI", 10), AutoScaleMode = Forms.AutoScaleMode.Font,
            FormBorderStyle = Forms.FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, TopMost = true,
            StartPosition = Forms.FormStartPosition.CenterScreen, ClientSize = new System.Drawing.Size(420, 290)
        };
        var name = new Forms.TextBox { Left = 12, Top = 12, Width = 290 };
        var search = new Forms.Button { Text = "Найти", Left = 310, Top = 10, Width = 98, Height = 30 };
        var list = new Forms.ListBox { Left = 12, Top = 48, Width = 396, Height = 160, IntegralHeight = false };
        var note = new Forms.Label { Left = 12, Top = 214, Width = 396, Height = 24, Text = "Название уйдёт на open-meteo.com" };
        var ok = new Forms.Button { Text = "Выбрать", Left = 204, Top = 246, Width = 98, Height = 32, Enabled = false, DialogResult = Forms.DialogResult.OK };
        var cancel = new Forms.Button { Text = "Отмена", Left = 310, Top = 246, Width = 98, Height = 32, DialogResult = Forms.DialogResult.Cancel };
        form.Controls.AddRange(new Forms.Control[] { name, search, list, note, ok, cancel });
        form.CancelButton = cancel;
        form.AcceptButton = search;
        var found = new List<(string Label, Town Town)>();
        search.Click += async (_, _) =>
        {
            if (name.Text.Trim().Length < 2) return;
            search.Enabled = false;
            note.Text = "Ищу…";
            List<(string, Town)>? answer = null;
            try { answer = await RealWeather.Find(name.Text.Trim()); }
            catch (Exception e) when (RealWeather.IsTrouble(e)) { }
            if (form.IsDisposed) return;
            search.Enabled = true;
            note.Text = answer is null ? "Нет связи, попробуйте позже" : answer.Count == 0 ? "Ничего не нашлось" : "Выберите город из списка";
            found = answer ?? new();
            list.Items.Clear();
            foreach (var f in found) list.Items.Add(f.Label);
            if (found.Count > 0) { list.SelectedIndex = 0; form.AcceptButton = ok; }
        };
        name.TextChanged += (_, _) => form.AcceptButton = search;
        list.SelectedIndexChanged += (_, _) => ok.Enabled = list.SelectedIndex >= 0;
        list.DoubleClick += (_, _) => { if (list.SelectedIndex >= 0) form.DialogResult = Forms.DialogResult.OK; };
        return form.ShowDialog() == Forms.DialogResult.OK && list.SelectedIndex >= 0 ? found[list.SelectedIndex].Town : null;
    }
}
