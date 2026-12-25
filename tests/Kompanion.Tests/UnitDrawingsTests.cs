using Kompanion.Client;

namespace Kompanion.Tests;

public class UnitDrawingsTests
{
    [Fact]
    public void Every_drawing_is_there_and_used()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root!.FullName, "Kompanion.slnx")))
        {
            root = root.Parent;
        }

        var files = Directory.GetFiles(Path.Combine(root.FullName, "src/Kompanion.Client/wwwroot/drawings")).Select(Path.GetFileNameWithoutExtension);
        Assert.Equal(files.Order(), UnitDrawings.All.Values.SelectMany(units => units.Values).Distinct().Order());
    }
}
