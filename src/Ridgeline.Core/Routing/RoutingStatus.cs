using System.Text.Json.Serialization;

namespace Ridgeline.Core.Routing;

/// <summary>The routing outcome, which is separate from where a quote is in its approval lifecycle.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RoutingStatus>))]
public enum RoutingStatus
{
    [JsonStringEnumMemberName("specialist_only")]
    SpecialistOnly,

    [JsonStringEnumMemberName("approver_required")]
    ApproverRequired,

    [JsonStringEnumMemberName("duplicate")]
    Duplicate,
}
