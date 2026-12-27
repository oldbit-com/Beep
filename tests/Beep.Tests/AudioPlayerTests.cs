using OldBit.Beep.Pcm;
using Shouldly;

namespace OldBit.Beep.Tests;

public class AudioPlayerTests
{
    private const int QueueSize = 4;

    [Fact]
    public void WhenQueueIsFull_RejectedDataShouldNotChangeQueuedData()
    {
        var queue = new QueueAudioPlayer(QueueSize);
        using var audioPlayer = CreateAudioPlayer(queue);

        for (byte i = 1; i <= QueueSize; i++)
        {
            audioPlayer.TryEnqueue([i]).ShouldBeTrue();
        }

        for (byte i = 100; i < 120; i++)
        {
            audioPlayer.TryEnqueue([i]).ShouldBeFalse();
        }

        queue.ReadAll().ShouldBe([1, 2, 3, 4]);
    }

    [Fact]
    public void WhenQueueOverflowsRepeatedly_AcceptedDataShouldPlayOnceAndInOrder()
    {
        var queue = new QueueAudioPlayer(QueueSize);
        using var audioPlayer = CreateAudioPlayer(queue);

        var accepted = new List<int>();
        var played = new List<int>();

        // Data arrives faster than it is played, so most of it is rejected
        for (byte i = 1; i <= 100; i++)
        {
            if (audioPlayer.TryEnqueue([i]))
            {
                accepted.Add(i);
            }

            if (i % 5 == 0)
            {
                played.Add(queue.ReadNext());
            }
        }

        played.AddRange(queue.ReadAll());

        played.ShouldBe(accepted);
    }

    [Fact]
    public async Task WhenEnqueuedAsync_DataShouldPlayInOrder()
    {
        var queue = new QueueAudioPlayer(capacity: 20);
        using var audioPlayer = CreateAudioPlayer(queue);

        for (byte i = 1; i <= 20; i++)
        {
            await audioPlayer.EnqueueAsync([i], cancellationToken: TestContext.Current.CancellationToken);
        }

        queue.ReadAll().ShouldBe(Enumerable.Range(1, 20));
    }

    private static AudioPlayer CreateAudioPlayer(IAudioPlayer audioPlayer) =>
        new(audioPlayer, AudioFormat.Unsigned8Bit) { Volume = 100 };

    /// <summary>
    /// Keeps the readers until the test reads them, the way the platform players do. A reader without data gives -1.
    /// </summary>
    private sealed class QueueAudioPlayer(int capacity) : IAudioPlayer
    {
        private readonly Queue<PcmDataReader> _queue = new();

        public event EventHandler<PlayerErrorEventArgs>? OnError { add { } remove { } }

        public ValueTask EnqueueAsync(PcmDataReader reader, CancellationToken cancellationToken)
        {
            TryEnqueue(reader).ShouldBeTrue();

            return ValueTask.CompletedTask;
        }

        public bool TryEnqueue(PcmDataReader reader)
        {
            if (_queue.Count == capacity)
            {
                return false;
            }

            _queue.Enqueue(reader);

            return true;
        }

        public int ReadNext()
        {
            var samples = new float[1];
            var count = _queue.Dequeue().ReadSamples(samples, samples.Length);

            return count == 0 ? -1 : (int)MathF.Round((samples[0] + 1) * 128);
        }

        public List<int> ReadAll()
        {
            var values = new List<int>();

            while (_queue.Count > 0)
            {
                values.Add(ReadNext());
            }

            return values;
        }

        public void Start() { }

        public void Stop() { }

        public void Dispose() { }
    }
}
