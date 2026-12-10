using Microsoft.Extensions.Configuration;

namespace MusicSearcher.ContractTests;

/// <summary>
/// Keys of the real services for the contract tests.
/// Keys come from user secrets or from the environment variable CONCERTBUDDY_ListenBrainzToken.
/// </summary>
internal static class ContractTestContext
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder()
        .AddUserSecrets(typeof(ContractTestContext).Assembly, optional: true)
        .AddEnvironmentVariables("CONCERTBUDDY_")
        .Build();

    public static string? ListenBrainzToken => Configuration["ListenBrainzToken"];
}
