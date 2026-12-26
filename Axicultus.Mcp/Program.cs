using Axicultus.Mcp;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Standard output carries only MCP messages: every log line goes to standard error.
if (args is [PowerPointHost.HelperArgument]) return PowerPointHost.Helper(); // the server's PowerPoint helper on its private desktop
string folder, app;
bool given;
try
{
    (string? named, app) = DataRoot.Arguments(args);
    given = named is not null;
    folder = DataRoot.Resolve(args);
}
catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException)
{
    Console.Error.WriteLine($"Axicultus.Mcp: {ex.Message}");
    return 2;
}
if (!Directory.Exists(folder))
{
    Console.Error.WriteLine($"Axicultus.Mcp: the working folder {folder}{(given ? "" : $" of {app}")} does not exist. Give one with --data-root <folder>, or name the app with --app <{DataRoot.WinForms}|{DataRoot.Wpf}>.");
    return 2;
}

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { Args = [], ContentRootPath = AppContext.BaseDirectory });
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options => options.LogToStandardErrorThreshold = LogLevel.Trace);
var root = new DataRoot(folder, machineSettings: !given, app);
builder.Services.AddSingleton(root);
builder.Services.AddSingleton<JobStore>();
builder.Services.AddSingleton(services => new PowerPointHost(services.GetRequiredService<DataRoot>()));
builder.Services.AddSingleton<IShrinkRefit, PowerPointRefit>();
builder.Services.AddSingleton<LookMemory>(); // the previous random look, for the server's life (ScoreTools is made per call)
// Claude reads this with the tools: a PC with both apps has a server for each, and their working folders can differ.
string serves = given ? $"the working folder {folder} (given with --data-root)" : $"the working folder of {app}: {folder}";
var mcp = builder.Services.AddMcpServer(options => options.ServerInstructions =
        $"This server reads and changes the service lists in {serves}. {DataRoot.WinForms} and {DataRoot.Wpf} are two apps, each with its own " +
        "working folder; when another server is connected for the other app, use the one of the app the operator names." +
        (given ? "" : " service_list_save saves a list in both apps at once: when its answer has otherApp.saved true, do not save the list again through the other server. " +
        "When it is false, tell the operator, with the reason given; the other app's list is saved in another way only when the operator says so."))
    .WithStdioServerTransport().WithTools<ReadTools>(ReadTools.Json).WithTools<WriteTools>(ReadTools.Json).WithTools<RenderTools>(ReadTools.Json).WithTools<ScoreTools>(ReadTools.Json).WithTools<WebTools>(ReadTools.Json);
if (root.DesignToolsOn()) mcp.WithTools<DesignTools>(ReadTools.Json); // off until their review is done (a122, task 4.4)
Console.Error.WriteLine($"Axicultus.Mcp: working folder {folder}{(given ? "" : $" ({app})")}");
var host = builder.Build();
var powerPoint = host.Services.GetRequiredService<PowerPointHost>();
await host.RunAsync(); // (disposes the services)
powerPoint.WaitIdle(TimeSpan.FromSeconds(90)); // a PowerPoint the server started has ended before the server does
return 0;
