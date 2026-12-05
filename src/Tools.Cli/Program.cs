using Tools.Core.Conversion;
using Tools.Core.Formats;
using Tools.Engines;

var planner = new RoutePlanner(EngineRegistry.CreateAll());

if (args.Length >= 1 && args[0] == "formats" && args.Length == 2)
{
    var from = FormatRegistry.FindByPath("x." + args[1]) ?? FormatRegistry.FindById(args[1]);
    if (from is null) { Console.Error.WriteLine($"Unknown format: {args[1]}"); return 2; }
    Console.WriteLine(string.Join(", ", planner.TargetsFrom(from.Id).Order()));
    return 0;
}

if (args.Length >= 3 && args[0] == "convert")
{
    var service = new ConversionService(planner);
    var failed = false;
    foreach (var file in args.Skip(2))
    {
        var r = await service.ConvertAsync(file, args[1]);
        Console.WriteLine(r.Succeeded ? $"{file} -> {r.Output}" : $"{file}: {r.Error}");
        failed |= !r.Succeeded;
    }
    return failed ? 1 : 0;
}

Console.WriteLine("""
    tools convert <format> <file>...   Convert files, e.g. tools convert png photo.jpg
    tools formats <format>             List what a format can become
    """);
return args.Length == 0 ? 0 : 2;
