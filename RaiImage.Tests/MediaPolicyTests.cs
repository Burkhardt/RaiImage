using OsLib;

namespace RaiImage.Tests;

public sealed class MediaPolicyTests : IDisposable
{
	private readonly RaiPath root = (Os.TempDir / ("cr127-" + Guid.NewGuid().ToString("N"))).mkdir();
	public void Dispose() => root.rmdir(depth: 8, deleteFiles: true);

	[Theory]
	[InlineData("Solo_5.jpg", "Solo_005.jpg")]
	[InlineData("Trio_5.jpg", "Trio_005.jpg")]
	[InlineData("S_1.jpg", "S_001.jpg")]
	[InlineData("Album_5.jpg", "Album_005.jpg")]
	[InlineData("ImgLab_5.jpg", "ImgLab_005.jpg")]
	public void KeepMeaningfulNames(string source, string expected)
	{
		var calls = 0;
		var name = ImageFile.EasyFileName(new RaiFile(root, source).FullName, false, _ => { calls++; return "Canon"; });
		Assert.Equal(expected, new RaiFile(name).NameWithExtension);
		Assert.Equal(0, calls);
	}

	[Theory]
	[InlineData("IMG", "warning: Properties/4281", "perties4281")]
	[InlineData("DSC", "AB-1", "AB1")]
	[InlineData("IMG", "Canon EOS 5D", "CanonEOS5D")]
	public void ModelIsReadFromOriginalEvenWithExistingTarget(string prefix, string model, string expected)
	{
		var original = new RaiFile(root, prefix + "_5.jpg");
		var reads = new List<string>();
		string Name() => ImageFile.EasyFileName(original.FullName, false, file => { reads.Add(file); return model; });
		var result = Name();
		Assert.Equal(expected + "_005.jpg", new RaiFile(result).NameWithExtension);
		new RaiFile(root, prefix == "IMG" ? "Img_005.jpg" : "Dsc_005.jpg").WriteNewDurable([1]);
		new RaiFile(result).WriteNewDurable([2]);
		Assert.Equal(result, Name());
		Assert.Equal(new[] { original.FullName, original.FullName }, reads);
	}

	[Fact]
	public void RemoveOneNumberUnderExplicitStorageId()
	{
		const string id = "NomsaSanDiegoState26_193";
		var bucket = new ItemTreePath(root, id).SubdirRoot.mkdir();
		RaiFile Create(string name)
		{
			var file = new RaiFile(bucket, name);
			file.WriteNewDurable([1]);
			return file;
		}
		var master = Create(id + "_005.jpg");
		var render = Create(id + "_005_Small.webp");
		var tile = Create(id + "_005_Large,Blue,Tiles-1.avif");
		var keep = new[] { Create(id + "_050.jpg"), Create(id + ".jpg"), Create(id + "Other_005.jpg"),
			Create(id + "_005.txt"), Create(id + "_005.raid"), Create("NomsaSanDiegoState26_160_005.jpg") };
		Assert.Throws<ArgumentOutOfRangeException>(() => NumberedImage.Remove(root, id, 0));
		Assert.Equal(3, NumberedImage.Remove(root, id, 5, dryRun: true).Files.Count);
		Assert.True(master.Exists());
		var result = NumberedImage.Remove(root, id, 5);
		Assert.Equal(3, result.RemovedCount);
		Assert.False(master.Exists() || render.Exists() || tile.Exists());
		Assert.All(keep, file => Assert.True(file.Exists()));
		Assert.True(NumberedImage.Remove(root, id, 5).NotFound);
	}
}
