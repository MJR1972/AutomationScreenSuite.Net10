//------------------------------------------------------------------------------
// File: AsyncJobRunner.cs
// Responsibility:
//   Provides cancellable categorized async execution with shared busy-state reporting.
// Key class:
//   AsyncJobRunner
// Workflow fit:
//   MainViewModel uses this for processing/export/estimate orchestration.
//------------------------------------------------------------------------------

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace AutomationScreenStudio.Utilities;

/// <summary>
/// Logical categories used for cancel/replace semantics in <see cref="AsyncJobRunner"/>.
/// </summary>
public enum AsyncJobCategory
{
    Processing,
    Export,
    SizeEstimate
}

/// <summary>
/// Result wrapper returned by <see cref="AsyncJobRunner"/> executions.
/// </summary>
public readonly record struct AsyncJobResult<T>(bool Succeeded, bool Canceled, T? Value, Exception? Exception)
{
    public static AsyncJobResult<T> Success(T value) => new(true, false, value, null);

    public static AsyncJobResult<T> CanceledResult() => new(false, true, default, null);

    public static AsyncJobResult<T> Failure(Exception exception) => new(false, false, default, exception);
}

/// <summary>
/// Runs async operations with per-category cancellation and aggregate busy state.
/// </summary>
public sealed class AsyncJobRunner : INotifyPropertyChanged, IDisposable
{
    private readonly Dictionary<AsyncJobCategory, CancellationTokenSource> categoryTokens = [];
    private readonly object gate = new();
    private int busyCount;
    private bool disposed;
    private string busyText = string.Empty;
    private CancellationToken currentToken = CancellationToken.None;

    public event PropertyChangedEventHandler? PropertyChanged;

    public bool IsBusy => busyCount > 0;

    public string BusyText
    {
        get => busyText;
        private set
        {
            if (busyText == value)
            {
                return;
            }

            busyText = value;
            OnPropertyChanged();
        }
    }

    public CancellationToken CurrentToken
    {
        get => currentToken;
        private set
        {
            if (currentToken == value)
            {
                return;
            }

            currentToken = value;
            OnPropertyChanged();
        }
    }

    public async Task<AsyncJobResult<T>> RunAsync<T>(
        AsyncJobCategory category,
        Func<CancellationToken, Task<T>> operation,
        bool affectsBusy,
        string? busyText = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(operation);

        CancellationTokenSource cts;
        lock (gate)
        {
            if (categoryTokens.TryGetValue(category, out var previous))
            {
                previous.Cancel();
                previous.Dispose();
            }

            cts = new CancellationTokenSource();
            categoryTokens[category] = cts;
            CurrentToken = cts.Token;
        }

        if (affectsBusy)
        {
            Interlocked.Increment(ref busyCount);
            OnPropertyChanged(nameof(IsBusy));
            if (!string.IsNullOrWhiteSpace(busyText))
            {
                BusyText = busyText;
            }
        }

        var sw = Stopwatch.StartNew();
        Debug.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Job start: {category}");

        try
        {
            var value = await operation(cts.Token).ConfigureAwait(true);
            sw.Stop();
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Job end: {category} ({sw.ElapsedMilliseconds}ms)");
            return AsyncJobResult<T>.Success(value);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            sw.Stop();
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Job canceled: {category} ({sw.ElapsedMilliseconds}ms)");
            return AsyncJobResult<T>.CanceledResult();
        }
        catch (Exception ex)
        {
            sw.Stop();
            Debug.WriteLine($"[{DateTime.Now:HH:mm:ss.fff}] Job failed: {category} ({sw.ElapsedMilliseconds}ms): {ex}");
            return AsyncJobResult<T>.Failure(ex);
        }
        finally
        {
            lock (gate)
            {
                if (categoryTokens.TryGetValue(category, out var active) && ReferenceEquals(active, cts))
                {
                    categoryTokens.Remove(category);
                    CurrentToken = CancellationToken.None;
                }
            }

            cts.Dispose();

            if (affectsBusy)
            {
                Interlocked.Decrement(ref busyCount);
                OnPropertyChanged(nameof(IsBusy));
                if (!IsBusy)
                {
                    BusyText = string.Empty;
                }
            }
        }
    }

    public void Cancel(AsyncJobCategory category)
    {
        lock (gate)
        {
            if (categoryTokens.TryGetValue(category, out var cts))
            {
                cts.Cancel();
            }
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;

        lock (gate)
        {
            foreach (var cts in categoryTokens.Values)
            {
                cts.Cancel();
                cts.Dispose();
            }

            categoryTokens.Clear();
        }
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
