using Etcd.Configuration;
using Etcd.Configuration.Console.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System;

using var configuration = new ConfigurationManager();
configuration.SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json");
configuration.AddEtcd(configuration.GetRequiredSection("etcd"), reloadOnChange: true);

using var services = new ServiceCollection()
    .AddSingleton<IConfiguration>(configuration)
    .AddSingleton<ITestService, TestService>()
    .BuildServiceProvider();
var testService = services.GetRequiredService<ITestService>();

// Try /namespace1/:company with the default Json key mode.
while (Console.ReadLine() is { } key && !key.Equals("quit", StringComparison.OrdinalIgnoreCase))
{
    if (key.Length > 0)
    {
        Console.WriteLine(testService.GetConfig(key));
    }
}
