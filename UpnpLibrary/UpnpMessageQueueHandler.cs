namespace UpnpLibrary;

internal class UpnpMessageQueueHandler<T> : IDisposable
{
    private readonly QueueSet<T> _queue;
    private readonly SemaphoreSlim _semaphore;
    private readonly Action? _clearTask;
    private readonly Func<QueueSet<T>, CancellationToken, Task> _wholeProcess;

    public UpnpMessageQueueHandler(Func<QueueSet<T>, CancellationToken, Task> asyncHandler,
        Action? clearTaskAction = null, QueueSet<T>? queue= null)
    {
        _semaphore = new(1, 1);
        _queue = queue ?? [];
        _wholeProcess = asyncHandler;
        _clearTask = clearTaskAction;
    }

    public bool TryAddMessage(T message)
        => _queue.TryEnqueue(message);

    public async Task WaitAsync(CancellationToken token = default)
    {
        await _semaphore.WaitAsync(token);
    }

    public void Release()
    {
        _semaphore.Release();
    }

    public async Task ProcessQueue(TimeSpan waitTime, CancellationToken token = default)
    {
        await Task.Delay(waitTime, token);
        await _semaphore.WaitAsync(token);
        await _wholeProcess(_queue, token);
        _semaphore.Release();
        _clearTask?.Invoke();
    }

    public void Dispose()
    {
        _semaphore.Dispose();
    }
}
