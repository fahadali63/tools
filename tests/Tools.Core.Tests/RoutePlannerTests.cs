using Tools.Core.Conversion;
using Xunit;

namespace Tools.Core.Tests;

public class RoutePlannerTests
{
    private sealed class Fake(string id, params ConversionEdge[] edges) : IConverter
    {
        public string Id => id;
        public string DisplayName => id;
        public IReadOnlyList<ConversionEdge> Edges => edges;
        public EngineStatus GetStatus() => EngineStatus.Ready;
        public Task ConvertAsync(ConversionStep step, CancellationToken ct) => Task.CompletedTask;
    }

    [Fact]
    public void Direct_route_is_one_step()
    {
        var planner = new RoutePlanner([new Fake("a", new("docx", "pdf"))]);
        var route = planner.Plan("docx", "pdf");
        Assert.NotNull(route);
        Assert.Single(route!.Steps);
    }

    [Fact]
    public void One_new_edge_unlocks_chained_routes()
    {
        var planner = new RoutePlanner([new Fake("a", new("epub", "pdf")), new Fake("b", new("pdf", "png"))]);
        var route = planner.Plan("epub", "png");
        Assert.NotNull(route);
        Assert.Equal(["pdf", "png"], route!.Steps.Select(s => s.To));
    }

    [Fact]
    public void Cheapest_route_wins()
    {
        var planner = new RoutePlanner([
            new Fake("slow", new("a", "c", 50)),
            new Fake("fast", new("a", "b", 10), new("b", "c", 10))]);
        Assert.Equal(20, planner.Plan("a", "c")!.Cost);
    }

    [Fact]
    public void Routes_longer_than_three_steps_are_refused()
    {
        var planner = new RoutePlanner([new Fake("a", new("1", "2"), new("2", "3"), new("3", "4"), new("4", "5"))]);
        Assert.NotNull(planner.Plan("1", "4"));
        Assert.Null(planner.Plan("1", "5"));
    }

    [Fact]
    public void Unavailable_engines_are_ignored()
    {
        var planner = new RoutePlanner([new Off()]);
        Assert.Null(planner.Plan("a", "b"));
    }

    private sealed class Off : IConverter
    {
        public string Id => "off";
        public string DisplayName => "off";
        public IReadOnlyList<ConversionEdge> Edges => [new("a", "b")];
        public EngineStatus GetStatus() => new(false, "not installed");
        public Task ConvertAsync(ConversionStep step, CancellationToken ct) => Task.CompletedTask;
    }
}
