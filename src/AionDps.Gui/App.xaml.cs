using System;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AionDps.Core.Engine;
using AionDps.Core.Export;
using AionDps.Core.Install;
using AionDps.Core.Model;
using AionDps.Core.Ranking;
using AionDps.Core.Storage;
using AionDps.Gui.Infrastructure;
using AionDps.Gui.Resources;
using AionDps.Gui.Views;

namespace AionDps.Gui;

public partial class App : Application
{
	private Mutex? _instance;

	private RankingUploader? _ranking;

	private bool _reportedFatal;

	protected override void OnStartup(StartupEventArgs e)
	{
		//IL_0165: Unknown result type (might be due to invalid IL or missing references)
		//IL_016f: Expected Obj, but got Unknown
		PinInvariantFormatting();
		FixInvariantGlobalizationVsWpf();
		EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(PromoteOpenedPopup));
		EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler(PromoteOpenedPopup));
		base.OnStartup(e);
		if (e.Args.Length == 2 && e.Args[0] == "--apply-update")
		{
			int result = Task.Run(() => UpdateHandoff.ApplyAsync(e.Args[1])).GetAwaiter().GetResult();
			Shutdown(result);
			return;
		}
		CliOptions cliOptions = CliOptions.Parse(e.Args);
		if (cliOptions.PacketRecordingUnavailable)
		{
			Console2.Write(UiMessages.Get("PacketRecordingRequiresInternalBuild"));
			Shutdown(2);
			return;
		}
		if (cliOptions.Help)
		{
			Console2.Write(Usage());
			Shutdown(0);
			return;
		}
		if (cliOptions.Detect || cliOptions.InstallTo != null || cliOptions.StatusOf != null || cliOptions.UninstallFrom != null)
		{
			Shutdown(InstallCli.Run(cliOptions));
			return;
		}
		if (cliOptions.SelfTest)
		{
			int exitCode = SelfTest.Run(cliOptions);
			Shutdown(exitCode);
			return;
		}
		if (cliOptions.RankingSample != null)
		{
			Shutdown(SelfTest.EmitRankingSample(cliOptions));
			return;
		}
		_instance = new Mutex(initiallyOwned: true, "Local\\origindpsmeter.gui.v1", out var createdNew);
		if (!createdNew)
		{
			MessageBox.Show(UiMessages.Get("OriginDpsIsAlreadyRunning"), UiMessages.Get("AppName"), MessageBoxButton.OK, MessageBoxImage.Asterisk);
			Shutdown(0);
			return;
		}
		DispatcherUnhandledException += OnUnhandled;
		UiSettings settings = UiSettings.Load();
		string directoryName = Path.GetDirectoryName(settings.Path);
		string path = ((directoryName != null && directoryName.Length > 0) ? directoryName : ".");
		MapCatalog.LoadOverrides(path);
		SessionArchive archive = new SessionArchive(Path.Combine(path, "sessions"))
		{
			FallbackApMultiplier = PvpOutcomeDetector.ClampMultiplier(settings.ApMultiplier)
		};
		ApiFileLog apiLog = new ApiFileLog(Path.Combine(path, "origin-dps.api.log"));
		int removedLines = apiLog.PruneOlderThan(DateTimeOffset.Now.AddDays(-7.0));
		apiLog.Write("log.retention_finished", new
		{
			removedLines = removedLines,
			retentionDays = 7
		});
		Skins.Apply(settings.Skin, null);
		TeamColors.Apply(settings.FriendlyColor, settings.EnemyColor);
		if (cliOptions.ForceWizard)
		{
			Setup.Run(settings, null, forcePick: true);
		}
		JsonNameResolver jsonNameResolver = cliOptions.LoadNames();
		AionDps.Gui.ViewModels.SkillRowVm.IconFallback = jsonNameResolver.SkillIcon;
		AionDps.Gui.ViewModels.SkillRowVm.NameFallback = jsonNameResolver.ResolveSkill;
		Task.Run((Action)jsonNameResolver.WarmItems);
		MeterEngine meterEngine = new MeterEngine(cliOptions.CreateSource(), cliOptions.CreateOptions(settings), jsonNameResolver)
		{
			SnapshotIntervalMs = settings.SnapshotIntervalMs
		};
		meterEngine.SetTargetFilter(0u);
		string current = AppVersion.Current;
		string queuePath = Path.Combine(path, "origin-dps.ranking.queue.jsonl");
		apiLog.Write("app.started", new
		{
			meterVersion = current,
			uploadEnabled = settings.RankingUpload,
			endpointConfigured = !string.IsNullOrWhiteSpace(settings.GetRankingConfig().Url),
			server = settings.RankingServer
		});
		_ranking = new RankingUploader(settings.GetRankingConfig, queuePath, current, apiLog);
		meterEngine.WantKillReports = () => settings.RankingUpload;
		meterEngine.CapturePacketWarned += (CapturePacketWarning warning) =>
		{
			apiLog.Write("capture.packet_warning", warning);
		};
		meterEngine.BossKilled += (RankingKill kill) =>
		{
			_ranking.Enqueue(kill);
		};
		meterEngine.BossAttemptDecided += (BossAttemptDecision decision) =>
		{
			apiLog.Write("encounter.boss_decision", decision);
		};
		meterEngine.WorldEntered += (uint mapId, uint rawD0, uint rawD1, uint instanceId, int personal, bool replay, bool split) =>
		{
			apiLog.Write("world.enter", new
			{
				mapId = mapId,
				mapName = MapCatalog.Resolve(mapId),
				rawD0 = rawD0,
				rawD1 = rawD1,
				instanceId = instanceId,
				personal = personal,
				replay = replay,
				split = split
			});
		};
		if (cliOptions.Replay == null && cliOptions.Screenshot == null && !cliOptions.ClipboardTest)
		{
			meterEngine.SessionSaved += archive.Save;
		}
		meterEngine.Start();
		MainWindow mainWindow = (MainWindow)(MainWindow = new MainWindow(meterEngine, settings, archive));
		if (cliOptions.Width > 0.0)
		{
			mainWindow.Width = cliOptions.Width;
		}
		if (cliOptions.Height > 0.0)
		{
			mainWindow.Height = cliOptions.Height;
		}
		mainWindow.Show();
		int updateStarted = Array.IndexOf(e.Args, "--update-started");
		if (updateStarted >= 0 && updateStarted + 1 < e.Args.Length)
		{
			((DispatcherObject)mainWindow).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				UpdateHandoff.ConfirmStartup(e.Args[updateStarted + 1]);
			}), (DispatcherPriority)3, Array.Empty<object>());
		}
		if (!AppVersion.IsTest && cliOptions.Replay == null && cliOptions.Screenshot == null && !cliOptions.ClipboardTest)
		{
			mainWindow.EnableUpdates();
		}
		if (cliOptions.Screenshot != null || cliOptions.ClipboardTest)
		{
			ScheduleCapture(mainWindow, cliOptions.Screenshot ?? "", cliOptions.ClipboardTest);
		}
		else if (!cliOptions.NoWizard && !cliOptions.ForceWizard)
		{
			((DispatcherObject)mainWindow).Dispatcher.BeginInvoke((Delegate)(Action)(() =>
			{
				EnsurePatched(settings);
			}), (DispatcherPriority)2, Array.Empty<object>());
		}
	}

	private static void EnsurePatched(UiSettings s)
	{
		byte[] array = Payload.ProducerDll();
		if (array == null)
		{
			return;
		}
		ClientFolder clientFolder = ClientFolder.Inspect(s.ClientRoot, "remembered");
		if (clientFolder != null)
		{
			MeterInstaller.Status status = MeterInstaller.Check(clientFolder, array);
			if (status.Installed || (clientFolder.IsGameRunning() && status.DllPresent && status.DllSha == null))
			{
				return;
			}
		}
		Setup.Run(s, Application.Current?.MainWindow, forcePick: false);
	}

	private static void PinInvariantFormatting()
	{
		CultureInfo cultureInfo = (CultureInfo.DefaultThreadCurrentUICulture = (CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture));
		Thread.CurrentThread.CurrentCulture = cultureInfo;
		Thread.CurrentThread.CurrentUICulture = cultureInfo;
	}

	private static void FixInvariantGlobalizationVsWpf()
	{
		XmlLanguage empty = XmlLanguage.Empty;
		Try(empty, typeof(FrameworkElement));
		Try(empty, typeof(DefinitionBase));
		static void Try(XmlLanguage lang, Type t)
		{
			try
			{
				FrameworkElement.LanguageProperty.OverrideMetadata(t, (PropertyMetadata)(object)new FrameworkPropertyMetadata((object)lang));
			}
			catch (ArgumentException)
			{
			}
		}
	}

	private static void ScheduleCapture(MainWindow win, string path, bool clipboardTest)
	{
		//IL_001c: Unknown result type (might be due to invalid IL or missing references)
		//IL_0021: Unknown result type (might be due to invalid IL or missing references)
		//IL_0039: Expected Obj, but got Unknown
		DispatcherTimer t = new DispatcherTimer
		{
			Interval = TimeSpan.FromMilliseconds(2500L, 0L)
		};
		t.Tick += async (object? _, EventArgs _) =>
		{
			t.Stop();
			try
			{
				win.DemoExpandTop();
				win.UpdateLayout();
				if (clipboardTest)
				{
					ChatStyle[] values = Enum.GetValues<ChatStyle>();
					foreach (ChatStyle style in values)
					{
						string text = await win.DemoCopyAsync(style);
						string text2;
						try
						{
							text2 = Clipboard.GetText();
						}
						catch (Exception ex)
						{
							text2 = "<read failed: " + ex.Message + ">";
						}
						Console2.Write($"--- clipboard {style} ---");
						Console2.Write("    toast    : " + text);
						Console2.Write($"    read back: {text2.Length} chars, first line: " + text2.Split('\n')[0].TrimEnd('\r'));
					}
				}
				if (!string.IsNullOrEmpty(path))
				{
					Capture(win, path);
					Console2.Write("screenshot written: " + path);
				}
			}
			catch (Exception ex2)
			{
				Console2.Write("capture failed: " + ex2);
			}
			win.Close();
		};
		t.Start();
	}

	private static void Capture(Window win, string path)
	{
		//IL_0142: Unknown result type (might be due to invalid IL or missing references)
		//IL_0147: Unknown result type (might be due to invalid IL or missing references)
		//IL_0164: Unknown result type (might be due to invalid IL or missing references)
		//IL_0169: Unknown result type (might be due to invalid IL or missing references)
		//IL_0234: Unknown result type (might be due to invalid IL or missing references)
		FrameworkElement frameworkElement = (FrameworkElement)win.Content;
		DpiScale dpi = VisualTreeHelper.GetDpi(frameworkElement);
		double num = frameworkElement.ActualWidth + frameworkElement.Margin.Left + frameworkElement.Margin.Right;
		double num2 = frameworkElement.ActualHeight + frameworkElement.Margin.Top + frameworkElement.Margin.Bottom;
		int num3 = (int)Math.Ceiling(num * dpi.DpiScaleX);
		int num4 = (int)Math.Ceiling(num2 * dpi.DpiScaleY);
		DefaultInterpolatedStringHandler defaultInterpolatedStringHandler = new DefaultInterpolatedStringHandler(81, 12);
		defaultInterpolatedStringHandler.AppendLiteral("capture: window ");
		defaultInterpolatedStringHandler.AppendFormatted(win.Width);
		defaultInterpolatedStringHandler.AppendLiteral("x");
		defaultInterpolatedStringHandler.AppendFormatted(win.Height);
		defaultInterpolatedStringHandler.AppendLiteral(" | content actual ");
		defaultInterpolatedStringHandler.AppendFormatted(frameworkElement.ActualWidth);
		defaultInterpolatedStringHandler.AppendLiteral("x");
		defaultInterpolatedStringHandler.AppendFormatted(frameworkElement.ActualHeight);
		defaultInterpolatedStringHandler.AppendLiteral(" + margin ");
		defaultInterpolatedStringHandler.AppendFormatted(frameworkElement.Margin);
		defaultInterpolatedStringHandler.AppendLiteral(" = ");
		defaultInterpolatedStringHandler.AppendFormatted(num);
		defaultInterpolatedStringHandler.AppendLiteral("x");
		defaultInterpolatedStringHandler.AppendFormatted(num2);
		defaultInterpolatedStringHandler.AppendLiteral(" | desired ");
		Size desiredSize = frameworkElement.DesiredSize;
		defaultInterpolatedStringHandler.AppendFormatted(desiredSize.Width);
		defaultInterpolatedStringHandler.AppendLiteral("x");
		desiredSize = frameworkElement.DesiredSize;
		defaultInterpolatedStringHandler.AppendFormatted(desiredSize.Height);
		defaultInterpolatedStringHandler.AppendLiteral(" | dpi ");
		defaultInterpolatedStringHandler.AppendFormatted(dpi.DpiScaleX);
		defaultInterpolatedStringHandler.AppendLiteral(" -> bitmap ");
		defaultInterpolatedStringHandler.AppendFormatted(num3);
		defaultInterpolatedStringHandler.AppendLiteral("x");
		defaultInterpolatedStringHandler.AppendFormatted(num4);
		Console2.Write(defaultInterpolatedStringHandler.ToStringAndClear());
		RenderTargetBitmap renderTargetBitmap = new RenderTargetBitmap(num3, num4, 96.0 * dpi.DpiScaleX, 96.0 * dpi.DpiScaleY, PixelFormats.Pbgra32);
		DrawingVisual drawingVisual = new DrawingVisual();
		using (DrawingContext drawingContext = drawingVisual.RenderOpen())
		{
			SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(59, 69, 82));
			drawingContext.DrawRectangle(brush, null, new Rect(0.0, 0.0, num, num2));
		}
		renderTargetBitmap.Render(drawingVisual);
		renderTargetBitmap.Render(frameworkElement);
		PngBitmapEncoder pngBitmapEncoder = new PngBitmapEncoder();
		pngBitmapEncoder.Frames.Add(BitmapFrame.Create(renderTargetBitmap));
		using FileStream stream = File.Create(path);
		pngBitmapEncoder.Save(stream);
	}

	private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
	{
		if (_reportedFatal)
		{
			e.Handled = true;
			return;
		}
		_reportedFatal = true;
		string text = Path.Combine(Path.GetDirectoryName(UiSettings.ResolvePath()) ?? AppContext.BaseDirectory, "origin-dps.gui.log");
		try
		{
			File.AppendAllText(text, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Exception}{Environment.NewLine}{Environment.NewLine}");
		}
		catch
		{
		}
		MessageBox.Show(UiMessages.Format("OriginDpsHitAnErrorAndHasToClose0Details1", e.Exception.Message, text), UiMessages.Get("AppName"), MessageBoxButton.OK, MessageBoxImage.Hand);
		e.Handled = true;
		Shutdown(1);
	}

	protected override void OnExit(ExitEventArgs e)
	{
		try
		{
			_instance?.ReleaseMutex();
		}
		catch
		{
		}
		_instance?.Dispose();
		base.OnExit(e);
	}

	internal static void ReassertOpenPopupsTopmost()
	{
		if (Win32.IsScreenCaptureActive())
		{
			return;
		}
		foreach (object item in PresentationSource.CurrentSources)
		{
			if (item is HwndSource hs && hs.Handle != IntPtr.Zero && hs.RootVisual is Window w && w.IsVisible && w.Topmost && w.Owner != null)
			{
				Win32.SetWindowPos(hs.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
			}
		}
		foreach (object item in PresentationSource.CurrentSources)
		{
			if (item is HwndSource hs && hs.Handle != IntPtr.Zero && hs.RootVisual is FrameworkElement fe && fe.IsVisible && fe.GetType().Name == "PopupRoot")
			{
				Win32.SetWindowPos(hs.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
			}
		}
	}

	private static void PromoteOpenedPopup(object sender, RoutedEventArgs e)
	{
		if (Win32.IsScreenCaptureActive())
		{
			return;
		}
		if (sender is DependencyObject d && PresentationSource.FromDependencyObject(d) is HwndSource hs && hs.Handle != IntPtr.Zero)
		{
			Win32.SetWindowPos(hs.Handle, Win32.HWND_TOPMOST, 0, 0, 0, 0, 19u);
		}
	}

	private static string Usage()
	{
		return UiMessages.Get("OriginDpsAionOrigin46DpsOverlayNoArgumentsRunTheSetupWizardI");
	}
}
