using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace D365FO.SmartDiff.Settings
{
	/// <summary>
	/// Stores an optional local AI provider API key encrypted with Windows DPAPI
	/// (<see cref="DataProtectionScope.CurrentUser"/>) under <c>%LOCALAPPDATA%\D365FO.SmartDiff\ai-secret.bin</c>.
	/// Never persists plaintext secrets to VS Options or settings.json.
	/// </summary>
	internal static class AiSecretStore
	{
		private static readonly byte[] AdditionalEntropy = Encoding.UTF8.GetBytes("D365FO.SmartDiff.AiReview.DPAPI.v1");

		private static string GetSecretFilePath()
		{
			string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
			if (string.IsNullOrWhiteSpace(localAppData))
			{
				localAppData = Path.GetTempPath();
			}

			return Path.Combine(localAppData, "D365FO.SmartDiff", "ai-secret.bin");
		}

		public static bool HasStoredKey()
		{
			try
			{
				string path = GetSecretFilePath();
				return File.Exists(path) && new FileInfo(path).Length > 0;
			}
			catch
			{
				return false;
			}
		}

		public static void SaveApiKey(string plainApiKey)
		{
			string trimmed = (plainApiKey ?? string.Empty).Trim();
			if (string.IsNullOrEmpty(trimmed))
			{
				ClearApiKey();
				return;
			}

			string path = GetSecretFilePath();
			string dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrWhiteSpace(dir))
			{
				Directory.CreateDirectory(dir);
			}

			byte[] plainBytes = Encoding.UTF8.GetBytes(trimmed);
			byte[] protectedBytes = ProtectedData.Protect(plainBytes, AdditionalEntropy, DataProtectionScope.CurrentUser);
			File.WriteAllBytes(path, protectedBytes);
		}

		public static string LoadApiKey()
		{
			try
			{
				string path = GetSecretFilePath();
				if (!File.Exists(path))
				{
					return string.Empty;
				}

				byte[] protectedBytes = File.ReadAllBytes(path);
				if (protectedBytes == null || protectedBytes.Length == 0)
				{
					return string.Empty;
				}

				byte[] plainBytes = ProtectedData.Unprotect(protectedBytes, AdditionalEntropy, DataProtectionScope.CurrentUser);
				return Encoding.UTF8.GetString(plainBytes).Trim();
			}
			catch
			{
				return string.Empty;
			}
		}

		public static void ClearApiKey()
		{
			try
			{
				string path = GetSecretFilePath();
				if (File.Exists(path))
				{
					File.Delete(path);
				}
			}
			catch
			{
			}
		}

		/// <summary>
		/// Resolves the active API key: environment variable first (recommended, zero disk storage),
		/// falling back to the local Windows DPAPI encrypted store.
		/// </summary>
		public static string ResolveEffectiveApiKey(string envVarName)
		{
			string trimmedEnv = (envVarName ?? string.Empty).Trim();
			if (!string.IsNullOrEmpty(trimmedEnv))
			{
				try
				{
					string fromEnv = Environment.GetEnvironmentVariable(trimmedEnv);
					if (!string.IsNullOrWhiteSpace(fromEnv))
					{
						return fromEnv.Trim();
					}
				}
				catch
				{
				}
			}

			return LoadApiKey();
		}
	}
}
