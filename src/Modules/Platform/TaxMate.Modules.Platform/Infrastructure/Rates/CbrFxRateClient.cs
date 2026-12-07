using System.Globalization;
using System.Net.Security;
using System.Security.Authentication;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Logging;

namespace TaxMate.Modules.Platform.Infrastructure.Rates;

public sealed class CbrFxRatePoint
{
    public DateOnly Date { get; init; }
    public decimal Rate { get; init; }
}

/// <summary>
/// HTTP-клиент XML_dynamic ЦБ РФ. Не используется из Application напрямую.
/// </summary>
public sealed class CbrFxRateClient
{
    /// <summary>
    /// HTTPS часто падает на Schannel (0x80090304) в части Windows-окружений;
    /// HTTP у ЦБ для XML_dynamic по-прежнему отдаёт те же данные.
    /// </summary>
    private static readonly string[] BaseUrls =
    [
        "http://www.cbr.ru/scripts/XML_dynamic.asp",
        "https://www.cbr.ru/scripts/XML_dynamic.asp",
        "http://cbr.ru/scripts/XML_dynamic.asp",
        "https://cbr.ru/scripts/XML_dynamic.asp",
    ];

    private static readonly Dictionary<string, string> CbrCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["USD"] = "R01235",
        ["EUR"] = "R01239",
        ["GBP"] = "R01035",
        ["CHF"] = "R01775",
        ["CNY"] = "R01375",
        ["HKD"] = "R01200",
    };

    private readonly HttpClient _http;
    private readonly ILogger<CbrFxRateClient> _logger;

    static CbrFxRateClient()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public CbrFxRateClient(HttpClient http, ILogger<CbrFxRateClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public bool SupportsCurrency(string currency)
        => CbrCodes.ContainsKey(currency);

    public static SocketsHttpHandler CreateHandler()
    {
        return new SocketsHttpHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.All,
            AllowAutoRedirect = true,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            SslOptions = new SslClientAuthenticationOptions
            {
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13
            }
        };
    }

    public async Task<IReadOnlyList<CbrFxRatePoint>> LoadRangeAsync(
        string currency,
        DateOnly from,
        DateOnly to,
        CancellationToken ct = default)
    {
        if (!CbrCodes.TryGetValue(currency, out var cbrCode))
            return [];

        if (to < from)
            return [];

        var result = new List<CbrFxRatePoint>();
        for (var cursor = from; cursor <= to; cursor = cursor.AddDays(90))
        {
            var windowTo = cursor.AddDays(89);
            if (windowTo > to) windowTo = to;
            var chunk = await LoadWindowAsync(currency, cbrCode, cursor, windowTo, ct);
            result.AddRange(chunk);
        }

        return result
            .GroupBy(x => x.Date)
            .Select(g => g.Last())
            .OrderBy(x => x.Date)
            .ToList();
    }

    private async Task<List<CbrFxRatePoint>> LoadWindowAsync(
        string currency,
        string cbrCode,
        DateOnly from,
        DateOnly to,
        CancellationToken ct)
    {
        var query = $"?date_req1={from:dd/MM/yyyy}&date_req2={to:dd/MM/yyyy}&VAL_NM_RQ={cbrCode}";
        Exception? lastError = null;

        foreach (var baseUrl in BaseUrls)
        {
            var url = baseUrl + query;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", "TaxMateParser/1.0");
                request.Headers.TryAddWithoutValidation("Accept", "application/xml,text/xml,*/*");

                using var response = await _http.SendAsync(request, ct);
                response.EnsureSuccessStatusCode();
                var bytes = await response.Content.ReadAsByteArrayAsync(ct);
                var list = ParseXml(bytes);

                _logger.LogInformation(
                    "ЦБ {Currency}: загружено {Count} курсов за {From}-{To} ({Host})",
                    currency, list.Count, from, to, baseUrl);
                return list;
            }
            catch (Exception ex) when (ex is HttpRequestException or AuthenticationException or IOException or TaskCanceledException)
            {
                lastError = ex;
                _logger.LogDebug(ex, "ЦБ {Currency}: не удалось через {Url}, пробуем следующий endpoint", currency, baseUrl);
            }
        }

        _logger.LogWarning(
            lastError,
            "Не удалось загрузить курсы ЦБ для {Currency} {From}-{To}",
            currency, from, to);
        return [];
    }

    private static List<CbrFxRatePoint> ParseXml(byte[] bytes)
    {
        var xml = Encoding.GetEncoding("windows-1251").GetString(bytes);
        var doc = XDocument.Parse(xml);
        var list = new List<CbrFxRatePoint>();

        foreach (var record in doc.Descendants("Record"))
        {
            var dateAttr = record.Attribute("Date")?.Value;
            var valueText = record.Element("Value")?.Value;
            var nominalText = record.Element("Nominal")?.Value ?? "1";
            if (dateAttr is null || valueText is null) continue;

            if (!DateOnly.TryParseExact(dateAttr, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                continue;

            var normalized = valueText.Replace(',', '.');
            if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out var value))
                continue;
            if (!int.TryParse(nominalText, out var nominal) || nominal <= 0)
                nominal = 1;

            list.Add(new CbrFxRatePoint { Date = date, Rate = value / nominal });
        }

        return list;
    }
}
