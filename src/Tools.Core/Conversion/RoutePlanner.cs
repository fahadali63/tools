namespace Tools.Core.Conversion;

public sealed record RouteStep(IConverter Converter, string From, string To);

public sealed record Route(IReadOnlyList<RouteStep> Steps, int Cost);

/// <summary>
/// Finds the cheapest chain of converter edges from one format to another (Dijkstra, at most
/// <see cref="MaxSteps"/> hops). One new edge can unlock many routes: add epub to pdf and epub to png comes for free.
/// </summary>
public sealed class RoutePlanner
{
    public const int MaxSteps = 3;

    private readonly IReadOnlyList<IConverter> _converters;

    public RoutePlanner(IEnumerable<IConverter> converters) =>
        _converters = converters.Where(c => c.GetStatus().Available).ToList();

    /// <summary>All formats reachable from <paramref name="from"/>.</summary>
    public IReadOnlyCollection<string> TargetsFrom(string from)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var edge in _converters.SelectMany(c => c.Edges).Select(e => e.To).Distinct())
            if (!string.Equals(edge, from, StringComparison.OrdinalIgnoreCase) && Plan(from, edge) is not null)
                found.Add(edge);
        return found;
    }

    /// <summary>The cheapest route, or null when none exists. Engine order breaks ties: earlier engines win.</summary>
    public Route? Plan(string from, string to)
    {
        if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase))
            return new Route([], 0);

        var dist = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [from] = 0 };
        var hops = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase) { [from] = 0 };
        var prev = new Dictionary<string, (string Node, RouteStep Step)>(StringComparer.OrdinalIgnoreCase);
        var queue = new PriorityQueue<string, int>();
        queue.Enqueue(from, 0);

        while (queue.TryDequeue(out var node, out var cost))
        {
            if (cost > dist[node]) continue; // stale entry
            if (string.Equals(node, to, StringComparison.OrdinalIgnoreCase)) break;
            if (hops[node] >= MaxSteps) continue;

            foreach (var converter in _converters)
            foreach (var edge in converter.Edges)
            {
                if (!string.Equals(edge.From, node, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(edge.To, edge.From, StringComparison.OrdinalIgnoreCase))
                    continue;
                var next = cost + edge.Cost;
                if (dist.TryGetValue(edge.To, out var known) && known <= next) continue;

                dist[edge.To] = next;
                hops[edge.To] = hops[node] + 1;
                prev[edge.To] = (node, new RouteStep(converter, edge.From, edge.To));
                queue.Enqueue(edge.To, next);
            }
        }

        if (!prev.ContainsKey(to)) return null;

        var steps = new List<RouteStep>();
        for (var node = to; !string.Equals(node, from, StringComparison.OrdinalIgnoreCase); node = prev[node].Node)
            steps.Add(prev[node].Step);
        steps.Reverse();
        return new Route(steps, dist[to]);
    }
}
