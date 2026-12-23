using System.Threading.Channels;
using Interfaces;
using Models;

namespace Services;

/// <summary>Coach answers to save after the response was sent.</summary>
public sealed record CoachSaveJob(
    Guid UserId,
    string App,
    string TargetLanguage,
    IReadOnlyList<QuestionResult> Results,
    IReadOnlyList<float[]>? Embeddings);

public interface ICoachSaveQueue
{
    /// <summary>False when the queue is full and the job was dropped.</summary>
    bool TryEnqueue(CoachSaveJob job);
}

public sealed class CoachSaveQueue : ICoachSaveQueue
{
    private readonly Channel<CoachSaveJob> _channel = Channel.CreateBounded<CoachSaveJob>(
        new BoundedChannelOptions(1000) { FullMode = BoundedChannelFullMode.DropWrite });

    public ChannelReader<CoachSaveJob> Reader => _channel.Reader;

    public bool TryEnqueue(CoachSaveJob job) => _channel.Writer.TryWrite(job);
}

/// <summary>Saves queued coach answers, one job at a time.</summary>
public sealed class CoachSaveWorker(CoachSaveQueue queue, IRagService rag, ILogger<CoachSaveWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    await rag.SaveAsync(job.UserId, job.App, job.TargetLanguage, job.Results, job.Embeddings, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // Losing one session's answers only makes later coaching a bit less informed.
                    logger.LogError(ex, "Could not save {Count} coach answers", job.Results.Count);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping: a normal exit, not an error.
        }
    }
}
