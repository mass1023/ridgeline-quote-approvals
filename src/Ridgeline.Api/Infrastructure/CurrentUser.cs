using Microsoft.AspNetCore.Http.Features;
using Ridgeline.Core.Domain;
using Ridgeline.Core.Reporting;

namespace Ridgeline.Api.Infrastructure;

/// <summary>
/// Identifies the caller by the X-User-Id header, which must be an approver_id in approvers.csv.
/// This stands in for real sign-in: the header is trusted as it is.
/// </summary>
public static class CurrentUser
{
    public const string HeaderName = "X-User-Id";

    public static void UseCurrentUser(this WebApplication app) => app.Use(async (context, next) =>
    {
        var userId = context.Request.Headers[HeaderName].ToString();
        var user = context.RequestServices.GetRequiredService<IReportingData>()
            .GetApprovers()
            .FirstOrDefault(approver => approver.ApproverId == userId);

        if (user is null)
        {
            await Results.Problem(
                    $"Send a known user id in the {HeaderName} header.", statusCode: StatusCodes.Status401Unauthorized)
                .ExecuteAsync(context);
            return;
        }

        context.Features.Set(user);
        await next(context);
    });

    public static Approver GetCurrentUser(this HttpContext context) => context.Features.GetRequiredFeature<Approver>();
}
