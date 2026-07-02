// Reactor.Community.ReactorFlow — Tier-2 UI test host entry point.
//
// Boots a real WinUI app on a dispatcher thread, then runs every registered
// display/interaction fixture in-process against a live ReactorHost window and
// emits TAP (Test Anything Protocol) to stdout. Exit code is 0 when all
// fixtures pass, 1 otherwise — so CI can gate on it like any other test suite.
//
// Usage:
//   dotnet run --project tests/Reactor.Community.ReactorFlow.UiTests -p:Platform=x64
//   dotnet run --project tests/Reactor.Community.ReactorFlow.UiTests -p:Platform=x64 -- --filter Display

using Reactor.Community.ReactorFlow.UiTests;

string? filter = null;
int filterIdx = Array.IndexOf(args, "--filter");
if (filterIdx >= 0 && filterIdx + 1 < args.Length)
{
    filter = args[filterIdx + 1];
}

FlowUiTestRunner.Run(filter);
