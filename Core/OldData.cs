using System;
using System.IO;

namespace B3RHub.Core;

/// <summary>b3r Hub used to be called KeyB3R. Takes over its songs list, favorites and settings.</summary>
public static class OldData
{
	public static void Move()
	{
		string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
		Move(Path.Combine(appData, "KeyB3R"), Path.Combine(appData, "B3RHub"));
	}

	public static void Move(string from, string to)
	{
		if (Directory.Exists(to) || !Directory.Exists(from))
		{
			return;
		}
		try
		{
			Directory.Move(from, to);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Still in use, most likely by KeyB3R itself. The next start tries again.
		}
	}
}
