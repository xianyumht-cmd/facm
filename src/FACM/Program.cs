using System;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using FACM.AppHost;
using FACM.AppHost.Modules;
using FACM.Mayhem;
using FACM.Online;
using FACM.Performance;
using FACM.Pets;
using FACM.Services;
#if GLASS_WORKBENCH_PREVIEW
using FACM.Presentation.Glass;
#endif

namespace FACM
{
    internal static class Program
    {
        private const string MutexName = @"Local\FACM-2C429A53-6710-48BC-A57C-32BEA688B25D";

        [STAThread]
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == FACM.League.LeagueHighlightWorker.Argument)
            {
                Environment.ExitCode = FACM.League.LeagueHighlightWorker.Run(args);
                return;
            }
#if UNIFIED_RELEASE_CANDIDATE
            UnifiedWebView2Bundle.Register();
            if (HasArgument(args, "--unified-runtime-fallback-smoke"))
            {
                try
                {
                    UnifiedWebView2Bundle.ValidateRuntimeFallbackForSmokeTest();
                    Environment.ExitCode = 0;
                }
                catch (Exception exception)
                {
                    AppLog.Error("Unified runtime fallback self-test failed", exception);
                    Environment.ExitCode = 7;
                }
                return;
            }
            if (HasArgument(args, "--unified-bundle-smoke"))
            {
                try { UnifiedWebView2Bundle.ValidateForSmokeTest(); Environment.ExitCode = 0; }
                catch (Exception exception)
                {
                    AppLog.Error("Unified WebView2 bundle self-test failed", exception);
                    Environment.ExitCode = 6;
                }
                return;
            }
#endif
#if GLASS_WORKBENCH_PREVIEW
            if (HasArgument(args, "--compact-public-source-probe"))
            {
                Environment.ExitCode = CompactLiveSourceProbe.Run(
                    System.IO.Path.Combine(Environment.CurrentDirectory,
                        "artifacts", "Compact-Public-Source-Probe"));
                return;
            }
            if (HasArgument(args, "--compact-live-pilot-smoke"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                try
                {
                    CompactLivePilotController.ValidateForSmokeTest();
                    CompactApprovedLivePanelForm.ValidateModeRankingIsolationForSmokeTest();
                    DiagnosticsExportService.ValidateForSmokeTest();
                }
                catch { Environment.ExitCode = 4; return; }
                Environment.ExitCode = CompactApprovedLivePanelForm.RunSmokeTest(
                    System.IO.Path.Combine(Environment.CurrentDirectory, "artifacts", "Live-Compact-Checks"));
                return;
            }
            if (HasArgument(args, "--unified-workspace-smoke"))
            {
                try { UnifiedWorkspaceForm.ValidateForSmokeTest(); Environment.ExitCode = 0; }
                catch (Exception exception)
                {
                    AppLog.Error("Unified workspace smoke failed", exception);
                    try
                    {
                        var dir = System.IO.Path.Combine(Environment.CurrentDirectory, "artifacts", "Unified-Workspace-Diagnostics");
                        System.IO.Directory.CreateDirectory(dir);
                        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "smoke-error.txt"),
                            exception.GetType().Name + ": " + exception.Message);
                    }
                    catch { }
                    Environment.ExitCode = 4;
                }
                return;
            }
            if (HasArgument(args, "--compact-preview-smoke"))
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Environment.ExitCode = NativeCompactPreviewPanelForm.RunSmokeTest(
                    System.IO.Path.Combine(Environment.CurrentDirectory, "artifacts", "Native-Compact-Checks"));
                return;
            }
            // The visual acceptance candidate must not start game, cloud, updater or account modules.
            if (HasArgument(args, "--glass-preview"))
            {
                if (string.Equals(Environment.GetEnvironmentVariable("GGMAN_GLASS_PREVIEW"), "1", StringComparison.Ordinal))
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    if (HasArgument(args, "--compact"))
                        Application.Run(new NativeCompactPreviewBallForm());
                    else
                        Application.Run(new GlassPreviewForm());
                }
                return;
            }
#if !UNIFIED_RELEASE_CANDIDATE
            if (args == null || args.Length == 0)
            {
                MessageBox.Show(
                    "请使用 Start-Compact-Preview.cmd 启动界面预览。", // ui-text-contract: allow
                    "GGman",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
#endif
#endif

            var startCleanup = HasArgument(args, "--cleanup");
            var petCatalogTest = HasArgument(args, "--pet-catalog-test");
            var animalPetSourceTest = HasArgument(args, "--animal-pet-source-test");
            var animalPetTest = HasArgument(args, "--animal-pet-test") || animalPetSourceTest;
            var mayhemSourceTest = HasArgument(args, "--mayhem-source-test");
            var mayhemBodyCancellationTest = HasArgument(args, "--mayhem-body-cancellation-test");
            var tencentMayhemPatchTest = HasArgument(args, "--tencent-mayhem-patch-test");
            var aramBaseBalanceTest = HasArgument(args, "--aram-base-balance-test");
            var floatingBallTest = HasArgument(args, "--floating-ball-test");
            var petLocatorTest = HasArgument(args, "--pet-locator-test");
            var embeddedPetHostTest = HasArgument(args, "--embedded-pethost-test");
            var gameLocatorTest = HasArgument(args, "--game-locator-test");
            var singleInstanceActivationTest = HasArgument(args, "--single-instance-activation-test");
            var facmHostTest = HasArgument(args, "--facm-host-test");
            var performanceContractTest = HasArgument(args, "--performance-contract-test");
            var leagueHistoryTest = HasArgument(args, "--league-history-test");
            var leagueDashboardTest = HasArgument(args, "--league-dashboard-test") || leagueHistoryTest;
            var updateMirrorTest = HasArgument(args, "--update-mirror-test");
            var usageTelemetryTest = HasArgument(args, "--usage-telemetry-test");
            var testMode = petCatalogTest || animalPetTest || mayhemSourceTest || mayhemBodyCancellationTest ||
                           tencentMayhemPatchTest || aramBaseBalanceTest || floatingBallTest || petLocatorTest ||
                           embeddedPetHostTest || gameLocatorTest || singleInstanceActivationTest || facmHostTest ||
                           performanceContractTest || leagueDashboardTest || updateMirrorTest || usageTelemetryTest;
            var instanceMutex = ResolveMutexName(
                startCleanup,
                petCatalogTest,
                animalPetTest,
                mayhemSourceTest,
                mayhemBodyCancellationTest,
                tencentMayhemPatchTest,
                aramBaseBalanceTest,
                floatingBallTest,
                petLocatorTest,
                embeddedPetHostTest,
                gameLocatorTest,
                singleInstanceActivationTest,
                facmHostTest,
                performanceContractTest,
                leagueDashboardTest,
                updateMirrorTest,
                usageTelemetryTest);

            bool createdNew;
            using (var mutex = new Mutex(true, instanceMutex, out createdNew))
            {
                if (!createdNew)
                {
                    if (!testMode && !startCleanup && SingleInstanceActivation.TrySignalExisting(TimeSpan.FromMilliseconds(1600)))
                    {
                        Environment.ExitCode = 0;
                        return;
                    }
                    if (!testMode)
                        MessageBox.Show(Ui("FACM 已经在运行。"), Ui("FACM"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Environment.ExitCode = 2;
                    return;
                }

                if (facmHostTest) { Environment.ExitCode = FacmHostSmokeTest.Run(); return; }
                if (performanceContractTest) { Environment.ExitCode = PerformanceContractSmokeTest.Run(); return; }
                if (leagueDashboardTest)
                {
                    if (leagueHistoryTest)
                    {
                        try
                        {
                            FACM.League.LeagueDynamicMessageSmokeTest.Validate();
                            FACM.League.LeagueStoreCatalogSource.ValidateOwnedAssetEncodingForSmokeTest();
                            FACM.League.LeagueFriendRosterActivity.ValidatePartySlotsForSmokeTest();
                            FACM.League.LeagueResearchIntegrationSmokeTest.Validate();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateWriteRetryAsync().GetAwaiter().GetResult();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateSessionRegionFenceAsync().GetAwaiter().GetResult();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateBenchRoleSelection();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateJustShowExistingChoiceAsync().GetAwaiter().GetResult();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateAutoBenchAsync().GetAwaiter().GetResult();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateGroupRefreshCancellation();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateRemoteGroupCatalog();
                            FACM.League.LeagueAutoPickBanSmokeTest.ValidateAkariAutoSelectTransfer();
                            FACM.League.LeagueEfficiencySmokeTest.ValidateAkariGameflowTransfer();
                            FACM.League.LeaguePostGameAutomationSmokeTest.Validate();
                            FACM.League.LeagueLobbyInvitationSmokeTest.Validate();
                            FACM.League.LeaguePlayerSmokeTest.ValidateCardCollectionSubjectFilters();
                            FACM.League.LeaguePlayerSmokeTest.ValidateModeCollectionPipeline();
                            FACM.League.LeaguePlayerHistoryHydrationSmokeTest.Validate();
                            FACM.League.LeagueMatchHistoryExportSmokeTest.Validate();
                            FACM.League.LeagueRespawnTimerSmokeTest.Validate();
                            FACM.League.LeagueSgpSmokeTest.ValidateRefreshCancellation();
                            FACM.League.LeagueSgpSmokeTest.ValidateSupportedQueueRefreshCancellation();
                            Console.WriteLine("GGman League history synthetic smoke passed.");
                            Environment.ExitCode = 0;
                        }
                        catch (Exception exception)
                        {
                            Console.Error.WriteLine(exception);
                            System.Diagnostics.Debug.WriteLine(exception);
                            Environment.ExitCode = 4;
                        }
                        return;
                    }
                    Environment.ExitCode = LeagueDashboardSmokeTest.Run();
                    return;
                }
                if (updateMirrorTest) { Environment.ExitCode = UpdateMirrorSmokeTest.Run(); return; }
                if (usageTelemetryTest) { UsageTelemetryModule.ValidateForSmokeTest(); Environment.ExitCode = 0; return; }
                if (singleInstanceActivationTest) { Environment.ExitCode = SingleInstanceActivation.RunSmokeTest(); return; }
                if (mayhemBodyCancellationTest) { Environment.ExitCode = CancelableHttpContentReaderSmokeTest.Run(); return; }
                if (tencentMayhemPatchTest) { Environment.ExitCode = TencentMayhemPatchSmokeTest.Run(); return; }
                if (aramBaseBalanceTest) { Environment.ExitCode = OpggAramBaseBalanceSmokeTest.Run(); return; }
                if (gameLocatorTest) { Environment.ExitCode = GameLocatorSmokeTest.Run(); return; }
                if (embeddedPetHostTest) { Environment.ExitCode = EmbeddedPetHostSmokeTest.Run(); return; }
                if (petCatalogTest) { Environment.ExitCode = RunPetCatalogTest(); return; }
                if (animalPetTest) { Environment.ExitCode = animalPetSourceTest ? AnimalPetSmokeTest.RunExternalAssets() : AnimalPetSmokeTest.Run(); return; }
                if (mayhemSourceTest) { Environment.ExitCode = MayhemSourceSmokeTest.Run(); return; }
                if (floatingBallTest) { Environment.ExitCode = FloatingBallSmokeTest.Run(); return; }
                if (petLocatorTest) { Environment.ExitCode = DesktopHomunculusLocatorSmokeTest.Run(); return; }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                try
                {
                    RuntimePaths.Initialize();
                }
                catch (Exception exception)
                {
                    AppLog.Error("FACM startup preparation failed", exception);
                    MessageBox.Show(
                        Ui("无法在 FACM.exe 所在目录创建或更新运行文件。\r\n\r\n请把整个 FACM 文件夹放到可写目录后重试，例如 D:\\FACM。\r\n\r\n" + exception.Message),
                        Ui("FACM 启动失败"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Environment.ExitCode = 3;
                    return;
                }

                Application.ThreadException += (sender, eventArgs) =>
                {
                    AppLog.Error("UI thread exception", eventArgs.Exception);
                    MessageBox.Show(Ui("程序遇到错误，详情已写入日志。"), Ui("FACM"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                };
                AppDomain.CurrentDomain.UnhandledException += (sender, eventArgs) =>
                {
                    AppLog.Error("Unhandled exception", eventArgs.ExceptionObject as Exception);
                };

                var settings = new SettingsModule();
                var cloudSync = new CloudSyncModule(settings);
                var usageTelemetry = new UsageTelemetryModule(cloudSync);
                var tools = new ToolsModule();
                var online = new OnlineModule();
                var pets = new PetsModule();
                var performance = new PerformanceModule();
                var leagueClient = new LeagueClientModule();
                var leagueDashboard = new LeagueDashboardModule(leagueClient, performance);
                var leaguePlayer = new LeaguePlayerModule(leagueClient, performance);
                var leagueLive = new LeagueLiveModule(leagueClient, performance, leagueDashboard);
                var leagueAdvisor = new LeagueBuildAdvisorModule(settings, leagueClient, performance);
                var leagueEfficiency = new LeagueEfficiencyModule(settings, leagueClient, leagueDashboard);
                var leagueGameRepair = new LeagueGameRepairModule(leagueClient, settings, leagueDashboard);
                var personalStats = new LeaguePersonalStatsModule(settings, cloudSync, leagueClient, leagueDashboard);
                var mayhem = new MayhemModule(leagueClient);
                var leagueHub = new LeagueHubModule(leagueDashboard, leaguePlayer, leagueLive, leagueAdvisor, leagueEfficiency, personalStats, mayhem, leagueGameRepair);
                var cleanup = new CleanupModule();
                var shell = new ShellModule(startCleanup, settings, tools, online, pets, leagueDashboard, leaguePlayer, leagueLive, mayhem, cleanup, leagueEfficiency);
                using (var host = CreateHost(startCleanup, settings, cloudSync, usageTelemetry, tools, online, pets, performance, leagueClient, leagueDashboard, leaguePlayer, leagueLive, leagueAdvisor, leagueEfficiency, leagueGameRepair, personalStats, mayhem, leagueHub, cleanup, shell))
                {
                    try
                    {
                        host.Initialize();
                    }
                    catch (Exception exception)
                    {
                        AppLog.Error("FACM host startup failed", exception);
                        MessageBox.Show(Ui("FACM 应用模块初始化失败，详情已写入日志。\r\n\r\n" + exception.Message), Ui("FACM 启动失败"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                        Environment.ExitCode = 3;
                        return;
                    }

                    var mainForm = shell.MainForm;
#if GLASS_WORKBENCH_PREVIEW
                    // Explicit candidate builds exercise the intended production default path.
                    // Normal Release builds remain native until signed release gates are met.
                    if (mainForm != null &&
#if UNIFIED_RELEASE_CANDIDATE
                        true)
#else
                        !startCleanup &&
                        HasArgument(args, "--unified-web-workbench") &&
                        string.Equals(Environment.GetEnvironmentVariable("GGMAN_UNIFIED_WEB_WORKBENCH"),
                            "1", StringComparison.Ordinal))
#endif
                    {
                        mainForm.EnableUnifiedWebWorkbench();
                    }
                    if (HasArgument(args, "--compact-live-pilot") &&
                        string.Equals(Environment.GetEnvironmentVariable("GGMAN_COMPACT_LIVE_PILOT"),
                            "1", StringComparison.Ordinal) && mainForm != null)
                    {
                        mainForm.EnableCompactLivePilot(leagueClient);
                    }
#endif
                    if (mainForm == null)
                    {
                        AppLog.Error("FACM shell module initialized without a MainForm", null);
                        Environment.ExitCode = 3;
                        return;
                    }

                    if (settings.IsFreshInstallation && !startCleanup)
                        mainForm.EnableFirstUseWelcome();

                    UsageTelemetryModule.Record("app_launch");
                    AppLog.Info("FACM started; cleanupRequested=" + startCleanup + "; elevated=" + cleanup.IsAdministrator);
                    SingleInstanceActivation activation = null;
                    try
                    {
                        if (!startCleanup) activation = SingleInstanceActivation.Listen(mainForm.RequestExternalActivation);
                        Application.Run(mainForm);
                    }
                    finally
                    {
                        if (activation != null) activation.Dispose();
                    }
                }
            }
        }

        private static FacmHost CreateHost(
            bool cleanupOnly,
            SettingsModule settings,
            CloudSyncModule cloudSync,
            UsageTelemetryModule usageTelemetry,
            ToolsModule tools,
            OnlineModule online,
            PetsModule pets,
            PerformanceModule performance,
            LeagueClientModule leagueClient,
            LeagueDashboardModule leagueDashboard,
            LeaguePlayerModule leaguePlayer,
            LeagueLiveModule leagueLive,
            LeagueBuildAdvisorModule leagueAdvisor,
            LeagueEfficiencyModule leagueEfficiency,
            LeagueGameRepairModule leagueGameRepair,
            LeaguePersonalStatsModule personalStats,
            MayhemModule mayhem,
            LeagueHubModule leagueHub,
            CleanupModule cleanup,
            ShellModule shell)
        {
            var host = new FacmHost();
            host.Register(new CompactMenuEnhancerModule());
            host.Register(settings);
            if (!cleanupOnly) host.Register(new StorageMaintenanceModule());
            host.Register(new GgmanAutoSyncModule(settings, leagueClient, leagueDashboard));
            host.Register(cloudSync);
            host.Register(usageTelemetry);
            host.Register(tools);
            host.Register(online);
            host.Register(pets);
            host.Register(performance);
            host.Register(leagueClient);
            host.Register(leagueDashboard);
            host.Register(leaguePlayer);
            host.Register(leagueLive);
            host.Register(leagueAdvisor);
            host.Register(leagueEfficiency);
            host.Register(leagueGameRepair);
            host.Register(personalStats);
            host.Register(mayhem);
            host.Register(leagueHub);
            host.Register(cleanup);
            host.Register(shell);
            return host;
        }

        private static string ResolveMutexName(
            bool startCleanup,
            bool petCatalogTest,
            bool animalPetTest,
            bool mayhemSourceTest,
            bool mayhemBodyCancellationTest,
            bool tencentMayhemPatchTest,
            bool aramBaseBalanceTest,
            bool floatingBallTest,
            bool petLocatorTest,
            bool embeddedPetHostTest,
            bool gameLocatorTest,
            bool singleInstanceActivationTest,
            bool facmHostTest,
            bool performanceContractTest,
            bool leagueDashboardTest,
            bool updateMirrorTest,
            bool usageTelemetryTest)
        {
            if (facmHostTest) return MutexName + "-FacmHostTest";
            if (performanceContractTest) return MutexName + "-PerformanceContractTest";
            if (leagueDashboardTest) return MutexName + "-LeagueDashboardTest";
            if (updateMirrorTest) return MutexName + "-UpdateMirrorTest";
            if (usageTelemetryTest) return MutexName + "-UsageTelemetryTest";
            if (singleInstanceActivationTest) return MutexName + "-SingleInstanceActivationTest";
            if (mayhemBodyCancellationTest) return MutexName + "-MayhemBodyCancellationTest";
            if (tencentMayhemPatchTest) return MutexName + "-TencentMayhemPatchTest";
            if (aramBaseBalanceTest) return MutexName + "-AramBaseBalanceTest";
            if (gameLocatorTest) return MutexName + "-GameLocatorTest";
            if (embeddedPetHostTest) return MutexName + "-EmbeddedPetHostTest";
            if (petCatalogTest) return MutexName + "-PetCatalogTest";
            if (animalPetTest) return MutexName + "-AnimalPetTest";
            if (mayhemSourceTest) return MutexName + "-MayhemSourceTest";
            if (floatingBallTest) return MutexName + "-FloatingBallTest";
            if (petLocatorTest) return MutexName + "-PetLocatorTest";
            return startCleanup ? MutexName + "-ElevatedCleanup" : MutexName;
        }

        private static int RunPetCatalogTest()
        {
            try
            {
                PetCatalogSmokeTest.Validate();
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 4;
            }
        }

        private static string Ui(string text)
        {
            try { return UiTextCatalog.Load().Translate(text); }
            catch { return text ?? string.Empty; }
        }

        private static bool HasArgument(string[] args, string value)
        {
            return args != null && args.Any(item => string.Equals(item, value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
