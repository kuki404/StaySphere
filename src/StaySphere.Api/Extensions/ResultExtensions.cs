using StaySphere.Application.Common;

namespace StaySphere.Api.Extensions;

/// <summary>Shared error->HTTP translation for Result/Result&lt;T&gt; failures, used across every feature slice.</summary>
public static class ResultExtensions
{
    public static IResult ToProblem(this Result result) => result.ErrorType switch
    {
        ResultErrorType.NotFound => TypedResults.NotFound(new { error = result.Error }),
        ResultErrorType.Conflict => TypedResults.Conflict(new { error = result.Error }),
        ResultErrorType.Forbidden => TypedResults.Forbid(),
        _ => TypedResults.BadRequest(new { error = result.Error })
    };
}
