namespace Tools.Core.Toolkit;

/// <summary>The tools that need nothing beyond .NET. Tools.Engines adds the image, PDF and media ones.</summary>
public static class BuiltInTools
{
    public static IEnumerable<ITool> All() =>
        TextTools.All()
            .Concat(EncodingTools.All())
            .Concat(GeneratorTools.All())
            .Concat(SecurityTools.All())
            .Concat(MathTools.All())
            .Concat(MoneyTools.All())
            .Concat(UnitTools.All())
            .Concat(DateTools.All())
            .Concat(NetTools.All())
            .Concat(DevTools.All())
            .Concat(ColorTools.All());
}
