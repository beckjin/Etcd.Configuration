# Etcd.Configuration

Load etcd v3 keys into .NET configuration and optionally reload them when keys change.
The [NuGet package](https://www.nuget.org/packages/Etcd.Configuration/) includes separate
`net8.0` and `net10.0` assemblies.

```sh
dotnet add package Etcd.Configuration
```

## Upgrading from 1.x

Version 2.0 drops .NET Standard 2.0. The `AddEtcd` signature, configuration section
and numeric key modes are unchanged. The new client, `dotnet-etcd` 10.0.0, requires
`Microsoft.Extensions.DependencyInjection` 10.0.14 or later on both targets. If your
application pins an older version of that package, update the reference as well.

## Configuration

Add an `etcd` section to `appsettings.json`. Both samples use a local etcd server.

```json
{
  "etcd": {
    "connectionString": "http://localhost:2379",
    "env": "",
    "prefixKeys": ["/namespace1/", "/namespace2/"],
    "keyMode": 1
  }
}
```

The provider reads each prefix with `env` prepended. For example, with `env` set to
`/dev` and prefix `/namespace1/`, the etcd key `/dev/namespace1/db/host` maps as follows.

| Key mode | Configuration key |
| --- | --- |
| `0` · Default | `/namespace1/db/host` |
| `1` · Json (default) | `/namespace1/:db:host` |
| `2` · RemovePrefix | `db/host` |

Keys are case-insensitive. If two prefixes map to the same configuration key, the
later prefix wins.

For authentication, supply `username` and `password` together. Use an `https://`
endpoint for TLS. Supply `caCert` for a private CA, or set `publicRootCa` to `true`
to use the system trust store. For mutual TLS, also set `clientCert` and `clientKey`.
Certificate and key fields take PEM text. Supply credentials and private keys through
a secret provider and keep them out of source control.

## ASP.NET Core

```csharp
using Etcd.Configuration;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEtcd(builder.Configuration.GetRequiredSection("etcd"), reloadOnChange: true);

var app = builder.Build();
app.MapGet("/company", (IConfiguration config) => config["/namespace1/:company"]);
app.Run();
```

The [API sample](https://github.com/beckjin/Etcd.Configuration/tree/master/samples/Etcd.Configuration.API)
binds `/namespace1/` to options and reads them through `IOptionsSnapshot<T>` on each request.

## Console application

Install `Microsoft.Extensions.Configuration.Json` for your target framework and copy
`appsettings.json` to the output directory as in the
[console sample](https://github.com/beckjin/Etcd.Configuration/tree/master/samples/Etcd.Configuration.Console).

```csharp
using Etcd.Configuration;
using Microsoft.Extensions.Configuration;

using var config = new ConfigurationManager();
config.SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json");
config.AddEtcd(config.GetRequiredSection("etcd"), reloadOnChange: true);
Console.WriteLine(config["/namespace1/:company"]);
```

By default, `AddEtcd` loads once. Setting `reloadOnChange: true` or passing an
`actionOnChange` callback enables watching. The callback receives a snapshot of
the updated etcd values. Disposing the configuration root closes the watches and client.

## Build and test

Use the .NET 10 SDK and install the .NET 8 runtime to run both test targets.
The Release build creates the NuGet and symbol packages in
`src/Etcd.Configuration/bin/Release/`.

```sh
dotnet build -c Release
dotnet test -c Release --no-build
```

Integration tests run when `ETCD_TEST_ENDPOINT` points to a disposable, unauthenticated
etcd server. They write to unique prefixes and clean them up. The command below runs
the two frameworks in sequence against the same server, as in CI.

```sh
ETCD_TEST_ENDPOINT=http://127.0.0.1:2379 dotnet test -c Release --no-build --max-parallel-test-modules 1
etcdctl put /namespace1/company "Example"
dotnet run --project samples/Etcd.Configuration.Console -f net8.0
# Enter /namespace1/:company, then quit.
dotnet run --project samples/Etcd.Configuration.API -f net10.0
# GET /WeatherForecast on the address printed at startup.
```

Both samples support either target framework. Install the corresponding ASP.NET Core
runtime when running the API sample.

## Publishing

To publish a new version, update `Version` in `src/Etcd.Configuration/Etcd.Configuration.csproj`
and merge the change into `master`. The
[Publish NuGet workflow](https://github.com/beckjin/Etcd.Configuration/actions/workflows/publish-nuget.yml)
builds and tests both targets before publishing the package and its symbols.
Pull requests only build and test. A manual run on `master` can retry a release.
NuGet skips package versions that already exist.

The `nuget` GitHub environment allows deployments from `master` only. Its
`NUGET_USER` variable holds the NuGet profile name. The
[Trusted Publishing policy](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)
must match this repository, `publish-nuget.yml`, and the `nuget` environment.
Limit the policy to new versions of `Etcd.Configuration`.
