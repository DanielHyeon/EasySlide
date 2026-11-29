// The ATEM UDP protocol (port 9910): the handshake, acknowledgements, resends, reconnect backoff and packet id
// arithmetic follow src/lib/atemSocketChild.ts of https://github.com/nrkno/sofie-atem-connection, which carries this
// notice:
//
// MIT License
//
// Copyright (c) 2023 Norsk rikskringkasting AS
//
// Permission is hereby granted, free of charge, to any person obtaining a copy
// of this software and associated documentation files (the "Software"), to deal
// in the Software without restriction, including without limitation the rights
// to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
// copies of the Software, and to permit persons to whom the Software is
// furnished to do so, subject to the following conditions:
//
// The above copyright notice and this permission notice shall be included in all
// copies or substantial portions of the Software.
//
// THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
// IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
// FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
// AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
// LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
// OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
// SOFTWARE.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace Axicultus.Atem;

/// <summary>
/// The program input of an ATEM over the network, for one IPv4 address. Reconnects by itself: after 5 s without a
/// packet, with a backoff from 1 s doubling to 30 s. Each attempt has its own socket, so nothing from an older
/// session reaches the new one.
/// </summary>
internal sealed class NetworkAtemConnection : AtemConnectionBase
{
    internal sealed record Timing(TimeSpan Tick, TimeSpan Silence, TimeSpan FirstRetry, TimeSpan MaxRetry, TimeSpan Resend, int MaxResends, int FirstPacketId = 1)
    {
        internal static Timing Default { get; } = new(TimeSpan.FromMilliseconds(20), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(60), 10);
    }

    private const int AckRequest = 0x01, NewSessionId = 0x02, RetransmitRequest = 0x08, AckReply = 0x10;
    private const int MaxPacketId = 1 << 15; // the switcher's packet ids are 15 bits
    private const int HelloSession = 0x53ab;
    private const byte HelloAccepted = 0x02, Disconnect = 0x04; // the first payload byte of a hello-type packet
    private const int SioUdpConnReset = unchecked((int)0x9800000C);
    private static readonly byte[] Hello = [0x10, 0x14, 0x53, 0xab, 0, 0, 0, 0, 0, 0x3a, 0, 0, 0x01, 0, 0, 0, 0, 0, 0, 0];

    private sealed class Sent(int id, byte[] datagram, long at)
    {
        public readonly int Id = id;
        public readonly byte[] Datagram = datagram;
        public readonly TaskCompletionSource<bool> Result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public long At = at;
        public int Resends;
    }

    private readonly object _gate = new();
    private readonly IPEndPoint? _device;
    private readonly Timing _timing;
    private readonly List<Sent> _inFlight = [];
    private Timer? _timer;
    private Socket? _socket;
    private bool _started, _handshaken, _ready;
    private bool _tookReliable; // one of the switcher's reliable packets taken since the handshake
    private bool _refused;      // this attempt's hello was answered with a refusal
    private int _session, _nextId, _lastReceivedId, _program, _attempts;
    private long _lastReceivedAt, _nextAttemptAt;

    public NetworkAtemConnection(string address) : this(address, 9910, Timing.Default) { }

    internal NetworkAtemConnection(string address, int port, Timing timing)
    {
        if (Dotted(address.Trim()) is { } ip) _device = new IPEndPoint(ip, port);
        _timing = timing;
    }

    /// <summary>
    /// Four plain decimal parts 0-255, else null. IPAddress.TryParse would connect somewhere else: "192.168.1" is
    /// 192.168.0.1, "192.168.010.240" (octal) is 192.168.8.240, "0x7f.0.0.1" is 127.0.0.1. A leading zero is refused,
    /// so the operator sees the address is wrong instead of reaching another host.
    /// </summary>
    internal static IPAddress? Dotted(string address)
    {
        var parts = address.Split('.');
        if (parts.Length != 4) return null;
        var bytes = new byte[4];
        for (int i = 0; i < 4; i++)
        {
            var part = parts[i];
            if (part.Length is 0 or > 3 || !part.All(char.IsAsciiDigit) || (part.Length > 1 && part[0] == '0') || int.Parse(part) > 255) return null;
            bytes[i] = (byte)int.Parse(part);
        }
        return new IPAddress(bytes);
    }

    private static long Now => Environment.TickCount64;

    public override void Start()
    {
        lock (_gate)
        {
            if (_started || Disposed) return;
            _started = true;
            if (_device is null)
            {
                SetStatus(new(AtemState.Failed, AtemFailure.InvalidAddress));
            }
            else
            {
                SetStatus(new(AtemState.Connecting));
                _timer = new Timer(_ => OnTick(), null, _timing.Tick, _timing.Tick);
                Restart(null);
            }
        }
        Publish();
    }

    public override void Reconnect()
    {
        bool start;
        lock (_gate)
        {
            start = !_started;
            if (!start && !Disposed && _device is not null)
            {
                _attempts = 0;
                SetStatus(new(AtemState.Connecting));
                Restart(null);
            }
        }
        if (start) Start();
        else Publish();
    }

    public override Task<bool> SetProgramInputAsync(int camera)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(camera, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(camera, 4);
        lock (_gate)
        {
            if (Disposed || !_ready) return Task.FromResult(false);
            var datagram = Header(AckRequest, 24, _session, 0, _nextId);
            BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(12), 12);
            "CPgI"u8.CopyTo(datagram.AsSpan(16));
            BinaryPrimitives.WriteUInt16BigEndian(datagram.AsSpan(22), (ushort)camera); // byte 20 is the M/E (0), 21 padding
            var sent = new Sent(_nextId, datagram, Now);
            _nextId = (_nextId + 1) % MaxPacketId;
            _inFlight.Add(sent);
            Send(datagram);
            return sent.Result.Task;
        }
    }

    public override void Dispose()
    {
        lock (_gate)
        {
            if (Disposed) return;
            Disposed = true;
            _timer?.Dispose();
            SendDisconnect();
            _socket?.Dispose();
            _socket = null;
            FailInFlight();
        }
    }

    /// <summary>A new socket and a new hello; whatever was waiting for the old connection fails.</summary>
    private void Restart(AtemFailure? failure)
    {
        FailInFlight();
        SendDisconnect();
        _socket?.Dispose();
        _socket = null;
        _handshaken = _ready = _tookReliable = _refused = false;
        _session = HelloSession;
        _nextId = _timing.FirstPacketId;
        _lastReceivedId = _program = 0;
        if (failure is { } reason) SetStatus(new(AtemState.Failed, reason));
        var delay = Math.Min(_timing.FirstRetry.TotalMilliseconds * Math.Pow(2, _attempts), _timing.MaxRetry.TotalMilliseconds);
        _attempts = Math.Min(_attempts + 1, 30);
        _nextAttemptAt = Now + (long)delay;
        _lastReceivedAt = Now;
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // An ICMP "port unreachable" would otherwise end every later receive with WSAECONNRESET (10054).
            socket.IOControl(SioUdpConnReset, [0, 0, 0, 0], null);
            socket.Connect(_device!); // only the switcher's datagrams arrive
        }
        catch (SocketException e)
        {
            socket?.Dispose();
            SetStatus(new(AtemState.Failed, failure ?? AtemFailure.NoResponse, 0, e.Message));
            return;
        }
        _socket = socket;
        Task.Run(() => ReceiveLoop(socket));
        Send(Hello);
    }

    /// <summary>Why a restart happens: a lost connection stays "lost" through the retries; an unanswered attempt is "no response".</summary>
    private AtemFailure LostReason => _ready || Status.Failure == AtemFailure.ConnectionLost ? AtemFailure.ConnectionLost : AtemFailure.NoResponse;

    private void FailInFlight()
    {
        foreach (var sent in _inFlight) sent.Result.TrySetResult(false);
        _inFlight.Clear();
    }

    private void OnTick()
    {
        try
        {
            lock (_gate)
            {
                if (Disposed) return;
                long now = Now;
                if (_handshaken ? now - _lastReceivedAt >= _timing.Silence.TotalMilliseconds : now >= _nextAttemptAt)
                {
                    Restart(_refused ? null : LostReason); // a refusal already says why
                }
                else
                {
                    foreach (var sent in _inFlight)
                    {
                        if (now - sent.At < _timing.Resend.TotalMilliseconds) continue;
                        if (sent.Resends >= _timing.MaxResends)
                        {
                            Restart(AtemFailure.ConnectionLost);
                            break;
                        }
                        sent.Resends++;
                        sent.At = now;
                        Send(sent.Datagram);
                    }
                }
            }
            Publish();
        }
        catch (Exception e) { Unexpected(e); }
    }

    private async Task ReceiveLoop(Socket socket)
    {
        var buffer = new byte[2048];
        while (true)
        {
            int length;
            try { length = await socket.ReceiveAsync(buffer, SocketFlags.None).ConfigureAwait(false); }
            catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { continue; }
            catch (Exception) { return; } // disposed, or a socket error: the next tick restarts if needed
            try
            {
                lock (_gate)
                {
                    if (socket != _socket) return;
                    Receive(buffer.AsSpan(0, length));
                }
                Publish();
            }
            catch (Exception e) { Unexpected(e); }
        }
    }

    private void Receive(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 12 || (BinaryPrimitives.ReadUInt16BigEndian(packet) & 0x07FF) != packet.Length) return;
        int flags = packet[0] >> 3;
        int remoteId = BinaryPrimitives.ReadUInt16BigEndian(packet[10..]);
        _lastReceivedAt = Now;
        if ((flags & NewSessionId) != 0)
        {
            bool accepted = packet.Length >= 13 && packet[12] == HelloAccepted;
            if (_handshaken)
            {
                // The switcher sends its answer again while our acknowledgement is missing (atemSocketChild.ts acks it
                // again); once one of its reliable packets has been taken, an answer is a late one and ignored.
                if (accepted && !_tookReliable) SendAck(remoteId);
                return;
            }
            if (!accepted)
            {
                // Recorded answers carry 0x02 (accepted); anything else did not give us a session. The backoff retries.
                var refused = new AtemStatus(AtemState.Failed, AtemFailure.Refused, 0, packet.Length < 13 ? "short hello answer" : $"hello answer 0x{packet[12]:X2}");
                if (Status != refused) SetStatus(refused);
                _refused = true;
                return;
            }
            _handshaken = true;
            _attempts = 0;
            _session = BinaryPrimitives.ReadUInt16BigEndian(packet[2..]);
            _lastReceivedId = remoteId;
            SendAck(remoteId);
            return;
        }
        if (!_handshaken) return;
        _session = BinaryPrimitives.ReadUInt16BigEndian(packet[2..]); // from here on the switcher's own session
        if ((flags & RetransmitRequest) != 0 && !RetransmitFrom(BinaryPrimitives.ReadUInt16BigEndian(packet[6..]) % MaxPacketId)) return;
        if ((flags & AckRequest) != 0 && remoteId < MaxPacketId)
        {
            // shortcut: a packet after a gap is dropped, not kept; the switcher resends it once the gap is acknowledged.
            if ((remoteId - _lastReceivedId + MaxPacketId) % MaxPacketId == 1)
            {
                _tookReliable = true;
                _lastReceivedId = remoteId;
                Commands(packet[12..]);
                SendAck(remoteId);
            }
            else if (Covered(_lastReceivedId, remoteId))
            {
                SendAck(_lastReceivedId); // a resend of one already taken
            }
        }
        if ((flags & AckReply) != 0)
        {
            int ackId = BinaryPrimitives.ReadUInt16BigEndian(packet[4..]);
            _inFlight.RemoveAll(sent =>
            {
                if (!Covered(ackId, sent.Id)) return false;
                sent.Result.TrySetResult(true);
                return true;
            });
        }
    }

    private void Commands(ReadOnlySpan<byte> commands)
    {
        while (commands.Length >= 8)
        {
            int length = BinaryPrimitives.ReadUInt16BigEndian(commands);
            if (length < 8 || length > commands.Length) break;
            var name = commands.Slice(4, 4);
            var body = commands[8..length];
            if (name.SequenceEqual("PrgI"u8) && body.Length >= 4 && body[0] == 0) _program = BinaryPrimitives.ReadUInt16BigEndian(body[2..]);
            else if (name.SequenceEqual("InCm"u8)) _ready = true;
            commands = commands[length..];
        }
        if (_ready) SetStatus(new(AtemState.Connected, AtemFailure.None, Camera(_program)));
    }

    /// <summary>Sends the switcher's requested packets again; false (and a restart) when it asks for one not in flight.</summary>
    private bool RetransmitFrom(int fromId)
    {
        int from = _inFlight.FindIndex(sent => sent.Id == fromId);
        if (from < 0)
        {
            Restart(LostReason);
            return false;
        }
        long now = Now;
        foreach (var sent in _inFlight.Skip(from))
        {
            sent.At = now;
            Send(sent.Datagram);
        }
        return true;
    }

    /// <summary>Whether an acknowledgement of <paramref name="ackId"/> covers <paramref name="packetId"/>, across the wrap.</summary>
    private static bool Covered(int ackId, int packetId)
    {
        const int tolerance = MaxPacketId / 2;
        bool shortlyBefore = packetId < ackId && packetId + tolerance > ackId;
        bool shortlyAfter = packetId > ackId && packetId < ackId + tolerance;
        bool beforeWrap = packetId > ackId + tolerance;
        return packetId == ackId || ((shortlyBefore || beforeWrap) && !shortlyAfter);
    }

    private void SendAck(int id) => Send(Header(AckReply, 12, _session, id, 0));

    /// <summary>Ends the session on the switcher, as the SDK does, so reconnects do not use up its connection slots.</summary>
    private void SendDisconnect()
    {
        if (!_handshaken) return;
        var datagram = Header(NewSessionId, 20, _session, 0, 0);
        datagram[12] = Disconnect;
        Send(datagram);
    }

    private void Send(byte[] datagram)
    {
        try { _socket?.Send(datagram); }
        catch (SocketException) { } // the silence or the resend limit restarts the connection
    }

    private static byte[] Header(int flags, int length, int session, int ack, int id)
    {
        var header = new byte[length];
        BinaryPrimitives.WriteUInt16BigEndian(header, (ushort)((flags << 11) | length));
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(2), (ushort)session);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)ack);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10), (ushort)id);
        return header;
    }

    /// <summary>A bug, not a network condition: shown with its text so it reaches the log, never thrown on a pool thread.</summary>
    private void Unexpected(Exception e)
    {
        lock (_gate) if (!Disposed) SetStatus(new(AtemState.Failed, AtemFailure.Unexpected, 0, e.ToString()));
        Publish();
    }
}
