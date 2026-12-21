using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AionDps.Gui.Infrastructure;

internal static class ItemIcons
{
	private static readonly object Gate = new object();

	private static readonly Dictionary<string, ImageSource?> Cache = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);

	private static ZipArchive? _zip;

	private static bool _opened;

	public static int Count
	{
		get
		{
			lock (Gate)
			{
				Open();
				return _zip?.Entries.Count ?? 0;
			}
		}
	}

	public static ImageSource? Get(string icon)
	{
		if (string.IsNullOrEmpty(icon))
		{
			return null;
		}
		lock (Gate)
		{
			if (Cache.TryGetValue(icon, out ImageSource value))
			{
				return value;
			}
			ImageSource imageSource = null;
			try
			{
				Open();
				ZipArchiveEntry zipArchiveEntry = _zip?.GetEntry(icon.ToLowerInvariant() + ".png");
				if (zipArchiveEntry != null)
				{
					using Stream stream = zipArchiveEntry.Open();
					MemoryStream memoryStream = new MemoryStream();
					stream.CopyTo(memoryStream);
					memoryStream.Position = 0L;
					BitmapImage bitmapImage = new BitmapImage();
					bitmapImage.BeginInit();
					bitmapImage.StreamSource = memoryStream;
					bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
					bitmapImage.EndInit();
					((Freezable)bitmapImage).Freeze();
					imageSource = bitmapImage;
				}
			}
			catch
			{
			}
			Cache[icon] = imageSource;
			return imageSource;
		}
	}

	private static void Open()
	{
		if (_opened)
		{
			return;
		}
		_opened = true;
		try
		{
			byte[] array = Payload.ResourceBytes("items.zip");
			if (array != null)
			{
				_zip = new ZipArchive(new MemoryStream(array), ZipArchiveMode.Read);
			}
		}
		catch
		{
			_zip = null;
		}
	}
}
