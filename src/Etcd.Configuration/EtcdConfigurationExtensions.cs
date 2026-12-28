using Microsoft.Extensions.Configuration;
using System;

namespace Etcd.Configuration
{
    public static class EtcdConfigurationExtensions
    {
        public static IConfigurationBuilder AddEtcd(this IConfigurationBuilder builder, IConfiguration etcdConfiguration, bool reloadOnChange = false, Action<IConfigurationRoot> actionOnChange = null)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentNullException.ThrowIfNull(etcdConfiguration);

            var options = etcdConfiguration.Get<EtcdOptions>()
                ?? throw new ArgumentException("The etcd configuration section is missing or empty.", nameof(etcdConfiguration));
            return builder.Add(new EtcdConfigurationSource(options, reloadOnChange, actionOnChange));
        }

        // Each configuration root owns its own client and watches, even when the builder is reused.
        private sealed class EtcdConfigurationSource(EtcdOptions options, bool reloadOnChange,
            Action<IConfigurationRoot> actionOnChange) : IConfigurationSource
        {
            public IConfigurationProvider Build(IConfigurationBuilder builder) =>
                new EtcdConfigurationProvider(new EtcdConfigurationRepository(options), reloadOnChange, actionOnChange);
        }
    }
}
