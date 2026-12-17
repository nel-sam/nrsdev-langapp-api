using Data;
using Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Configuration.UserSecrets;
using Models;

namespace Routes;

internal sealed record ResultRequest(string TargetLanguage, string NativeLanguage, List<QuestionResult> Results);

public static class ResultRoutes
{
    public static void MapResultRoutes(this IEndpointRouteBuilder app)
    {
        app.MapPost("/results", async (ResultRequest request, ILlmService llmService, IRagService ragService, HttpContext context) =>
        {

            // The next few lines is where the RAG magic happens
            // Save results for use in future coaching sessions
            string? userId = null;

            if (context.Request.Headers.ContainsKey("Authorization"))
            {
                Console.WriteLine(context.Request.Headers["Authorization"]);

                var authentication = await context.AuthenticateAsync(JwtBearerDefaults.AuthenticationScheme);

                if (!authentication.Succeeded || authentication.Principal is null)
                {
                    return Results.Unauthorized();
                }

                var issuer = authentication.Principal.FindFirst("iss")?.Value;
                var subject = authentication.Principal.FindFirst("sub")?.Value;

                if (string.IsNullOrEmpty(issuer) || string.IsNullOrEmpty(subject))
                {
                    return Results.Unauthorized();
                }

                userId = subject;
            }

            // Before getting the analysis, fetch past results and add them to the context of the
            // call to the LLM (via the analysisService)
            var similarHistory = userId is null ? [] : await ragService.GetAsync(userId, request.Results);

            // Calls LLM to analyze the results and provide feedback, recommendations, and next steps
            var result = await llmService.AnalyzeAsync(
                request.TargetLanguage, 
                "N5", // TODO: this should be determined somehow
                request.NativeLanguage,
                request.Results,
                similarHistory
            );

            // Save new history for future sessions. 
            // TODO: put on a background queue to improve performance and user experience
            if (userId is not null)
                await ragService.SaveAsync(userId, request.Results);

            return Results.Ok(result);
        })
        .AllowAnonymous()
        .RequireRateLimiting("limit");
    }
}