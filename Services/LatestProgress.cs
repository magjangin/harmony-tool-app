using Avalonia.Threading;

namespace HarmonyToolApp.Services;

/// <summary>
/// 마지막 값만 들고 있다가 일정 간격으로 화면에 넘긴다. <see cref="Progress{T}"/> 는 보고마다 화면 작업을 하나씩
/// 예약하므로 게임 수백 개를 빠르게 훑으면 창이 밀린다.
/// </summary>
public sealed class LatestProgress<T>(Action<T> show, int intervalMs = 50) : IProgress<T>
{
    private readonly object _gate = new();
    private T? _latest;
    private bool _scheduled;

    public void Report(T value)
    {
        lock (_gate)
        {
            _latest = value;
            if (_scheduled) return;
            _scheduled = true;
        }
        _ = Task.Delay(intervalMs).ContinueWith(_ => Dispatcher.UIThread.Post(Flush), TaskScheduler.Default);
    }

    private void Flush()
    {
        T latest;
        lock (_gate)
        {
            latest = _latest!;
            _scheduled = false;
        }
        show(latest);
    }
}
