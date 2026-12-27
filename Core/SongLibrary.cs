using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace B3RHub.Core;

public static class SongLibrary
{
	public static List<SongItem> Scan(string folder, ISet<string> favorites)
	{
		EnumerationOptions enumerationOptions = new EnumerationOptions
		{
			RecurseSubdirectories = true,
			IgnoreInaccessible = true
		};
		return (from f in Directory.EnumerateFiles(folder, "*", enumerationOptions).Where((string f) =>
			{
				string text = Path.GetExtension(f).ToLowerInvariant();
				return (text == ".mid" || text == ".midi") ? true : false;
			})
			select new SongItem(f, CleanTitle(Path.GetFileNameWithoutExtension(f)), favorites.Contains(f))).OrderBy((SongItem s) => s.Title, StringComparer.CurrentCultureIgnoreCase).ToList();
	}

	public static string CleanTitle(string name)
	{
		string text = Regex.Replace(name, "^\\d{4,}_", "");
		text = text.Replace('_', ' ');
		if (!text.Contains(" - "))
		{
			text = text.Replace("--", " – ").Replace('-', ' ');
		}
		text = Regex.Replace(text, "\\s+", " ").Trim(new char[3] { ' ', '-', '.' });
		if (text.Length != 0)
		{
			return text;
		}
		return name;
	}
}
