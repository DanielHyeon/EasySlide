using System;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Atem;

/// <summary>The status and its event, shared by the network and the USB connection.</summary>
internal abstract class AtemConnectionBase : IAtemConnection
{
    private readonly object _raise = new();
    private volatile AtemStatus _status = new(AtemState.NotConnected);
    private AtemStatus _raised = new(AtemState.NotConnected);
    private bool _draining;

    /// <summary>Set under the implementation's lock; after it no event starts.</summary>
    protected volatile bool Disposed;

    public AtemStatus Status => _status;

    public event EventHandler<AtemStatus>? StatusChanged;

    public abstract void Start();

    public abstract void Reconnect();

    public abstract Task<bool> SetProgramInputAsync(int camera);

    public abstract void Dispose();

    protected static int Camera(long input) => input is >= 1 and <= 4 ? (int)input : 0;

    /// <summary>Called under the implementation's lock; <see cref="Publish"/> raises it after the lock is let go.</summary>
    protected void SetStatus(AtemStatus status) => _status = status;

    /// <summary>
    /// Has <see cref="StatusChanged"/> raised for the latest status, on a pool thread, and returns at once: no caller
    /// ever waits for a handler (one that waits for the UI thread would otherwise hang the UI thread's Reconnect). One
    /// drain at a time reads the latest status before each event, so the events keep their order and the last one is
    /// the latest status; statuses that were replaced before the drain read them are skipped.
    /// </summary>
    protected void Publish()
    {
        lock (_raise)
        {
            if (_draining) return; // the running drain reads the status again after its event
            _draining = true;
        }
        ThreadPool.UnsafeQueueUserWorkItem(_ => Drain(), null);
    }

    private void Drain()
    {
        while (true)
        {
            AtemStatus status;
            lock (_raise)
            {
                status = _status;
                if (Disposed || status == _raised)
                {
                    _draining = false;
                    return;
                }
                _raised = status;
            }
            foreach (var handler in StatusChanged?.GetInvocationList() ?? [])
            {
                // Each on its own: one screen's bug must not keep the status from the others, nor end a pool thread.
                try { ((EventHandler<AtemStatus>)handler)(this, status); }
                catch (Exception) { }
            }
        }
    }
}
