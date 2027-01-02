using System.IO;
using Burroughs.Formats;
using Xunit;

namespace Burroughs.Tests;

public class GameFilesTests
{
    [Fact]
    public void A_file_of_the_mod_takes_the_place_of_the_game_s()
    {
        string root = Directory.CreateTempSubdirectory().FullName, data = Path.Combine(root, "data"), over = Path.Combine(root, "over");
        foreach (string folder in new[] { data, over }) Directory.CreateDirectory(Path.Combine(folder, "art"));
        File.WriteAllText(Path.Combine(data, "art", "one.txt"), "game");
        File.WriteAllText(Path.Combine(data, "art", "two.txt"), "game");
        File.WriteAllText(Path.Combine(over, "art", "One.txt"), "mod");
        File.WriteAllText(Path.Combine(over, "art", "new.txt"), "mod");
        string At(string name) => Path.Combine(data, "art", name);
        try
        {
            GameFiles.Lay(data, over);
            Assert.Equal(("mod", "game", "mod"), (GameFiles.ReadAllText(At("one.txt")), GameFiles.ReadAllText(Path.Combine(data, "other", "..", "art", "two.txt")), GameFiles.ReadAllText(At("new.txt"))));
            Assert.True(GameFiles.Exists(At("new.txt")) && GameFiles.Replaced(At("one.txt")) && !GameFiles.Replaced(At("two.txt")) && !GameFiles.Exists(At("none.txt")));
            Assert.Equal(3, GameFiles.List(Path.Combine(data, "art")).Length);
            Assert.Equal(root, GameFiles.At(root)); // outside the data nothing changes
            GameFiles.Lay(data, null);
            Assert.Equal("game", GameFiles.ReadAllText(At("one.txt")));
            Assert.False(GameFiles.Exists(At("new.txt")));
        }
        finally { GameFiles.Lay(data, null); Directory.Delete(root, true); }
    }
}
