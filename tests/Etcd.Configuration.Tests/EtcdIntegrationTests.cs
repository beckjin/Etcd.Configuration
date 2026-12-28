using dotnet_etcd;
using Microsoft.Extensions.Configuration;
using System;
using System.Threading.Tasks;
using Xunit;

namespace Etcd.Configuration.Tests;

public class EtcdIntegrationTests
{
    private const string SkipReason = "Set ETCD_TEST_ENDPOINT to run against a test etcd instance.";
    private static string Endpoint => Environment.GetEnvironmentVariable("ETCD_TEST_ENDPOINT");
    public static bool HasEndpoint => !string.IsNullOrWhiteSpace(Endpoint);

    [Fact(Skip = SkipReason, SkipUnless = nameof(HasEndpoint))]
    public void DisposingOneRootDoesNotBreakAnotherBuiltFromTheSameBuilder()
    {
        using var settings = new ConfigurationManager
        {
            ["connectionString"] = Endpoint,
            ["prefixKeys:0"] = $"/test-{Guid.NewGuid():N}/"
        };
        var builder = new ConfigurationBuilder().AddEtcd(settings);
        using var root = (ConfigurationRoot)builder.Build();
        using (var other = (ConfigurationRoot)builder.Build())
        {
            Assert.NotSame(Assert.Single(root.Providers), Assert.Single(other.Providers));
        }

        root.Reload();
    }

    [Theory(Skip = SkipReason, SkipUnless = nameof(HasEndpoint))]
    [InlineData(EtcdConfigrationKeyMode.Default)]
    [InlineData(EtcdConfigrationKeyMode.Json)]
    [InlineData(EtcdConfigrationKeyMode.RemovePrefix)]
    public void OnlyTheLeadingPrefixIsRemoved(EtcdConfigrationKeyMode mode)
    {
        var prefix = $"/test-{Guid.NewGuid():N}/";
        var key = $"{prefix}nested{prefix}name";
        var expected = mode switch
        {
            EtcdConfigrationKeyMode.Default => key,
            EtcdConfigrationKeyMode.Json => $"{prefix}:nested:{prefix.Trim('/')}:name",
            _ => $"nested{prefix}name"
        };
        using var client = new EtcdClient(Endpoint);
        using var repository = new EtcdConfigurationRepository(new EtcdOptions
        {
            ConnectionString = Endpoint,
            PrefixKeys = [prefix],
            KeyMode = mode
        });
        var cancellation = TestContext.Current.CancellationToken;
        client.Put(key, "value", cancellationToken: cancellation);
        try
        {
            var data = repository.GetConfig();
            Assert.Single(data);
            Assert.Equal("value", data[expected.ToUpperInvariant()]);
        }
        finally
        {
            client.Delete(key, cancellationToken: cancellation);
        }
    }

    [Fact(Skip = SkipReason, SkipUnless = nameof(HasEndpoint))]
    public async Task WatchesBothPrefixesAndReloadsUpdatesAndDeletes()
    {
        var env = $"/test-{Guid.NewGuid():N}";
        var cancellation = TestContext.Current.CancellationToken;
        using var client = new EtcdClient(Endpoint);
        await client.PutAsync($"{env}/app/name", "before", cancellationToken: cancellation);
        try
        {
            using var config = new ConfigurationManager
            {
                ["etcd:connectionString"] = Endpoint,
                ["etcd:env"] = env,
                ["etcd:prefixKeys:0"] = "/app/",
                ["etcd:prefixKeys:1"] = "/db/"
            };
            config.AddEtcd(config.GetSection("etcd"), reloadOnChange: true);
            Assert.Equal("before", config["/app/:name"]);

            var changed = NextReload(config);
            await client.PutAsync($"{env}/db/connection/host", "localhost", cancellationToken: cancellation);
            await changed.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
            Assert.Equal("localhost", config["/db/:connection:host"]);

            changed = NextReload(config);
            await client.DeleteAsync($"{env}/app/name", cancellationToken: cancellation);
            await changed.WaitAsync(TimeSpan.FromSeconds(10), cancellation);
            Assert.Null(config["/app/:name"]);
        }
        finally
        {
            client.DeleteRange($"{env}/", cancellationToken: cancellation);
        }
    }

    private static Task NextReload(IConfiguration config)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        config.GetReloadToken().RegisterChangeCallback(_ => changed.TrySetResult(), null);
        return changed.Task;
    }
}
