using Data;
using Models;

namespace Interfaces;

public interface IRagService
{
    Task SaveAsync(string userName, List<QuestionResult> questionResults);

    Task<IEnumerable<SessionEmbeddingSimilarities>> GetAsync(string userName, List<QuestionResult> questionResults);
}