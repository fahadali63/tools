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
        public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
    }

    [Fact]
    public void Direct_route_is_one_step()
    {
        var planner = new RoutePlanner([new Fake("a", new ConversionEdge("docx", "pdf"))]);
        var route = planner.Plan("docx", "pdf");
        Assert.NotNull(route);
        Assert.Single(route!.Steps);
    }

    [Fact]
    public void One_new_edge_unlocks_chained_routes()
    {
        var planner = new RoutePlanner([new Fake("a", new ConversionEdge("epub", "pdf")), new Fake("b", new ConversionEdge("pdf", "png"))]);
        var route = planner.Plan("epub", "png");
        Assert.NotNull(route);
        Assert.Equal(["pdf", "png"], route!.Steps.Select(s => s.To));
    }

    [Fact]
    public void Cheapest_route_wins()
    {
        var planner = new RoutePlanner([
            new Fake("slow", new ConversionEdge("a", "c", 50)),
            new Fake("fast", new ConversionEdge("a", "b", 10), new ConversionEdge("b", "c", 10))]);
        Assert.Equal(20, planner.Plan("a", "c")!.Cost);
    }

    [Fact]
    public void Routes_longer_than_three_steps_are_refused()
    {
        var planner = new RoutePlanner([new Fake("a", new ConversionEdge("1", "2"), new ConversionEdge("2", "3"), new ConversionEdge("3", "4"), new ConversionEdge("4", "5"))]);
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
        public IReadOnlyList<ConversionEdge> Edges => [new ConversionEdge("a", "b")];
        public EngineStatus GetStatus() => new(false, "not installed");
        public Task<IReadOnlyList<string>> ConvertAsync(ConversionStep step, CancellationToken ct) => Task.FromResult<IReadOnlyList<string>>([]);
    }
}
