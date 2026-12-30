using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using OsLib;

namespace RaiImage;

/// <summary>CR022 streaming copy. Existing files keep their identity. Verify after close.</summary>
public static class MediaTransfer
{
	public static async Task WriteVerifiedAsync(RaiFile destination, Stream source, long length,
		byte[] sha256, bool update, CancellationToken ct = default)
	{
		if (length < 0 || sha256?.Length != SHA256.HashSizeInBytes) throw new ArgumentException("Invalid media verification data.");
		if (destination.IsSymbolicLink) throw new IOException("Refusing a linked media destination.");
		if (update)
		{
			using var output = destination.OpenUpdate();
			await source.CopyToAsync(output, ct).ConfigureAwait(false);
			output.SetLength(output.Position);
		}
		else await destination.WriteNewFromAsync(source, ct).ConfigureAwait(false);
		using var check = destination.OpenRead();
		var actual = await SHA256.HashDataAsync(check, ct).ConfigureAwait(false);
		if (check.Length != length || !sha256.SequenceEqual(actual))
			throw new IOException($"Media content verification failed for {destination.NameWithExtension}.");
	}
}

/// <summary>A single video preset and optionally its matching poster, in one exact storage home.</summary>
public sealed class MediaRendition
{
	private readonly List<(RaiFile Source, RaiFile Target)> files = new();
	public IReadOnlyList<RaiFile> Sources => files.Select(f => f.Source).ToArray();

	public MediaRendition(RaiPath tree, string itemId, string preset, string extension = "mp4", bool poster = false)
	{
		var home = new ItemTreePath(tree, MediaTreeRoot.Segment(itemId));
		preset = MediaTreeRoot.Segment(preset);
		if (!MediaTypes.IsVideo(extension) || !extension.All(char.IsAsciiLetterOrDigit))
			throw new ArgumentException("Specify a video extension without a dot.");
		_ = tree.RelativeDirectoryName(home.SubdirRoot);
		if (home.SubdirRoot.IsSymbolicLink || home.SubdirRoot.Parent.IsSymbolicLink)
			throw new IOException("Refusing a linked item directory.");
		Add(preset, "", extension);
		if (poster) Add(preset + "_Poster", "Poster", "jpg");

		void Add(string from, string to, string ext)
		{
			var source = new ImageTreeFile(home, from, ext);
			var target = new ImageTreeFile(home, to, ext);
			_ = home.SubdirRoot.RelativeFileName(source);
			_ = home.SubdirRoot.RelativeFileName(target);
			if (source.IsSymbolicLink || target.IsSymbolicLink)
				throw new IOException("Refusing a linked rendition or master.");
			if (!source.Exists()) throw new FileNotFoundException($"Missing rendition: {source.NameWithExtension}");
			files.Add((source, target));
		}
	}

	/// <summary>Copy to the master names, retaining the preset. The pair is not transactional.</summary>
	public async Task PromoteAsync(CancellationToken ct = default)
	{
		if (files.Any(f => f.Source.Length == 0)) throw new InvalidDataException("Cannot promote empty media.");
		foreach (var (source, target) in files)
		{
			using var input = source.OpenRead();
			var hash = await SHA256.HashDataAsync(input, ct).ConfigureAwait(false);
			input.Position = 0;
			await MediaTransfer.WriteVerifiedAsync(target, input, input.Length, hash, target.Exists(), ct).ConfigureAwait(false);
		}
	}
}
