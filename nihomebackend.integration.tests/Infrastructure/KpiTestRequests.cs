using System.Text.Json;

namespace NihomeBackend.IntegrationTests.Infrastructure;

/// <summary>Builds KPI configuration requests from the configuration the API returned.</summary>
internal static class KpiTestRequests
{
    public sealed record IndicatorChange(
        decimal? Weight = null,
        decimal? Target = null,
        bool ClearTarget = false,
        decimal? ZeroScoreValue = null,
        decimal? Threshold = null,
        bool? IsActive = null,
        bool ClearWeight = false);

    public static JsonElement Position(JsonElement configuration, string code) =>
        configuration.GetProperty("positions").EnumerateArray()
            .Single(item => item.GetProperty("code").GetString() == code);

    public static JsonElement Indicator(JsonElement position, string code) =>
        position.GetProperty("indicators").EnumerateArray()
            .Single(item => item.GetProperty("code").GetString() == code);

    /// <summary>The position as it is, with the given indicator changes, roles, share or evaluator.</summary>
    public static object PositionBody(
        JsonElement position,
        IReadOnlyDictionary<string, IndicatorChange>? changes = null,
        IEnumerable<string>? roleCodes = null,
        int? share = null,
        bool clearShare = false,
        string? evaluatorRoleCode = null,
        bool? isActive = null) => new
        {
            isActive = isActive ?? position.GetProperty("isActive").GetBoolean(),
            quantitativeSharePercent = clearShare ? null : share ?? NullableInt(position.GetProperty("quantitativeSharePercent")),
            evaluatorRoleCode = evaluatorRoleCode ?? position.GetProperty("evaluatorRoleCode").GetString(),
            roleCodes = roleCodes?.ToArray() ??
                position.GetProperty("roleCodes").EnumerateArray().Select(item => item.GetString()!).ToArray(),
            indicators = position.GetProperty("indicators").EnumerateArray().Select(indicator =>
            {
                var change = changes?.GetValueOrDefault(indicator.GetProperty("code").GetString()!) ?? new IndicatorChange();
                return new
                {
                    id = indicator.GetProperty("id").GetInt32(),
                    weight = change.ClearWeight ? (decimal?)null : change.Weight ?? indicator.GetProperty("weight").GetDecimal(),
                    targetValue = change.ClearTarget ? null : change.Target ?? NullableDecimal(indicator.GetProperty("targetValue")),
                    zeroScoreValue = change.ZeroScoreValue ?? NullableDecimal(indicator.GetProperty("zeroScoreValue")),
                    minimumAcceptableScore = change.Threshold ?? NullableDecimal(indicator.GetProperty("minimumAcceptableScore")),
                    targetDirection = indicator.GetProperty("targetDirection").GetString(),
                    isActive = change.IsActive ?? indicator.GetProperty("isActive").GetBoolean(),
                    rowVersion = indicator.GetProperty("rowVersion").GetString(),
                };
            }).ToArray(),
            rowVersion = position.GetProperty("rowVersion").GetString(),
        };

    public static object SettingsBody(JsonElement settings, int? share = null, bool? requireData = null, bool clearShare = false) => new
    {
        quantitativeSharePercent = clearShare ? (int?)null : share ?? settings.GetProperty("quantitativeSharePercent").GetInt32(),
        scoreFloor = settings.GetProperty("scoreFloor").GetDecimal(),
        scoreCap = settings.GetProperty("scoreCap").GetDecimal(),
        lockDayOfMonth = settings.GetProperty("lockDayOfMonth").GetInt32(),
        autoCalculationEnabled = settings.GetProperty("autoCalculationEnabled").GetBoolean(),
        requireQuantitativeData = requireData ?? settings.GetProperty("requireQuantitativeData").GetBoolean(),
        internalRevisionReasonCodes = settings.GetProperty("internalRevisionReasonCodes"),
        paymentRunCutoffDay = settings.GetProperty("paymentRunCutoffDay").GetInt32(),
        paymentRunPayDay = settings.GetProperty("paymentRunPayDay").GetInt32(),
        complaintDays = settings.GetProperty("complaintDays").GetInt32(),
        rowVersion = settings.GetProperty("rowVersion").GetString(),
    };

    /// <summary>A review giving every active criterion the same score.</summary>
    public static object ReviewBody(JsonElement configuration, int userId, decimal score, string? rowVersion = null) => new
    {
        userId,
        scores = configuration.GetProperty("criteria").EnumerateArray()
            .Where(item => item.GetProperty("isActive").GetBoolean())
            .Select(item => new { code = item.GetProperty("code").GetString(), score })
            .ToArray(),
        comment = "Hoàn thành tốt việc được giao trong tháng.",
        rowVersion,
    };

    public static async Task<HttpResponseMessage> CalculateAsync(HttpClient client, int year, int month, int userId)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/kpi/calculate")
        {
            Content = JsonContent.Create(new { year, month, userId }),
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        return await client.SendAsync(request);
    }

    public static JsonElement Score(JsonElement dashboard, string code) =>
        dashboard.GetProperty("scores").EnumerateArray().Single(item => item.GetProperty("code").GetString() == code);

    private static int? NullableInt(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetInt32();

    private static decimal? NullableDecimal(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null : value.GetDecimal();
}
