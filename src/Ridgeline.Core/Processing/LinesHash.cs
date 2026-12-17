using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Ridgeline.Core.Domain;

namespace Ridgeline.Core.Processing;

/// <summary>Identifies what a draft asks for: its part numbers and quantities, in any line order.</summary>
public static class LinesHash
{
    public static string Compute(IEnumerable<DraftLine> lines)
    {
        var content = string.Join('\n', lines
            .Select(line => string.Create(CultureInfo.InvariantCulture, $"{line.PartNumber}|{line.Quantity}"))
            .Order(StringComparer.Ordinal));

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));
    }
}
