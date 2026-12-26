using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using LiteNetLib;

namespace Chum.Net
{
    /// <summary>Joins a game over UDP by address. Looking up a name happens in the background; nothing here blocks.</summary>
    public sealed class LiteNetClient : IClientTransport, ILiteNetEventListener
    {
        readonly LiteNetManager net;
        readonly string where;
        readonly int port;
        Task<IPAddress[]> lookup;
        LiteNetPeer server;
        string failure;
        bool over;

        public event Action Connected;
        public event Action<string> Disconnected;
        public event DataHandler Received;

        /// <param name="address">A name, an IP, or either with ":port" at the end, which then wins over port.</param>
        public LiteNetClient(string address, int port)
        {
            net = LiteNetServer.Manager(this);
            net.ReconnectDelay = 400; net.MaxConnectAttempts = 15; // six seconds
            if (!LanAddress.Split(address, ref port, out where)) { failure = $"\"{address}\" is not an address. It should look like 192.168.1.20"; return; }
            this.port = port;
            if (!net.Start(0)) { failure = "This device would not open a network connection"; return; }
            if (IPAddress.TryParse(where, out var ip)) Aim(ip); else lookup = Dns.GetHostAddressesAsync(where);
        }

        void Aim(IPAddress ip)
        {
            try { server = net.Connect(new IPEndPoint(ip, port), LiteNetServer.Key); }
            catch (Exception) { failure = "This device has no network connection"; }
        }

        public void Poll()
        {
            if (over) return;
            if (lookup != null && lookup.IsCompleted)
            {
                var found = lookup.Status == TaskStatus.RanToCompletion ? lookup.Result : Array.Empty<IPAddress>();
                _ = lookup.Exception; // seen, so that it does not come back when the task is collected
                lookup = null;
                if (found.Length == 0) failure = $"There is no \"{where}\" to be found";
                else Aim(Array.Find(found, a => a.AddressFamily == AddressFamily.InterNetwork) ?? found[0]);
            }
            net.PollEvents();
            if (failure != null) Finish(failure);
        }

        void Finish(string why)
        {
            if (over) return;
            over = true;
            net.Stop();
            Disconnected?.Invoke(why);
        }

        public void Send(ReadOnlySpan<byte> data, Delivery delivery)
        {
            if (over || server == null) return;
            if (delivery == Delivery.Reliable) server.Send(data, DeliveryMethod.ReliableOrdered);
            else if (data.Length <= LiteNetServer.Mtu - 8) server.Send(data, DeliveryMethod.Unreliable);
            net.TriggerUpdate();
        }

        public void Dispose()
        {
            if (over) return;
            over = true;
            net.Stop(); // says goodbye on the way out
        }

        // ------------------------------------------------------------------ LiteNetLib calls these from PollEvents

        void ILiteNetEventListener.OnPeerConnected(LiteNetPeer peer) { if (!over) Connected?.Invoke(); }

        void ILiteNetEventListener.OnPeerDisconnected(LiteNetPeer peer, DisconnectInfo info)
        {
            string said = "";
            if (info.AdditionalData != null && info.AdditionalData.AvailableBytes > 0)
            {
                var r = new NetReader(info.AdditionalData.GetRemainingBytesSpan());
                said = r.Text(120);
                if (r.Failed) said = "";
            }
            failure ??= said.Length > 0 ? said : Explain(info.Reason);
        }

        string Explain(DisconnectReason reason)
        {
            switch (reason)
            {
                case DisconnectReason.ConnectionFailed: return $"Nobody answers at {where}. Is the game running there?";
                case DisconnectReason.HostUnreachable: case DisconnectReason.NetworkUnreachable: return $"There is no way to reach {where} from this network";
                case DisconnectReason.InvalidProtocol: return Protocol.Explain(Refusal.HostIsNewer);
                case DisconnectReason.ConnectionRejected: return $"{where} is not a CHUM game";
                case DisconnectReason.RemoteConnectionClose: return Protocol.Explain(Refusal.HostClosed);
                default: return "Lost contact with the island";
            }
        }

        void ILiteNetEventListener.OnNetworkReceive(LiteNetPeer peer, NetPacketReader reader, DeliveryMethod how) { if (!over) Received?.Invoke(reader.GetRemainingBytesSpan()); }
        void ILiteNetEventListener.OnConnectionRequest(LiteConnectionRequest request) => request.RejectForce();
        void ILiteNetEventListener.OnNetworkError(IPEndPoint from, SocketError error) { }
        void ILiteNetEventListener.OnNetworkLatencyUpdate(LiteNetPeer peer, int latency) { }
    }
}
