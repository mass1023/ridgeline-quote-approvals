using System.Globalization;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Reporting;
using Ridgeline.Api.Rules;
using Ridgeline.Api.Stock;
using Ridgeline.Core.Reporting;
using Ridgeline.Core.Rules;
using Ridgeline.Core.Stock;

// Find appsettings.json next to the app, not in whatever folder it was started from.
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory,
});

builder.Services.AddSingleton<TimeProvider>(services =>
{
    var fixedNow = services.GetRequiredService<IConfiguration>()["Clock:FixedNow"];
    return string.IsNullOrWhiteSpace(fixedNow)
        ? TimeProvider.System
        : new FixedTimeProvider(DateTimeOffset.Parse(fixedNow, CultureInfo.InvariantCulture));
});

builder.Services.AddSingleton(_ => ApprovalRulesFile.Load(ApprovalRulesFile.DefaultPath));

builder.Services.AddSingleton<IReportingData>(services =>
{
    var folder = services.GetRequiredService<IConfiguration>()["REPORTING_DATA_PATH"];
    return new CsvReportingData(RepoPaths.Resolve(
        string.IsNullOrWhiteSpace(folder) ? "data/reporting_db" : folder));
});

builder.Services.AddStockApiClient();

var app = builder.Build();

// Load these now so that bad settings or data stop startup instead of failing the first request.
var clock = app.Services.GetRequiredService<TimeProvider>();
app.Services.GetRequiredService<ApprovalRules>();
app.Services.GetRequiredService<IStockService>(); // only checks STOCK_API_URL; makes no request
var reporting = app.Services.GetRequiredService<IReportingData>();

app.Logger.LogInformation(
    "Clock is {Now:O}; reporting data was exported at {ExportedAt:O}",
    clock.GetLocalNow(),
    reporting.ExportedAt);

app.Run();
