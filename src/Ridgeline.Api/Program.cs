using System.Globalization;
using System.Text.Json;
using Ridgeline.Api.Drafts;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Api.Persistence;
using Ridgeline.Api.Quotes;
using Ridgeline.Api.Reporting;
using Ridgeline.Api.Rules;
using Ridgeline.Api.Stock;
using Ridgeline.Core.Processing;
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
builder.Services.AddTransient<QuoteProcessor>();

builder.Services.AddSingleton(services => AppPaths.From(services.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<QuoteRepository>();

builder.Services.AddProblemDetails();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower);

var app = builder.Build();

// Load these now so that bad settings or data stop startup instead of failing the first request.
var clock = app.Services.GetRequiredService<TimeProvider>();
app.Services.GetRequiredService<ApprovalRules>();
app.Services.GetRequiredService<IStockService>(); // only checks STOCK_API_URL; makes no request
app.Services.GetRequiredService<QuoteRepository>().CreateTablesIfMissing();
var reporting = app.Services.GetRequiredService<IReportingData>();

app.Logger.LogInformation(
    "Clock is {Now:O}; reporting data was exported at {ExportedAt:O}",
    clock.GetLocalNow(),
    reporting.ExportedAt);

app.UseExceptionHandler();
app.UseCurrentUser();

app.MapDraftEndpoints();
app.MapQuoteEndpoints();

app.Run();
