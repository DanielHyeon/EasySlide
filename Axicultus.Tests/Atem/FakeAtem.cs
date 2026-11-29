using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Wpf.Tests.Atem;

/// <summary>
/// A switcher on loopback speaking the ATEM UDP protocol the way the real one was recorded: a hello (payload 0x01)
/// answered with the hello's session and 0x02, the handshake acknowledged with that session, then reliable packets under
/// the switcher's own session, which every later packet from the client must carry; a disconnect (0x04) is answered
/// with 0x05. Commands are applied in packet order, and what the client has not acknowledged is sent again.
/// </summary>
internal sealed class FakeAtem : IDisposable
{
    private const int AckRequest = 0x01, NewSessionId = 0x02, RetransmitRequest = 0x08, AckReply = 0x10;
    private const int MaxPacketId = 1 << 15;
    private const int SioUdpConnReset = unchecked((int)0x9800000C);

    private enum Phase { Idle, AwaitHandshakeAck, Established }

    private readonly object _gate = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Timer _keepAlive;
    private readonly byte[][]? _replay;
    private readonly List<(int Session, int Id)> _acks = [];
    private readonly List<(string Name, byte[] Body)> _commands = [];
    private readonly List<int> _clientIds = [];
    private readonly List<int> _disconnects = [];
    private readonly Dictionary<int, byte[]> _unacked = [];
    private Socket _socket;
    private Phase _phase;
    private IPEndPoint? _client;
    private byte[]? _held, _helloAnswer;
    private int _helloSession, _session, _sessions, _nextId, _lastClientId = -1;
    private int _received, _hellos;

    /// <param name="replay">Recorded datagrams: the hello's answer, then the connect dump (session bytes of the answer are patched).</param>
    /// <param name="reopenable">
    /// For <see cref="GoAway"/>/<see cref="ComeBack"/>: a port picked outside Windows' dynamic range (49152-65535), so no
    /// other program's ephemeral socket takes it while it is closed.
    /// </param>
    public FakeAtem(byte[][]? replay = null, int keepAliveMs = 50, bool reopenable = false)
    {
        _replay = replay;
        _socket = reopenable ? OpenOutsideDynamicRange() : Open(0);
        Port = ((IPEndPoint)_socket.LocalEndPoint!).Port;
        var socket = _socket;
        _ = Task.Run(() => Receive(socket));
        _keepAlive = new Timer(_ => KeepAlive(), null, keepAliveMs, keepAliveMs);
    }

    public int Port { get; }

    /// <summary>Receives (and counts) but never answers or sends.</summary>
    public bool Silent { get; set; }

    /// <summary>Counts hellos but does not answer them.</summary>
    public bool IgnoreHellos { get; set; }

    /// <summary>Answers a hello with this first payload byte instead of 0x02 (accepted).</summary>
    public byte? HelloAnswer { get; set; }

    /// <summary>Handshake acknowledgements from the client to throw away; the hello answer is sent again until one arrives.</summary>
    public int DropHandshakeAcks { get; set; }

    /// <summary>Reliable datagrams from the client to throw away before applying any.</summary>
    public int DropFromClient { get; set; }

    /// <summary>Reliable packets to the client to lose (they stay unacknowledged, so they are sent again).</summary>
    public int DropToClient { get; set; }

    /// <summary>Sends the next reliable packet to the client after the one that follows it.</summary>
    public bool ReorderNext { get; set; }

    /// <summary>Sends every reliable packet to the client twice.</summary>
    public bool DuplicateToClient { get; set; }

    /// <summary>Sends unacknowledged packets again with each keep-alive, as the switcher does.</summary>
    public bool Retransmit { get; set; } = true;

    /// <summary>Applies the client's commands but holds their acknowledgements until <see cref="ReleaseAcks"/>.</summary>
    public bool HoldAcks { get; set; }

    /// <summary>Answers a program change with PrgI, as the switcher does.</summary>
    public bool EchoProgram { get; set; } = true;

    /// <summary>Leaves InCm out of the connect dump (until <see cref="SendInitComplete"/>).</summary>
    public bool WithholdInCm { get; set; }

    /// <summary>Leaves PrgI out of the connect dump.</summary>
    public bool DumpWithoutPrgI { get; set; }

    /// <summary>The packet id of the hello's answer; the switcher's reliable packets follow it.</summary>
    public int HandshakePacketId { get; set; }

    public int Program { get; set; } = 1;

    /// <summary>Every datagram that reached the fake, answered or not.</summary>
    public int Received => Volatile.Read(ref _received);

    public int Hellos => Volatile.Read(ref _hellos);

    public int Session { get { lock (_gate) return _session; } }

    public int HelloSession { get { lock (_gate) return _helloSession; } }

    /// <summary>The client's acknowledgements: the session they carried and the id they acknowledged.</summary>
    public (int Session, int Id)[] Acks { get { lock (_gate) return [.. _acks]; } }

    /// <summary>The commands the fake applied, as name and body.</summary>
    public (string Name, byte[] Body)[] Commands { get { lock (_gate) return [.. _commands]; } }

    /// <summary>The packet ids of the client's reliable packets, dropped ones included.</summary>
    public int[] ClientIds { get { lock (_gate) return [.. _clientIds]; } }

    /// <summary>The sessions the client's disconnect packets carried.</summary>
    public int[] Disconnects { get { lock (_gate) return [.. _disconnects]; } }

    public int LastSentId { get { lock (_gate) return (_nextId + MaxPacketId - 1) % MaxPacketId; } }

    /// <summary>The id the next reliable packet will carry.</summary>
    public int NextId { get { lock (_gate) return _nextId; } }

    public void SetProgram(int input)
    {
        lock (_gate)
        {
            Program = input;
            SendReliable(PrgI());
        }
    }

    /// <summary>Sends <paramref name="payload"/> (commands, maybe malformed) as one reliable packet.</summary>
    public void SendCommands(byte[] payload) { lock (_gate) SendReliable(payload); }

    public void SendProgramState() { lock (_gate) SendReliable(PrgI()); }

    public void SendInitComplete() { lock (_gate) SendReliable(InCm()); }

    /// <summary>Sends <paramref name="datagram"/> to the client as it is, outside the packet bookkeeping.</summary>
    public void SendRaw(byte[] datagram) { lock (_gate) Send(datagram); }

    /// <summary>A reliable datagram as the fake would send it next (its id, its session), without sending it.</summary>
    public byte[] NextReliable(byte[] payload)
    {
        lock (_gate)
        {
            var datagram = Header(AckRequest, 12 + payload.Length, _session, 0, _nextId);
            payload.CopyTo(datagram, 12);
            return datagram;
        }
    }

    public void ReleaseAcks()
    {
        lock (_gate)
        {
            HoldAcks = false;
            if (_lastClientId >= 0) Send(Header(AckReply, 12, _session, _lastClientId, 0));
        }
    }

    /// <summary>Asks the client to send its packets again from <paramref name="fromId"/>.</summary>
    public void RequestRetransmit(int fromId)
    {
        lock (_gate)
        {
            var datagram = Header(RetransmitRequest, 12, _session, 0, 0);
            BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(6), (ushort)fromId);
            Send(datagram);
        }
    }

    /// <summary>A reboot: the client is forgotten and its packets are ignored until it says hello again.</summary>
    public void RestartSession() { lock (_gate) _phase = Phase.Idle; }

    /// <summary>Closes the port: the client's datagrams now get ICMP "port unreachable".</summary>
    public void GoAway() { lock (_gate) _socket.Dispose(); }

    /// <summary>Opens the same port again, keeping the session.</summary>
    public void ComeBack()
    {
        lock (_gate)
        {
            try { _socket = Open(Port); }
            catch (SocketException e) { throw new InvalidOperationException($"port {Port} was taken while closed", e); }
            var socket = _socket;
            _ = Task.Run(() => Receive(socket));
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _keepAlive.Dispose();
        lock (_gate) _socket.Dispose();
    }

    internal static byte[] Command(string name, params byte[] body)
    {
        var command = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16BigEndian(command, (ushort)command.Length);
        Encoding.ASCII.GetBytes(name).CopyTo(command, 4);
        body.CopyTo(command, 8);
        return command;
    }

    internal static byte[] Header(int flags, int length, int session, int ack, int id)
    {
        var header = new byte[length];
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)((flags << 11) | length));
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)session);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)ack);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10), (ushort)id);
        return header;
    }

    private static Socket Open(int port)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
            socket.Bind(new IPEndPoint(IPAddress.Loopback, port));
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static Socket OpenOutsideDynamicRange()
    {
        for (int tries = 0; ; tries++)
        {
            try { return Open(Random.Shared.Next(20000, 45000)); }
            catch (SocketException) when (tries < 100) { } // taken or reserved: another one
        }
    }

    private byte[] PrgI()
    {
        var body = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(body.AsSpan(2), (ushort)Program);
        return Command("PrgI", body);
    }

    private static byte[] InCm() => Command("InCm", 0x01, 0x20, 0x33, 0x02);

    private async Task Receive(Socket socket)
    {
        var buffer = new byte[2048];
        while (!_stop.IsCancellationRequested)
        {
            SocketReceiveFromResult result;
            try { result = await socket.ReceiveFromAsync(buffer, SocketFlags.None, new IPEndPoint(IPAddress.Any, 0), _stop.Token); }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { continue; }
            catch (Exception) { return; }
            Interlocked.Increment(ref _received);
            lock (_gate) if (!Silent) Handle(buffer.AsSpan(0, result.ReceivedBytes).ToArray(), (IPEndPoint)result.RemoteEndPoint);
        }
    }

    private void Handle(byte[] datagram, IPEndPoint from)
    {
        if (datagram.Length < 12 || (BinaryPrimitives.ReadUInt16BigEndian(datagram) & 0x07FF) != datagram.Length) return;
        int flags = datagram[0] >> 3;
        int session = BinaryPrimitives.ReadUInt16BigEndian(datagram.AsSpan(2));
        int id = BinaryPrimitives.ReadUInt16BigEndian(datagram.AsSpan(10));
        if ((flags & NewSessionId) != 0 && datagram.Length >= 13 && datagram[12] == 0x04)
        {
            _disconnects.Add(session);
            var answer = Header(NewSessionId, 20, session, 0, 0);
            answer[12] = 0x05;
            Send(answer, from);
            if (from.Equals(_client) && (session == _session || session == _helloSession)) _phase = Phase.Idle;
            return;
        }
        if ((flags & NewSessionId) != 0)
        {
            Interlocked.Increment(ref _hellos);
            if (IgnoreHellos) return;
            _client = from;
            _helloSession = session;
            _sessions++;
            _session = 0x8000 | _sessions;
            _lastClientId = -1;
            _unacked.Clear();
            _held = null;
            _phase = Phase.AwaitHandshakeAck;
            if (_replay is { } replay)
            {
                var answer = (byte[])replay[0].Clone();
                BinaryPrimitives.WriteUInt16BigEndian(answer.AsSpan(2), (ushort)session);
                Send(answer);
                return;
            }
            var hello = Header(NewSessionId, 20, session, 0, HandshakePacketId);
            hello[12] = HelloAnswer ?? 0x02;
            hello[15] = (byte)_sessions;
            _helloAnswer = hello;
            Send(hello);
            if (HelloAnswer is not null) _phase = Phase.Idle;
            _nextId = (HandshakePacketId + 1) % MaxPacketId;
            return;
        }
        if (!from.Equals(_client)) return;
        if (_phase == Phase.AwaitHandshakeAck)
        {
            if ((flags & AckReply) == 0 || session != _helloSession) return;
            _acks.Add((session, BinaryPrimitives.ReadUInt16BigEndian(datagram.AsSpan(4))));
            if (DropHandshakeAcks > 0)
            {
                DropHandshakeAcks--;
                return;
            }
            _phase = Phase.Established;
            if (_replay is { } replay)
            {
                _session = BinaryPrimitives.ReadUInt16BigEndian(replay[1].AsSpan(2));
                foreach (var packet in replay.Skip(1)) Send(packet);
                return;
            }
            byte[] dump = [.. Command("_ver", 0x00, 0x02, 0x00, 0x1e), .. DumpWithoutPrgI ? [] : PrgI(), .. WithholdInCm ? [] : InCm()];
            SendReliable(dump);
            return;
        }
        if (_phase != Phase.Established || session != _session) return;
        if ((flags & AckReply) != 0)
        {
            int ack = BinaryPrimitives.ReadUInt16BigEndian(datagram.AsSpan(4));
            _acks.Add((session, ack));
            foreach (int unacked in _unacked.Keys.Where(unacked => (ack - unacked + MaxPacketId) % MaxPacketId < MaxPacketId / 2).ToList()) _unacked.Remove(unacked);
        }
        if ((flags & AckRequest) == 0) return;
        _clientIds.Add(id);
        if (DropFromClient > 0)
        {
            DropFromClient--;
            return;
        }
        if (_lastClientId < 0 || id == (_lastClientId + 1) % MaxPacketId)
        {
            _lastClientId = id;
            Apply(datagram.AsSpan(12));
        }
        else if (id != _lastClientId && (id - _lastClientId + MaxPacketId) % MaxPacketId < MaxPacketId / 2) return; // after a gap
        if (!HoldAcks) Send(Header(AckReply, 12, _session, _lastClientId, 0));
    }

    private void Apply(ReadOnlySpan<byte> commands)
    {
        while (commands.Length >= 8)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(commands);
            if (length < 8 || length > commands.Length) return;
            var name = Encoding.ASCII.GetString(commands.Slice(4, 4));
            var body = commands[8..length].ToArray();
            _commands.Add((name, body));
            if (name == "CPgI" && body.Length >= 4 && body[0] == 0)
            {
                Program = BinaryPrimitives.ReadUInt16BigEndian(body.AsSpan(2));
                if (EchoProgram) SendReliable(PrgI());
            }
            commands = commands[length..];
        }
    }

    private void SendReliable(byte[] payload)
    {
        if (_phase != Phase.Established || _replay is not null) return;
        var datagram = Header(AckRequest, 12 + payload.Length, _session, 0, _nextId);
        payload.CopyTo(datagram, 12);
        _unacked[_nextId] = datagram;
        _nextId = (_nextId + 1) % MaxPacketId;
        if (DropToClient > 0)
        {
            DropToClient--;
            return;
        }
        if (ReorderNext)
        {
            ReorderNext = false;
            _held = datagram;
            return;
        }
        Send(datagram);
        if (DuplicateToClient) Send(datagram);
        if (_held is { } held)
        {
            _held = null;
            Send(held);
        }
    }

    /// <summary>Sends what the client has not acknowledged again (as the switcher does), then an empty packet.</summary>
    private void KeepAlive()
    {
        lock (_gate)
        {
            if (_phase == Phase.AwaitHandshakeAck && _helloAnswer is not null && _replay is null) Send(_helloAnswer); // until acknowledged
            if (_phase != Phase.Established || _replay is not null) return;
            if (Retransmit) foreach (var datagram in _unacked.Values.Where(d => d != _held)) Send(datagram);
            SendReliable([]);
        }
    }

    private void Send(byte[] datagram) { if (_client is not null) Send(datagram, _client); }

    private void Send(byte[] datagram, IPEndPoint to)
    {
        if (Silent) return;
        try { _socket.SendTo(datagram, to); }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
    }
}

internal static class Eventually
{
    /// <summary>Waits for <paramref name="condition"/>; the limit is only there to end a broken test.</summary>
    public static async Task True(Func<bool> condition, string because, int seconds = 20)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.Elapsed > TimeSpan.FromSeconds(seconds)) throw new TimeoutException("Gave up waiting: " + because);
            await Task.Delay(10);
        }
    }

    /// <summary>A command's result, or a failed test (not a hung run) when it never comes.</summary>
    public static Task<T> Within<T>(this Task<T> task, int seconds = 20) => task.WaitAsync(TimeSpan.FromSeconds(seconds));
}
