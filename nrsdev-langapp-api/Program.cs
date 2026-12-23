using Extensions;
using Interfaces;
using Routes;
using Scalar.AspNetCore;
using Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// Add core via extension method
builder.Services.AddCoreServices(builder.Configuration);
builder.Services.AddAuth(builder.Configuration);
builder.Services.AddStudyMixes(builder.Configuration);
builder.Services.AddAzureOpenAi(builder.Configuration);
builder.Services.AddSingleton<ILlmService, LlmService>();
builder.Services.AddRateLimits();

builder.Services.AddCors(options =>
{
    options.AddPolicy("NaleluDev", policy =>
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var app = builder.Build();

// Only needed for testing the app in a browser locally; native mobile clients don't use CORS.
if (app.Environment.IsDevelopment())
{
    app.UseCors("NaleluDev");
}

app.UseAuthentication();
app.UseAuthorization();

app.MigrateDatabase();
app.UseRateLimiter();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();

    // Add a UI for Scalar API on localhost:5030/scalar/v1
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();

// Map API routes
var api = app.MapGroup("/api");
api.MapCoachRoutes();
api.MapHistoryRoutes();
api.MapAccountRoutes();
api.MapBillingRoutes();
api.MapConfigRoutes();

app.Run();

// For WebApplicationFactory in the tests.
public partial class Program;
