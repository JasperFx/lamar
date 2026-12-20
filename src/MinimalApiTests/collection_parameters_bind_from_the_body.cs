using System.Linq;
using System.Threading.Tasks;
using Alba;
using Lamar.Microsoft.DependencyInjection;
using Microsoft.AspNetCore.Builder;
using Shouldly;
using Xunit;

namespace MinimalApiTests;

// Minimal APIs and [ApiController] ask IServiceProviderIsService whether a parameter is a service. Lamar 16
// said yes to any array, so an array parameter was taken from the container as an empty array instead of
// being read from the request body
public class collection_parameters_bind_from_the_body
{
    public record Point(int X, int Y);

    [Fact]
    public async Task array_parameters_are_read_from_the_body()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Host.UseLamar();

        await using var host = await AlbaHost.For(builder, app =>
        {
            app.MapPost("/sum", (int[] numbers) => numbers.Sum());
            app.MapPost("/points", (Point[] points) => points.Sum(p => p.X + p.Y));
        });

        var sum = await host.Scenario(x => x.Post.Json(new[] { 1, 2, 3 }).ToUrl("/sum"));
        sum.ReadAsText().ShouldBe("6");

        var points = await host.Scenario(x => x.Post.Json(new[] { new Point(1, 2), new Point(3, 4) }).ToUrl("/points"));
        points.ReadAsText().ShouldBe("10");
    }
}
