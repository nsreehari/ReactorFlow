// The Tier-2 harness: owns the test Window, mounts a ReactorFlow surface into a
// ReactorHost, pumps the dispatcher to idle, and exposes visual-tree queries and
// an interaction driver so fixtures can assert what actually rendered and what
// happens when a control is invoked.
//
// Waiting discipline mirrors Reactor's TESTING.md guidance: never Task.Delay as a
// synchronization primitive — always drain the host to idle, force layout, and
// re-query a predicate via WaitFor.

using Microsoft.UI.Dispatching;
using Microsoft.UI.Reactor;
using Microsoft.UI.Reactor.Core;
using Microsoft.UI.Reactor.Hosting;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;

namespace Reactor.Community.ReactorFlow.UiTests;

internal sealed class FlowTestHarness
{
    private readonly Window _window;
    private ReactorHost? _host;

    public FlowTestHarness(Window window) => _window = window;

    public int Failures { get; private set; }
    public void RecordFailure() => Failures++;
    public Window Window => _window;

    // Tear down any previously-mounted surface so each fixture starts clean.
    public async Task ResetAsync()
    {
        if (_host is not null)
        {
            _host.Dispose();
            _host = null;
        }

        _window.Content = null;
        await YieldAsync();
    }

    // Mount a ReactorFlow surface (or any Reactor element) and pump to idle.
    // Element is the record a Component<...> factory returns; the host wraps it
    // in a render func so re-renders reconcile against the same description.
    public async Task MountAsync(Element root)
    {
        _host = new ReactorHost(_window);
        _host.Mount(_ => root);
        await WaitForIdleAsync();
    }

    // Drain render passes, force a synchronous layout so ActualWidth/Height are
    // current, then yield Low so WinUI's deferred realization messages settle.
    public async Task WaitForIdleAsync()
    {
        for (int pass = 0; pass < 4; pass++)
        {
            if (_host is not null)
            {
                await _host.WaitForIdleAsync();
            }

            (_window.Content as UIElement)?.UpdateLayout();
            await YieldAsync();
            (_window.Content as UIElement)?.UpdateLayout();

            if (pass + 1 >= 2 && (_host is null || _host.IsIdle))
            {
                break;
            }
        }

        // Small breathing room for the compositor between fixture transitions.
        await Task.Delay(16);
    }

    // Re-query a predicate against the live tree until it holds (or times out).
    // The predicate MUST re-query each call — capturing a stale value defeats it.
    public async Task<bool> WaitFor(Func<bool> condition, int maxPasses = 25)
    {
        for (int i = 0; i < maxPasses; i++)
        {
            if (condition())
            {
                return true;
            }

            await WaitForIdleAsync();
        }

        return condition();
    }

    // Re-query a selector until it yields a non-null value (or times out), pumping
    // to idle between attempts. Returns the value, or null if it never appeared.
    public async Task<T?> WaitForValue<T>(Func<T?> selector, int maxPasses = 25) where T : class
    {
        for (int i = 0; i < maxPasses; i++)
        {
            T? value = selector();
            if (value is not null)
            {
                return value;
            }

            await WaitForIdleAsync();
        }

        return selector();
    }

    private Task YieldAsync()
    {
        DispatcherQueue dq = DispatcherQueue.GetForCurrentThread();
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!dq.TryEnqueue(DispatcherQueuePriority.Low, () => tcs.TrySetResult()))
        {
            tcs.TrySetResult();
        }

        return tcs.Task;
    }

    // -- TAP assertions --------------------------------------------------------
    // These emit diagnostic comment lines; the runner emits the authoritative
    // numbered "ok/not ok" line per fixture based on the failure count.
    public void Check(string name, bool result)
    {
        Console.WriteLine($"#   {(result ? "PASS" : "FAIL")}: {name}");
        if (!result)
        {
            Failures++;
        }
    }

    // -- Visual-tree queries ---------------------------------------------------
    public IEnumerable<T> Descendants<T>() where T : DependencyObject
        => Descendants<T>(_window.Content);

    public static IEnumerable<T> Descendants<T>(DependencyObject? root) where T : DependencyObject
    {
        if (root is null)
        {
            yield break;
        }

        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                yield return match;
            }

            foreach (T descendant in Descendants<T>(child))
            {
                yield return descendant;
            }
        }
    }

    public T? FindFirst<T>(Func<T, bool>? predicate = null) where T : DependencyObject
        => Descendants<T>().FirstOrDefault(x => predicate is null || predicate(x));

    public int CountOf<T>(Func<T, bool>? predicate = null) where T : DependencyObject
        => Descendants<T>().Count(x => predicate is null || predicate(x));

    public TextBlock? FindText(string text)
        => FindFirst<TextBlock>(tb => string.Equals(tb.Text, text, StringComparison.Ordinal));

    // The rendered node-body Border for the node whose default label is <nodeText>. Its local
    // origin coincides with the node's world origin (the renderer output fills the node canvas at
    // 0,0), so it is the precise reference frame for world-coordinate injection — robust to any
    // pane/window offset that a raw window.Content-relative locator would miss.
    public Border? FindNodeBorder(string nodeText)
    {
        DependencyObject? cur = FindText(nodeText);
        while (cur is not null)
        {
            cur = VisualTreeHelper.GetParent(cur);
            if (cur is Border border)
            {
                return border;
            }
        }

        return null;
    }

    // -- Interaction driver ----------------------------------------------------
    // Invokes the first control whose UIA name matches, via the Invoke pattern.
    // This is the deterministic, coordinate-free way to drive a Reactor Button
    // inside a node — and the ReactorFlow Controls overlay ("Zoom in" / "Zoom out"
    // / "Fit view"). Pointer-based pan/zoom/drag are layered on below via SendInput.
    public bool InvokeByAutomationName(string automationName)
    {
        foreach (Control control in Descendants<Control>())
        {
            AutomationPeer? peer = FrameworkElementAutomationPeer.CreatePeerForElement(control);
            if (peer is null || !string.Equals(peer.GetName(), automationName, StringComparison.Ordinal))
            {
                continue;
            }

            if (peer.GetPattern(PatternInterface.Invoke) is IInvokeProvider invoke)
            {
                invoke.Invoke();
                return true;
            }
        }

        return false;
    }

    // Locate the first control whose UIA name matches (without invoking it).
    public Control? FindByAutomationName(string automationName)
    {
        foreach (Control control in Descendants<Control>())
        {
            AutomationPeer? peer = FrameworkElementAutomationPeer.CreatePeerForElement(control);
            if (peer is not null && string.Equals(peer.GetName(), automationName, StringComparison.Ordinal))
            {
                return control;
            }
        }

        return null;
    }

    // -- Real-pointer injection ------------------------------------------------
    // The mini-map's pan/zoom/node-drag (and surface pan / wheel-zoom / node drag)
    // are driven by real PointerRoutedEventArgs, which cannot be synthesized in
    // process. We compute the target's physical screen point on the UI thread, then
    // run the Win32 SendInput gesture on a thread-pool thread so THIS (UI) thread
    // stays free to pump the injected pointer messages while the gesture is live.
    public IntPtr Hwnd => WinRT.Interop.WindowNative.GetWindowHandle(_window);

    // Physical-screen-pixel point at (fracX, fracY) of an element's bounds.
    public InputInjector.POINT ScreenPoint(UIElement element, double fracX = 0.5, double fracY = 0.5)
    {
        double w = (element as FrameworkElement)?.ActualWidth ?? 0;
        double h = (element as FrameworkElement)?.ActualHeight ?? 0;
        GeneralTransform transform = element.TransformToVisual(_window.Content);
        Point inClient = transform.TransformPoint(new Point(w * fracX, h * fracY));
        double scale = element.XamlRoot?.RasterizationScale ?? 1.0;
        var pt = new InputInjector.POINT { X = (int)Math.Round(inClient.X * scale), Y = (int)Math.Round(inClient.Y * scale) };
        InputInjector.ClientToScreen(Hwnd, ref pt);
        return pt;
    }

    // Physical-screen-pixel point at an element-LOCAL (DIP) coordinate. For the surface
    // pane at an identity viewport (0,0,1) a world point (wx, wy) maps to pane-local
    // (wx, wy), so this doubles as a world-point locator when the fixture starts unpanned.
    public InputInjector.POINT ScreenPointLocal(UIElement element, double localX, double localY)
    {
        GeneralTransform transform = element.TransformToVisual(_window.Content);
        Point inClient = transform.TransformPoint(new Point(localX, localY));
        double scale = element.XamlRoot?.RasterizationScale ?? 1.0;
        var pt = new InputInjector.POINT { X = (int)Math.Round(inClient.X * scale), Y = (int)Math.Round(inClient.Y * scale) };
        InputInjector.ClientToScreen(Hwnd, ref pt);
        return pt;
    }

    public async Task ClickElementAsync(UIElement element, double fracX = 0.5, double fracY = 0.5)
    {
        InputInjector.POINT p = ScreenPoint(element, fracX, fracY);
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.Click(p.X, p.Y);
        });
        await WaitForIdleAsync();
    }

    // Left-click at an element-local (DIP) point — used to hit an edge midpoint or a
    // world anchor by coordinate rather than by element center.
    public async Task ClickAtLocalAsync(UIElement element, double localX, double localY)
    {
        InputInjector.POINT p = ScreenPointLocal(element, localX, localY);
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.Click(p.X, p.Y);
        });
        await WaitForIdleAsync();
    }

    // Retries a click at an element-local point until <condition> holds (or attempts run out).
    // Absorbs the occasional first-pointer-input-after-mount loss (window activation) and
    // transient misses on small/thin targets without making the fixture flaky.
    public async Task<bool> ClickAtLocalUntilAsync(UIElement element, double localX, double localY, Func<bool> condition, int attempts = 4)
    {
        for (int i = 0; i < attempts && !condition(); i++)
        {
            await ClickAtLocalAsync(element, localX, localY);
            if (await WaitFor(condition, 6))
            {
                return true;
            }
        }

        return condition();
    }

    // Retries an element-relative click until <condition> holds (or attempts run out).
    public async Task<bool> ClickElementUntilAsync(UIElement element, Func<bool> condition, double fracX = 0.5, double fracY = 0.5, int attempts = 4)
    {
        for (int i = 0; i < attempts && !condition(); i++)
        {
            await ClickElementAsync(element, fracX, fracY);
            if (await WaitFor(condition, 6))
            {
                return true;
            }
        }

        return condition();
    }

    // Retries a local-coordinate drag until <condition> holds (or attempts run out).
    public async Task<bool> DragBetweenLocalUntilAsync(UIElement element, double fromX, double fromY, double toX, double toY, Func<bool> condition, int attempts = 4)
    {
        for (int i = 0; i < attempts && !condition(); i++)
        {
            await DragBetweenLocalAsync(element, fromX, fromY, toX, toY);
            if (await WaitFor(condition, 6))
            {
                return true;
            }
        }

        return condition();
    }

    // Shift-held left-click at an element's (fracX, fracY) — drives additive multi-select.
    public async Task ShiftClickElementAsync(UIElement element, double fracX = 0.5, double fracY = 0.5)
    {
        InputInjector.POINT p = ScreenPoint(element, fracX, fracY);
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.ClickWithModifier(p.X, p.Y, InputInjector.VK_SHIFT);
        });
        await WaitForIdleAsync();
    }

    // Press the Delete key (foreground first) — drives keyboard-triggered deletion of the selection.
    public async Task PressDeleteAsync()
    {
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.KeyPress(InputInjector.VK_DELETE);
        });
        await WaitForIdleAsync();
    }

    // Left-button drag between two element-local (DIP) points, with intermediate steps so
    // WinUI crosses its drag-detection threshold. Used for port->port connect and edge reconnect.
    public async Task DragBetweenLocalAsync(UIElement element, double fromX, double fromY, double toX, double toY)
    {
        InputInjector.POINT s = ScreenPointLocal(element, fromX, fromY);
        InputInjector.POINT e = ScreenPointLocal(element, toX, toY);
        var path = new List<(int X, int Y)>
        {
            (s.X, s.Y),
            (s.X + ((e.X - s.X) / 3), s.Y + ((e.Y - s.Y) / 3)),
            (s.X + (2 * (e.X - s.X) / 3), s.Y + (2 * (e.Y - s.Y) / 3)),
            (e.X, e.Y),
        };
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.Drag(path);
        });
        await WaitForIdleAsync();
    }

    public async Task WheelOverElementAsync(UIElement element, int delta, double fracX = 0.5, double fracY = 0.5)
    {
        InputInjector.POINT p = ScreenPoint(element, fracX, fracY);
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.Wheel(p.X, p.Y, delta);
        });
        await WaitForIdleAsync();
    }

    // Drag from (fracX, fracY) of an element by a physical-screen-pixel delta, with
    // two intermediate steps so WinUI crosses its drag-detection threshold.
    public async Task DragElementByAsync(UIElement element, int dx, int dy, double fracX = 0.5, double fracY = 0.5)
    {
        InputInjector.POINT s = ScreenPoint(element, fracX, fracY);
        var path = new List<(int X, int Y)>
        {
            (s.X, s.Y),
            (s.X + (dx / 3), s.Y + (dy / 3)),
            (s.X + (2 * dx / 3), s.Y + (2 * dy / 3)),
            (s.X + dx, s.Y + dy),
        };
        IntPtr hwnd = Hwnd;
        await Task.Run(() =>
        {
            InputInjector.Foreground(hwnd);
            InputInjector.Drag(path);
        });
        await WaitForIdleAsync();
    }

    // -- Mini-map element locators ---------------------------------------------
    // The mini-map frame is a Canvas sized to its options Width (default 200) with a
    // clamped height (90..160). Node rects inside it carry a Canvas.Left and stay
    // hit-testable; the viewport indicator / dim mask are IsHitTestVisible=false.
    public Canvas? FindMiniMapCanvas()
        => Descendants<Canvas>().FirstOrDefault(c =>
            !double.IsNaN(c.Width) && Math.Abs(c.Width - 200) < 0.5 && c.Height >= 90 && c.Height <= 160);

    public IReadOnlyList<Rectangle> MiniMapNodeRects()
    {
        Canvas? mini = FindMiniMapCanvas();
        return mini is null
            ? Array.Empty<Rectangle>()
            : Descendants<Rectangle>(mini)
                .Where(r => !double.IsNaN(Canvas.GetLeft(r)) && r.IsHitTestVisible)
                .ToList();
    }
}
