using Microsoft.Extensions.Configuration;
using System;

namespace Etcd.Configuration
{
    public class EtcdConfigurationProvider : ConfigurationProvider, IConfigurationSource, IConfigrationWatcher, IDisposable
    {
        private readonly IConfigrationRepository _configRepository;
        private readonly Action<IConfigurationRoot> _actionOnChange;
        private readonly bool _watch;
        private readonly object _sync = new();
        private bool _loaded;
        private bool _disposed;

        public EtcdConfigurationProvider(IConfigrationRepository configRepository, bool reloadOnChange, Action<IConfigurationRoot> actionOnChange)
        {
            _configRepository = configRepository ?? throw new ArgumentNullException(nameof(configRepository));
            _actionOnChange = actionOnChange;
            _watch = reloadOnChange || actionOnChange != null;
        }

        public override void Load()
        {
            lock (_sync)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                try
                {
                    // WatchRange waits for registration. Subscribe before reading to avoid a gap.
                    if (!_loaded && _watch)
                    {
                        _configRepository.Watch(this);
                    }

                    Data = _configRepository.GetConfig();
                    _loaded = true;
                }
                catch when (!_loaded)
                {
                    // A failed initial load leaves no configuration root to dispose the provider.
                    Dispose();
                    throw;
                }
            }
        }

        public void FireChange()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                Data = _configRepository.GetConfig();
            }

            _actionOnChange?.Invoke(new ConfigurationBuilder().AddInMemoryCollection(Data).Build());
            OnReload();
        }

        public IConfigurationProvider Build(IConfigurationBuilder builder) => this;

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _configRepository.Dispose();
            }
        }
    }
}
