using System;
using System.Net;
using System.Net.Sockets;

namespace ScrapCircuit.Sim
{
    public enum LobbyState { Connecting, Connected, Failed }

    /// <summary>
    /// The handshake before an online match. The joining side says hello with its game version and data fingerprint;
    /// the host answers with the match settings (seed, rounds, input delay); the match starts when both have them.
    /// Runs over the same unreliable link as the match, so every message repeats until it is answered.
    /// Call Tick about 60 times a second until State leaves Connecting.
    /// </summary>
    public sealed class NetLobby
    {
        public const int Protocol = 1;
        public const int PacketHello = 1, PacketWelcome = 2, PacketReady = 3, PacketReject = 6;

        public LobbyState State { get; private set; }
        public string Error { get; private set; }
        /// <summary>Match settings: chosen by the host, received by the joiner.</summary>
        public uint Seed; public int RoundsToWin, InputDelay = 2;
        public readonly bool Host;
        /// <summary>True on the host once a joiner has said hello (the match starts when they confirm).</summary>
        public bool PeerSeen { get; private set; }
        public int Ticks { get; private set; }
        /// <summary>The id both sides give their RollbackSession for this match.</summary>
        public ushort MatchId { get { return (ushort)(Seed ^ (Seed >> 16)); } }

        readonly IDatagramLink link;
        readonly uint fingerprint;
        readonly byte[] buf = new byte[1024];

        public NetLobby(IDatagramLink link, bool host, uint dataFingerprint, uint seed = 1, int roundsToWin = 0, int inputDelay = 2)
        {
            this.link = link; Host = host; fingerprint = dataFingerprint;
            Seed = seed == 0 ? 1u : seed; RoundsToWin = roundsToWin; InputDelay = inputDelay;
        }

        public void Tick()
        {
            if (State != LobbyState.Connecting) return;
            Ticks++;
            int len;
            while (State == LobbyState.Connecting && (len = link.Receive(buf)) > 0) Handle(len);
            if (State != LobbyState.Connecting) return;
            if (Host) { if (PeerSeen && Ticks % 6 == 0) SendWelcome(); }
            else if (Ticks % 10 == 1) SendHello();
        }

        void Handle(int len)
        {
            int type = buf[0];
            if (Host)
            {
                if (type == PacketHello && len >= 13)
                {
                    int n = 1;
                    int magic = Get32(ref n), proto = Get32(ref n); uint fp = (uint)Get32(ref n);
                    if (magic != Magic) return;
                    if (proto != Protocol || fp != fingerprint) { buf[0] = PacketReject; buf[1] = (byte)(proto != Protocol ? 1 : 2); link.Send(buf, 2); return; }
                    PeerSeen = true;
                    SendWelcome();
                }
                // The joiner's confirmation, or its first match packet if the confirmation was lost.
                else if (PeerSeen && type == PacketReady && len >= 5) { int n = 1; if ((uint)Get32(ref n) == Seed) State = LobbyState.Connected; }
                else if (PeerSeen && type == RollbackSession.PacketInput && len >= 3 && (buf[1] | (buf[2] << 8)) == MatchId) State = LobbyState.Connected;
            }
            else
            {
                if (type == PacketWelcome && len >= 17)
                {
                    int n = 1;
                    if (Get32(ref n) != Magic) return;
                    Seed = (uint)Get32(ref n); RoundsToWin = Get32(ref n); InputDelay = Get32(ref n);
                    n = 0; buf[n++] = PacketReady; Put32(ref n, (int)Seed);
                    for (int i = 0; i < 3; i++) link.Send(buf, n);
                    State = LobbyState.Connected;
                }
                else if (type == PacketReject && len >= 2)
                {
                    Error = buf[1] == 1 ? "The host runs a different version of the game." : "The host's game data is different. Both players need the same build.";
                    State = LobbyState.Failed;
                }
            }
        }

        const int Magic = 0x50524353;   // "SCRP"

        void SendHello() { int n = 0; buf[n++] = PacketHello; Put32(ref n, Magic); Put32(ref n, Protocol); Put32(ref n, (int)fingerprint); link.Send(buf, n); }

        void SendWelcome()
        {
            int n = 0; buf[n++] = PacketWelcome; Put32(ref n, Magic); Put32(ref n, (int)Seed); Put32(ref n, RoundsToWin); Put32(ref n, InputDelay);
            link.Send(buf, n);
        }

        void Put32(ref int n, int v) { buf[n++] = (byte)v; buf[n++] = (byte)(v >> 8); buf[n++] = (byte)(v >> 16); buf[n++] = (byte)(v >> 24); }
        int Get32(ref int n) { int v = buf[n] | (buf[n + 1] << 8) | (buf[n + 2] << 16) | (buf[n + 3] << 24); n += 4; return v; }
    }

    /// <summary>
    /// A real UDP link between two players. The host listens on a port and locks onto the first address that
    /// talks to it; the joiner sends to the host's address. Never blocks: Receive returns 0 when nothing is waiting.
    /// </summary>
    public sealed class UdpLink : IDatagramLink, IDisposable
    {
        public const int DefaultPort = 7777;
        readonly Socket socket;
        EndPoint remote;
        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
        readonly bool host;
        public int LocalPort { get { return ((IPEndPoint)socket.LocalEndPoint).Port; } }
        public bool HasPeer { get { return remote != null; } }

        UdpLink(bool host, int bindPort)
        {
            this.host = host;
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Blocking = false;
            socket.Bind(new IPEndPoint(IPAddress.Any, bindPort));
        }

        /// <summary>Listen for a joiner on this port (0 picks a free one).</summary>
        public static UdpLink Listen(int port = DefaultPort) { return new UdpLink(true, port); }

        /// <summary>Connect to a host given as "address" or "address:port". Throws if the address cannot be understood.</summary>
        public static UdpLink Connect(string address)
        {
            string hostName; int port;
            ParseAddress(address, out hostName, out port);
            IPAddress ip;
            if (!IPAddress.TryParse(hostName, out ip))
            {
                ip = null;
                foreach (IPAddress a in Dns.GetHostAddresses(hostName)) if (a.AddressFamily == AddressFamily.InterNetwork) { ip = a; break; }
                if (ip == null) throw new ArgumentException("No IPv4 address found for " + hostName);
            }
            var link = new UdpLink(false, 0);
            link.remote = new IPEndPoint(ip, port);
            return link;
        }

        public static void ParseAddress(string address, out string hostName, out int port)
        {
            address = (address ?? "").Trim();
            port = DefaultPort; hostName = address;
            int colon = address.LastIndexOf(':');
            if (colon > 0 && colon == address.IndexOf(':'))
            {
                int p;
                if (!int.TryParse(address.Substring(colon + 1), out p) || p < 1 || p > 65535) throw new ArgumentException("Bad port in " + address);
                port = p; hostName = address.Substring(0, colon);
            }
            if (hostName.Length == 0) throw new ArgumentException("Enter the host's address.");
        }

        bool closed;

        public void Send(byte[] data, int length)
        {
            if (remote == null || closed) return;
            try { socket.SendTo(data, 0, length, SocketFlags.None, remote); }
            catch (SocketException) { }      // a full buffer or an unreachable peer: the next tick sends again
        }

        public int Receive(byte[] buffer)
        {
            if (closed) return 0;
            for (int tries = 0; tries < 16; tries++)
            {
                int n;
                try
                {
                    if (socket.Available <= 0) return 0;
                    n = socket.ReceiveFrom(buffer, 0, buffer.Length, SocketFlags.None, ref from);
                }
                catch (ObjectDisposedException) { return 0; }
                catch (SocketException e)
                {
                    // Windows reports "connection reset" on UDP when the other side's port is closed; keep listening.
                    if (e.SocketErrorCode == SocketError.ConnectionReset || e.SocketErrorCode == SocketError.MessageSize) continue;
                    return 0;
                }
                if (n <= 0) continue;
                if (remote == null)
                {
                    // Only a proper hello from the game locks the host onto an address.
                    if (!host || n < 5 || buffer[0] != NetLobby.PacketHello || buffer[1] != 0x53 || buffer[2] != 0x43 || buffer[3] != 0x52 || buffer[4] != 0x50) continue;
                    remote = new IPEndPoint(((IPEndPoint)from).Address, ((IPEndPoint)from).Port);
                }
                else if (!remote.Equals(from)) continue;      // ignore strangers once a peer is known
                return n;
            }
            return 0;
        }

        /// <summary>Host only: forget the current joiner and listen for a new one.</summary>
        public void ForgetPeer() { if (host) remote = null; }

        public void Dispose() { closed = true; try { socket.Close(); } catch (Exception) { } }
    }
}
