using OsLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
namespace RaiImage.Tests;

public class Cr102Tests
{
	private static JObject Fixtures()
	{
		using var input = new System.IO.StringReader(new TextFile(new RaiPath(AppContext.BaseDirectory), "cr102", "json").ReadAllText());
		using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
		return JObject.Load(reader);
	}

	[Fact]
	public void ExplicitHomeRejectsInvalidRenderingAndExtensionTokens()
	{
		var home = new ItemTreePath(new RaiPath(AppContext.BaseDirectory), "RBVista26_201");
		foreach (var row in Fixtures()["invalidRenditions"]!)
		{
			Assert.Throws<ArgumentException>(() => new ImageTreeFile(home, (string)row[0]!, (string)row[1]!));
			Assert.Throws<ArgumentException>(() => new ItemTreeTextFile(home, (string)row[0]!, (string)row[1]!));
		}
	}

	[Fact]
	public void ExplicitHomeKeepsRepeatedBucketsAndNumericRendering()
	{
		var root = new RaiPath(AppContext.BaseDirectory) / "Show_201" / "Show_201";
		var home = new ItemTreePath(root, "Show_201");
		var file = new ImageTreeFile(home, "123_Poster", "jpg");
		Assert.Equal("Show_201", file.ItemId);
		Assert.Equal("123_Poster", file.NameExt);
		Assert.Equal(-1, file.ImageNumber);
		Assert.Equal(home.SubdirRoot.FullPath, file.SubdirRoot.FullPath);
		Assert.Equal("Show_201_123_Poster.jpg", file.NameWithExtension);
	}

	[Theory]
	[InlineData("LiveMediaCloud")]
	[InlineData("TestMediaCloud")]
	[InlineData("LiveDataCloud")]
	[InlineData("TestDataCloud")]
	public void CloudTreeRootsMatchLastroWithoutReadingMedia(string role)
	{
		if (!Os.IsConfigLoaded) Assert.Skip("No RAIkeep configuration.");
		var provider = role switch
		{
			"LiveMediaCloud" => Os.LiveMediaCloud,
			"TestMediaCloud" => Os.TestMediaCloud,
			"LiveDataCloud" => Os.LiveDataCloud,
			_ => Os.TestDataCloud
		};
		if (string.IsNullOrWhiteSpace(provider)) Assert.Skip($"No configured {role}.");
		var cases = Fixtures();
		var row = cases["cloudTrees"]!.Single(r => (string)r[0]! == role);
		var expected = Os.CloudRoot(provider) / new RaiRelPath((string)row[3]!);
		var tree = (string)row[2]!;
		Assert.Equal(expected.FullPath, MediaTreeRoot.Resolve(provider, tree, (string)row[1]!).FullPath);
		if (role.Contains("Media")) Assert.Equal(expected.FullPath, MediaTreeRoot.Resolve(provider, tree).FullPath);
		else Assert.Throws<ArgumentException>(() => MediaTreeRoot.Resolve(provider, tree));
		Assert.Throws<ArgumentException>(() => MediaTreeRoot.Resolve(provider, "../escape", "Studio"));
	}

	[Fact]
	public void NativeNamingMatchesSharedFixtures()
	{
		var root = new RaiPath(AppContext.BaseDirectory);
		var cases = Fixtures();
		foreach (var row in cases["trees"]!)
		{
			var tree = new ItemTreePath(root, (string)row[0]!);
			Assert.Equal((string)row[1]!, tree.Topdir.Segments.Single());
			Assert.Equal((string)row[2]!, tree.Subdir.Segments.Single());
		}
		foreach (var row in cases["renditions"]!)
		{
			var home = new ItemTreePath(root, (string)row[0]!);
			foreach (var naming in new[] { ImageNamingConvention.ItemTemplate, ImageNamingConvention.Structured })
			{
				var file = naming == ImageNamingConvention.ItemTemplate
					? new ImageTreeFile(home, (string)row[1]!, (string)row[2]!)
					: new ImageTreeFile(home, (string)row[1]!, (string)row[2]!, naming);
				Assert.Equal(home.ItemId, file.ItemId);
				Assert.Equal((string)row[1]!, file.NameExt);
				Assert.Equal(-1, file.ImageNumber);
				Assert.Equal(home.SubdirRoot.FullPath, file.SubdirRoot.FullPath);
				Assert.Equal(root.FullPath + (string)row[3]!, file.FullName);
			}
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
