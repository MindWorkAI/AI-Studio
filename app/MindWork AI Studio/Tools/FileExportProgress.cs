namespace AIStudio.Tools;

/// <summary>
/// What a file export does right now, for the notification that it runs, and a way to cancel it from there.
/// </summary>
/// <remarks>
/// The export reports its steps from wherever it runs, e.g., a thread of the pool, while the notification reads them
/// on the renderer of its window. It is an object rather than a message on the bus: the notification appears only
/// after a moment, see FileExportFeedback, and then reads the step it missed. Dispose of it once the export is over;
/// canceling it afterward does nothing.
/// </remarks>
public sealed class FileExportProgress : IDisposable
{
    private readonly Lock stateLock = new();
    private readonly CancellationTokenSource? cancellation;

    private string step = string.Empty;
    private bool isCanceled;
    private bool isDisposed;

    /// <summary>
    /// Creates the progress of an export.
    /// </summary>
    /// <param name="canCancel">Whether the user may cancel the export from its notification.</param>
    public FileExportProgress(bool canCancel)
    {
        this.cancellation = canCancel ? new CancellationTokenSource() : null;
        this.Token = this.cancellation?.Token ?? CancellationToken.None;
    }

    /// <summary>
    /// Raised whenever the step changes or the export is canceled, on the thread which changed it.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// The token which tells the export that the user canceled it; none for an export which cannot be canceled.
    /// </summary>
    public CancellationToken Token { get; }

    /// <summary>
    /// What the export does right now, e.g., "The AI is analyzing the document template..."; empty while it does
    /// nothing worth naming besides writing the file.
    /// </summary>
    public string Step
    {
        get
        {
            lock (this.stateLock)
                return this.step;
        }
    }

    /// <summary>
    /// Whether the user can still cancel the export: it allows that, and nobody canceled it yet.
    /// </summary>
    public bool CanCancel
    {
        get
        {
            lock (this.stateLock)
                return this.cancellation is not null && !this.isCanceled && !this.isDisposed;
        }
    }

    /// <summary>
    /// Tells what the export does now.
    /// </summary>
    /// <param name="newStep">The text of the step, in the language of the user; empty for none.</param>
    public void Report(string newStep)
    {
        lock (this.stateLock)
        {
            if (this.step == newStep)
                return;

            this.step = newStep;
        }

        this.Changed?.Invoke();
    }

    /// <summary>
    /// Cancels the export, unless it is over or cannot be canceled.
    /// </summary>
    public void Cancel()
    {
        // Within the lock, so that the export cannot dispose of the source meanwhile:
        lock (this.stateLock)
        {
            if (this.cancellation is null || this.isCanceled || this.isDisposed)
                return;

            this.isCanceled = true;
            this.cancellation.Cancel();
        }

        this.Changed?.Invoke();
    }

    #region Implementation of IDisposable

    public void Dispose()
    {
        lock (this.stateLock)
        {
            if (this.isDisposed)
                return;

            this.isDisposed = true;
            this.cancellation?.Dispose();
        }
    }

    #endregion
}