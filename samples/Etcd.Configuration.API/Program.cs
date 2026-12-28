using Etcd.Configuration;
using Etcd.Configuration.API.ConfigOptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEtcd(builder.Configuration.GetRequiredSection("etcd"), reloadOnChange: true);
builder.Services.Configure<Namespace1Options>(builder.Configuration.GetSection("/namespace1/"));
builder.Services.AddControllers();

var app = builder.Build();
app.UseAuthorization();
app.MapControllers();
app.Run();
