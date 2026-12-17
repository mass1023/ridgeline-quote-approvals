using System.Text.Json;
using System.Text.Json.Serialization;
using Ridgeline.Api.Infrastructure;
using Ridgeline.Core.Rules;

namespace Ridgeline.Api.Rules;

public static class ApprovalRulesFile
{
    private const string RelativePath = "rules/approval-rules.json";

    /// <summary>The file in the repo, or the copy in the build output when run outside the repo.</summary>
    public static string DefaultPath =>
        RepoPaths.Resolve(RelativePath) is var path && File.Exists(path)
            ? path
            : Path.GetFullPath(RelativePath, AppContext.BaseDirectory);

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
