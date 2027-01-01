#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using OsLib;

namespace RaiImage;

public sealed record ImageRemovalFile(RaiFile File, Exception? Failure);
public sealed record ImageRemovalResult(bool DryRun, IReadOnlyList<ImageRemovalFile> Files)
{
	public bool NotFound => Files.Count == 0;
	public int RemovedCount => DryRun ? 0 : Files.Count(entry => entry.Failure is null);
}

public static class NumberedImage
{
	/// <summary>Remove a single numbered master and its renditions across supported tree layouts.</summary>
	public static ImageRemovalResult Remove(RaiPath root, string itemId, int imageNumber, bool dryRun = false)
	{
		ArgumentNullException.ThrowIfNull(root);
		if (string.IsNullOrWhiteSpace(itemId) || itemId is "." or ".." || itemId.IndexOfAny(['/', '\\']) >= 0)
			throw new ArgumentException("Expected a plain storage ID.", nameof(itemId));
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageNumber);
		var prefix = ImageTreeUnicode.Normalize(itemId) + "_";
		var media = MediaTypes.Default.Array.Concat(ImageTypes.Default.Array)
			.Concat(["avif", "jpeg", "tif", "gif", "heic", "heif"])
			.Select(ext => ext.TrimStart('.')).ToHashSet(StringComparer.OrdinalIgnoreCase);
		bool Matches(RaiFile file)
		{
			if (!media.Contains(file.Ext.TrimStart('.')) || MediaTypes.IsCatalogOrMetadata(file.Ext)) return false;
			// Read only the number after the literal ID, including IDs containing underscores.
			var stem = ImageTreeUnicode.Normalize(file.Name);
			if (!stem.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
			var suffix = stem.AsSpan(prefix.Length);
			var end = suffix.IndexOfAny('_', ',');
			return int.TryParse(end < 0 ? suffix : suffix[..end], NumberStyles.None,
				CultureInfo.InvariantCulture, out var number) && number == imageNumber;
		}

		var homes = Enum.GetValues<PathConventionType>()
			.Select(convention => new ItemTreePath(root, itemId, convention))
			.DistinctBy(home => home.SubdirRoot.FullPath, StringComparer.Ordinal)
			.Select(home => (Home: home, Files: home.SelectFiles().Where(Matches).ToArray()))
			.Where(bucket => bucket.Files.Length > 0).ToArray();
		var results = new List<ImageRemovalFile>();
		foreach (var file in homes.SelectMany(bucket => bucket.Files)
			.DistinctBy(file => file.FullName, StringComparer.Ordinal)
			.OrderBy(file => file.FullName, StringComparer.Ordinal))
		{
			try
			{
				if (!dryRun && file.rm() != 0) throw new IOException("File removal could not be verified.");
				results.Add(new(file, null));
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
			{
				results.Add(new(file, ex));
			}
		}
		if (!dryRun && results.All(entry => entry.Failure is null))
			foreach (var bucket in homes) bucket.Home.PruneEmptyDirectories();
		return new(dryRun, results);
	}
}
