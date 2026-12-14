using Axicultus.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Standard output carries only MCP messages: every log line goes to standard error.
string folder;
bool given;
try
{
    given = DataRoot.DataRootArgument(args) is not null;
    folder = DataRoot.Resolve(args);
}
catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
{
    Console.Error.WriteLine($"Axicultus.Mcp: {ex.Message}");
    return 2;
}
if (!Directory.Exists(folder))
{
    Console.Error.WriteLine($"Axicultus.Mcp: the working folder {folder} does not exist. Give one with --data-root <folder>.");
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], ContentRootPath = AppContext.BaseDirectory });
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services.AddSingleton(new DataRoot(folder, machineSettings: !given));
builder.Services.AddSingleton<JobStore>();
builder.Services.AddSingleton<IShrinkRefit, ShrinkRefitUnavailable>();
builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<ReadTools>(ReadTools.Json).WithTools<WriteTools>(ReadTools.Json);
Console.Error.WriteLine($"Axicultus.Mcp: working folder {folder}");
await builder.Build().RunAsync();
return 0;
