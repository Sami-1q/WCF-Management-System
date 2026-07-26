using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Wcf.Infrastructure;
using Xunit;

namespace Wcf.IntegrationTests;

public sealed class SeedDataTests
{
    [Fact]
    public async Task Built_in_administrator_uses_admin_username()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddDbContext<AppDbContext>(options =>
            options.UseInMemoryDatabase($"seed-tests-{Guid.NewGuid():N}"));
        services.AddIdentityCore<AppUser>(options =>
            {
                options.Password.RequiredLength = 12;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        await using var provider = services.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();

        await SeedData.InitializeAsync(db, roles, users, "UnitTestOnly!2026", seedDemoUsers: true, disableDemoUsers: false);

        var administrator = await users.FindByNameAsync("admin");
        Assert.NotNull(administrator);
        Assert.Equal("admin@example.invalid", administrator.Email);
    }
}
