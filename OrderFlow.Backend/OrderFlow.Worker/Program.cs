
using OrderFlow.Infrastructure;
using OrderFlow.Worker.Consumers;
using OrderFlow.Worker.HostedServices;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddSingleton<OrderCreatedConsumer>();

builder.Services.AddHostedService<OrderConsumerBackgroundService>();

var host = builder.Build();

await host.RunAsync();
