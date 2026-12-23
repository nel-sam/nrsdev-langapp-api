using System.Data;
using Dapper;
using Npgsql;
using Pgvector;

namespace Data;

/*
    Every repository opens a short-lived connection per operation, the
    idiomatic Dapper pattern. NpgsqlDataSource pools the physical
    connections, so opening one is cheap.
*/
public interface IDbConnectionFactory
{
    Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default);
}

public sealed class NpgsqlConnectionFactory(NpgsqlDataSource dataSource) : IDbConnectionFactory
{
    public async Task<NpgsqlConnection> OpenAsync(CancellationToken ct = default) =>
        await dataSource.OpenConnectionAsync(ct);

    public static NpgsqlDataSource CreateDataSource(string connectionString)
    {
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.UseVector();
        return builder.Build();
    }
}

/// <summary>Lets Dapper send and read pgvector's vector type.</summary>
public sealed class VectorTypeHandler : SqlMapper.TypeHandler<Vector?>
{
    public override Vector? Parse(object value) => value as Vector;

    public override void SetValue(IDbDataParameter parameter, Vector? value)
    {
        parameter.Value = value is null ? DBNull.Value : value;
        if (parameter is NpgsqlParameter npgsqlParameter)
        {
            npgsqlParameter.DataTypeName = "vector";
        }
    }
}
