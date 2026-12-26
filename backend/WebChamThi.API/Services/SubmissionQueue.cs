using System.Collections.Concurrent;
using System.Threading.Channels;

namespace WebChamThi.API.Services;

public class SubmissionQueue
{
    // Giới hạn tối đa 500 bài đang chờ trong hàng đợi RAM để bảo vệ bộ nhớ
    private readonly Channel<int> _queue = Channel.CreateBounded<int>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.Wait });
    private readonly ConcurrentDictionary<int, byte> _queuedIds = new();
    private int _pendingCount;

    public int PendingCount => Math.Max(0, Volatile.Read(ref _pendingCount));

    public async ValueTask<int> EnqueueAsync(int submissionId, CancellationToken cancellationToken = default)
    {
        if (!_queuedIds.TryAdd(submissionId, 0))
            return Math.Max(1, PendingCount);

        var pos = Interlocked.Increment(ref _pendingCount);
        try
        {
            await _queue.Writer.WriteAsync(submissionId, cancellationToken);
            return pos;
        }
        catch
        {
            Interlocked.Decrement(ref _pendingCount);
            _queuedIds.TryRemove(submissionId, out _);
            throw;
        }
    }

    // Dùng cho luồng khôi phục định kỳ: không chờ block, bỏ qua nếu ID đã nằm trong queue
    public bool TryEnqueue(int submissionId)
    {
        if (!_queuedIds.TryAdd(submissionId, 0))
            return false;

        Interlocked.Increment(ref _pendingCount);
        if (_queue.Writer.TryWrite(submissionId))
            return true;

        Interlocked.Decrement(ref _pendingCount);
        _queuedIds.TryRemove(submissionId, out _);
        return false;
    }

    public async IAsyncEnumerable<int> DequeueAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var id in _queue.Reader.ReadAllAsync(cancellationToken))
        {
            Interlocked.Decrement(ref _pendingCount);
            _queuedIds.TryRemove(id, out _);
            yield return id;
        }
    }
}
