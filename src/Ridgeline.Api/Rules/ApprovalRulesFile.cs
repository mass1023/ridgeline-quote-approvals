using System.Text.Json;
using System.Text.Json.Serialization;
using Ridgeline.Core.Rules;

namespace Ridgeline.Api.Rules;

public static class ApprovalRulesFile
{
    /// <summary>The copy of rules/approval-rules.json in the build output.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "rules", "approval-rules.json");

    // Strict on purpose: a misspelled, missing or null setting must stop startup, not weaken the policy.
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectNullableAnnotations = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    public static ApprovalRules Load(string path)
    {
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<ApprovalRules>(stream, Options)
            ?? throw new InvalidDataException($"{path} is empty.");
    }
}
