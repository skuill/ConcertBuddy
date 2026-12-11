using Microsoft.Extensions.Caching.Memory;
using Telegram.Bot.Types;

namespace ConcertBuddy.ConsoleApp.TelegramBot.Screens;

/// <summary>
/// Who asked for a screen posted to a group (#14). Everyone in a group sees the message and may press its buttons: the
/// one who asked moves it, anyone else gets their own copy, so the screen does not jump between people. Kept in memory
/// for a day after the last tap; after that or a restart nobody owns the message and every tap gets a copy.
/// </summary>
public sealed class ScreenOwners : IDisposable
{
    private const int MaxMessages = 10_000;

    private static readonly TimeSpan Lifetime = TimeSpan.FromDays(1);

    private readonly MemoryCache _owners = new(new MemoryCacheOptions { SizeLimit = MaxMessages });

    public void Set(ScreenMessage message, User owner)
    {
        _owners.Set(message, owner, new MemoryCacheEntryOptions { Size = 1, SlidingExpiration = Lifetime });
    }

    public User? Get(ScreenMessage message)
    {
        return _owners.TryGetValue(message, out User? owner) ? owner : null;
    }

    public bool IsOwner(ScreenMessage message, long userId)
    {
        return Get(message)?.Id == userId;
    }

    public void Dispose()
    {
        _owners.Dispose();
    }
}
