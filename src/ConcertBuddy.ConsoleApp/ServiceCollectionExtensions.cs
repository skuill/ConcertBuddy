using ConcertBuddy.ConsoleApp.TelegramBot.Callback;
using ConcertBuddy.ConsoleApp.TelegramBot.Handler;
using ConcertBuddy.ConsoleApp.TelegramBot.Screens;
using LyricsScraperNET.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MusicSearcher;
using MusicSearcher.Http;
using MusicSearcher.MusicService.Abstract;
using MusicSearcher.MusicService.ListenBrainz;
using MusicSearcher.MusicService.SetlistFm;
using MusicSearcher.MusicService.Wikipedia;
using MusicSearcher.MusicService.Yandex;
using MusicSearcher.Search;
using Serilog;
using Serilog.Extensions.Logging;
using SetlistNet;
using Telegram.Bot;

namespace ConcertBuddy.ConsoleApp;

public static class ServiceCollectionExtensions
{
    public const string TelegramClientName = "Telegram";

    /// <summary>
    /// Downloads the audio of a track, so the bot uploads it with a readable file name.
    /// </summary>
    public const string AudioClientName = "Audio";

    /// <summary>
    /// "Too Many Requests: retry after X" (429): the Telegram client waits X seconds and sends the request again by itself
    /// when X is at most this, so a flood in a group only slows a screen down. A longer wait fails the command (#14).
    /// </summary>
    public const int TelegramRetryThresholdSeconds = 60;

    /// <summary>
    /// How many times the Telegram client sends one request in all, the first time included, before the 429 fails the command.
    /// </summary>
    public const int TelegramRetryCount = 3;

    private const string ConfigurationSectionName = "Configuration";

    public static IServiceCollection AddConcertBuddy(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(ConfigurationSectionName);
        var settings = section.Get<Configuration>() ?? new Configuration();

        services.AddOptions<Configuration>()
            .Bind(section)
            .Validate(x => !string.IsNullOrWhiteSpace(x.TelegramToken), $"{ConfigurationSectionName}:{nameof(Configuration.TelegramToken)} is required.")
            .ValidateOnStart();

        Log.Logger = new LoggerConfiguration()
            .ReadFrom.Configuration(configuration)
            .CreateLogger();

        // AddSerilog adds a rule for its provider, and only a rule for the same provider can override it.
        services.AddLogging(configure => configure.AddSerilog(dispose: true).AddFilter<SerilogLoggerProvider>("Polly", LogLevel.Warning));

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<UserKeys>();

        // Screens (#48): the codec keeps the long button data of all chats, so it lives as long as the bot.
        services.AddSingleton<CallbackCodec>();
        services.AddSingleton<ScreenVersions>();
        services.AddSingleton<ScreenOwners>();
        services.AddTransient<ScreenSender>();
        services.AddScoped<ArtistSearch>();
        services.AddScoped<SearchScreens>();
        services.AddScoped<ArtistScreens>();
        services.AddScoped<SetlistScreens>();
        services.AddScoped<TrackScreens>();
        services.AddSingleton<InfoScreens>();
        services.AddTransient<BotProfile>();
        services.AddSingleton<BotIdentity>();
        services.AddHttpClient(AudioClientName, client => client.Timeout = TimeSpan.FromSeconds(60)).RemoveAllLoggers();

        services.AddHttpClient(TelegramClientName)
                .RemoveAllLoggers()
                .AddTypedClient<ITelegramBotClient>((httpClient, provider) => new TelegramBotClient(
                    new TelegramBotClientOptions(provider.GetRequiredService<IOptions<Configuration>>().Value.TelegramToken!)
                    {
                        // The package defaults today, set here so that an update of the package does not change them unnoticed.
                        RetryThreshold = TelegramRetryThresholdSeconds,
                        RetryCount = TelegramRetryCount,
                    },
                    httpClient));

        services.AddLyricScraperClientService(configuration);
        services.AddMusicServiceHttpClients()
                .AddScoped<SetlistApi>(
                    s => new SetlistApi(
                        settings.SetlistFmApiKey!,
                        httpClient: s.GetRequiredService<IHttpClientFactory>().CreateClient(MusicServiceHttpClients.SetlistFmClientName)))
                .AddScoped<ISetlistFmServiceClient, SetlistFmServiceClient>()
                .AddScoped<IBotHandlers, BotHandlers>()
                .AddScoped<IMusicSearcherClient, MusicSearcherClient>();

        if (settings.IsYandexAvailable())
        {
            services.AddScoped<IMusicServiceClient>(s => new YandexServiceClient(settings.YandexToken!));
        }

        // No key: the biography, the article link and the search when MusicBrainz is busy (#100).
        services.AddScoped<IMusicServiceClient>(s => new WikipediaServiceClient(
            new WikimediaApi(s.GetRequiredService<IHttpClientFactory>().CreateClient(MusicServiceHttpClients.WikimediaClientName)),
            s.GetRequiredService<TimeProvider>()));

        if (settings.IsListenBrainzAvailable())
        {
            services.AddScoped<IMusicServiceClient>(s => new ListenBrainzServiceClient(
                s.GetRequiredService<IHttpClientFactory>().CreateClient(MusicServiceHttpClients.ListenBrainzClientName),
                settings.ListenBrainzToken!,
                s.GetRequiredService<TimeProvider>()));
        }

        services.AddHostedService<BotPollingService>();

        return services;
    }
}
