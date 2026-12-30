using System;
using OsLib;

namespace RaiImage;

/// <summary>Resolve an explicitly selected cloud without consulting tenant subscriptions.</summary>
public static class MediaTreeRoot
{
	public static bool IsFlat(string provider) =>
		!string.IsNullOrWhiteSpace(provider) &&
		(string.Equals(provider, Os.LiveMediaCloud, StringComparison.OrdinalIgnoreCase) ||
			string.Equals(provider, Os.TestMediaCloud, StringComparison.OrdinalIgnoreCase));

	public static RaiPath Resolve(string provider, string tree, string domain = null)
	{
		var root = Os.CloudRoot(provider);
		var parent = IsFlat(provider) ? root : root / Segment(domain) / "Image";
		return parent / Segment(tree);
	}

	internal static string Segment(string value)
	{
		if (string.IsNullOrWhiteSpace(value) || value != value.Trim() || value == "." || value.Contains("..")
			|| value.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 || Array.Exists(value.ToCharArray(), char.IsControl))
			throw new ArgumentException("Expected a single safe media path segment.");
		return value.Normalize();
	}
}
