using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using OsLib;
using System.Collections.Generic;
namespace RaiImage
{
	public static class Extensions
	{
		public static Size Parse(this string str)
		{
			try
			{
				var a = str.Split('x');
				return new Size { Width = int.Parse(a[0]), Height = int.Parse(a[1]) };
			}
			catch (Exception) { }
			return Size.noSize;
		}
	}
	public class Size
	{
		public int Width { get; set; }
		public int Height { get; set; }
		public override string ToString() => $"{Width}x{Height}";
		public Size(System.Drawing.Size from)
		{
			Width = from.Width;
			Height = from.Height;
		}
		public Size() { }
		public static System.Drawing.Size nosize = new(0, 0);
		public static Size noSize = new(nosize);
		public static System.Drawing.Size HSEmidsize = new(1040, 1300);
		public static System.Drawing.Size HSEfullsize = new(2080, 2600);
	}
	/// <summary>
	/// ImageFile — a file with structured naming for image assets.
	/// Implements INamingConvention to compose and parse filenames from components.
	/// </summary>
	/// <remarks>Convention: all string properties return an empty string, never null.</remarks>
	public class ImageFile : RaiFile, INamingConvention
	{
		public const int NoImageNumber = -1;
		#region naming convention
		/// <summary>
		/// Controls how the file name is composed from and parsed into components.
		/// Legacy: ItemId_Color_ImageNumber_NameExt,TileTemplate-TileNumber
		/// ItemTemplate: ItemId_TemplateName (TemplateName maps to NameExt)
		/// </summary>
		public ImageNamingConvention NamingConvention
		{
			get => namingConvention;
			set
			{
				namingConvention = value;
				ApplyNamingConvention();
			}
		}
		#pragma warning disable RAI016 // Historical file constructors retain their published default.
		internal const ImageNamingConvention DefaultNamingConvention = ImageNamingConvention.Legacy;
#pragma warning restore RAI016
		private ImageNamingConvention namingConvention = DefaultNamingConvention;
		/// <summary>
		/// True after the constructor has finished and the naming convention
		/// governs the Name property. During construction, Parse() runs legacy
		/// parsing regardless of the convention setting.
		/// </summary>
		protected bool conventionActive;
		public void ApplyNamingConvention()
		{
			if (!conventionActive)
				return;
			if (namingConvention == ImageNamingConvention.ItemTemplate)
				ParseItemTemplateName();
			else if (namingConvention == ImageNamingConvention.Structured)
				ParseStructuredName();
		}
		/// <summary>
		/// Parse the raw name field into ItemId and TemplateName (stored in NameExt).
		/// "1234567890_thumbnail" -> ItemId="1234567890", NameExt="thumbnail"
		/// "1234567890"           -> ItemId="1234567890", NameExt=""
		/// "abc_thumb_large"      -> ItemId="abc",        NameExt="thumb_large"
		/// </summary>
		private void ParseItemTemplateName()
		{
			var rawName = ImageTreeUnicode.Normalize(name);
			name = rawName;
			var pos = rawName.IndexOf('_');
			if (pos >= 0)
			{
				itemId = ImageTreeUnicode.Normalize(rawName[..pos]);
				nameExt = ImageTreeUnicode.Normalize(rawName[(pos + 1)..]);
			}
			else
			{
				itemId = ImageTreeUnicode.Normalize(rawName);
				nameExt = string.Empty;
			}
			imageNumber = NoImageNumber;
			Color = null;
			tileTemplate = string.Empty;
			tileNumber = string.Empty;
		}
		/// <summary>
		/// Parse the raw name field into structured components using the Structured convention.
		/// Format: ItemId[_ImageNumber[_NameExt]][,Color[,TileTemplate[-TileNumber]]]
		/// The comma separates the positional prefix from optional metadata.
		/// </summary>
		private void ParseStructuredName()
		{
			var rawName = ImageTreeUnicode.Normalize(name);
			name = rawName;
			// Split positional prefix from metadata at first comma
			var commaPos = rawName.IndexOf(',');
			var positional = commaPos >= 0 ? rawName[..commaPos] : rawName;
			var metadata = commaPos >= 0 ? rawName[(commaPos + 1)..] : string.Empty;
			// Positional: ItemId[_ImageNumber[_NameExt]]
			var parts = positional.Split('_');
			itemId = ImageTreeUnicode.Normalize(parts[0]);
			imageNumber = NoImageNumber;
			nameExt = string.Empty;
			if (parts.Length == 2)
			{
				if (int.TryParse(parts[1], out int num))
					imageNumber = num;
				else
					nameExt = parts[1];
			}
			else if (parts.Length >= 3)
			{
				if (int.TryParse(parts[1], out int num))
					imageNumber = num;
				nameExt = parts.Length >= 3
					? string.Join("_", parts[(int.TryParse(parts[1], out _) ? 2 : 1)..])
					: string.Empty;
			}
			// Metadata: [Color[,TileTemplate[-TileNumber]]]
			Color = null;
			tileTemplate = string.Empty;
			tileNumber = string.Empty;
			if (!string.IsNullOrEmpty(metadata))
			{
				var metaParts = metadata.Split(',');
				if (metaParts.Length >= 1 && !string.IsNullOrEmpty(metaParts[0]))
				{
					var colorName = metaParts[0];
					try
					{
						var looked = ColorInfo.Get(colorName);
						Color = looked;
					}
					catch
					{
						// ColorNamesFile not initialized — store name with placeholder code
						Color = new ColorInfo("#000000", colorName);
					}
				}
				if (metaParts.Length >= 2 && !string.IsNullOrEmpty(metaParts[1]))
				{
					var tilePart = metaParts[1];
					var dashPos = tilePart.IndexOf('-');
					if (dashPos >= 0)
					{
						tileTemplate = tilePart[..dashPos];
						tileNumber = tilePart[(dashPos + 1)..];
					}
					else
					{
						tileTemplate = tilePart;
					}
				}
			}
		}
		#endregion
		#region Name composition
		/// <summary>
		/// FullName: Path + Name + "." + Ext
		/// </summary>
		public override string FullName
		{
			get
			{
				string n = Path + Name;
				if (!string.IsNullOrEmpty(Ext))
					n += "." + Ext;
				return n;
			}
		}
		/// <summary>
		/// Just ItemId and ImageNumber, e.g. "308024_01"
		/// </summary>
		public string ShortName
		{
			get
			{
				string n = "";
				if (!string.IsNullOrEmpty(ItemId))
					n += ItemId;
				if (imageNumber >= 0)
					n += "_" + ImageNumber.ToString(namingConvention == ImageNamingConvention.Structured ? "D3" : "D2");
				return n.Length > 0 ? n : base.Name;
			}
		}
		/// <summary>
		/// The composed file name (without path or extension).
		/// Composition depends on NamingConvention:
		/// Legacy:       ItemId_Color_ImageNumber_NameExt,TileTemplate-TileNumber
		/// ItemTemplate: ItemId_TemplateName (TemplateName = NameExt)
		/// Structured:   ItemId_ImageNumber_NameExt,Color,TileTemplate-TileNumber
		/// </summary>
		/// <remarks>
		/// Example Legacy:      308024_0DEAD0_01_zoom,4x4tile-17
		/// Example ItemTemplate: 1234567890_thumbnail
		/// Example Structured:  471100_03_FullSizeHQ,Himmelblau,TilesZoomLevel3-37
		/// Subscribers are NOT part of the name — they come through the folder structure.
		/// </remarks>
		public override string Name
		{
			get
			{
				if (conventionActive && namingConvention == ImageNamingConvention.ItemTemplate)
				{
					var id = ItemId ?? string.Empty;
					return string.IsNullOrEmpty(nameExt) ? id : $"{id}_{nameExt}";
				}
				if (conventionActive && namingConvention == ImageNamingConvention.Structured)
					return ComposeStructuredName();
				return ComposeLegacyName();
			}
			set
			{
				base.Name = value;
				if (conventionActive)
					ApplyNamingConvention();
			}
		}
		/// <summary>
		/// Compose the legacy format: ItemId_Color_ImageNumber_NameExt,TileTemplate-TileNumber
		/// </summary>
		private string ComposeLegacyName()
		{
			string n = "";
			if (!string.IsNullOrEmpty(ItemId))
				n += ItemId;
			if (Color != null)
				n += "_" + Color.Code[1..];
			if (imageNumber >= 0)
				n += "_" + ImageNumber.ToString("D2");
			if (!string.IsNullOrEmpty(NameExt))
				n += "_" + NameExt;
			if (!string.IsNullOrEmpty(TileTemplate))
				n += "," + TileTemplate;
			if (!string.IsNullOrEmpty(TileNumber))
				n += "-" + TileNumber;
			return n.Length > 0 ? n : base.Name;
		}
		/// <summary>
		/// Compose the structured format: ItemId[_ImageNumber[_NameExt]][,Color[,TileTemplate[-TileNumber]]]
		/// The comma marks the boundary between the glob-searchable positional prefix and metadata.
		/// </summary>
		private string ComposeStructuredName()
		{
			var n = ItemId ?? string.Empty;
			if (imageNumber >= 0)
				n += "_" + imageNumber.ToString("D3");
			if (!string.IsNullOrEmpty(NameExt))
				n += "_" + NameExt;
			// Metadata section after comma
			var colorStr = Color != null
				? (!string.IsNullOrEmpty(Color.Name) ? Color.Name : Color.Code[1..])
				: string.Empty;
			if (!string.IsNullOrEmpty(colorStr))
				n += "," + colorStr;
			if (!string.IsNullOrEmpty(TileTemplate))
			{
				if (string.IsNullOrEmpty(colorStr))
					n += ","; // empty color slot to preserve position
				n += "," + TileTemplate;
				if (!string.IsNullOrEmpty(TileNumber))
					n += "-" + TileNumber;
			}
			return n.Length > 0 ? n : base.Name;
		}
		/// <summary>
		/// Without dir structure but with "." and with extension, e.g. "123456.png"
		/// </summary>
		public override string NameWithExtension =>
			string.IsNullOrEmpty(Name) ? string.Empty : Name + (string.IsNullOrEmpty(Ext) ? string.Empty : "." + Ext);
		#endregion
		#region naming components
		public System.Drawing.Image Image { get; set; }
		public virtual string ItemId
		{
			get => itemId;
			set => itemId = string.IsNullOrEmpty(value)
				? string.Empty
				: ImageTreeUnicode.Normalize(Regex.Replace(ImageTreeUnicode.Normalize(value), @"[,\- _]+(.)?", m =>
					m.Groups[1].Success
						? m.Groups[1].Value.ToUpperInvariant()
						: string.Empty));
		}
		protected string itemId = string.Empty;
		public virtual string Sku
		{
			get => ItemId;
			set => ItemId = value;
		}
		/// <summary>
		/// Name extension / template name component.
		/// In Legacy convention: the NameExt segment after ImageNumber.
		/// In ItemTemplate convention: the TemplateName (ImageMagick rendering template).
		/// </summary>
		public virtual string NameExt
		{
			get => nameExt;
			set => nameExt = ImageTreeUnicode.Normalize(value);
		}
		protected string nameExt = string.Empty;
		/// <summary>
		/// Alias for NameExt when using the ItemTemplate naming convention.
		/// The ImageMagick rendering template name used to produce this image variant.
		/// </summary>
		public string TemplateName
		{
			get => nameExt;
			set => nameExt = ImageTreeUnicode.Normalize(value);
		}
		public int ImageNumber
		{
			get => imageNumber;
			set => imageNumber = value < 0 ? NoImageNumber : value;
		}
		protected int imageNumber = NoImageNumber;
		public string TileTemplate
		{
			get => string.IsNullOrEmpty(tileTemplate) ? string.Empty : tileTemplate;
			set => tileTemplate = ImageTreeUnicode.Normalize(value);
		}
		protected string tileTemplate = string.Empty;
		public string TileNumber
		{
			get => tileNumber;
			set => tileNumber = ImageTreeUnicode.Normalize(value);
		}
		protected string tileNumber = string.Empty;
		public ColorInfo Color { get; set; }
		#endregion
		#region image loading
		/// <summary>Load Image from file into a System.Drawing.Bitmap object.</summary>
		/// <param name="clone">when true, clones the image and stream</param>
		/// <remarks>Closes the file handle as soon as possible.</remarks>
		/// <returns>the new System.Drawing.Image or null</returns>
		public System.Drawing.Image FromFile(bool clone)
		{
			if (!OperatingSystem.IsWindowsVersionAtLeast(6, 1))
				return null;
			string fileName = FullName;
			if (!Exists())
				return null;
			int retry = 10;
			while (retry > 0)
			{
				try
				{
					var ms = new MemoryStream();
					using (var fs = new RaiFile(fileName).OpenRead())
						fs.CopyTo(ms);	// TODO Rainer: RaiFile could have a method to read the whole file into a MemoryStream with retry logic built in, since this pattern is common for all file access
					var img = System.Drawing.Image.FromStream(ms);
					if (clone)
					{
						Image = (System.Drawing.Image)img.Clone();
						var ms2 = new MemoryStream();
						ms.CopyTo(ms2);
						Image.Tag = ms2;
					}
					else
					{
						Image = img;
						Image.Tag = ms;
					}
					retry = 0;
				}
				catch (Exception)
				{
					Image = null;
					retry--;
					Thread.Sleep(new Random().Next(50));
				}
			}
			return Image;
		}
		#endregion
		#region parsing
		public static string BlankToCamelCase(string filename)
		{
			if (filename.Length == 0)
				return filename;
			var array = filename.Split([' ', '\u00b7'], StringSplitOptions.RemoveEmptyEntries);
			for (int i = 1; i < array.Length; i++)
			{
				var x = array[i].ToCharArray();
				x[0] = char.ToUpper(array[i][0]);
				array[i] = new string(x);
			}
			return string.Join("", array);
		}
		public static string EasyFileName(string pic, bool renameFile = false)
		{
			var sourceFile = new RaiFile(pic);
			var sourceName = sourceFile.Name;
			while (sourceName.EndsWith('_'))
			{
				sourceName = sourceName[..^1];
				if (sourceName.Length == 0)
					sourceName = "0";
			}
			var (itemName, discoveredImageNumber) = SplitTrailingImageNumber(sourceName);
			var words = Regex.Split(itemName, @"[\s_-]+").Select(word =>
				word.Any(char.IsLetter) && word.Where(char.IsLetter).All(char.IsUpper) ? word.ToLowerInvariant() : word);
			var itemId = new RaiUtils.WordCase(string.Join(" ", words)).PascalCase;
			var imgFile = new ImageFile(new RaiFile(new RaiPath(sourceFile.Path.FullPath), itemId + "." + sourceFile.Ext).FullName, ImageNamingConvention.Structured);
			if (discoveredImageNumber != NoImageNumber)
				imgFile.ImageNumber = discoveredImageNumber;
			if (imgFile.ImageNumber == NoImageNumber)
				imgFile.ImageNumber = 1;
			if (string.IsNullOrEmpty(imgFile.Ext))
				imgFile.Ext = "jpg";
			if (IsWeakItemId(imgFile.ItemId) /*|| HasWeakOriginalPrefix(pic)*/)
			{
				string exifModelResult = string.Empty;
				try
				{
					var identifyFileName = imgFile.Exists() ? imgFile.FullName : new RaiFile(pic).FullName;
					if (new ImageMagick().Identify("-ping -format \"%[exif:Model]\"", identifyFileName, ref exifModelResult) == 0
						&& !string.IsNullOrWhiteSpace(exifModelResult))
					{
						var sanitizedModel = Regex.Replace(exifModelResult, "[^a-zA-Z0-9]", "");
						if (!string.IsNullOrEmpty(sanitizedModel))
							imgFile.ItemId = sanitizedModel;
					}
				}
				catch
				{
				}
			}
			if (imgFile.ItemId.Length < 4)
			{
				if (imgFile.ItemId.ToLower() == "img")
				{
					if (imgFile.ImageNumber > 100000)
					{
						imgFile.ItemId = (imgFile.ImageNumber / 100000).ToString();
						imgFile.ImageNumber %= 100000;
					}
					else if (imgFile.ImageNumber > 10)
					{
						imgFile.ItemId += (imgFile.ImageNumber / 10).ToString();
						imgFile.ImageNumber %= 10;
					}
					else imgFile.ItemId = nameof(Image);
				}
				else if (string.IsNullOrWhiteSpace(imgFile.ItemId))
					imgFile.ItemId = "0";
				if (Regex.IsMatch(imgFile.ItemId, "^[0-9]+$"))
					while (imgFile.ItemId.Length < 4)
						imgFile.ItemId = "0" + imgFile.ItemId;
				else
					while (imgFile.ItemId.Length < 4)
						imgFile.ItemId += "0";
			}
			if (renameFile)
			{
				var from = new RaiFile(pic);
				if (from.FullName != imgFile.FullName)
					imgFile.mv(from);
			}
			return imgFile.FullName;
		}
		private static (string itemName, int imageNumber) SplitTrailingImageNumber(string sourceName)
		{
			// Only the final delimiter-separated numeric token is the image number.
			// Earlier numeric tokens remain part of the item identity.
			// Numeric-only identifiers and digits embedded in descriptive words retain their existing meaning.
			var match = Regex.Match(sourceName ?? string.Empty, @"^(?<itemName>.*?)[-_](?<imageNumber>[0-9]+)$");
			if (!match.Success)
				match = Regex.Match(sourceName ?? string.Empty, @"^(?<itemName>.*?)(?<imageNumber>[0-9]+)$");
			var itemName = match.Groups["itemName"].Value;
			if (!match.Success
				|| string.IsNullOrWhiteSpace(itemName)
				|| !itemName.Any(char.IsLetter))
				return (sourceName, NoImageNumber);

			return int.TryParse(match.Groups["imageNumber"].Value, out var imageNumber)
				? (itemName, imageNumber)
				: (sourceName, NoImageNumber);
		}
		private static bool IsWeakItemId(string itemId)
		{
			itemId ??= string.Empty;
			var lower = itemId.ToLower();
			return itemId.Length < 5 || lower == "img" || lower == "dsc";
		}
		/* unneccesary access to file system just for a filename that might not even be connected to a physical file instance (yet)
		private static bool HasWeakOriginalPrefix(string pic)
		{
			var name = System.IO.Path.GetFileNameWithoutExtension(pic) ?? string.Empty;
			return name.StartsWith("IMG", StringComparison.OrdinalIgnoreCase)
				|| name.StartsWith("DSC", StringComparison.OrdinalIgnoreCase);
		}
		*/
		/// <summary>
		/// Parse the raw name string into structured components (legacy convention).
		/// Handles camera/phone naming patterns, color codes, image numbers,
		/// tile templates and tile numbers.
		/// </summary>
		/// <example>"c:/temp/kill/308024_01_200x300,4x4tile-17.tiff"</example>
		protected void Parse()
		{
			base.name = ImageTreeUnicode.Normalize(base.Name);
			#region translate special phone and camera naming conventions
			base.name = BlankToCamelCase(
				base.Name
				.Replace("_Film", "Film_")
				.Replace("(", "")
				.Replace(")", ""));
			var currentName = base.Name;
			if (currentName.ToUpper().StartsWith("WP_20"))
				base.name = currentName[5..];
			currentName = base.Name;
			if (currentName.ToLower().StartsWith("photo-"))
				base.name = DateTimeOffset.UtcNow.ToString("yyMMdd") + "_" + currentName[6..];
			currentName = base.Name;
			if (currentName.ToLower().StartsWith("photo") || currentName.ToLower().StartsWith("image"))
				base.name = DateTimeOffset.UtcNow.ToString("yyMMdd") + currentName[5..];
			currentName = base.Name;
			if (currentName.ToUpper().StartsWith("IMG") || currentName.ToUpper().StartsWith("_MG"))
				base.name = DateTimeOffset.UtcNow.ToString("yyMMdd") + currentName[3..];
			currentName = base.Name;
			if (currentName.StartsWith("20") && currentName.Length > 5 && currentName[..5].Contains('-'))
			{
				var fields = currentName.Split(['-', ' ', '.', ':']);
				base.name = (int.Parse(fields[0]) - 2000).ToString("D2") + fields[1] + fields[2] + fields[3] + "_" + fields[4] + fields[5];
			}
			#endregion
			var csvValues = name.Split(',');
			#region Sku, Color, ImageNumber and NameExt
			var parts = csvValues[0].Split('_');
			int j = parts.Length;
			imageNumber = NoImageNumber;
			Color = null;
			nameExt = string.Empty;
			if (j == 2) // Sku_Number or Sku_NameExt
			{
				if (char.IsLetter(parts[1][0]))
					nameExt = parts[1];
				else SetImageNumber(parts[1]);
			}
			else if (j == 3) // Sku_Dye_Number or Sku_Number_NameExt
			{
				ColorInfo cInfo;
				if (parts[1].Length != 6 || (cInfo = new ColorInfo("#" + parts[1])).Color == System.Drawing.Color.Empty)
				{
					SetImageNumber(parts[1]);
					nameExt = BlankToCamelCase(parts[2]);
				}
				else
				{
					Color = cInfo;
					SetImageNumber(parts[2]);
					nameExt = string.Empty;
				}
			}
			else if (j >= 4) // Sku_Dye_Number_NameExt or Sku_Number_NameExt_SomeOtherStuff
			{
				ColorInfo cInfo = null;
				bool correctLength = parts[1].Length == 6;
				if (correctLength)
					cInfo = new ColorInfo("#" + parts[1]);
				if (correctLength && cInfo.Color != System.Drawing.Color.Empty)
				{
					Color = cInfo;
					SetImageNumber(parts[2]);
					nameExt = BlankToCamelCase(parts[3]);
				}
				else
				{
					Color = null;
					SetImageNumber(parts[1]);
					nameExt = BlankToCamelCase(parts[2]);
				}
			}
			ItemId = parts[0];
			#endregion
			#region TileTemplate
			if (csvValues.Length > 1)
			{
				tileTemplate = csvValues[1];
				int k = tileTemplate.IndexOf('-');
				if (k >= 0)
				{
					string tileNumberString = tileTemplate[(k + 1)..];
					int i = 0;
					while (i < tileNumberString.Length && char.IsDigit(tileNumberString[i]))
						i++;
					if (i < tileNumberString.Length)
						tileNumberString = tileNumberString.Remove(i);
					tileNumber = tileNumberString;
					tileTemplate = tileTemplate[..k];
				}
				else
				{
					tileNumber = string.Empty;
				}
			}
			#endregion
		}
		public void SetImageNumber(string s)
		{
			ImageNumber = int.TryParse(s, out int number) ? number : NoImageNumber;
		}
		#endregion
		/// <summary>Get first file that is a match in the filesystem.</summary>
		/// <param name="extensions">comma separated string with extensions</param>
		/// <param name="splitMode">explicit split mode to use for ImageTreeFile probing</param>
		/// <param name="colorInfo">null by default; will be wildcarded if null</param>
		/// <returns>false if no file exists for any passed-in extensions</returns>
		public bool ExtendToFirstExistingFile(string extensions, PathConventionType splitMode = PathConventionType.ItemIdTree8x2, ColorInfo colorInfo = null)
		{
			var searchRoot = this is ImageTreeFile treeFile
				? ImageTreeUnicode.ResolveExistingBucket(treeFile)
				: Path;
			if (!searchRoot.Exists())
				throw new RaiPathNotFoundException(
					$"Image lookup path does not exist: {searchRoot.FullPath}", searchRoot.FullPath);
			var dirEntries = searchRoot.EnumerateFiles("*").ToList();
			string[] extArray = extensions.Split([',', ' '], StringSplitOptions.RemoveEmptyEntries);
			if (extArray.Length > 0)
			{
				foreach (string extension in extArray)
				{
					var matches = new List<(RaiFile File, ImageFile Image)>();
					foreach (var dirEntry in dirEntries)
					{
						// An explicit home already supplies the complete storage stem.
						// Do not interpret a trailing _193 as a sequence or template.
						if (this is ImageTreeFile { ExplicitHome: not null } && colorInfo == null)
						{
							if (ImageTreeUnicode.CanonicalEquals(dirEntry.Name, ItemId, StringComparison.OrdinalIgnoreCase)
								&& string.Equals(extension, dirEntry.Ext, StringComparison.OrdinalIgnoreCase))
								matches.Add((dirEntry, null));
							continue;
						}
						var foundImage = new ImageFile(dirEntry.FullName, NamingConvention);

						// 1. Matches ItemId (case-insensitive)
						if (!ImageTreeUnicode.CanonicalEquals(foundImage.ItemId, ItemId, StringComparison.OrdinalIgnoreCase))
							continue;

						// 2. Matches ImageNumber exactly (both NoImageNumber or specific match)
						if (foundImage.ImageNumber != ImageNumber)
							continue;

						// 3. Must be a real source (no NameExt/Template name)
						if (!string.IsNullOrEmpty(foundImage.NameExt))
							continue;

						// 4. Matches requested color if colorInfo is provided
						if (colorInfo != null)
						{
							if (foundImage.Color == null || !string.Equals(foundImage.Color.Code, colorInfo.Code, StringComparison.OrdinalIgnoreCase))
								continue;
						}

						// 5. Matches target extension (case-insensitive)
						if (string.Equals(extension, foundImage.Ext, StringComparison.OrdinalIgnoreCase))
							matches.Add((dirEntry, foundImage));
					}
					if (matches.Count > 1)
						throw new RaiImageIOException(
							$"Multiple canonically equivalent source images match '{ItemId}.{extension}' under '{searchRoot.FullPath}'.");
					if (matches.Count == 1)
					{
						var match = matches[0];
						Ext = match.File.Ext;
						Color = match.Image?.Color;
						if (match.Image != null && ImageNumber == NoImageNumber)
							ImageNumber = match.Image.ImageNumber;
						if (this is ImageTreeFile resolvedTreeFile)
							resolvedTreeFile.BindResolvedFile(match.File);
						return true;
					}
				}
			}
			return false;
		}
		#region constructors
		/// <summary>
		/// Construct from a full file path string. Parses the filename into
		/// structured components. Convention defaults to Legacy.
		/// </summary>
		public ImageFile(string filename,
			ImageNamingConvention naming = DefaultNamingConvention)
			: base(filename)
		{
			Image = null;
			itemId = string.Empty;
			nameExt = string.Empty;
			tileTemplate = string.Empty;
			Parse();
			namingConvention = naming;
			conventionActive = true;
			ApplyNamingConvention();
		}
		public ImageFile(string name, string path, string nameExt, string ext)
			: this(new RaiPath(path), name, nameExt, ext)
		{
		}
		// A chosen home supplies the complete ID. Parsing the composed name would
		// reinterpret underscores inside the ID as rendering or sequence delimiters.
		private protected ImageFile(ItemTreePath home, string rendering, string ext, ImageNamingConvention naming)
			: base(home.RootPath)
		{
			itemId = home.ItemId;
			nameExt = ItemTreeTextFile.ValidateNameExt(rendering);
			namingConvention = naming;
			conventionActive = true;
			name = Name;
			Ext = string.IsNullOrEmpty(ext) ? string.Empty : ItemTreeTextFile.ValidateExtension(ext);
		}

		public ImageFile(RaiPath path, string name, string nameExt, string ext)
			: base(path, string.IsNullOrEmpty(nameExt) ? name : $"{name}_{nameExt}", ext)
		{
			Image = null;
			itemId = string.Empty;
			if (ext != null && ext.Length == 0)
			{
				base.name = string.IsNullOrEmpty(nameExt) ? name : $"{name}_{nameExt}";
				Ext = string.Empty;
			}
			this.nameExt = string.Empty;
			tileTemplate = string.Empty;
			Parse();
			conventionActive = true;
		}
		#endregion
	}
	/// <summary>
	/// ImageTreeFile — an ImageFile stored in a directory tree derived from ItemId.
	/// Implements IPathConvention for the directory layout.
	/// Inherits INamingConvention from ImageFile.
	/// </summary>
	public partial class ImageTreeFile : ImageFile, IPathConvention
	{
		private string resolvedFullName;
		/// <summary>The current ItemId-derived tree home for this image file.</summary>
		public ItemTreePath ItemPath => new(Path, ItemId, Convention);
		/// <summary>The subscriber root before ItemId bucket segments are appended.</summary>
		public RaiPath SubscriberRoot => ItemPath.RootPath;
		#region path convention — directory tree layout
		public PathConventionType Convention
		{
			get { return field; }
			set
			{
				field = value;
				ApplyPathConvention();
			}
		} = PathConventionType.ItemIdTree8x2;
		public void ApplyPathConvention()
		{
			var (tLen, sLen) = ItemTreePath.ConventionSplit(Convention, ItemId);
			var id = ImageTreeUnicode.Normalize(ItemId);
			// strip any existing topdir/subdir segments from Path
			if (id.Length > 0)
			{
				var top = ItemTreePath.SanitizeSegment(ImageTreeUnicode.TakeTextElements(id, tLen));
				var sub = sLen > 0
					? ItemTreePath.SanitizeSegment(ImageTreeUnicode.TakeTextElements(id, tLen + sLen))
					: string.Empty;
				var pathStr = base.Path.ToString();
				base.Path = new RaiPath(string.IsNullOrEmpty(sub)
					? ImageTreeUnicode.RemoveEquivalentBucketSuffix(pathStr, top)
					: ImageTreeUnicode.RemoveEquivalentBucketSuffix(pathStr, top, sub));
			}
			topdir = id.Length > 0
				? new RaiRelPath(ItemTreePath.SanitizeSegment(ImageTreeUnicode.TakeTextElements(id, tLen)))
				: new RaiRelPath();
			subdir = sLen > 0 && id.Length > 0
				? new RaiRelPath(ItemTreePath.SanitizeSegment(ImageTreeUnicode.TakeTextElements(id, tLen + sLen)))
				: new RaiRelPath();
		}
		#endregion
		#region composed path — SubdirRoot + Name + Ext
		/// <summary>
		/// FullName uses SubdirRoot (Path + topdir + subdir) instead of just Path.
		/// </summary>
		public override string FullName
		{
			get
			{
				if (!string.IsNullOrEmpty(resolvedFullName))
					return resolvedFullName;
				string n = SubdirRoot + Name;
				if (!string.IsNullOrEmpty(Ext))
					n += "." + Ext;
				return n;
			}
		}
		internal ItemTreePath ExplicitHome { get; }
		internal void BindResolvedFile(RaiFile file)
		{
			ArgumentNullException.ThrowIfNull(file);
			resolvedFullName = file.FullName;
		}
		private RaiRelPath topdir = new RaiRelPath();
		public RaiRelPath Topdir => topdir;
		private RaiRelPath subdir = new RaiRelPath();
		public RaiRelPath Subdir => subdir;
		/// <summary>Path + topdir/</summary>
		public RaiPath TopdirRoot => topdir.IsEmpty ? new RaiPath(base.Path.ToString()) : base.Path / topdir;
		/// <summary>Path + topdir/ + subdir/</summary>
		public RaiPath SubdirRoot => subdir.IsEmpty ? TopdirRoot : base.Path / topdir / subdir;
		/// <summary>
		/// Path is the root without topdir/subdir.
		/// Use TopdirRoot or SubdirRoot for the full tree path.
		/// </summary>
		public override RaiPath Path
		{
			get
			{
				ApplyPathConvention();
				return base.Path;
			}
			set
			{
				base.Path = value;
				ApplyPathConvention();
			}
		}
		#endregion
		#region zoom — resize via ImageMagick
		protected System.Drawing.Size size;
		protected int zoomHseMedium(ref ImageFile from)
		{
			string fromName = Os.Escape(from.FullName, EscapeMode.paramEsc);
			int rc = new ImageMagick().Convert("-density 72 -quality 100 -adaptive-resize 1040x1300", fromName, Os.Escape(FullName, EscapeMode.paramEsc));
			if (rc == 0)
				size = Size.HSEmidsize;
			return rc;
		}
		protected int zoomHse(ref ImageFile from)
		{
			string fromName = Os.Escape(from.FullName, EscapeMode.paramEsc);
			int rc = new ImageMagick().Convert("-density 72 -quality 100 -adaptive-resize 2080x2600", fromName, Os.Escape(FullName, EscapeMode.paramEsc));
			if (rc == 0)
				size = Size.HSEfullsize;
			return rc;
		}
		protected int dontZoom(ref ImageFile from)
		{
			string fromName = Os.Escape(from.FullName, EscapeMode.paramEsc);
			int rc = new ImageMagick().Convert("-density 72 -quality 100", fromName, Os.Escape(FullName, EscapeMode.paramEsc));
			if (rc == 0)
				size = Size.nosize;
			return rc;
		}
		#endregion
		public override string ItemId
		{
			get => base.ItemId;
			set
			{
				base.ItemId = value;
				ApplyPathConvention();
			}
		}
		public override string Sku
		{
			get => ItemId;
			set => ItemId = value;
		}
		public override RaiPath mkdir() => SubdirRoot.mkdir();
		/// <summary>
		/// Copy the file to multiple destinations, preserving the tree structure.
		/// </summary>
		public new bool CopyTo(List<RaiPath> destDirs)
		{
			try
			{
				foreach (var destDir in destDirs)
				{
					var dest = new ImageTreeFile(FullName, Convention);
					dest.Path = destDir;
					dest.mkdir();
					dest.cp(this);
				}
			}
			catch (Exception) { return false; }
			return true;
		}
		/// <summary>
		/// Move files from fromDir into a directory tree structure in toDirRoot.
		/// </summary>
		public static int MoveToTree(string fromDir, string toDirRoot, PathConventionType splitMode = PathConventionType.ItemIdTree8x2, string filter = "*.jpg", string remove = "")
		{
			int count = 0;
			foreach (var source in new RaiPath(fromDir).EnumerateFiles(filter))
			{
				var dest = new ImageTreeFile(source.FullName.Replace(remove, ""), splitMode);
				dest.Path = new RaiPath(toDirRoot);
				dest.mv(source);
				Console.WriteLine($"{source.FullName} moved to {dest.FullName}");
				count++;
			}
			return count;
		}
		/// <summary>
		/// Deletes the directory tree (depth 2) for this file.
		/// </summary>
		public void rmdir() => SubdirRoot.rmdir(2, true);
		#region constructors
		/// <summary>
		/// Construct an image file in an existing item tree home. The extension can
		/// remain empty until <see cref="ImageFile.ExtendToFirstExistingFile"/> resolves
		/// the first available image source.
		/// </summary>
		public ImageTreeFile(
			ItemTreePath itemPath,
			string nameExt = "",
			string ext = "",
			ImageNamingConvention naming = ImageNamingConvention.ItemTemplate)
			: base(itemPath ?? throw new ArgumentNullException(nameof(itemPath)), nameExt, ext, naming)
		{
			ExplicitHome = itemPath;
			Convention = itemPath.Convention;
			// A subscriber root may itself end with the same bucket names.
			base.Path = itemPath.RootPath;
		}

		/// <summary>
		/// Construct an unresolved image from a plain file name or stem below a
		/// subscriber root. Call <see cref="ImageFile.ExtendToFirstExistingFile"/>
		/// to select the first existing physical image extension.
		/// </summary>
		public ImageTreeFile(
			RaiPath rootPath,
			string name,
			PathConventionType convention = PathConventionType.ItemIdTree8x2)
			: this(rootPath, name, InferSourceNamingConvention(name), convention)
		{
		}

		public ImageTreeFile(
			RaiPath rootPath,
			string name,
			ImageNamingConvention naming,
			PathConventionType convention = PathConventionType.ItemIdTree8x2)
			: this(
				rootPath ?? throw new ArgumentNullException(nameof(rootPath)),
				ValidatedStem(name),
				string.Empty,
				string.Empty,
				convention,
				naming)
		{
		}

		private static string ValidatedStem(string name)
		{
			if (string.IsNullOrWhiteSpace(name)
				|| name.Contains('/')
				|| name.Contains('\\'))
				throw new ArgumentException("Name must be a plain file name or stem.", nameof(name));
			var stem = ImageTreeUnicode.Normalize(TemplateSetting.StripKnownExtension(name));
			return string.IsNullOrWhiteSpace(stem)
				? throw new ArgumentException("Name is required.", nameof(name))
				: stem;
		}

		/// <summary>
		/// Construct from a full file path string.
		/// Parse() runs the legacy parser, then the naming convention is applied.
		/// </summary>
		public ImageTreeFile(string file,
			PathConventionType splitMode = PathConventionType.ItemIdTree8x2,
			ImageNamingConvention naming = DefaultNamingConvention)
			: base(file, naming)
		{
			Convention = splitMode;
		}
		/// <summary>
		/// Construct from structured components using the ItemTemplate naming convention.
		/// The directory tree is built from the itemId according to the path convention.
		/// </summary>
		public ImageTreeFile(RaiPath rootPath, string itemId, string templateName, string ext,
			PathConventionType pathConvention = PathConventionType.ItemIdTree8x2)
			: this(rootPath, itemId, templateName, ext, pathConvention, ImageNamingConvention.ItemTemplate)
		{
		}
		public ImageTreeFile(RaiPath rootPath, string itemId, string templateName, string ext,
			PathConventionType pathConvention, ImageNamingConvention naming)
			: base(rootPath, itemId, templateName, ext)
		{
			NamingConvention = naming;
			Convention = pathConvention;
		}
		/// <summary>
		/// Construct from legacy components (name, path, nameExt, ext).
		/// </summary>
		public ImageTreeFile(string itemName, RaiPath path, string nameExt, string ext,
			PathConventionType splitMode = PathConventionType.ItemIdTree8x2,
			ImageNamingConvention naming = DefaultNamingConvention)
			: base(itemName, naming)
		{
			base.Path = path;
			NameExt = string.IsNullOrEmpty(nameExt) ? string.Empty : nameExt;
			Ext = string.IsNullOrEmpty(ext) ? string.Empty : ext;
			Convention = splitMode;
		}
		#endregion
	}
}
