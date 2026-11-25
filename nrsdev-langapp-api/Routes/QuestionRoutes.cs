using System.Text.Json;
using Models;

namespace Routes;

public static class QuestionRoutes
{
    public static void MapQuestionRoutes(this IEndpointRouteBuilder app)
    {
        // TOOD: This is deprecated and should be removed once all apps use the new endpoint
        app.MapGet("/questions/{language}", async (string language) =>
        {
            var json = await File.ReadAllTextAsync("TempData/questions-jp.json");
            var questions = JsonSerializer.Deserialize<List<Question>>(json) ?? [];
            
            // Pick 8 random questions
            questions = questions.OrderBy(_ => Guid.NewGuid()).Take(8).ToList();

            return questions;
        })
        .WithName("GetQuestions");

        // TODO: create endpoint that looks at the user's history and 
        // returns a list of test-abilities that have been historically weak on
    }
}