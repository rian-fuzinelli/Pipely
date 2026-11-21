using Microsoft.AspNetCore.Identity;
using Pipely.Domain.Flows;

namespace Pipely.Api.Common;

/// <summary>Uniform RFC 7807 responses for expected failures.</summary>
internal static class Problems
{
    public static IResult NotFound() => Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Resource not found.");

    public static IResult Conflict(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status409Conflict, title: "Conflict.", detail: detail);

    public static IResult Unauthorized(string detail) =>
        Results.Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Unauthorized.", detail: detail);

    public static IResult Validation(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static IResult FromIdentity(IdentityResult result) =>
        Results.ValidationProblem(result.Errors
            .GroupBy(e => e.Code)
            .ToDictionary(g => g.Key, g => g.Select(e => e.Description).ToArray()));

    /// <summary>Keyed by node id (or "flow") so the editor can highlight the offending node.</summary>
    public static IResult FromFlowValidation(IEnumerable<FlowValidationError> errors) =>
        Results.ValidationProblem(errors
            .GroupBy(e => e.NodeId ?? "flow")
            .ToDictionary(g => g.Key, g => g.Select(e => e.Message).ToArray()));
}
