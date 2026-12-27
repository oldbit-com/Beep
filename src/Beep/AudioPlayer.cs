using OldBit.Beep.Filters;
using OldBit.Beep.Pcm;
using OldBit.Beep.Platforms.Linux;
using OldBit.Beep.Platforms.MacOS;
using OldBit.Beep.Platforms.Windows;

namespace OldBit.Beep;

/// <summary>
/// Represents a simple multiplatform audio player.
/// </summary>
public class AudioPlayer : IDisposable
{
    private readonly IAudioPlayer _audioPlayer;
    private readonly VolumeFilter _volumeFilter;
    private readonly AudioFormat _audioFormat;
    private bool _isStarted;

    /// <summary>
    /// Occurs when an error occurs during audio playback.
    /// </summary>
    public event EventHandler<PlayerErrorEventArgs>? OnError;

    /// <summary>
    /// Initializes a new instance of the <see cref="AudioPlayer"/> class with specified audio format, sample rate, channel count, and player options.
    /// </summary>
    /// <param name="audioFormat">The audio format to be used by the audio player.</param>
    /// <param name="sampleRate">The sample rate of the audio data. Defaults to 44100 Hz.</param>
    /// <param name="channelCount">The number of audio channels. Defaults to 2 for stereo sound.</param>
    /// <param name="playerOptions">Optional player options to customize the behavior of the audio player. If not provided, default options are used.</param>
    /// <exception cref="PlatformNotSupportedException">Thrown when the current platform is not supported. </exception>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when arguments are not valid.</exception>
    public AudioPlayer(AudioFormat audioFormat, int sampleRate = 44100, int channelCount = 2, PlayerOptions? playerOptions = null)
        : this(CreatePlatformPlayer(sampleRate, channelCount, playerOptions), audioFormat)
    {
    }

    internal AudioPlayer(IAudioPlayer audioPlayer, AudioFormat audioFormat)
    {
        _audioFormat = audioFormat;
        _volumeFilter = new VolumeFilter(50);

        _audioPlayer = audioPlayer;
        _audioPlayer.OnError += (sender, args) => { OnError?.Invoke(sender, args); };
    }

    /// <summary>
    /// Gets or sets the volume of the audio player. The volume must be between 1 and 100.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"></exception>
    public int Volume
    {
        get => _volumeFilter.Volume;
        set
        {
            if (value is < 0 or > 100)
            {
                throw new ArgumentOutOfRangeException(nameof(Volume), "The volume must be between 0 and 100.");
            }

            _volumeFilter.Volume = value;
        }
    }

    /// <summary>
    /// Gets a value indicating whether the current platform is supported.
    /// </summary>
    public bool IsPlatformSupported => _audioPlayer is not SilentAudioPlayer;

    /// <summary>
    /// Enqueues the audio data to be played.
    /// </summary>
    /// <param name="data">The audio data to enqueue.</param>
    /// <param name="count">The number of bytes to play. If set to -1, it means all.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <remarks>
    /// The data is not copied, so the array must not be modified until it has been played. When reusing arrays,
    /// up to <see cref="PlayerOptions.BufferQueueSize"/> + 1 of them can be in use by the player at the same time.
    /// </remarks>
    public async Task EnqueueAsync(byte[] data, int count = -1, CancellationToken cancellationToken = default)
    {
        var reader = CreateReader(data, count);

        await _audioPlayer.EnqueueAsync(reader, cancellationToken);
    }

    /// <summary>
    /// Attempts to enqueue the audio data to be played.
    /// </summary>
    /// <param name="data">The audio data to enqueue.</param>
    /// <param name="count">The number of bytes to play. If set to -1, it means all.</param>
    /// <returns>
    /// true if the audio data was successfully enqueued; otherwise, false.
    /// </returns>
    /// <remarks>
    /// The data is not copied, so the array must not be modified until it has been played. When reusing arrays,
    /// up to <see cref="PlayerOptions.BufferQueueSize"/> + 1 of them can be in use by the player at the same time.
    /// An array that was not enqueued can be reused straight away.
    /// </remarks>
    public bool TryEnqueue(byte[] data, int count = -1)
    {
        var reader = CreateReader(data, count);

        return _audioPlayer.TryEnqueue(reader);
    }

    private static IAudioPlayer CreatePlatformPlayer(int sampleRate, int channelCount, PlayerOptions? playerOptions)
    {
        playerOptions?.ThrowIfNotValid();
        playerOptions ??= PlayerOptions.Default;

        IAudioPlayer audioPlayer;

        if (playerOptions.UseSilentAudioPlayer)
        {
            audioPlayer = new SilentAudioPlayer();
        }
        else if (OperatingSystem.IsMacOS())
        {
            audioPlayer = new AudioQueuePlayer(sampleRate, channelCount, playerOptions);
        }
        else if (OperatingSystem.IsWindows())
        {
            audioPlayer = new CoreAudioPlayer(sampleRate, channelCount, playerOptions);
        }
        else if (OperatingSystem.IsLinux())
        {
            audioPlayer = new AlsaPlayer(sampleRate, channelCount, playerOptions);
        }
        else
        {
            if (playerOptions.ThrowOnUnsupportedPlatform)
            {
                throw new PlatformNotSupportedException($"The {Environment.OSVersion.VersionString} platform is not supported.");
            }

            audioPlayer = new SilentAudioPlayer();
        }

        return audioPlayer;
    }

    // Readers are not reused. The player may still be reading the previous ones, and changing a queued reader
    // would replace or empty the data waiting to be played.
    private PcmDataReader CreateReader(byte[] data, int count)
    {
        var reader = new PcmDataReader(_audioFormat, _volumeFilter);
        reader.SetData(data, count);

        return reader;
    }

    /// <summary>
    /// Starts the audio player.
    /// </summary>
    public void Start()
    {
        if (_isStarted)
        {
            return;
        }

        _audioPlayer.Start();
        _isStarted = true;
    }

    /// <summary>
    /// Stops the audio player.
    /// </summary>
    public void Stop()
    {
        if (!_isStarted)
        {
            return;
        }

        _audioPlayer.Stop();
        _isStarted = false;
    }

    /// <summary>
    /// Disposes the audio player.
    /// </summary>
    public void Dispose()
    {
        _audioPlayer.Dispose();
        GC.SuppressFinalize(this);
    }
}