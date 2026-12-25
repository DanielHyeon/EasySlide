using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Axicultus.Mcp.Tests;

/// <summary>
/// A small HTTP/1.1 server on 127.0.0.1 for the download tests (never the internet). Each request's path is handed to the
/// test, which writes the raw response; every request's head (request line and headers) is kept.
/// </summary>
public sealed class LocalHttp : IDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Func<string, Stream, Task> respond;

    public ConcurrentQueue<string> Heads { get; } = new();
    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public string Url(string path) => $"http://127.0.0.1:{Port}{path}";

    public LocalHttp(Func<string, Stream, Task> respond)
    {
        this.respond = respond;
        listener.Start();
        _ = AcceptAsync();
    }

    private async Task AcceptAsync()
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(stop.Token); }
            catch (Exception) { return; }
            _ = ServeAsync(client);
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var head = new StringBuilder();
                var one = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await stream.ReadAsync(one, stop.Token) == 1)
                    head.Append((char)one[0]);
                Heads.Enqueue(head.ToString());
                string path = head.ToString().Split(' ') is [_, var p, ..] ? p : "/";
                await respond(path, stream);
                await stream.FlushAsync();
            }
            catch (Exception) { } // the client went away (a refused download stops reading)
        }
    }

    public static Task Send(Stream stream, string text) => stream.WriteAsync(Encoding.ASCII.GetBytes(text)).AsTask();

    public static async Task File(Stream stream, byte[] body, string extraHeaders = "")
    {
        await Send(stream, $"HTTP/1.1 200 OK\r\nContent-Length: {body.Length}\r\nConnection: close\r\n{extraHeaders}\r\n");
        await stream.WriteAsync(body);
    }

    public static Task Redirect(Stream stream, string location, string extraHeaders = "") =>
        Send(stream, $"HTTP/1.1 302 Found\r\nLocation: {location}\r\nContent-Length: 0\r\nConnection: close\r\n{extraHeaders}\r\n");

    /// <summary>A body of <paramref name="length"/> zero bytes in chunks, without Content-Length.</summary>
    public static async Task Chunked(Stream stream, long length)
    {
        await Send(stream, "HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n");
        var chunk = new byte[1 << 20];
        for (long sent = 0; sent < length;)
        {
            int n = (int)Math.Min(chunk.Length, length - sent);
            await Send(stream, n.ToString("x") + "\r\n");
            await stream.WriteAsync(chunk.AsMemory(0, n));
            await Send(stream, "\r\n");
            sent += n;
        }
        await Send(stream, "0\r\n\r\n");
    }

    public void Dispose()
    {
        stop.Cancel();
        listener.Stop();
        listener.Dispose();
        stop.Dispose();
    }
}

/// <summary>Hand-built packages for the file check: a clean deck from <see cref="TestDecks"/>, changed entry by entry.</summary>
public static class TestPackages
{
    public static byte[] Clean()
    {
        using var folder = new TempFolder();
        return System.IO.File.ReadAllBytes(TestDecks.Sermon(folder));
    }

    public static byte[] Change(Action<ZipArchive> change) => Change(Clean(), change);

    public static byte[] Change(byte[] deck, Action<ZipArchive> change)
    {
        var stream = new MemoryStream();
        stream.Write(deck);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true)) change(zip);
        return stream.ToArray();
    }

    public static string Read(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    /// <summary>The XML of all parts whose name begins so, one after another.</summary>
    public static string ReadAll(byte[] deck, string start)
    {
        using var zip = new ZipArchive(new MemoryStream(deck));
        return string.Concat(zip.Entries.Where(e => e.FullName.StartsWith(start, StringComparison.Ordinal) && e.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(e => Read(zip, e.FullName)));
    }

    public static void Put(ZipArchive zip, string name, string text) => Put(zip, name, Encoding.UTF8.GetBytes(text));

    public static void Put(ZipArchive zip, string name, byte[] bytes)
    {
        zip.GetEntry(name)?.Delete();
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(bytes);
    }

    /// <summary>The first slide's relationships part.</summary>
    public static string SlideRels(ZipArchive zip) => zip.Entries.Select(e => e.FullName).Where(n => n.StartsWith("ppt/slides/_rels/", StringComparison.Ordinal)).Order().First();

    public static void AddRelationship(ZipArchive zip, string part, string type, string target, bool external)
    {
        string rels = Read(zip, part).Replace("</Relationships>",
            $"""<Relationship Id="rIdAdded" Type="{type}" Target="{target}"{(external ? " TargetMode=\"External\"" : "")}/></Relationships>""", StringComparison.Ordinal);
        Put(zip, part, rels);
    }

    public static void ReplaceInContentTypes(ZipArchive zip, string from, string to) =>
        Put(zip, "[Content_Types].xml", Read(zip, "[Content_Types].xml").Replace(from, to, StringComparison.Ordinal));

    public const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
}
