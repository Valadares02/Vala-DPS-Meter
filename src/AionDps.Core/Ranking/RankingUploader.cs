using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using AionDps.Core.Protocol;

namespace AionDps.Core.Ranking;

public sealed class RankingUploader : IDisposable
{
	private enum UploadResult
	{
		Accepted,
		InvalidReport,
		Retry
	}

	private const int MaxQueued = 200;

	private static readonly HttpClient Http = new HttpClient
	{
		Timeout = TimeSpan.FromSeconds(15L)
	};

	private static readonly JsonSerializerOptions Wire = new JsonSerializerOptions
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
	};

	private readonly Func<RankingConfig> _config;

	private readonly string _queuePath;

	private readonly string _meterVersion;

	private readonly ApiFileLog _log;

	private readonly object _lock = new object();

	private readonly Queue<string> _queue = new Queue<string>();

	private int _queueLimit = 200;

	private readonly Dictionary<string, int> _attempts = new Dictionary<string, int>(StringComparer.Ordinal);

	private bool _flushing;

	private bool _disposed;

	public RankingUploader(Func<RankingConfig> config, string queuePath, string meterVersion, ApiFileLog log)
	{
		_config = config;
		_queuePath = queuePath;
		_meterVersion = meterVersion;
		_log = log;
		LoadQueue();
		if (_queue.Count > 0)
		{
			Kick();
		}
	}

	public void Enqueue(RankingKill kill)
	{
		if (!kill.Quality.IsCertain || kill.HasEstimatedHealing || kill.CaptureIncomplete || kill.TruncatedPacketCount != 0)
		{
			if (kill.CaptureIncomplete)
			{
				kill.Partial = true;
			}
			List<string> list = new List<string>();
			if (kill.CaptureIncomplete)
			{
				list.Add("capture_incomplete");
			}
			else if (kill.TruncatedPacketCount != 0)
			{
				list.Add("capture_truncated_packet");
			}
			if (kill.Quality.Estimated != 0L)
			{
				list.Add("estimated_damage");
			}
			if (kill.Quality.Unassigned != 0L)
			{
				list.Add("unassigned_damage");
			}
			if (kill.HasEstimatedHealing)
			{
				list.Add("estimated_healing");
			}
			_log.Write("upload.quality_notice", new
			{
				killId = kill.KillId,
				meterVersion = _meterVersion,
				boss = kill.Boss,
				durationMs = kill.Kill.DurationMs,
				partial = kill.Partial,
				participantCount = kill.Participants.Count,
				reasons = list,
				confirmed = kill.Quality.Confirmed,
				estimated = kill.Quality.Estimated,
				unassigned = kill.Quality.Unassigned,
				estimatedHealing = kill.HasEstimatedHealing,
				captureIncomplete = kill.CaptureIncomplete,
				captureFaults = kill.CaptureFaults.ToString(),
				truncatedPackets = kill.TruncatedPacketCount,
				packetFaults = kill.PacketFaultCount,
				captureOpcodes = kill.CaptureOpcodes.Select(Op.Name).ToArray()
			});
		}
		try
		{
			RankingConfig rankingConfig = _config();
			kill.MeterVersion = _meterVersion;
			kill.Server = rankingConfig.Server;
			if (!rankingConfig.IncludeRotation)
			{
				kill.ReporterRotation = null;
				kill.RotationTruncated = false;
			}
			string item = JsonSerializer.Serialize(kill, Wire);
			object obj = Summarize(kill);
			_log.Write("report.built", obj);
			if (rankingConfig.Enabled && !string.IsNullOrWhiteSpace(rankingConfig.Url))
			{
				lock (_lock)
				{
					while (_queue.Count >= _queueLimit)
					{
						string json = _queue.Dequeue();
						_log.Write("upload.queue_dropped_oldest", new
						{
							report = Summarize(json),
							queueLimit = _queueLimit
						});
					}
					_queue.Enqueue(item);
					bool queuePersisted = SaveQueue();
					_log.Write("upload.queued", new
					{
						report = obj,
						queueCount = _queue.Count,
						queuePersisted = queuePersisted,
						endpointHost = EndpointHost(rankingConfig.Url)
					});
				}
				Kick();
			}
			else
			{
				_log.Write("upload.skipped", new
				{
					report = obj,
					reason = ((!rankingConfig.Enabled) ? "upload_disabled" : "endpoint_missing")
				});
			}
		}
		catch (Exception ex)
		{
			_log.Write("report.enqueue_failed", new
			{
				killId = kill.KillId,
				bossName = kill.Boss.Name,
				participantCount = kill.Participants.Count,
				errorType = ex.GetType().Name,
				error = ex.Message
			});
		}
	}

	private void Kick()
	{
		lock (_lock)
		{
			if (_flushing || _disposed)
			{
				return;
			}
			_flushing = true;
		}
		Task.Run((Func<Task?>)FlushLoop);
	}

	private async Task FlushLoop()
	{
		try
		{
			string line;
			int attempt;
			while (true)
			{
				RankingConfig cfg;
				lock (_lock)
				{
					cfg = _config();
					if (_disposed || _queue.Count == 0 || !cfg.Enabled || cfg.Url.Length == 0)
					{
						_flushing = false;
						return;
					}
					line = _queue.Peek();
					string killId = GetKillId(line);
					attempt = _attempts.GetValueOrDefault(killId) + 1;
					_attempts[killId] = attempt;
				}
				if (await Post(cfg, line, attempt).ConfigureAwait(continueOnCapturedContext: false) == UploadResult.Retry)
				{
					break;
				}
				lock (_lock)
				{
					if (_queue.Count > 0 && _queue.Peek() == line)
					{
						_queue.Dequeue();
					}
					_attempts.Remove(GetKillId(line));
					SaveQueue();
				}
				line = null;
			}
			lock (_lock)
			{
				_flushing = false;
				_log.Write("upload.retry_deferred", new
				{
					report = Summarize(line),
					attempt = attempt,
					queueCount = _queue.Count,
					retryOn = "next_report_or_restart"
				});
			}
		}
		catch (Exception ex)
		{
			lock (_lock)
			{
				_flushing = false;
				_log.Write("upload.worker_failed", new
				{
					errorType = ex.GetType().Name,
					error = ex.Message,
					queueCount = _queue.Count
				});
			}
		}
	}

	private async Task<UploadResult> Post(RankingConfig cfg, string json, int attempt)
	{
		object report = Summarize(json);
		int requestBytes = Encoding.UTF8.GetByteCount(json);
		Stopwatch timer = Stopwatch.StartNew();
		_log.Write("upload.attempt", new
		{
			report = report,
			attempt = attempt,
			endpointHost = EndpointHost(cfg.Url),
			tokenConfigured = (cfg.Token.Length > 0),
			requestBytes = requestBytes
		});
		try
		{
			using HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Post, cfg.Url)
			{
				Content = new StringContent(json, Encoding.UTF8, "application/json")
			};
			if (cfg.Token.Length > 0)
			{
				req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.Token);
			}
			using HttpResponseMessage resp = await Http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(continueOnCapturedContext: false);
			int statusCode = (int)resp.StatusCode;
			bool accepted = statusCode >= 200 && statusCode < 300;
			UploadResponseMetadata uploadResponseMetadata = await UploadResponseMetadata.Read(resp, accepted, Http.Timeout).ConfigureAwait(continueOnCapturedContext: false);
			string requestId = (resp.Headers.TryGetValues("X-Request-Id", out IEnumerable<string> values) ? values.FirstOrDefault() : null);
			_log.Write(accepted ? "upload.accepted" : "upload.rejected", new
			{
				killId = GetKillId(json),
				attempt = attempt,
				httpStatus = (int)resp.StatusCode,
				reason = resp.ReasonPhrase,
				reportId = uploadResponseMetadata.ReportId,
				serverStatus = uploadResponseMetadata.Status,
				errorCode = uploadResponseMetadata.ErrorCode,
				validationErrors = uploadResponseMetadata.ValidationErrors,
				validationErrorCount = uploadResponseMetadata.ValidationErrorCount,
				report = report,
				requestId = requestId,
				elapsedMs = timer.ElapsedMilliseconds,
				retryAfter = resp.Headers.RetryAfter?.ToString()
			});
			UploadResult result;
			if (accepted)
			{
				result = UploadResult.Accepted;
			}
			else
			{
				statusCode = (int)resp.StatusCode;
				bool flag = ((statusCode == 400 || statusCode == 413 || statusCode == 422) ? true : false);
				result = (flag ? UploadResult.InvalidReport : UploadResult.Retry);
			}
			return result;
		}
		catch (Exception ex)
		{
			_log.Write("upload.transport_error", new
			{
				killId = GetKillId(json),
				attempt = attempt,
				elapsedMs = timer.ElapsedMilliseconds,
				requestBytes = requestBytes,
				errorType = ex.GetType().Name,
				error = Redact(ex.Message, cfg.Token)
			});
			return UploadResult.Retry;
		}
	}

	private void LoadQueue()
	{
		try
		{
			if (!File.Exists(_queuePath))
			{
				_log.Write("upload.queue_loaded", new
				{
					queueCount = 0
				});
				return;
			}
			string[] array = File.ReadAllLines(_queuePath);
			foreach (string text in array)
			{
				if (text.Trim().Length > 0)
				{
					_queue.Enqueue(text);
				}
			}
			_queueLimit = checked(_queue.Count + 200);
			_log.Write("upload.queue_loaded", new
			{
				queueCount = _queue.Count,
				droppedOverLimit = 0
			});
		}
		catch (Exception ex)
		{
			_log.Write("upload.queue_load_failed", new
			{
				errorType = ex.GetType().Name,
				error = ex.Message
			});
		}
	}

	private bool SaveQueue()
	{
		try
		{
			if (_queue.Count == 0)
			{
				if (File.Exists(_queuePath))
				{
					File.Delete(_queuePath);
				}
				return true;
			}
			string text = _queuePath + ".tmp";
			File.WriteAllLines(text, _queue);
			File.Copy(text, _queuePath, overwrite: true);
			File.Delete(text);
			return true;
		}
		catch (Exception ex)
		{
			_log.Write("upload.queue_save_failed", new
			{
				errorType = ex.GetType().Name,
				error = ex.Message,
				queueCount = _queue.Count
			});
			return false;
		}
	}

	private static object Summarize(string json)
	{
		try
		{
			RankingKill rankingKill = JsonSerializer.Deserialize<RankingKill>(json, Wire);
			return (rankingKill == null) ? new
			{
				summaryUnavailable = true
			} : Summarize(rankingKill);
		}
		catch (JsonException)
		{
			return new
			{
				summaryUnavailable = true
			};
		}
	}

	private static object Summarize(RankingKill kill)
	{
		return new
		{
			schema = kill.Schema,
			meterVersion = kill.MeterVersion,
			server = kill.Server,
			killId = kill.KillId,
			partial = kill.Partial,
			boss = new
			{
				templateId = kill.Boss.TemplateId,
				name = kill.Boss.Name,
				grade = kill.Boss.Grade
			},
			endedAtUnixMs = kill.Kill.EndedAt,
			durationMs = kill.Kill.DurationMs,
			raidDamage = kill.Totals.RaidDamage,
			raidDps = kill.Totals.RaidDps,
			reporter = kill.Participants.FirstOrDefault((RankingParticipant participant) => participant.IsReporter)?.Name,
			participantCount = kill.Participants.Count
		};
	}

	private static string GetKillId(string json)
	{
		try
		{
			using JsonDocument jsonDocument = JsonDocument.Parse(json);
			JsonElement value;
			return jsonDocument.RootElement.TryGetProperty("killId", out value) ? (value.GetString() ?? "unknown") : "unknown";
		}
		catch (JsonException)
		{
			return "unknown";
		}
	}

	private static string EndpointHost(string url)
	{
		try
		{
			return new Uri(url).Host;
		}
		catch (UriFormatException)
		{
			return "invalid";
		}
	}

	private static string Redact(string message, string token)
	{
		if (token.Length != 0)
		{
			return message.Replace(token, "<redacted>", StringComparison.Ordinal);
		}
		return message;
	}

	public static string ToJson(RankingKill kill, bool pretty)
	{
		return JsonSerializer.Serialize(kill, new JsonSerializerOptions(Wire)
		{
			WriteIndented = pretty
		});
	}

	public void Dispose()
	{
		lock (_lock)
		{
			_disposed = true;
		}
	}
}
