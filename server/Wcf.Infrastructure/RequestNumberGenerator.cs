using System.Data;
using System.Globalization;
using Microsoft.EntityFrameworkCore;

namespace Wcf.Infrastructure;

public sealed class RequestNumberGenerator(AppDbContext db)
{
    private static long _inMemorySequence;

    public async Task<string> NextAsync(CancellationToken cancellationToken)
    {
        long value;
        if (db.Database.IsRelational())
        {
            var connection = db.Database.GetDbConnection();
            if (connection.State != ConnectionState.Open) await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "SELECT nextval('\"RequestNumberSequence\"')";
            value = Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }
        else
        {
            value = Interlocked.Increment(ref _inMemorySequence);
        }

        var year = DateTime.UtcNow.ToString("yyyy", CultureInfo.InvariantCulture);
        return $"WCF-{year}-{value.ToString("D6", CultureInfo.InvariantCulture)}";
    }
}
