using Microsoft.EntityFrameworkCore;
using Wcf.Infrastructure;
using Xunit;

namespace Wcf.IntegrationTests;

public sealed class RequestNumberGeneratorTests
{
    [Fact]
    public async Task Produces_gregorian_sequential_ticket_numbers()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"number-tests-{Guid.NewGuid():N}")
            .Options;
        await using var db = new AppDbContext(options);
        var generator = new RequestNumberGenerator(db);

        var first = await generator.NextAsync(TestContext.Current.CancellationToken);
        var second = await generator.NextAsync(TestContext.Current.CancellationToken);

        Assert.Matches(@"^WCF-\d{4}-\d{6}$", first);
        Assert.Equal(DateTime.UtcNow.Year.ToString(), first.Split('-')[1]);
        Assert.Equal(long.Parse(first.Split('-')[2]) + 1, long.Parse(second.Split('-')[2]));
    }
}
