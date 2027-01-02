using System.Text.Json;

// Inert CLI probe for S3 end-to-end evidence. It implements the same two
// headless flags as the shipped QuotaTray.exe and prints fixture payloads in
// the ProbeJson contract — no credential files, no network, no real account.
//
//   QUOTA_FIXTURE_SCENARIO=full|not-configured|error|partial|legacy|suspect|tall
//   optional per-provider overrides: QUOTA_FIXTURE_SCENARIO_KIMI /
//   QUOTA_FIXTURE_SCENARIO_DEEPSEEK
//
// Built locally (bin/obj are gitignored) and pointed at with
// QUOTA_TRAY_PROBE_EXE; never shipped.

var options = new JsonSerializerOptions
{
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    WriteIndented = false,
};

var scenario = Environment.GetEnvironmentVariable("QUOTA_FIXTURE_SCENARIO") ?? "full";
var kimiScenario = Environment.GetEnvironmentVariable("QUOTA_FIXTURE_SCENARIO_KIMI") ?? scenario;
var deepSeekScenario = Environment.GetEnvironmentVariable("QUOTA_FIXTURE_SCENARIO_DEEPSEEK") ?? scenario;

if (args.Length != 1 || args[0] is not ("--test-fetch" or "--test-deepseek"))
{
    Console.Error.WriteLine("usage: FixtureProbe --test-fetch | --test-deepseek");
    return 2;
}

// Optional file-backed mode for refresh tests: a directory holding fetch.json
// and/or deepseek.json is read on every invocation, so a test can change the
// payload between manual Refresh clicks without restarting the app.
var fixtureDir = Environment.GetEnvironmentVariable("QUOTA_FIXTURE_FILES");
if (!string.IsNullOrWhiteSpace(fixtureDir))
{
    var file = Path.Combine(fixtureDir, args[0] == "--test-fetch" ? "fetch.json" : "deepseek.json");
    if (File.Exists(file))
    {
        Console.WriteLine(File.ReadAllText(file));
        return 0;
    }
}

var now = DateTimeOffset.Now.ToString("O");
object payload = args[0] == "--test-fetch"
    ? Kimi(kimiScenario, now)
    : DeepSeek(deepSeekScenario, now);
Console.WriteLine(JsonSerializer.Serialize(payload, options));
return 0;

static object Kimi(string scenario, string now)
{
    if (scenario == "not-configured")
    {
        return new { windows = Array.Empty<object>(), extra = (object?)null, fetchedAt = now, error = "no-token" };
    }

    if (scenario == "error")
    {
        return new { windows = Array.Empty<object>(), extra = (object?)null, fetchedAt = now, error = "token-expired" };
    }

    if (scenario is "legacy" or "legacy-full")
    {
        return new
        {
            windows = new object[]
            {
                new { kind = "weekly", percent = 12.0, resetAt = (string?)null },
                new { kind = "five_hour", percent = 31.0, resetAt = (string?)null },
            },
            extra = new { state = "NoData", balanceCents = (long?)null, monthlyEnabled = false, monthlyUsedCents = (long?)null, monthlyLimitCents = (long?)null },
            fetchedAt = now,
            error = (string?)null,
        };
    }

    return new
    {
        windows = new object[]
        {
            new { kind = "five_hour", percent = 31.0, resetAt = DateTimeOffset.Now.AddHours(3.5).ToString("O") },
            new { kind = "monthly", percent = 12.0, resetAt = DateTimeOffset.Now.AddDays(17).ToString("O") },
        },
        extra = new
        {
            state = "Ready",
            balanceCents = 1000L,
            monthlyEnabled = true,
            monthlyUsedCents = 1200L,
            monthlyLimitCents = 10000L,
        },
        fetchedAt = now,
        error = (string?)null,
    };
}

static object DeepSeek(string scenario, string now)
{
    if (scenario == "not-configured")
    {
        return new
        {
            balance = (object?)null,
            usage = (object?)null,
            balanceError = "no-api-key",
            usageError = "no-user-token",
            fetchedAt = now,
        };
    }

    if (scenario == "error")
    {
        return new
        {
            balance = (object?)null,
            usage = (object?)null,
            balanceError = "server-error",
            usageError = "token-expired",
            fetchedAt = now,
        };
    }

    var balance = new
    {
        isAvailable = true,
        currency = "CNY",
        total = 45.44,
        granted = 0.0,
        toppedUp = 45.44,
    };

    if (scenario == "partial")
    {
        return new
        {
            balance,
            usage = (object?)null,
            balanceError = (string?)null,
            usageError = "token-expired",
            fetchedAt = now,
        };
    }

    if (scenario == "suspect")
    {
        return new
        {
            balance,
            usage = new
            {
                monthTokens = 0L,
                monthRequests = 0L,
                monthCost = 0.0,
                cacheHitRate = (double?)null,
                todayTokens = 27000L,
                todayCost = 0.43,
                usageSuspect = true,
                byModel = Array.Empty<object>(),
            },
            balanceError = (string?)null,
            usageError = (string?)null,
            fetchedAt = now,
        };
    }

    if (scenario == "tall")
    {
        var tallModels = Enumerable.Range(1, 18).Select(i => new
        {
            model = $"fixture-model-{i:00}",
            displayName = $"Fixture Model {i:00}",
            monthTokens = (long)(2_000_000 - i * 73_000),
            monthRequests = 400L + i,
            monthCost = Math.Round(3.10 - i * 0.11, 2),
            cacheHitRate = (double?)(90.0 - i),
            todayTokens = 15000L + i * 1000,
            todayCost = Math.Round(0.20 + i * 0.01, 2),
        }).ToArray();
        return new
        {
            balance,
            usage = new
            {
                monthTokens = tallModels.Sum(m => m.monthTokens),
                monthRequests = tallModels.Sum(m => m.monthRequests),
                monthCost = tallModels.Sum(m => m.monthCost),
                cacheHitRate = 80.0,
                todayTokens = tallModels.Sum(m => m.todayTokens),
                todayCost = tallModels.Sum(m => m.todayCost),
                usageSuspect = false,
                byModel = tallModels,
            },
            balanceError = (string?)null,
            usageError = (string?)null,
            fetchedAt = now,
        };
    }

    var models = new[]
    {
        new { model = "deepseek-v4-flash", displayName = "DeepSeek-V4.1-Flash", monthTokens = 665_797_039L, monthRequests = 6200L, monthCost = 28.50316864, cacheHitRate = (double?)99.6, todayTokens = 123_000_000L, todayCost = 4.531104 },
        new { model = "deepseek-v4-pro", displayName = "DeepSeek-V4.1-Pro", monthTokens = 184_200_311L, monthRequests = 4100L, monthCost = 12.88204117, cacheHitRate = (double?)71.3, todayTokens = 62_000_000L, todayCost = 1.902244 },
        new { model = "deepseek-chat", displayName = "DeepSeek-V3.2", monthTokens = 41_203_311L, monthRequests = 1800L, monthCost = 2.13409922, cacheHitRate = (double?)58.4, todayTokens = 38_000_000L, todayCost = 0.301188 },
        new { model = "deepseek-reasoner", displayName = "DeepSeek-V4.1-Reasoner-Pro-Max-Extended", monthTokens = 9_033_112L, monthRequests = 400L, monthCost = 0.88201133, cacheHitRate = (double?)null, todayTokens = 11_000_000L, todayCost = 0.112004 },
    };
    return new
    {
        balance,
        usage = new
        {
            monthTokens = models.Sum(m => m.monthTokens),
            monthRequests = models.Sum(m => m.monthRequests),
            monthCost = Math.Round(models.Sum(m => m.monthCost), 8),
            cacheHitRate = 83.2,
            todayTokens = models.Sum(m => m.todayTokens),
            todayCost = Math.Round(models.Sum(m => m.todayCost), 8),
            usageSuspect = false,
            byModel = models,
        },
        balanceError = (string?)null,
        usageError = (string?)null,
        fetchedAt = now,
    };
}
