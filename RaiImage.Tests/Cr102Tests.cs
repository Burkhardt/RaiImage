using OsLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace RaiImage.Tests;

public class Cr102Tests
{
	[Fact]
	public void NativeNamingMatchesSharedFixtures()
	{
		var root = new RaiPath(AppContext.BaseDirectory);
		using var input = new System.IO.StringReader(new TextFile(root, "cr102", "json").ReadAllText());
		using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
		var cases = JObject.Load(reader);
		foreach (var row in cases["trees"]!)
		{
			var tree = new ItemTreePath(root, (string)row[0]!);
			Assert.Equal((string)row[1]!, tree.Topdir.Segments.Single());
			Assert.Equal((string)row[2]!, tree.Subdir.Segments.Single());
		}
		foreach (var bad in cases["invalid"]!)
			Assert.ThrowsAny<ArgumentException>(() => new ItemTreeTextFile(root, (string)bad!, "album", "json"));

		// Opaque storage identity and the parsed number can imply different homes.
		var stored = new ItemTreePath(root, "Show_201");
		var parsed = new ImageTreeFile(root.FullPath + "Show_201.mp4", naming: ImageNamingConvention.Structured);
		Assert.NotEqual(stored.Subdir.Segments.Single(), new ItemTreePath(root, parsed.ItemId).Subdir.Segments.Single());
		foreach (var row in cases["files"]!)
		{
			var image = new ImageTreeFile(root.FullPath + (string)row[0]!, naming: ImageNamingConvention.Structured);
			Assert.Equal((string)row[1]!, image.ItemId);
			Assert.Equal((int)row[2]!, image.ImageNumber);
			Assert.Equal((string)row[3]!, image.NameExt);
			Assert.Equal((string)row[4]!, image.Ext);
		}
	}
}
