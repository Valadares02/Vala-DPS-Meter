using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;

namespace AionDps.Core.Ranking;

public sealed class ApiFileLog
{
	private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

	private readonly string _path;

	private readonly object _gate = new object();

	public ApiFileLog(string path)
	{
		_path = path;
	}

	public void Write(string eventName, object? details = null)
	{
		lock (_gate)
		{
			WriteLocked(eventName, details);
		}
	}

	public int PruneOlderThan(DateTimeOffset cutoff)
	{
		lock (_gate)
		{
			if (!File.Exists(_path))
			{
				return 0;
			}
			string text = _path + ".prune.tmp";
			int num = 0;
			try
			{
				using (StreamReader streamReader = new StreamReader(_path, Encoding.UTF8))
				{
					using StreamWriter streamWriter = new StreamWriter(text, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
					string text2;
					while ((text2 = streamReader.ReadLine()) != null)
					{
						if (TryGetTimestamp(text2, out var timestamp) && timestamp < cutoff)
						{
							num++;
						}
						else
						{
							streamWriter.WriteLine(text2);
						}
					}
				}
				if (num > 0)
				{
					File.Move(text, _path, overwrite: true);
				}
				else if (File.Exists(text))
				{
					File.Delete(text);
				}
				return num;
			}
			catch (Exception ex)
			{
				try
				{
					if (File.Exists(text))
					{
						File.Delete(text);
					}
				}
				catch
				{
				}
				WriteLocked("log.cleanup_failed", new
				{
					cutoff = cutoff,
					errorType = ex.GetType().Name,
					error = ex.Message
				});
				return 0;
			}
		}
	}

	private void WriteLocked(string eventName, object? details)
	{
		try
		{
			string directoryName = Path.GetDirectoryName(_path);
			if (!string.IsNullOrEmpty(directoryName))
			{
				Directory.CreateDirectory(directoryName);
			}
			string text = JsonSerializer.Serialize(new
			{
				timestamp = DateTimeOffset.Now,
				@event = eventName,
				data = details
			}, JsonOptions);
			File.AppendAllText(_path, text + Environment.NewLine, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
		}
		catch
		{
		}
	}

	private static bool TryGetTimestamp(string line, out DateTimeOffset timestamp)
	{
		timestamp = default;
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(line);
			JsonElement value;
			return jsonDocument.RootElement.TryGetProperty("timestamp", out value) && value.ValueKind == JsonValueKind.String && DateTimeOffset.TryParse(value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.None, out timestamp);
		}
		catch (JsonException)
		{
		}
		return false;
	}
}
