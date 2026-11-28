using System.Diagnostics;
using FluentValidation.Results;
using Microsoft.AspNetCore.Mvc;
using SaaS.SharedKernel;

namespace SaaS.Api.Infrastructure.Web;

public static class ResultExtensions
{
    public static IResult ToProblemResult(this Result result, HttpContext httpContext)
    {
        if (result.IsSuccess)
            throw new InvalidOperationException("Cannot convert a successful Result to a ProblemResult.");

        var statusCode = result.Error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status400BadRequest
        };

        var problem = new ProblemDetails
        {
            Type = "https://tools.ietf.org/html/rfc9457",
            Title = result.Error.Type.ToString(),
            Status = statusCode,
            Detail = result.Error.Message,
            Instance = httpContext.Request.Path
        };

        problem.Extensions["errorCode"] = result.Error.Code;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        return Results.Problem(problem);
    }

    public static IResult ToValidationProblem(this ValidationResult validationResult, HttpContext httpContext)
    {
        var errors = validationResult.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

        return Results.ValidationProblem(
            errors,
            detail: "One or more validation errors occurred.",
            instance: httpContext.Request.Path,
            title: "Validation Failed",
            type: "https://tools.ietf.org/html/rfc9457",
            extensions: new Dictionary<string, object?>
            {
                ["errorCode"] = "validation.failed",
                ["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier
            });
    }
}
