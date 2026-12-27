using System;
using System.Collections.Generic;
using System.Text;
using Chum.Net;
using Unity.Networking.Transport;
using Unity.Networking.Transport.Relay;
using Unity.Networking.Transport.Utilities;
using UnityEngine;

namespace Chum.Relay
{
    /// <summary>What both ends of a relayed connection share: Unity's network driver with a lane for messages that must arrive and one for those that may not. Main thread only, like the driver.</summary>
    sealed class RelayDriver : IDisposable
    {
        const int QueueFull = -5;       // Error.StatusCode.NetworkSendQueueFull: enough reliable messages are under way, try again later
        const byte Goodbye = 0xFF;      // first byte of the one message that is ours and not the game's

        NetworkDriver driver;
        readonly NetworkPipeline ordered;
        readonly byte[] incoming = new byte[2048];

        public RelayDriver(RelayServerData relay)
        {
            var settings = new NetworkSettings();
            settings.WithRelayParameters(ref relay);
            settings.WithReliableStageParameters(windowSize: 64);
            settings.WithNetworkConfigParameters(connectTimeoutMS: 500, maxConnectAttempts: 16, disconnectTimeoutMS: 20_000);
            driver = NetworkDriver.Create(settings);
            ordered = driver.CreatePipeline(typeof(ReliableSequencedPipelineStage));
            if (driver.Bind(NetworkEndpoint.AnyIpv4) == 0) return;
            driver.Dispose();
            throw new RelayException("This device would not open a network connection.");
        }

        /// <summary>The relay has forgotten about this room, usually after the device slept for a while.</summary>
        public bool Forgotten => driver.IsCreated && driver.GetRelayConnectionStatus() == RelayConnectionStatus.AllocationInvalid;
        public bool Listen() => driver.Listen() == 0;
        public NetworkConnection Accept() => driver.Accept();
        public NetworkConnection Connect() => driver.Connect();
        public void Disconnect(NetworkConnection c) { if (driver.IsCreated) driver.Disconnect(c); }
        /// <summary>Closes for good. The driver only tells the other side in its next update; without that one they would stare at somebody who is gone until the line times out.</summary>
        public void HangUp() { if (!driver.IsCreated) return; Receive(); Flush(); driver.Dispose(); }
        public void Receive() => driver.ScheduleUpdate().Complete();
        public void Flush() => driver.ScheduleFlushSend().Complete();
        public void Dispose() { if (driver.IsCreated) driver.Dispose(); }

        /// <summary>The next thing that happened. data is good until the next call.</summary>
        public NetworkEvent.Type Next(out NetworkConnection from, out ReadOnlySpan<byte> data, out Delivery how)
        {
            var what = driver.PopEvent(out from, out var reader, out var lane);
            data = default; how = lane == ordered ? Delivery.Reliable : Delivery.Unreliable;
            if (what != NetworkEvent.Type.Data || reader.Length > incoming.Length) return what;
            var into = new Span<byte>(incoming, 0, reader.Length);
            reader.ReadBytes(into);
            data = into;
            return what;
        }

        /// <summary>False when it has to be tried again later. Whatever else goes wrong means that the connection is ending anyway.</summary>
        public bool Send(NetworkConnection to, Span<byte> data, Delivery how)
        {
            int code = driver.BeginSend(how == Delivery.Reliable ? ordered : NetworkPipeline.Null, to, out var writer, data.Length);
            if (code == 0) { writer.WriteBytes(data); code = driver.EndSend(writer); }
            return code != QueueFull;
        }

        public void SayGoodbye(NetworkConnection to, string why)
        {
            var words = new byte[1 + Encoding.UTF8.GetMaxByteCount(Math.Min(why.Length, 120))];
            words[0] = Goodbye;
            int n = Encoding.UTF8.GetBytes(why, 0, Math.Min(why.Length, 120), words, 1);
            Send(to, new Span<byte>(words, 0, n + 1), Delivery.Reliable);
        }

        public static bool IsGoodbye(ReadOnlySpan<byte> data, out string why)
        {
            bool yes = data.Length > 0 && data[0] == Goodbye;
            why = yes ? Encoding.UTF8.GetString(data.Slice(1)) : null;
            return yes;
        }
    }

    /// <summary>Messages that must arrive but found the window full, kept in order.</summary>
    sealed class Backlog
    {
        const int TooMany = 4000;       // about four megabytes: whoever is that far behind is not coming back
        readonly Queue<(byte[] data, int length)> waiting = new Queue<(byte[], int)>();
        readonly Stack<byte[]> spare = new Stack<byte[]>();

        public bool Hopeless => waiting.Count > TooMany;

        public void Send(RelayDriver driver, NetworkConnection to, ReadOnlySpan<byte> data, Delivery how)
        {
            var copy = data.Length <= 1400 && spare.Count > 0 ? spare.Pop() : new byte[Math.Max(1400, data.Length)];
            data.CopyTo(copy);
            if (how == Delivery.Unreliable) { driver.Send(to, new Span<byte>(copy, 0, data.Length), how); Keep(copy); return; }
            waiting.Enqueue((copy, data.Length));
            Catch(driver, to);
        }

        public void Catch(RelayDriver driver, NetworkConnection to)
        {
            while (waiting.Count > 0)
            {
                var (data, length) = waiting.Peek();
                if (!driver.Send(to, new Span<byte>(data, 0, length), Delivery.Reliable)) return;
                waiting.Dequeue(); Keep(data);
            }
        }

        void Keep(byte[] data) { if (data.Length == 1400 && spare.Count < 128) spare.Push(data); }
    }

    /// <summary>
    /// Serves friends who come in over the relay. The game server has its own thread but Unity's driver insists on the main one,
    /// so every guest is let in through a MemoryTransport, which bridges the two; this only carries messages from one to the other.
    /// </summary>
    sealed class RelayServer : IServerTransport
    {
        sealed class Guest { public NetworkConnection Line; public IClientTransport Seat; public readonly Backlog Backlog = new Backlog(); public float LeavesAt = float.MaxValue; public string Why; public bool Lost; }

        readonly MemoryTransport inside = new MemoryTransport();
        readonly RelayDriver driver;
        readonly List<Guest> guests = new List<Guest>();
        volatile string code;
        volatile bool closed;

        public event Action<int> PeerConnected { add => inside.PeerConnected += value; remove => inside.PeerConnected -= value; }
        public event Action<int, string> PeerDisconnected { add => inside.PeerDisconnected += value; remove => inside.PeerDisconnected -= value; }
        public event PeerDataHandler Received { add => inside.Received += value; remove => inside.Received -= value; }
        public string PublicAddress => code;

        public RelayServer(RelayServerData relay, string roomCode)
        {
            code = roomCode;
            driver = new RelayDriver(relay);
            if (!driver.Listen()) { driver.Dispose(); throw new RelayException("This device would not open a network connection."); }
            RelayPump.For(Pump, End);
        }

        // The game server's thread.
        public void Poll() => inside.Poll();
        public void Send(int peer, ReadOnlySpan<byte> data, Delivery delivery) => inside.Send(peer, data, delivery);
        public void Disconnect(int peer, string reason) => inside.Disconnect(peer, reason);
        public void Dispose() { inside.Dispose(); closed = true; }

        // The main thread, twice a frame. Returns false when there is nothing left to do.
        bool Pump()
        {
            driver.Receive();
            if (driver.Forgotten && code.Length > 0) { code = ""; Debug.LogWarning("The relay has closed this room. Friends who are on the same network can still join."); }
            for (var line = driver.Accept(); line.IsCreated; line = driver.Accept()) guests.Add(Welcome(line));
            for (var what = driver.Next(out var from, out var data, out var how); what != NetworkEvent.Type.Empty; what = driver.Next(out from, out data, out how))
            {
                Guest guest = null;
                for (int i = 0; i < guests.Count; i++) if (guests[i].Line == from) guest = guests[i];
                if (guest == null) continue;
                if (what == NetworkEvent.Type.Data) guest.Seat.Send(data, how); else if (what == NetworkEvent.Type.Disconnect) guest.Lost = true;
            }
            for (int i = guests.Count - 1; i >= 0; i--)
            {
                var guest = guests[i];
                if (!guest.Lost && guest.Why == null) { guest.Backlog.Catch(driver, guest.Line); guest.Seat.Poll(); guest.Lost = guest.Backlog.Hopeless; }
                if (guest.Why != null && guest.LeavesAt == float.MaxValue) { driver.SayGoodbye(guest.Line, guest.Why); guest.LeavesAt = Time.realtimeSinceStartup + 0.7f; }
                if (!guest.Lost && Time.realtimeSinceStartup < guest.LeavesAt) continue;
                driver.Disconnect(guest.Line); guest.Seat.Dispose(); guests.RemoveAt(i);
            }
            driver.Flush();
            if (!closed || guests.Count > 0) return true;
            End();
            return false;
        }

        void End() { foreach (var guest in guests) driver.Disconnect(guest.Line); guests.Clear(); closed = true; driver.HangUp(); }

        Guest Welcome(NetworkConnection line)
        {
            var guest = new Guest { Line = line, Seat = inside.Connect() };
            guest.Seat.Received += data => guest.Backlog.Send(driver, line, data, MemoryTransport.MayBeLost(data) ? Delivery.Unreliable : Delivery.Reliable);
            guest.Seat.Disconnected += why => guest.Why = why;  // the goodbye gets most of a second to arrive before the line is cut
            return guest;
        }

    }

    /// <summary>Joins a room. The session polls it from the main thread, so nothing needs bridging.</summary>
    sealed class RelayClient : IClientTransport
    {
        const float GiveUpAfter = 9;

        readonly RelayDriver driver;
        readonly NetworkConnection line;
        readonly Backlog backlog = new Backlog();
        readonly float since = Time.realtimeSinceStartup;
        bool connected, over;
        string said;

        public event Action Connected;
        public event Action<string> Disconnected;
        public event DataHandler Received;

        public RelayClient(RelayServerData relay) { driver = new RelayDriver(relay); line = driver.Connect(); }

        public void Poll()
        {
            if (over) return;
            driver.Receive();
            string end = null;
            while (!over)       // whoever listens may hang up in the middle of it
            {
                var what = driver.Next(out _, out var data, out _);
                if (what == NetworkEvent.Type.Empty) break;
                switch (what)
                {
                    case NetworkEvent.Type.Connect: connected = true; Connected?.Invoke(); break;
                    case NetworkEvent.Type.Data: if (RelayDriver.IsGoodbye(data, out string why)) end = said = why; else Received?.Invoke(data); break;
                    case NetworkEvent.Type.Disconnect: end = said ?? (connected ? "Lost contact with the island" : "The host of this room does not answer"); break;
                }
            }
            if (over) return;
            if (end == null && driver.Forgotten) end = connected ? "Lost contact with the island" : "This room is closed";
            if (end == null && !connected && Time.realtimeSinceStartup - since > GiveUpAfter) end = "The host of this room does not answer";
            if (end == null) { backlog.Catch(driver, line); driver.Flush(); return; }
            Close();
            Disconnected?.Invoke(end);
        }

        public void Send(ReadOnlySpan<byte> data, Delivery delivery)
        {
            if (over || !connected) return;
            backlog.Send(driver, line, data, delivery);
        }

        void Close() { over = true; driver.Disconnect(line); driver.HangUp(); }
        public void Dispose() { if (!over) Close(); }
    }

    /// <summary>Lends a relay server its place in the frame.</summary>
    sealed class RelayPump : MonoBehaviour
    {
        Func<bool> pump;
        Action end;

        public static RelayPump For(Func<bool> pump, Action end)
        {
            var g = new GameObject("Relay") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(g);
            var p = g.AddComponent<RelayPump>();
            p.pump = pump; p.end = end;
            return p;
        }

        void Update() => Run();
        void LateUpdate() => Run();
        void Run() { if (pump != null && !pump()) { pump = null; Destroy(gameObject); } }
        void OnDestroy() { if (pump != null) end(); }  // the application is closing: native memory has to be handed back
    }
}
