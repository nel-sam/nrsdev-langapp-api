using Data;
using Interfaces;
using Models;

public sealed class InMemorySessionEmbeddingRepository : ISessionEmbeddingRepository
{
    private readonly List<SessionEmbedding> _store = [];

    public Task SaveAsync(List<SessionEmbedding> embeddings)
    {
        _store.AddRange(embeddings);
        return Task.CompletedTask;
    }

    public Task<List<SessionEmbedding>> GetAllForUserAsync(string userId) =>
        Task.FromResult(_store.Where(e => e.UserId == userId).ToList());

    // The methods below are not currently being tested
    public Task SaveAsync(IEnumerable<SessionEmbedding> sessionEmbeddings)
    {
        throw new NotImplementedException();
    }

    Task<IEnumerable<SessionEmbedding>> ISessionEmbeddingRepository.GetAllForUserAsync(string userName)
    {
        throw new NotImplementedException();
    }
}