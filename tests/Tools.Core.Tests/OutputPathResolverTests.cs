using Tools.Core.Conversion;
using Xunit;

namespace Tools.Core.Tests;

public class OutputPathResolverTests
{
    [Fact]
    public void Uses_the_source_folder_and_new_extension()
    {
        var path = OutputPathResolver.Resolve(Path.Combine("dir", "photo.jpg"), "png", exists: _ => false);
        Assert.Equal("photo.png", Path.GetFileName(path));
    }

    [Fact]
    public void Taken_names_get_a_number()
    {
        var taken = new HashSet<string> { "photo.png", "photo (2).png" };
        var path = OutputPathResolver.Resolve(Path.Combine("dir", "photo.jpg"), "png", exists: p => taken.Contains(Path.GetFileName(p)));
        Assert.Equal("photo (3).png", Path.GetFileName(path));
    }

    [Fact]
    public void Never_returns_the_source_path()
    {
        var source = Path.Combine("dir", "photo.png");
        var path = OutputPathResolver.Resolve(source, "png", exists: _ => false);
        Assert.Equal("photo (2).png", Path.GetFileName(path));
    }
}
