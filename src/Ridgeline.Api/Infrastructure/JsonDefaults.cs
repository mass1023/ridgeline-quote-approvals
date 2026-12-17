using System.Text.Json;

namespace Ridgeline.Api.Infrastructure;

public static class JsonDefaults
{
    /// <summary>snake_case, as in the sample data. Nulls are written, and missing required values are rejected.</summary>
    public static readonly JsonSerializerOptions SnakeCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };
}
