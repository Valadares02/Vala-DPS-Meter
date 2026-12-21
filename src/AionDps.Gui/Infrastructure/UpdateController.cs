using System;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using AionDps.Core.Configuration;
using AionDps.Core.Updates;
using AionDps.Gui.Resources;

namespace AionDps.Gui.Infrastructure;

internal sealed class UpdateController : IDisposable
{
	private readonly HttpClient _http;

	private readonly UpdateClient _client;

	private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();

	private CancellationTokenSource? _operation;

	private bool _automaticStarted;

	private bool _disposed;

	private readonly DispatcherTimer _checkTimer = new DispatcherTimer((DispatcherPriority)4)
	{
		Interval = TimeSpan.FromSeconds(MeterDefaults.Int("updates.CheckIntervalSeconds"))
	};

	internal VerifiedUpdate? Available { get; private set; }

	internal bool Busy { get; private set; }

	internal double Progress { get; private set; }

	internal string Status { get; private set; } = UiMessages.Get("UpdateIdle");

	internal event Action? Changed;

	internal UpdateController(HttpMessageHandler? handler = null)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected Obj, but got Unknown
		_http = new HttpClient(handler ?? new HttpClientHandler
		{
			AllowAutoRedirect = false
		})
		{
			Timeout = TimeSpan.FromSeconds(MeterDefaults.Int("updates.RequestTimeoutSeconds"))
		};
		_client = new UpdateClient(_http, UpdateHandoff.ManifestUrl, MeterDefaults.Int("updates.MaximumManifestBytes"), MeterDefaults.Int("updates.MaximumDownloadBytes"), $"Vala-DPS/{AppVersion.Current}");
	}

	internal UpdateController(HttpClient http, UpdateClient client)
	{
		//IL_000d: Unknown result type (might be due to invalid IL or missing references)
		//IL_0012: Unknown result type (might be due to invalid IL or missing references)
		//IL_002d: Expected Obj, but got Unknown
		_http = http;
		_client = client;
	}

	internal void StartAutomaticChecks()
	{
		if (!_automaticStarted && !_disposed)
		{
			_automaticStarted = true;
			_checkTimer.Tick += OnAutomaticCheck;
			_checkTimer.Start();
			CheckAsync();
		}
	}

	private async void OnAutomaticCheck(object? sender, EventArgs e)
	{
		await CheckAsync();
	}

	internal async Task CheckAsync()
	{
		if (Busy || _disposed)
		{
			return;
		}
		Begin("UpdateChecking");
		try
		{
			Available = await _client.CheckAsync(UpdateManifest.ParseVersion(AppVersion.Current), _operation.Token);
			Status = ((Available == null) ? UiMessages.Get("UpdateCurrent") : UiMessages.Format("UpdateAvailableVersion", Available.Payload.Version));
		}
		catch (Exception error) when (Expected(error))
		{
			Status = UiMessages.Get("UpdateCheckFailed");
		}
		finally
		{
			End();
		}
	}

	internal async Task InstallAsync(Action restart)
	{
		if (Busy || Available == null || _disposed)
		{
			return;
		}
		string? directory = null;
		bool handedOff = false;
		VerifiedUpdate targetRelease = Available;
		Begin("UpdateDownloading");
		CancellationToken token = _operation.Token;
		try
		{
			directory = UpdateHandoff.CreateDirectory();
			double totalMb = targetRelease.Payload.Size / (1024.0 * 1024.0);
			Progress<double> progress = new Progress<double>((double value) =>
			{
				Progress = value;
				double doneMb = value * totalMb;
				Status = $"Downloading v{targetRelease.Payload.Version}... {doneMb:0.0} / {totalMb:0.0} MB ({(int)(value * 100)}%)";
				Changed?.Invoke();
			});
			await _client.DownloadAsync(targetRelease, Path.Combine(directory, "download.exe"), progress, token);
			token.ThrowIfCancellationRequested();
			Status = UiMessages.Get("UpdatePreparing");
			Changed?.Invoke();
			await UpdateHandoff.LaunchAsync(directory, targetRelease, token);
			handedOff = true;
			restart();
		}
		catch (Exception error) when (Expected(error))
		{
			if (error is OperationCanceledException && _operation?.IsCancellationRequested == true)
			{
				Status = (Available != null) ? UiMessages.Format("UpdateAvailableVersion", Available.Payload.Version) : UiMessages.Get("UpdateIdle");
			}
			else if (error is InvalidOperationException && error.Message == "update_requires_single_file")
			{
				Status = "Auto-update only works in the published Vala DPS.exe.";
			}
			else if (error is UnauthorizedAccessException)
			{
				Status = "Cannot write to this folder. Move Vala DPS.exe out of Program Files.";
			}
			else
			{
				Status = UiMessages.Get("UpdateInstallFailed");
			}
		}
		finally
		{
			if (directory != null && !handedOff)
			{
				try
				{
					File.WriteAllText(Path.Combine(directory, "finished"), "finished");
				}
				catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) ? true : false)
				{
				}
			}
			End();
		}
	}

	internal void Cancel()
	{
		if (!_disposed)
		{
			_operation?.Cancel();
		}
	}

	private static bool Expected(Exception error)
	{
		if (error is HttpRequestException || error is IOException || error is UnauthorizedAccessException || error is CryptographicException || error is JsonException || error is ArgumentException || error is InvalidOperationException || error is OperationCanceledException || error is Win32Exception || error is FormatException)
		{
			return true;
		}
		return false;
	}

	private void Begin(string key)
	{
		_operation?.Dispose();
		_operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
		_operation.CancelAfter(TimeSpan.FromSeconds(MeterDefaults.Int("updates.OperationTimeoutSeconds")));
		Busy = true;
		Progress = 0.0;
		Status = UiMessages.Get(key);
		Changed?.Invoke();
	}

	private void End()
	{
		Busy = false;
		if (!_disposed)
		{
			Changed?.Invoke();
		}
	}

	public void Dispose()
	{
		if (!_disposed)
		{
			_disposed = true;
			_checkTimer.Stop();
			_checkTimer.Tick -= OnAutomaticCheck;
			CancellationTokenSource? operation = _operation;
			_operation = null;
			_lifetime.Cancel();
			operation?.Dispose();
			_lifetime.Dispose();
			_http.Dispose();
			Changed = null;
		}
	}
}
