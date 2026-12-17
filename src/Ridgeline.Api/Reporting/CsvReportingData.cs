using System.Globalization;
using System.Text.Json;
using CsvHelper;
using Ridgeline.Core.Domain;
using Ridgeline.Core.Reporting;

namespace Ridgeline.Api.Reporting;

/// <summary>Reads the reporting export once and serves it from memory. Never writes to the export folder.</summary>
public sealed class CsvReportingData : IReportingData
{
    private const string DateFormat = "yyyy-MM-dd";

    private readonly Dictionary<string, Product> _products;
    private readonly Dictionary<string, Customer> _customers;
    private readonly ILookup<(string CustomerId, string PartNumber), ContractPrice> _contractPrices;
    private readonly IReadOnlyList<Approver> _approvers;

    public CsvReportingData(string folder)
    {
        _products = ReadCsv(folder, "products.csv", row => new Product(
                Required(row, "part_number"),
                Required(row, "description"),
                Required(row, "category"),
                Required(row, "unit"),
                Money(row, "list_price"),
                Required(row, "status"),
                Optional(row, "replaced_by"),
                Required(row, "primary_warehouse")))
            .ToDictionary(p => p.PartNumber);

        _customers = ReadCsv(folder, "customers.csv", row => new Customer(
                Required(row, "customer_id"),
                Required(row, "name"),
                Required(row, "region"),
                Required(row, "pricing_tier")))
            .ToDictionary(c => c.CustomerId);

        _contractPrices = ReadCsv(folder, "contract_prices.csv", row => new ContractPrice(
                Required(row, "customer_id"),
                Required(row, "part_number"),
                Money(row, "contract_price"),
                Date(Required(row, "valid_from")),
                Date(Required(row, "valid_to"))))
            .ToLookup(p => (p.CustomerId, p.PartNumber));

        _approvers = ReadCsv(folder, "approvers.csv", row => new Approver(
                Required(row, "approver_id"),
                Required(row, "name"),
                Required(row, "role"),
                Required(row, "region"),
                Optional(row, "backup_approver_id"),
                OptionalDate(row, "out_of_office_from"),
                OptionalDate(row, "out_of_office_to")))
            .AsReadOnly();

        ExportedAt = ReadExportedAt(folder);
    }

    public DateTimeOffset ExportedAt { get; }

    public Product? GetProduct(string partNumber) => _products.GetValueOrDefault(partNumber);

    public Customer? GetCustomer(string customerId) => _customers.GetValueOrDefault(customerId);

    public IReadOnlyList<ContractPrice> GetContractPrices(string customerId, string partNumber) =>
        _contractPrices[(customerId, partNumber)].ToList();

    public IReadOnlyList<Approver> GetApprovers() => _approvers;

    private static List<T> ReadCsv<T>(string folder, string fileName, Func<CsvReader, T> map)
    {
        using var reader = new StreamReader(Path.Combine(folder, fileName));
        using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);

        var rows = new List<T>();
        csv.Read();
        csv.ReadHeader();
        while (csv.Read())
        {
            try
            {
                rows.Add(map(csv));
            }
            catch (Exception ex) when (ex is FormatException or CsvHelperException)
            {
                throw new InvalidDataException($"{fileName}, line {csv.Parser.RawRow}: {ex.Message}", ex);
            }
        }

        return rows;
    }

    private static DateTimeOffset ReadExportedAt(string folder)
    {
        using var stream = File.OpenRead(Path.Combine(folder, "export_metadata.json"));
        using var metadata = JsonDocument.Parse(stream);
        return metadata.RootElement.GetProperty("exported_at").GetDateTimeOffset();
    }

    private static string? Optional(CsvReader row, string column)
    {
        var value = row.GetField(column);
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string Required(CsvReader row, string column) =>
        Optional(row, column) ?? throw new FormatException($"'{column}' is empty.");

    private static decimal Money(CsvReader row, string column) =>
        decimal.Parse(Required(row, column), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static DateOnly Date(string value) =>
        DateOnly.ParseExact(value, DateFormat, CultureInfo.InvariantCulture);

    private static DateOnly? OptionalDate(CsvReader row, string column) =>
        Optional(row, column) is { } value ? Date(value) : null;
}
