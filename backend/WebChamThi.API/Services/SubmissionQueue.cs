using System.Threading.Channels;

namespace WebChamThi.API.Services;

public class SubmissionQueue
{
    // Giới hạn tối đa 500 bài đang chờ trong hàng đợi RAM để bảo vệ bộ nhớ
    private readonly Channel<int> _queue = Channel.CreateBounded<int>(
        new BoundedChannelOptions(500) { FullMode = BoundedChannelFullMode.Wait });
    private int _pendingCount;

    public async ValueTask<int> EnqueueAsync(int submissionId, CancellationToken cancellationToken = default)
    {
        var pos = Interlocked.Increment(ref _pendingCount);
        await _queue.Writer.WriteAsync(submissionId, cancellationToken);
        return pos;
    }

    public async IAsyncEnumerable<int> DequeueAllAsync(
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var id in _queue.Reader.ReadAllAsync(cancellationToken))
        {
            Interlocked.Decrement(ref _pendingCount);
            yield return id;
        }
    }
}
