using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Verse;

namespace SanctumBridge
{
	/// <summary>
	/// The key Sanctum gave out. It has a file of its own that only this user can read, outside
	/// the Config folder, so it doesn't go along when someone shares their mod settings. It is
	/// never written to the log.
	/// </summary>
	public static class BridgeKey
	{
		private const int MaxLength = 200;
		private static readonly Regex Format = new Regex("^sbk_[A-Za-z0-9_-]{43}$", RegexOptions.CultureInvariant);

		private static string key;
		private static bool loaded;

		private static string FilePath => Path.Combine(GenFilePaths.SaveDataFolderPath, "SanctumBridge.key");

		public static bool Saved => Value != null;

		internal static string Value
		{
			get
			{
				if (!loaded)
				{
					loaded = true;
					key = Read();
				}
				return key;
			}
		}

		public static bool LooksRight(string text) => Format.IsMatch(text.Trim());

		private static string Read()
		{
			try
			{
				FileInfo file = new FileInfo(FilePath);
				if (!file.Exists || file.Length > MaxLength)
					return null;
				string text = File.ReadAllText(file.FullName).Trim();
				return LooksRight(text) ? text : null;
			}
			catch (Exception e)
			{
				Log.Warning("[BL] Sanctum Bridge: could not read the key file: " + e.Message);
				return null;
			}
		}

		public static void Save(string text)
		{
			text = text.Trim();
			// Made new each time, so it always has these rights from its first byte.
			File.Delete(FilePath);
			FileStreamOptions options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
			if (!OperatingSystem.IsWindows())
				options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
			using (FileStream file = new FileStream(FilePath, options))
				file.Write(Encoding.ASCII.GetBytes(text));
			key = text;
			loaded = true;
		}

		public static void Forget()
		{
			key = null;
			loaded = true;
			try
			{
				File.Delete(FilePath);
			}
			catch (Exception e)
			{
				Log.Error("[BL] Sanctum Bridge: could not delete the key file: " + e.Message);
			}
		}
	}
}
