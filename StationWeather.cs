using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

internal static class StationWeather
{
    internal sealed record City(string Name, double Lat, double Lon);
    internal sealed record Reading(int CityIndex, double Celsius, int Code, bool Day, DateTimeOffset Observed);

    // Keep the order stable for saved selections. Coordinates are public city centers.
    public static readonly City[] Cities =
    [
        new("서울", 37.5665, 126.9780),
        new("부산", 35.1796, 129.0756),
        new("인천", 37.4563, 126.7052),
        new("대구", 35.8714, 128.6014),
        new("대전", 36.3504, 127.3845),
        new("광주", 35.1595, 126.8526),
        new("울산", 35.5384, 129.3114),
        new("세종", 36.4800, 127.2890),
        new("수원", 37.2636, 127.0286),
        new("성남", 37.4200, 127.1265),
        new("춘천", 37.8813, 127.7300),
        new("강릉", 37.7519, 128.8761),
        new("청주", 36.6424, 127.4890),
        new("천안", 36.8151, 127.1139),
        new("전주", 35.8242, 127.1480),
        new("목포", 34.8118, 126.3922),
        new("여수", 34.7604, 127.6622),
        new("포항", 36.0190, 129.3435),
        new("창원", 35.2280, 128.6811),
        new("제주", 33.4996, 126.5312)
    ];

    private static readonly HttpClient Client = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        ConnectTimeout = TimeSpan.FromSeconds(4),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5)
    })
    {
        Timeout = TimeSpan.FromSeconds(9),
        MaxResponseContentBufferSize = 16 * 1024
    };

    internal static async Task<Reading> LoadAsync(int cityIndex, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if ((uint)cityIndex >= (uint)Cities.Length) throw new ArgumentOutOfRangeException(nameof(cityIndex));
        var city = Cities[cityIndex];
        string url = FormattableString.Invariant(
            $"https://api.open-meteo.com/v1/forecast?latitude={city.Lat}&longitude={city.Lon}&current=temperature_2m,weather_code,is_day&timeformat=unixtime&timezone=UTC");

        using var response = await Client.GetAsync(url, HttpCompletionOption.ResponseContentRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (!string.Equals(response.Content.Headers.ContentType?.MediaType, "application/json", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("날씨 응답 형식을 확인할 수 없습니다.");
        byte[] payload = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return Parse(cityIndex, payload);
    }

    private static Reading Parse(int cityIndex, byte[] payload)
    {
        using var json = JsonDocument.Parse(payload, new JsonDocumentOptions { MaxDepth = 8 });
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("current_units", out var units) || units.ValueKind != JsonValueKind.Object ||
            !units.TryGetProperty("temperature_2m", out var unit) || unit.ValueKind != JsonValueKind.String || !unit.ValueEquals("°C") ||
            !units.TryGetProperty("time", out var scale) || scale.ValueKind != JsonValueKind.String || !scale.ValueEquals("unixtime") ||
            !root.TryGetProperty("current", out var current) || current.ValueKind != JsonValueKind.Object ||
            !current.TryGetProperty("temperature_2m", out var temp) || temp.ValueKind != JsonValueKind.Number ||
            !temp.TryGetDouble(out double degrees) || !double.IsFinite(degrees) || degrees is < -100 or > 70 ||
            !current.TryGetProperty("weather_code", out var weather) || weather.ValueKind != JsonValueKind.Number ||
            !weather.TryGetInt32(out int code) || Description(code) == Unknown ||
            !current.TryGetProperty("is_day", out var day) || day.ValueKind != JsonValueKind.Number ||
            !day.TryGetInt32(out int daylight) || daylight is not (0 or 1) ||
            !current.TryGetProperty("time", out var time) || time.ValueKind != JsonValueKind.Number ||
            !time.TryGetInt64(out long seconds) || seconds is < 946684800 or > 4102444800)
            throw new InvalidDataException("날씨 응답의 시각, 단위 또는 수치가 올바르지 않습니다.");
        return new Reading(cityIndex, degrees, code, daylight == 1, DateTimeOffset.FromUnixTimeSeconds(seconds));
    }

    // https://open-meteo.com/en/docs#weathervariables
    private const string Unknown = "날씨 정보 없음";
    internal static string Description(int code) => code switch
    {
        0 => "맑음", 1 => "대체로 맑음", 2 => "구름 조금", 3 => "흐림",
        45 => "안개", 48 => "착빙 안개",
        51 => "약한 이슬비", 53 => "이슬비", 55 => "짙은 이슬비",
        56 or 57 => "어는 이슬비",
        61 => "약한 비", 63 => "비", 65 => "강한 비",
        66 or 67 => "어는 비",
        71 => "약한 눈", 73 => "눈", 75 => "강한 눈", 77 => "싸락눈",
        80 => "약한 소나기", 81 => "소나기", 82 => "강한 소나기",
        85 => "소낙눈", 86 => "강한 소낙눈",
        95 => "뇌우", 96 => "우박 동반 뇌우", 97 => "강한 뇌우", 99 => "강한 우박 동반 뇌우",
        _ => Unknown
    };
}
