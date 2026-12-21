using System.Diagnostics;

namespace AIStudio.Tools.Services.Indexing;

internal sealed partial class FileSourceIndexer
{
    /// <summary>
    /// A file system watcher which keeps a failure during its start until the start is over. Every watcher of the indexer is one.
    /// </summary>
    /// <remarks>
    /// .NET reports a folder which refuses to be watched, e.g., a SharePoint site opened through WebDAV,
    /// from within the start of the watcher, on the same stack. Creating the next watcher right there would
    /// nest one start into the other until the stack overflows, which ends the whole process. So whoever
    /// starts a watcher learns about such a failure only once the start is over.
    /// <br /><br />
    /// A class, so that a failure is compared by reference and removes only its own watcher.
    /// </remarks>
    /// <param name="watcher">The watcher, which does not run yet.</param>
    private sealed class GuardedWatcher(FileSystemWatcher watcher) : IDisposable
    {
        private readonly Lock stateLock = new();
        private bool isStarted;
        private Exception? startFailure;
        private long startedTimestamp;
        private long? overflowLoggedTimestamp;

        /// <summary>
        /// How long the watcher has been working since its start.
        /// </summary>
        public TimeSpan RunningTime => Stopwatch.GetElapsedTime(this.startedTimestamp);

        /// <summary>
        /// Starts the watcher, and hands its errors to the given handlers from then on.
        /// </summary>
        /// <param name="startWatcher">Starts the watcher, cf. StartWatcher.</param>
        /// <param name="onOverflow">Handles the changes which the watcher lost because too many arrived at once, whether it is still starting or not.</param>
        /// <param name="onFailure">Handles a failure of the watcher after its start.</param>
        /// <returns>The failure which the file system reported during the start, or null when the watcher works.</returns>
        public Exception? Start(Action<FileSystemWatcher> startWatcher, Action<InternalBufferOverflowException> onOverflow, Action<Exception> onFailure)
        {
            watcher.Error += (_, args) =>
            {
                //
                // Too many changes at once, e.g., from a sync tool. The watcher lost some of them but goes
                // on working, so it is no failure of the folder:
                //
                var exception = args.GetException();
                if (exception is InternalBufferOverflowException overflow)
                    onOverflow(overflow);
                else if (!this.KeepStartFailure(exception))
                    onFailure(exception);
            };

            startWatcher(watcher);
            lock (this.stateLock)
            {
                this.isStarted = true;
                this.startedTimestamp = Stopwatch.GetTimestamp();
                return this.startFailure;
            }
        }

        /// <summary>
        /// Whether an overflow gets a line in the log. The first one does, and then at most one per WATCHER_SUMMARY_SECONDS.
        /// </summary>
        public bool IsOverflowLogDue()
        {
            lock (this.stateLock)
            {
                if (this.overflowLoggedTimestamp is { } lastTimestamp && Stopwatch.GetElapsedTime(lastTimestamp) < TimeSpan.FromSeconds(WATCHER_SUMMARY_SECONDS))
                    return false;

                this.overflowLoggedTimestamp = Stopwatch.GetTimestamp();
                return true;
            }
        }

        /// <inheritdoc />
        public void Dispose() => watcher.Dispose();

        /// <summary>
        /// Keeps a failure for the end of the start while the watcher is still starting.
        /// </summary>
        /// <returns>Whether the failure was kept. Otherwise, the watcher was working already.</returns>
        private bool KeepStartFailure(Exception exception)
        {
            lock (this.stateLock)
            {
                if (this.isStarted)
                    return false;

                this.startFailure ??= exception;
                return true;
            }
        }
    }
}