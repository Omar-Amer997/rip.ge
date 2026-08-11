using rip.ge.Messaging;
using rip.ge.MessageProcessor;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.Configure<MessagingOptions>(builder.Configuration.GetSection("Messaging"));
builder.Services.AddHostedService<UserSignedUpWorker>();

await builder.Build().RunAsync();
