using System.Collections.Concurrent;
using System.Drawing;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;
using FlaUI.UIA3;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// FlaUI UIA3 lookup on one STA thread. The worker waits at most the timeout and then
/// keeps the click with no element. A hung <c>FromPoint</c> stays on this thread.
/// A second call into a guarded process (Revit) is not started while that call is still
/// inside the provider. Other processes still queue on this thread, one call at a time.
/// Value pattern, text pattern, and LegacyIAccessible value are never read.
/// Chromium and Edge expose page content through UIA only after they notice a UI Automation
/// client. <c>FromPoint</c> is that client. Browser chrome is available immediately; the page
/// DOM can show up on the same call or the next one. This does not flip the system screen-reader flag.
/// </summary>
internal sealed class FlaUiElementLookup : IElementLookup, IFocusLookup, IUiaFlight, IDisposable
{
    private readonly BlockingCollection<LookupJob> _jobs = new();
    private readonly UiaFlightCounter _flight = new();
    private readonly object _startGate = new();
    private Thread? _thread;
    private int _disposed;

    public bool Blocks(string? processName) => _flight.Blocks(processName);

    public ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken) =>
        Lookup(x, y, timeout, cancellationToken, null);

    public ElementLookupResult Lookup(
        int x,
        int y,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? processName) =>
        Enqueue(focused: false, x, y, timeout, cancellationToken, processName);

    public ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken) =>
        LookupFocused(timeout, cancellationToken, null);

    public ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken, string? processName) =>
        Enqueue(focused: true, 0, 0, timeout, cancellationToken, processName);

    private ElementLookupResult Enqueue(
        bool focused,
        int x,
        int y,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? processName)
    {
        if (Volatile.Read(ref _disposed) != 0)
            return ElementLookupResult.Missing;

        if (_flight.Blocks(processName))
            return ElementLookupResult.Timeout;

        EnsureStarted();
        var done = new TaskCompletionSource<ElementSnapshot?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var job = new LookupJob(focused, x, y, processName, done);
        _flight.Enter(processName);
        if (!_jobs.TryAdd(job))
        {
            _flight.Leave(processName);
            return ElementLookupResult.Timeout;
        }

        try
        {
            if (!done.Task.Wait(timeout, cancellationToken))
                return ElementLookupResult.Timeout;
        }
        catch (OperationCanceledException)
        {
            throw;
        }

        var snapshot = done.Task.Result;
        return snapshot is null ? ElementLookupResult.Missing : new ElementLookupResult(snapshot, false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _jobs.CompleteAdding();
        if (_thread is { IsAlive: true })
            _thread.Join(TimeSpan.FromMilliseconds(500));
    }

    private void EnsureStarted()
    {
        if (_thread is not null)
            return;

        lock (_startGate)
        {
            if (_thread is not null)
                return;

            var thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "SopRecorder.Uia",
            };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            _thread = thread;
        }
    }

    private void Loop()
    {
        UIA3Automation? automation = null;
        try
        {
            automation = new UIA3Automation();
            var walker = automation.TreeWalkerFactory.GetControlViewWalker();
            foreach (var job in _jobs.GetConsumingEnumerable())
            {
                ElementSnapshot? snapshot = null;
                try
                {
                    snapshot = job.Focused
                        ? ReadFocused(automation, walker)
                        : Read(automation, walker, job.X, job.Y);
                }
                catch (Exception)
                {
                    snapshot = null;
                }

                Finish(job, snapshot);
            }
        }
        catch (Exception)
        {
            foreach (var job in _jobs.GetConsumingEnumerable())
                Finish(job, null);
        }
        finally
        {
            automation?.Dispose();
        }
    }

    private static ElementSnapshot? ReadFocused(UIA3Automation automation, FlaUI.Core.ITreeWalker walker)
    {
        AutomationElement element;
        try
        {
            element = automation.FocusedElement();
        }
        catch (Exception)
        {
            return null;
        }

        return element is null ? null : Describe(element, walker, includeFieldKey: true);
    }

    private static ElementSnapshot? Read(UIA3Automation automation, FlaUI.Core.ITreeWalker walker, int x, int y)
    {
        AutomationElement element;
        try
        {
            element = automation.FromPoint(new Point(x, y));
        }
        catch (Exception)
        {
            return null;
        }

        return element is null ? null : Describe(element, walker, includeFieldKey: false);
    }

    private static ElementSnapshot? Describe(AutomationElement element, FlaUI.Core.ITreeWalker walker, bool includeFieldKey)
    {

        var isPassword = ReadBool(element, static item => item.Properties.IsPassword);
        var controlType = ReadControlType(element);
        // isPassword only sets the flag. The Value pattern is still not read.
        var names = ReadNames(element, walker);
        var ancestors = new List<string?>(ElementLabel.MaxAncestors);
        NameCandidates? parentNames = null;
        AutomationElement? immediate = null;
        var current = element;
        for (var i = 0; i < ElementLabel.MaxAncestors; i++)
        {
            AutomationElement? parent;
            try
            {
                parent = walker.GetParent(current);
            }
            catch (Exception)
            {
                break;
            }

            if (parent is null)
                break;

            if (i == 0)
                immediate = parent;

            ancestors.Add(ReadText(parent, static item => item.Properties.Name));
            current = parent;
        }

        if (ElementLabel.NeedsParentName(controlType) && immediate is not null)
            parentNames = ReadNames(immediate, walker);

        return new ElementSnapshot(
            names,
            controlType,
            ReadText(element, static item => item.Properties.AutomationId),
            ReadText(element, static item => item.Properties.ClassName),
            ReadBounds(element),
            isPassword,
            ancestors,
            parentNames,
            includeFieldKey ? ReadFieldKey(element) : null);
    }

    /// <summary>
    /// Runtime id identifies the focused element while it exists. It is not written to the session.
    /// </summary>
    private static string? ReadFieldKey(AutomationElement element)
    {
        try
        {
            if (!element.Properties.RuntimeId.TryGetValue(out var id) || id is null || id.Length == 0)
                return null;
            return string.Join('-', id);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static NameCandidates ReadNames(AutomationElement element, FlaUI.Core.ITreeWalker walker)
    {
        // RECORDER.md order. These are names, not the control's text.
        // Value pattern, text pattern, and LegacyIAccessible.Value are never read,
        // including when IsPassword is true.
        var name = ReadText(element, static item => item.Properties.Name);
        var legacy = ReadLegacyName(element);
        var help = ReadText(element, static item => item.Properties.HelpText);
        var labeledBy = ReadLabeledBy(element);
        var child = FirstNamedChild(element, walker);
        return new NameCandidates(name, legacy, help, labeledBy, child);
    }

    /// <summary>
    /// LegacyIAccessible.Name is accName. <see cref="ILegacyIAccessiblePattern.Value"/> is accValue
    /// (the control text) and is intentionally not touched.
    /// </summary>
    private static string? ReadLegacyName(AutomationElement element)
    {
        try
        {
            var legacy = element.Patterns.LegacyIAccessible;
            if (!legacy.IsSupported)
                return null;
            var pattern = legacy.PatternOrDefault;
            if (pattern is null)
                return null;
            if (!pattern.Name.TryGetValue(out var value))
                return null;
            return Clean(value);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? ReadLabeledBy(AutomationElement element)
    {
        try
        {
            if (!element.Properties.LabeledBy.TryGetValue(out var label) || label is null)
                return null;
            return ReadText(label, static item => item.Properties.Name);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? FirstNamedChild(AutomationElement element, FlaUI.Core.ITreeWalker walker)
    {
        AutomationElement? child;
        try
        {
            child = walker.GetFirstChild(element);
        }
        catch (Exception)
        {
            return null;
        }

        for (var i = 0; i < 8 && child is not null; i++)
        {
            var name = ReadText(child, static item => item.Properties.Name);
            if (name is not null)
                return name;

            try
            {
                child = walker.GetNextSibling(child);
            }
            catch (Exception)
            {
                return null;
            }
        }

        return null;
    }

    private static string? ReadControlType(AutomationElement element)
    {
        try
        {
            if (!element.Properties.ControlType.TryGetValue(out var controlType))
                return null;
            if (controlType == ControlType.Unknown)
                return null;
            return controlType.ToString();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static bool ReadBool(AutomationElement element, Func<AutomationElement, FlaUI.Core.AutomationProperty<bool>> property)
    {
        try
        {
            var automationProperty = property(element);
            return automationProperty.TryGetValue(out var value) && value;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string? ReadText(AutomationElement element, Func<AutomationElement, FlaUI.Core.AutomationProperty<string>> property)
    {
        try
        {
            var automationProperty = property(element);
            if (!automationProperty.TryGetValue(out var value))
                return null;
            return Clean(value);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static Bounds ReadBounds(AutomationElement element)
    {
        try
        {
            var rect = element.BoundingRectangle;
            var width = rect.Width < 0 ? 0 : rect.Width;
            var height = rect.Height < 0 ? 0 : rect.Height;
            return new Bounds(rect.X, rect.Y, width, height);
        }
        catch (Exception)
        {
            return default;
        }
    }

    private static string? Clean(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return value.Trim();
    }

    private void Finish(LookupJob job, ElementSnapshot? snapshot)
    {
        job.Done.TrySetResult(snapshot);
        _flight.Leave(job.Process);
    }

    private readonly record struct LookupJob(
        bool Focused,
        int X,
        int Y,
        string? Process,
        TaskCompletionSource<ElementSnapshot?> Done);
}
