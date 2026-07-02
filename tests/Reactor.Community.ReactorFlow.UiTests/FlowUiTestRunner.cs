// Bootstraps a real WinUI app on a dispatcher thread and runs the registered
// display/interaction fixtures against a live ReactorHost window. Mirrors the
// proven bootstrap Reactor's own self-test host uses (Application.Start +
// DispatcherQueueSynchronizationContext + ReactorApplication), trimmed to the
// public surface a consumer package can rely on: ReactorHost + ReactorApplication.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Reactor;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Reactor.Community.ReactorFlow.UiTests;

internal static class FlowUiTestRunner
{
    public static void Run(string? filter = null)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        Application.Start(_ =>
        {
            var syncContext = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(syncContext);
            new ReactorApplication();

            var dispatcher = DispatcherQueue.GetForCurrentThread();
            var window = new Window { Title = "ReactorFlow UI Tests" };
            window.AppWindow.Resize(new SizeInt32(1024, 720));
            var harness = new FlowTestHarness(window);

            dispatcher.TryEnqueue(async () =>
            {
                int exitCode = 0;
                try
                {
                    window.Activate();

                    IReadOnlyList<IFlowFixture> fixtures = FlowFixtureRegistry.All;
                    if (filter is not null)
                    {
                        fixtures = fixtures
                            .Where(f => f.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                            .ToArray();
                    }

                    Console.WriteLine("TAP version 14");
                    Console.WriteLine($"1..{fixtures.Count}");

                    int index = 0;
                    foreach (IFlowFixture fixture in fixtures)
                    {
                        index++;
                        int failuresBefore = harness.Failures;
                        Console.WriteLine($"# running: {fixture.Name}");
                        try
                        {
                            await harness.ResetAsync();
                            await fixture.RunAsync(harness);
                            bool ok = harness.Failures == failuresBefore;
                            Console.WriteLine($"{(ok ? "ok" : "not ok")} {index} - {fixture.Name}");
                        }
                        catch (Exception ex)
                        {
                            harness.RecordFailure();
                            Console.WriteLine($"not ok {index} - {fixture.Name} # {ex.GetType().Name}: {ex.Message}");
                            Console.Error.WriteLine(ex);
                        }
                    }

                    Console.WriteLine($"# total failures: {harness.Failures}");
                    exitCode = harness.Failures == 0 ? 0 : 1;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(ex);
                    exitCode = 1;
                }
                finally
                {
                    Environment.Exit(exitCode);
                }
            });
        });
    }
}
