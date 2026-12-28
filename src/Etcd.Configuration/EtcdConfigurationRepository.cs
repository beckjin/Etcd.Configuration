using dotnet_etcd;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace Etcd.Configuration
{
    public class EtcdConfigurationRepository : IConfigrationRepository
    {
        private readonly EtcdOptions _etcdOptions;
        private readonly EtcdClient _etcdClient;
        private readonly X509Certificate2Collection _certificates = new();
        private bool _disposed;

        public EtcdConfigurationRepository(EtcdOptions etcdOptions)
        {
            ArgumentNullException.ThrowIfNull(etcdOptions);
            ArgumentException.ThrowIfNullOrWhiteSpace(etcdOptions.ConnectionString);
            if (etcdOptions.PrefixKeys is not { Count: > 0 })
            {
                throw new ArgumentException("At least one prefix key is required.", nameof(etcdOptions.PrefixKeys));
            }

            if (string.IsNullOrWhiteSpace(etcdOptions.ClientCert) != string.IsNullOrWhiteSpace(etcdOptions.ClientKey))
            {
                throw new ArgumentException("ClientCert and ClientKey must be supplied together.", nameof(etcdOptions));
            }

            _etcdOptions = etcdOptions;
            var endpoints = etcdOptions.ConnectionString.Split(',', StringSplitOptions.TrimEntries);
            var useTls = etcdOptions.PublicRootCa || !string.IsNullOrWhiteSpace(etcdOptions.CaCert)
                || !string.IsNullOrWhiteSpace(etcdOptions.ClientCert)
                || endpoints.Any(endpoint => endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
            var connectionString = string.Join(",", endpoints.Select(WithDefaultPort));

            try
            {
                _etcdClient = useTls
                    ? new EtcdClient(connectionString, configureSslOptions: ConfigureSslOptions)
                    : new EtcdClient(connectionString);

                if (!string.IsNullOrEmpty(etcdOptions.Username) && !string.IsNullOrEmpty(etcdOptions.Password))
                {
                    _etcdClient.SetCredentials(etcdOptions.Username, etcdOptions.Password);
                }
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        private static string WithDefaultPort(string endpoint)
        {
            // dotnet-etcd now uses HTTP(S) default ports for URLs. Keep 2379 for existing configurations.
            if (Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
                && endpoint.TrimEnd('/').Equals($"{uri.Scheme}://{uri.Host}", StringComparison.OrdinalIgnoreCase))
            {
                return $"{uri.Scheme}://{uri.Host}:2379";
            }

            return endpoint;
        }

        private void ConfigureSslOptions(SslClientAuthenticationOptions ssl)
        {
            if (!_etcdOptions.PublicRootCa && !string.IsNullOrWhiteSpace(_etcdOptions.CaCert))
            {
                _certificates.ImportFromPem(_etcdOptions.CaCert);
                if (_certificates.Count == 0)
                {
                    throw new ArgumentException("CaCert must contain a PEM certificate.", nameof(EtcdOptions.CaCert));
                }

                ssl.CertificateChainPolicy = new X509ChainPolicy
                {
                    TrustMode = X509ChainTrustMode.CustomRootTrust,
                    RevocationMode = ssl.CertificateRevocationCheckMode
                };
                ssl.CertificateChainPolicy.CustomTrustStore.AddRange(_certificates);
            }

            if (!string.IsNullOrWhiteSpace(_etcdOptions.ClientCert))
            {
                var client = X509Certificate2.CreateFromPem(_etcdOptions.ClientCert, _etcdOptions.ClientKey);
                _certificates.Add(client);
                ssl.ClientCertificates = new X509CertificateCollection { client };
            }
        }

        public IDictionary<string, string> GetConfig()
        {
            var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var env = _etcdOptions.Env ?? string.Empty;

            foreach (var prefixKey in _etcdOptions.PrefixKeys)
            {
                var fullPrefixKey = env + prefixKey;
                foreach (var item in _etcdClient.GetRange(fullPrefixKey).Kvs)
                {
                    var key = item.Key.ToStringUtf8();
                    var configKey = _etcdOptions.KeyMode switch
                    {
                        EtcdConfigrationKeyMode.Json => $"{prefixKey}:{key[fullPrefixKey.Length..].Replace('/', ':')}",
                        EtcdConfigrationKeyMode.RemovePrefix => key[fullPrefixKey.Length..],
                        _ => key[env.Length..]
                    };
                    data[configKey] = item.Value.ToStringUtf8();
                }
            }

            return data;
        }

        public void Watch(IConfigrationWatcher watcher)
        {
            var keys = _etcdOptions.PrefixKeys.Select(prefix => _etcdOptions.Env + prefix).ToArray();
            _etcdClient.WatchRange(keys, response =>
            {
                if (response.Events.Count > 0)
                {
                    watcher.FireChange();
                }
            });
        }

        protected void Dispose(bool disposing)
        {
            if (!disposing || _disposed)
            {
                return;
            }

            _disposed = true;
            _etcdClient?.Dispose();
            foreach (var certificate in _certificates)
            {
                certificate.Dispose();
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }
    }
}
