using System;
using System.Collections.Generic;
using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Axicultus.Wpf.Captions;

/// <summary>Read-only browser source. Each browser owns a bounded latest-value queue.</summary>
public sealed class CaptionBroadcastServer : IDisposable
{
    public const string Url = "http://127.0.0.1:17948/";
    private readonly int _port;
    internal string Address { get; private set; } = Url;
    private readonly CaptionSession _session;
    private readonly Lock _sync = new();
    private readonly HashSet<Channel<PublishedCaption>> _clients = [];
    private PublishedCaption _latest;
    private WebApplication? _server;
    private bool _disposed;
    private readonly SemaphoreSlim _start = new(1, 1);
    public CaptionBroadcastServer(CaptionSession session) : this(session, 17948) { }
    internal CaptionBroadcastServer(CaptionSession session, int port)
    {
        _port = port;
        _session = session;
        _latest = session.ForObs;
        _session.PublishedChanged += Publish;
    }

    private void Publish(PublishedCaption _)
    {
        var state = _session.ForObs;
        lock (_sync)
        {
            _latest = state;
            foreach (var client in _clients) client.Writer.TryWrite(state);
        }
    }

    public Task StartAsync() => Task.Run(StartCoreAsync);

    private async Task StartCoreAsync()
    {
        await _start.WaitAsync().ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_server != null) return;
            var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ApplicationName = typeof(CaptionBroadcastServer).Assembly.FullName });
            builder.Configuration.Sources.Clear();
            builder.Logging.ClearProviders();
            builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, _port));
            var app = builder.Build();
            app.UseWebSockets();
            app.MapGet("/", (HttpContext context) =>
            {
                context.Response.Headers.CacheControl = "no-store"; // an updated Axicultus must never be shown an old page
                return Results.Content(Page, "text/html; charset=utf-8");
            });
            app.MapGet("/captions", ServeAsync);
            try { await app.StartAsync().ConfigureAwait(false); }
            catch { await app.DisposeAsync().ConfigureAwait(false); throw; }
            Address = System.Linq.Enumerable.Single(app.Urls).TrimEnd('/') + "/";
            _server = app;
        }
        finally { _start.Release(); }
    }

    private async Task ServeAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest ||
            (context.Request.Headers.Origin.Count > 0 && context.Request.Headers.Origin.ToString() != $"http://127.0.0.1:{context.Connection.LocalPort}"))
        { context.Response.StatusCode = 400; return; }
        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var client = Channel.CreateBounded<PublishedCaption>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest });
        lock (_sync)
        {
            if (_disposed) return;
            _clients.Add(client);
            client.Writer.TryWrite(_latest);
        }
        using var end = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        var reader = WatchCloseAsync(socket, end);
        try
        {
            await foreach (var value in client.Reader.ReadAllAsync(end.Token))
                await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(value).AsMemory(), WebSocketMessageType.Text, true, end.Token);
        }
        catch (OperationCanceledException) { }
        catch (WebSocketException) { }
        finally
        {
            lock (_sync) _clients.Remove(client);
            end.Cancel();
            socket.Abort();
            await reader;
        }
    }

    private static async Task WatchCloseAsync(WebSocket socket, CancellationTokenSource end)
    {
        try { await socket.ReceiveAsync(new byte[128].AsMemory(), end.Token); }
        catch (Exception error) when (error is WebSocketException or OperationCanceledException) { }
        finally { end.Cancel(); }
    }

    public void Dispose()
    {
        _start.Wait();
        try
        {
            if (_disposed) return;
            _session.PublishedChanged -= Publish;
            lock (_sync)
            {
                _disposed = true;
                foreach (var client in _clients) client.Writer.TryComplete();
            }
            _server?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        finally { _start.Release(); }
    }

    internal const string Page = """
        <!doctype html><html lang="ko"><meta charset="utf-8"><style>
        html,body{margin:0;height:100%;overflow:hidden;background:transparent}
        body{display:flex;flex-direction:column;align-items:center;justify-content:flex-end}
        /* Caption area of 1-3 lines at the chosen text size (same as the camera screen); fit() sets it and shrinks long text to it; over 100 % the text is so many times as large and the area grows. */
        #caption{box-sizing:border-box;width:88%;height:calc(19.2vh + 1.5vh);margin-bottom:5vh;padding:.75vh 2.75vh;border-radius:2vh;
          background:#101010cf;display:flex;align-items:center;justify-content:center}
        #caption.plain{background:transparent;text-shadow:0 0 .12em #000,0 0 .12em #000,.05em .05em .1em #000}
        #caption.empty{display:none}
        /* A line breaks between words, not inside a Korean word (keep-all); only a word longer than the line is split. */
        #text{width:100%;color:white;text-align:center;font:600 5vh/1.28 'Malgun Gothic',sans-serif;white-space:pre-wrap;word-break:keep-all;overflow-wrap:break-word}
        #score{display:none;max-width:92%;max-height:42vh;margin-bottom:4vh;border-radius:.3em}</style>
        <img id="score" alt=""><div id="caption" class="empty"><div id="text"></div></div><script>
        const caption=document.getElementById('caption'),text=document.getElementById('text'),score=document.getElementById('score');
        let lines=3,size=1,most=.9;
        function shrink(s,least,room){text.style.fontSize=s+'px';while(text.offsetHeight>room+.5&&s>least){s*=.94;text.style.fontSize=s+'px'}return s}
        function fit(){let base=innerHeight*.05*Math.min(1,size),pad;
          const frame=()=>{pad=base*.15;caption.style.padding=pad+'px '+base*.55+'px'};
          frame();const s=shrink(base,base*.35,base*1.28*lines);
          if(size>1){base*=size;frame();shrink(s*size,s,innerHeight*most-2*pad)}
          caption.style.height=(Math.max(base*1.28*lines,text.offsetHeight)+2*pad)+'px'}
        function show(c){text.textContent=c.Text;text.style.color=c.Color;caption.className=(c.Text?'':'empty ')+(c.Box?'':'plain');
          caption.style.background=c.Box&&c.Back||'';
          lines=Math.min(3,Math.max(1,c.Lines||3));size=(c.Size||100)/100;most=.9-(c.Image?c.ScoreHeight||.22:0);
          score.style.background=c.ScoreBox&&c.Back||'';
          if(c.Image){score.src=c.Image;score.style.display='block';score.style.marginBottom=c.Text?'1vh':'4vh';score.style.maxHeight=(100*(c.ScoreHeight||.22))+'vh'}
          else{score.removeAttribute('src');score.style.display='none'}
          if(c.Text)fit()}
        addEventListener('resize',fit);
        /* After a lost connection (Axicultus restarted, maybe updated) reload once it is back, so OBS runs the new page. */
        let lost=false;
        function connect(){const ws=new WebSocket('ws://'+location.host+'/captions');
          ws.onopen=()=>{if(lost)location.reload()};
          ws.onmessage=e=>show(JSON.parse(e.data));
          ws.onclose=()=>{lost=true;show({Text:'',Color:'#FFFFFF',Box:true});setTimeout(connect,1000)};
          ws.onerror=()=>ws.close()}connect();</script></html>
        """;
}
