using System;
using System.Collections.Generic;

namespace Chum.Net
{
    /// <summary>
    /// Joins a server and clients inside one process: how a host plays their own game, and how tests connect. Server and
    /// clients may live on different threads.
    /// </summary>
    public sealed class MemoryTransport : IServerTransport
    {
        /// <summary>One direction of one connection. Only its owner on the receiving side takes things out.</summary>
        sealed class Pipe
        {
            struct Packet { public byte[] Data; public int Length; public bool MayDrop; }

            const int MaxDroppable = 64;                    // three seconds of snapshots; whoever is further behind wants only the newest
            const int MaxWaiting = 48 * 1024 * 1024;        // somebody who left the headset on the table for a day
            readonly Queue<Packet> queue = new Queue<Packet>();
            readonly Stack<byte[]> spare = new Stack<byte[]>();
            int droppable, skip, waiting;
            public bool Overflowed { get; private set; }

            public void Put(ReadOnlySpan<byte> data, bool mayDrop)
            {
                lock (queue)
                {
                    if (Overflowed) return;
                    if ((waiting += data.Length) > MaxWaiting) { Overflowed = true; queue.Clear(); return; }
                    var copy = data.Length <= Protocol.MaxMessageBytes && spare.Count > 0 ? spare.Pop() : new byte[Math.Max(data.Length, Protocol.MaxMessageBytes)];
                    data.CopyTo(copy);
                    queue.Enqueue(new Packet { Data = copy, Length = data.Length, MayDrop = mayDrop });
                    if (mayDrop && ++droppable - skip > MaxDroppable) skip++;
                }
            }

            public bool Take(out byte[] data, out int length)
            {
                lock (queue)
                {
                    while (queue.Count > 0)
                    {
                        var p = queue.Dequeue(); waiting -= p.Length;
                        if (p.MayDrop) { droppable--; if (skip > 0) { skip--; Keep(p.Data); continue; } }
                        data = p.Data; length = p.Length;
                        return true;
                    }
                }
                data = null; length = 0;
                return false;
            }

            public void Return(byte[] data) { lock (queue) Keep(data); }
            void Keep(byte[] data) { if (data.Length == Protocol.MaxMessageBytes && spare.Count < 256) spare.Push(data); }
        }

        sealed class Client : IClientTransport
        {
            public readonly MemoryTransport Owner;
            public readonly int Id;
            public readonly Pipe ToServer = new Pipe(), ToClient = new Pipe();
            public volatile string Ended;       // why the server hung up
            public volatile bool Left;          // the client hung up
            public bool ServerKnows;            // touched by the server's thread only
            bool greeted, told;

            public Client(MemoryTransport owner, int id) { Owner = owner; Id = id; }

            public event Action Connected;
            public event Action<string> Disconnected;
            public event DataHandler Received;

            public void Poll()
            {
                if (Left) return;
                if (!greeted) { greeted = true; Connected?.Invoke(); }
                string ended = Ended; // read first, so everything sent before hanging up is still delivered
                while (!Left && ToClient.Take(out var data, out int length))
                {
                    Received?.Invoke(new ReadOnlySpan<byte>(data, 0, length));
                    ToClient.Return(data);
                }
                if (ended != null && !told && !Left) { told = true; Disconnected?.Invoke(ended); }
            }

            public void Send(ReadOnlySpan<byte> data, Delivery delivery) { if (!Left && Ended == null) ToServer.Put(data, delivery == Delivery.Unreliable); }
            public void Dispose() => Left = true;
        }

        readonly List<Client> arriving = new List<Client>();    // guarded by itself
        readonly List<Client> clients = new List<Client>();     // the server's thread only
        int nextId;

        public event Action<int> PeerConnected;
        public event Action<int, string> PeerDisconnected;
        public event PeerDataHandler Received;
        public string PublicAddress => "";

        /// <summary>Whether a message from the server is one it could do without, for passing it on over another network.</summary>
        public static bool MayBeLost(ReadOnlySpan<byte> message) => message.Length > 0 && (message[0] == (byte)Msg.Snapshot || message[0] == (byte)Msg.VoiceFrom);

        /// <summary>A new client end. May be called from any thread, also before the server is running.</summary>
        public IClientTransport Connect()
        {
            lock (arriving) { var c = new Client(this, ++nextId); arriving.Add(c); return c; }
        }

        public void Poll()
        {
            int from = clients.Count;
            lock (arriving) { clients.AddRange(arriving); arriving.Clear(); }
            for (int i = from; i < clients.Count; i++) PeerConnected?.Invoke(clients[i].Id);
            for (int i = clients.Count - 1; i >= 0; i--)
            {
                var c = clients[i];
                bool left = c.Left;
                while (c.Ended == null && c.ToServer.Take(out var data, out int length))
                {
                    Received?.Invoke(c.Id, new ReadOnlySpan<byte>(data, 0, length));
                    c.ToServer.Return(data);
                }
                if (c.Ended != null) { clients.Remove(c); continue; }
                if (c.ToClient.Overflowed) { c.Ended = "You were away for too long"; left = true; }
                if (!left) continue;
                clients.Remove(c);
                PeerDisconnected?.Invoke(c.Id, "left");
            }
        }

        Client Find(int peer)
        {
            for (int i = 0; i < clients.Count; i++) if (clients[i].Id == peer) return clients[i];
            return null;
        }

        public void Send(int peer, ReadOnlySpan<byte> data, Delivery delivery) { var c = Find(peer); if (c != null && c.Ended == null) c.ToClient.Put(data, delivery == Delivery.Unreliable); }
        public void Disconnect(int peer, string reason) { var c = Find(peer); if (c != null && c.Ended == null) c.Ended = reason ?? ""; }

        public void Dispose()
        {
            foreach (var c in clients) c.Ended ??= Protocol.Explain(Refusal.HostClosed);
            lock (arriving) foreach (var c in arriving) c.Ended ??= Protocol.Explain(Refusal.HostClosed);
        }
    }
}
