using System;
using System.Collections.Generic;

namespace ScrapCircuit.Sim
{
    /// <summary>
    /// An unreliable datagram link to the other player. Packets may be lost, repeated or arrive out of order.
    /// Receive returns the length of the next packet copied into the buffer, or 0 when there is none.
    /// </summary>
    public interface IDatagramLink
    {
        void Send(byte[] data, int length);
        int Receive(byte[] buffer);
    }

    /// <summary>
    /// Rollback netcode for two players. Each side runs its own GameSim and only button presses cross the network.
    /// Local inputs are applied after a small fixed delay; the other player's inputs are predicted (their last known
    /// input repeats) until the real ones arrive. When a prediction was wrong, the sim is restored to the frame of
    /// the first wrong input and re-run with the corrected inputs.
    ///
    /// Call Tick once per 60 Hz frame with the local player's buttons. It returns false when the frame was not
    /// advanced (waiting for the other side); present nothing new that frame.
    /// </summary>
    public sealed class RollbackSession
    {
        public const int PacketInput = 4, PacketBye = 5;
        const int N = 128, Mask = N - 1;            // ring size for inputs and snapshots
        public const int CheckInterval = 32;        // frames between desync checksums

        public readonly GameSim Sim;
        public readonly int Local;
        public int InputDelay = 2, MaxPrediction = 8;
        /// <summary>Tags this match's packets so leftovers from an earlier match on the same link are ignored.</summary>
        public ushort MatchId;
        /// <summary>The other player said goodbye (left the match on purpose).</summary>
        public bool PeerLeft { get; private set; }

        readonly IDatagramLink link;
        readonly ushort[] localIn = new ushort[N], remoteIn = new ushort[N], usedRemote = new ushort[N];
        readonly GameState[] snaps = new GameState[N];
        readonly List<SimEvent>[] shown = new List<SimEvent>[N];
        readonly byte[] buf = new byte[1024];

        int cur;                    // frames stepped so far; the next frame to step
        int localHave = -1;         // highest frame that has a local input
        int remoteHave = -1;        // highest frame whose remote input has arrived (contiguous from 0)
        int remoteAck = -1;         // highest local frame the other side has confirmed receiving
        int firstWrong = -1;        // earliest frame stepped with a wrong prediction, or -1
        int ticks, lastRecvTick = -1, lastSyncWait = -100;
        int remoteFrame = -1, remoteAdvantage;
        int nextCheck = CheckInterval, sentCheckFrame = -1;
        ulong sentCheckSum;
        readonly Dictionary<int, ulong> myChecks = new Dictionary<int, ulong>(), theirChecks = new Dictionary<int, ulong>();

        /// <summary>Events to present this tick: the new frame's events plus any that a rollback revealed late.</summary>
        public readonly List<SimEvent> Presented = new List<SimEvent>();
        /// <summary>Optional: every confirmed input pair in frame order (p0, p1), for replays and tests.</summary>
        public List<ushort> InputLog;

        public int Frame { get { return cur; } }
        /// <summary>Frames whose inputs from both players are final.</summary>
        public int ConfirmedFrames { get { return Math.Min(cur, remoteHave + 1); } }
        public bool Desynced { get; private set; }
        public int DesyncFrame { get; private set; }
        public int Rollbacks { get; private set; }
        public int MaxRollbackFrames { get; private set; }
        public int LastRollbackFrames { get; private set; }
        public int Waits { get; private set; }
        /// <summary>Ticks since anything arrived from the other side (60 = one second). -1 before the first packet.</summary>
        public int SilentTicks { get { return lastRecvTick < 0 ? -1 : ticks - lastRecvTick; } }
        /// <summary>How many frames of the other player's inputs are currently being guessed.</summary>
        public int PredictedFrames { get { return Math.Max(0, cur - (remoteHave + 1)); } }

        public RollbackSession(GameSim sim, int localPlayer, IDatagramLink link)
        {
            Sim = sim; Local = localPlayer; this.link = link;
            for (int i = 0; i < N; i++) { snaps[i] = new GameState(); shown[i] = new List<SimEvent>(4); }
        }

        public bool Tick(int localBits)
        {
            ticks++;
            Presented.Clear();
            LastRollbackFrames = 0;
            int len;
            while ((len = link.Receive(buf)) > 0) Handle(buf, len);
            if (firstWrong >= 0) Rollback();
            ConfirmProgress();

            bool wait = cur - (remoteHave + 1) >= MaxPrediction;
            // Time sync: if this side runs ahead of the other, let it catch up one frame at a time.
            if (!wait && remoteFrame >= 0)
            {
                int advantage = cur - (remoteFrame + (ticks - lastRecvTick));
                if (advantage - remoteAdvantage >= 2 && ticks - lastSyncWait >= 6) { wait = true; lastSyncWait = ticks; }
            }
            if (wait) { Waits++; Send(); return false; }

            // The local input pressed now takes effect InputDelay frames later, on both machines alike.
            int at = cur + InputDelay;
            while (localHave < at) { localHave++; localIn[localHave & Mask] = localHave == at ? (ushort)localBits : (ushort)0; }

            StepFrame(cur, false);
            cur++;
            ConfirmProgress();
            Send();
            return true;
        }

        void StepFrame(int f, bool resim)
        {
            snaps[f & Mask].CopyFrom(Sim.S);
            ushort r = f <= remoteHave ? remoteIn[f & Mask] : (remoteHave >= 0 ? remoteIn[remoteHave & Mask] : (ushort)0);
            usedRemote[f & Mask] = r;
            ushort l = localIn[f & Mask];
            if (Local == 0) Sim.Step(new InputFrame(l), new InputFrame(r)); else Sim.Step(new InputFrame(r), new InputFrame(l));

            List<SimEvent> old = shown[f & Mask];
            if (resim)
            {
                // Present what the corrected frame produced and the guessed frame did not (a hit that really happened).
                for (int i = 0; i < Sim.Events.Count; i++)
                {
                    SimEvent e = Sim.Events[i];
                    if (!LateWorthy(e.Type)) continue;
                    bool had = false;
                    for (int j = 0; j < old.Count && !had; j++) had = old[j].Type == e.Type && old[j].Player == e.Player && old[j].A == e.A;
                    if (!had) Presented.Add(e);
                }
            }
            else Presented.AddRange(Sim.Events);
            old.Clear(); old.AddRange(Sim.Events);
        }

        static bool LateWorthy(EventType t)
        {
            return t != EventType.Swing && t != EventType.MoveStart && t != EventType.Jump && t != EventType.Dash
                && t != EventType.BackDash && t != EventType.AirDash;
        }

        void Rollback()
        {
            int to = firstWrong, end = cur;
            firstWrong = -1;
            Sim.S.CopyFrom(snaps[to & Mask]);
            for (int f = to; f < end; f++) StepFrame(f, true);
            Rollbacks++;
            LastRollbackFrames = end - to;
            if (end - to > MaxRollbackFrames) MaxRollbackFrames = end - to;
        }

        /// <summary>Log confirmed inputs and take a checksum of every CheckInterval-th frame once it is final.</summary>
        int logged;
        void ConfirmProgress()
        {
            int confirmed = ConfirmedFrames;
            if (InputLog != null)
                for (; logged < confirmed; logged++)
                {
                    ushort l = localIn[logged & Mask], r = remoteIn[logged & Mask];
                    InputLog.Add(Local == 0 ? l : r); InputLog.Add(Local == 0 ? r : l);
                }
            // snaps[c] is the state before frame c; it is final once every earlier input is confirmed and re-simulated.
            while (nextCheck < cur && nextCheck <= confirmed && firstWrong < 0)
            {
                ulong sum = snaps[nextCheck & Mask].Checksum();
                myChecks[nextCheck] = sum;
                sentCheckFrame = nextCheck; sentCheckSum = sum;
                Compare(nextCheck);
                myChecks.Remove(nextCheck - CheckInterval * 8);
                theirChecks.Remove(nextCheck - CheckInterval * 8);
                nextCheck += CheckInterval;
            }
        }

        void Compare(int frame)
        {
            ulong a, b;
            if (!Desynced && myChecks.TryGetValue(frame, out a) && theirChecks.TryGetValue(frame, out b) && a != b) { Desynced = true; DesyncFrame = frame; }
        }

        // ---------------------------------------------------------------- wire format
        // [0] type  [1..2] match id  then: [4] sender frame  [5] sender advantage (sbyte)  [6..9] ack  [10..13] first input frame
        // [1] count  [count * 2] u16 inputs  [4] check frame  [8] checksum

        void Send()
        {
            int start = remoteAck + 1, count = Math.Min(localHave - start + 1, 64);
            if (count < 0) count = 0;
            int advantage = remoteFrame < 0 ? 0 : cur - (remoteFrame + (ticks - lastRecvTick));
            int n = 0;
            buf[n++] = PacketInput; buf[n++] = (byte)MatchId; buf[n++] = (byte)(MatchId >> 8);
            Put32(ref n, cur);
            buf[n++] = (byte)(sbyte)Math.Max(-127, Math.Min(127, advantage));
            Put32(ref n, remoteHave);
            Put32(ref n, start);
            buf[n++] = (byte)count;
            for (int i = 0; i < count; i++) { ushort v = localIn[(start + i) & Mask]; buf[n++] = (byte)v; buf[n++] = (byte)(v >> 8); }
            Put32(ref n, sentCheckFrame);
            Put32(ref n, (int)(uint)sentCheckSum); Put32(ref n, (int)(uint)(sentCheckSum >> 32));
            link.Send(buf, n);
        }

        void Handle(byte[] b, int len)
        {
            if (len >= 3 && b[0] == PacketBye && (b[1] | (b[2] << 8)) == MatchId) { PeerLeft = true; return; }
            if (len < 17 || b[0] != PacketInput || (b[1] | (b[2] << 8)) != MatchId) return;
            int n = 3;
            int theirFrame = Get32(b, ref n);
            int theirAdv = (sbyte)b[n++];
            int ack = Get32(b, ref n);
            int start = Get32(b, ref n);
            int count = b[n++];
            if (len < 17 + count * 2 + 12 || start < 0) return;
            lastRecvTick = ticks;
            if (theirFrame >= remoteFrame) { remoteFrame = theirFrame; remoteAdvantage = theirAdv; }
            if (ack > remoteAck && ack <= localHave) remoteAck = ack;
            for (int i = 0; i < count; i++)
            {
                ushort v = (ushort)(b[n] | (b[n + 1] << 8)); n += 2;
                int f = start + i;
                if (f != remoteHave + 1 || f >= cur + N / 2) continue;      // only the next frame in order; repeats are ignored
                remoteIn[f & Mask] = v; remoteHave = f;
                if (f < cur && usedRemote[f & Mask] != v && (firstWrong < 0 || f < firstWrong)) firstWrong = f;
            }
            int checkFrame = Get32(b, ref n);
            ulong sum = (uint)Get32(b, ref n); sum |= (ulong)(uint)Get32(b, ref n) << 32;
            if (checkFrame > 0 && !theirChecks.ContainsKey(checkFrame) && checkFrame > nextCheck - CheckInterval * 8) { theirChecks[checkFrame] = sum; Compare(checkFrame); }
        }

        /// <summary>Tell the other side this player is leaving. Sent a few times because packets can be lost.</summary>
        public void SendBye()
        {
            buf[0] = PacketBye; buf[1] = (byte)MatchId; buf[2] = (byte)(MatchId >> 8);
            for (int i = 0; i < 4; i++) link.Send(buf, 3);
        }

        void Put32(ref int n, int v) { buf[n++] = (byte)v; buf[n++] = (byte)(v >> 8); buf[n++] = (byte)(v >> 16); buf[n++] = (byte)(v >> 24); }
        static int Get32(byte[] b, ref int n) { int v = b[n] | (b[n + 1] << 8) | (b[n + 2] << 16) | (b[n + 3] << 24); n += 4; return v; }
    }

    /// <summary>
    /// A fake network for tests and for trying rollback on one machine: two linked ends with configurable delay,
    /// jitter, loss and duplication, all in ticks and driven by a seeded generator so runs repeat exactly.
    /// </summary>
    public sealed class FakeNetwork
    {
        public int Delay = 3, Jitter = 0, LossPercent = 0, DuplicatePercent = 0;
        public int Now;
        uint rng;
        readonly End[] ends;

        public FakeNetwork(uint seed = 1) { rng = seed == 0 ? 1u : seed; ends = new[] { new End(this, 0), new End(this, 1) }; }
        public IDatagramLink Link(int side) { return ends[side]; }
        public void Advance() { Now++; }

        int Rand(int n) { rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5; return n <= 0 ? 0 : (int)(rng % (uint)n); }

        sealed class Packet { public int At; public byte[] Data; }

        sealed class End : IDatagramLink
        {
            readonly FakeNetwork net; readonly int side;
            public readonly List<Packet> Inbox = new List<Packet>();
            public End(FakeNetwork n, int s) { net = n; side = s; }

            public void Send(byte[] data, int length)
            {
                int copies = net.Rand(100) < net.LossPercent ? 0 : net.Rand(100) < net.DuplicatePercent ? 2 : 1;
                for (int c = 0; c < copies; c++)
                {
                    var p = new Packet { At = net.Now + net.Delay + net.Rand(net.Jitter + 1), Data = new byte[length] };
                    Array.Copy(data, p.Data, length);
                    net.ends[1 - side].Inbox.Add(p);
                }
            }

            public int Receive(byte[] buffer)
            {
                for (int i = 0; i < Inbox.Count; i++)
                    if (Inbox[i].At <= net.Now)
                    {
                        Packet p = Inbox[i]; Inbox.RemoveAt(i);
                        Array.Copy(p.Data, buffer, p.Data.Length);
                        return p.Data.Length;
                    }
                return 0;
            }
        }
    }
}
