namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// One tap on a message: its screens replace the message only while no newer tap on it has started (#92).
/// </summary>
public sealed class ScreenEdit : IDisposable
{
    private readonly ScreenSender _sender;
    private readonly ScreenVersions _versions;
    private readonly ScreenMessage _message;
    private readonly long _version;
    private readonly TimeProvider _timeProvider;

    internal ScreenEdit(ScreenSender sender, ScreenVersions versions, TimeProvider timeProvider, ScreenMessage message)
    {
        _sender = sender;
        _versions = versions;
        _timeProvider = timeProvider;
        _message = message;
        _version = versions.Begin(message);
    }

    /// <summary>
    /// False when a newer tap on the message took over.
    /// </summary>
    public bool IsLatest => _versions.IsLatest(_message, _version);

    /// <summary>
    /// False when a newer tap on the message took over: the screen is dropped and the message keeps the newer one.
    /// </summary>
    public async Task<bool> EditAsync(Screen screen)
    {
        if (!IsLatest)
        {
            return false;
        }

        await _sender.EditAsync(_message, screen);
        return true;
    }

    /// <summary>
    /// How long a screen may take before the message shows <see cref="CommonScreens.Loading"/> (#94).
    /// </summary>
    public static readonly TimeSpan LoadingDelay = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Builds a screen and shows the loading screen meanwhile when it is not built within <see cref="LoadingDelay"/>, so a
    /// fast screen does not blink. The delay starts before the build, so it counts all of it.
    /// </summary>
    public async Task<T> BuildWithLoadingAsync<T>(Func<Task<T>> build)
    {
        using var stop = new CancellationTokenSource();
        var delay = Task.Delay(LoadingDelay, _timeProvider, stop.Token);
        var building = build();
        if (await Task.WhenAny(building, delay) == delay)
        {
            await EditAsync(CommonScreens.Loading);
        }
        stop.Cancel();
        return await building;
    }

    public void Dispose()
    {
        _versions.End(_message, _version);
    }
}
