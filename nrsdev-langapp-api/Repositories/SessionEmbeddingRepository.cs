using Dapper;
using Data;
using Interfaces;
using Microsoft.Data.Sqlite;
using Models;

public class SessionEmbeddingRepository(IDbConnectionFactory factory) : ISessionEmbeddingRepository
{
    public async Task SaveAsync(IEnumerable<SessionEmbedding> sessionEmbeddings)
    {
        using var connection = factory.CreateConnection();
        using var transaction = connection.BeginTransaction();

        try
        {
            await connection.ExecuteAsync(
            """
            INSERT INTO session_embeddings (UserId, Summary, CreatedAt, Embedding)
            VALUES (@UserId, @Summary, @CreatedAt, @Embedding)
            """,
                sessionEmbeddings,
                transaction
            );

            transaction.Commit();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 19) // 19 is unique key exception
        {
            // TODO: Retries can trigger this exception. Ignore for now but this should
            // be addressed better
        }
    }

    public async Task<IEnumerable<SessionEmbedding>> GetAllForUserAsync(string userId)
    {
        using var connection = factory.CreateConnection();

        return await connection.QueryAsync<SessionEmbedding>(
           """
            SELECT UserId, Summary, Embedding, CreatedAt
            FROM session_embeddings
            WHERE UserId = @UserId
            """,
           new { UserId = userId }
       );
    }
}