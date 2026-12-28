using Microsoft.Extensions.Configuration;
using System;
using System.Collections.Generic;
using Xunit;

namespace Etcd.Configuration.Tests;

public class EtcdConfigurationProviderTests
{
    [Fact]
    public void LoadingWithoutReloadDoesNotWatch()
    {
        var repository = new TestRepository();
        using var provider = new EtcdConfigurationProvider(repository, false, null);

        provider.Load();

        Assert.True(provider.TryGet("key", out var value));
        Assert.Equal("before", value);
        Assert.Null(repository.Watcher);
    }

    [Fact]
    public void CallbackAloneEnablesWatchingAndSeesTheUpdatedConfiguration()
    {
        var repository = new TestRepository();
        string snapshot = null;
        using var provider = new EtcdConfigurationProvider(repository, false, config => snapshot = config["key"]);
        provider.Load();
        provider.Load();
        var token = provider.GetReloadToken();

        repository.Value = "after";
        repository.Watcher.FireChange();

        Assert.Equal(1, repository.Watches);
        Assert.Equal("after", snapshot);
        Assert.True(token.HasChanged);
        Assert.True(provider.TryGet("key", out var value));
        Assert.Equal("after", value);
    }

    [Fact]
    public void DisposingTheRootReleasesTheRepositoryAndIgnoresQueuedChanges()
    {
        var repository = new TestRepository();
        var provider = new EtcdConfigurationProvider(repository, true, null);
        var root = new ConfigurationBuilder().Add(provider).Build();
        var token = root.GetReloadToken();

        ((IDisposable)root).Dispose();
        repository.Watcher.FireChange();
        provider.Dispose();

        Assert.Equal(1, repository.Disposals);
        Assert.False(token.HasChanged);
    }

    [Fact]
    public void FailedInitialLoadReleasesTheWatch()
    {
        var repository = new TestRepository { FailLoad = true };
        using var provider = new EtcdConfigurationProvider(repository, true, null);

        Assert.Throws<InvalidOperationException>(provider.Load);

        Assert.Equal(1, repository.Disposals);
    }

    [Fact]
    public void EmptyEtcdSectionReportsAConfigurationError()
    {
        using var configuration = new ConfigurationManager();
        Assert.Throws<ArgumentException>(() => configuration.AddEtcd(configuration.GetSection("etcd")));
    }

    [Fact]
    public void ClientCertificateRequiresItsKey()
    {
        var options = new EtcdOptions
        {
            ConnectionString = "https://localhost:2379",
            PrefixKeys = ["/app/"],
            ClientCert = "certificate"
        };
        Assert.Throws<ArgumentException>(() => new EtcdConfigurationRepository(options));
    }

    private sealed class TestRepository : IConfigrationRepository
    {
        public string Value { get; set; } = "before";
        public bool FailLoad { get; init; }
        public IConfigrationWatcher Watcher { get; private set; }
        public int Watches { get; private set; }
        public int Disposals { get; private set; }

        public IDictionary<string, string> GetConfig() => FailLoad
            ? throw new InvalidOperationException()
            : new Dictionary<string, string> { ["key"] = Value };

        public void Watch(IConfigrationWatcher watcher)
        {
            Watcher = watcher;
            Watches++;
        }

        public void Dispose() => Disposals++;
    }
}
