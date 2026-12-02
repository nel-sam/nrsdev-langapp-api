using Azure;
using Azure.AI.OpenAI;
using Interfaces;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Services;

public sealed class EvalFixture : IAsyncLifetime
{
    public IChatClient ChatClient { get; private set; } = null!;
    public IChatClient JudgeClient { get; private set; } = null!;
    public ILlmService Llm { get; private set; } = null!;
    public IEmbeddingService Embeddings { get; private set; } = null!;

    private readonly IConfiguration _config;

    public EvalFixture()
    {
        _config = new ConfigurationBuilder()
            .AddUserSecrets<EvalFixture>(optional: true)
            .AddEnvironmentVariables()
            .Build();
    }

    public Task InitializeAsync()
    {
        ChatClient = CreateChatClient();
        Llm = new LlmService(ChatClient);
        JudgeClient = CreateJudgeClient();
        Embeddings = CreateEmbeddingService();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        ChatClient.Dispose();
        JudgeClient.Dispose();
        return Task.CompletedTask;
    }

    private IChatClient CreateChatClient()
    {
        // Wire up your provider. Read keys from user secrets or environment variables.
        var endpoint = _config["AzureOpenAi:Endpoint"] ?? throw new InvalidOperationException("AzureOpenAi:Endpoint missing");
        var apiKey = _config["AzureOpenAi:ApiKey"] ?? throw new InvalidOperationException("AzureOpenAi:ApiKey missing");
        var deployment = _config["AzureOpenAi:Deployment"] ?? throw new InvalidOperationException("AzureOpenAi:Deployment missing");

        return new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey))
            .GetChatClient(deployment)
            .AsIChatClient();
    }

    private IChatClient CreateJudgeClient()
    {
        var endpoint = _config["AzureOpenAi:Endpoint"] ?? throw new InvalidOperationException("AzureOpenAi:Endpoint missing");
        var apiKey = _config["AzureOpenAi:ApiKey"] ?? throw new InvalidOperationException("AzureOpenAi:ApiKey missing");
        var deployment = _config["AzureOpenAi:JudgeDeployment"] ?? throw new InvalidOperationException("AzureOpenAi:JudgeDeployment missing");

        return new AzureOpenAIClient(new Uri(endpoint), new AzureKeyCredential(apiKey))
            .GetChatClient(deployment)
            .AsIChatClient();
    }

    private IEmbeddingService CreateEmbeddingService()
    {
        // Use the same embedding implementation and model as production so the
        // retrieval eval measures the real behavior.
        return new EmbeddingService(_config);
    }
}