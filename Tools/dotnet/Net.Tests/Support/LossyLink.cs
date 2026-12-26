using System;
using System.Collections.Generic;
using Chum.Net;

/// <summary>How bad a connection is. All times in seconds, for one direction.</summary>
public sealed class LinkQuality
{
    public double Latency = 0.002, Jitter, Loss, SpikeEvery, SpikeLasts;
    /// <summary>Jitter alone already reorders datagrams; this share of them is held back a good deal longer.</summary>
    public double Straggle;

    public static LinkQuality Perfect => new LinkQuality { Latency = 0 };
    public static LinkQuality Home => new LinkQuality { Latency = 0.02, Jitter = 0.004, Loss = 0.002 };
    /// <summary>80 ms +/- 30 ms there and back, 3 % lost.</summary>
    public static LinkQuality Bad => new LinkQuality { Latency = 0.04, Jitter = 0.015, Loss = 0.03, Straggle = 0.01 };
    /// <summary>The same numbers each way, for the pessimists.</summary>
    public static LinkQuality Awful => new LinkQuality { Latency = 0.08, Jitter = 0.03, Loss = 0.03, Straggle = 0.01 };
}

/// <summary>
/// One direction of a bad connection: datagrams get lost, late and out of order; reliable messages arrive in order but wait
/// for whatever was lost before them to be sent again, as they do over a real network.
/// </summary>
public sealed class LossyPipe
{
    struct Late { public double At; public long Order; public byte[] Data; public Delivery Delivery; public int Peer; }
    readonly List<Late> waiting = new List<Late>();
    readonly Dictionary<int, double> reliableAt = new Dictionary<int, double>();
    readonly LinkQuality q; readonly Random dice; long order;
    public long Sent, Lost;

    public LossyPipe(LinkQuality quality, int seed) { q = quality; dice = new Random(seed); }

    double Travel(double now)
    {
        double t = q.Latency + (dice.NextDouble() * 2 - 1) * q.Jitter;
        if (dice.NextDouble() < q.Straggle) t += 0.02 + dice.NextDouble() * 0.12;
        if (q.SpikeEvery > 0 && now % q.SpikeEvery < q.SpikeLasts) t += q.SpikeLasts - now % q.SpikeEvery;
        return Math.Max(0, t);
    }

    public void Put(double now, int peer, ReadOnlySpan<byte> data, Delivery delivery)
    {
        Sent++;
        double at = now + Travel(now);
        bool lost = dice.NextDouble() < q.Loss;
        if (lost) Lost++;
        if (delivery == Delivery.Unreliable) { if (lost) return; }
        else
        {
            while (lost) { at += 0.03 + 2.2 * (q.Latency + q.Jitter); lost = dice.NextDouble() < q.Loss; }
            reliableAt.TryGetValue(peer, out double before);
            reliableAt[peer] = at = Math.Max(at, before);
        }
        waiting.Add(new Late { At = at, Order = order++, Data = data.ToArray(), Delivery = delivery, Peer = peer });
    }

    public void Deliver(double now, Action<int, byte[], Delivery> to)
    {
        while (true)
        {
            int next = -1;
            for (int i = 0; i < waiting.Count; i++)
                if (waiting[i].At <= now && (next < 0 || waiting[i].At < waiting[next].At || waiting[i].At == waiting[next].At && waiting[i].Order < waiting[next].Order)) next = i;
            if (next < 0) return;
            var p = waiting[next]; waiting.RemoveAt(next);
            to(p.Peer, p.Data, p.Delivery);
        }
    }

    public void Forget(int peer) { waiting.RemoveAll(p => p.Peer == peer); reliableAt.Remove(peer); }
}

/// <summary>Makes everything a server sends travel over a bad connection.</summary>
public sealed class LossyServer : IServerTransport
{
    readonly IServerTransport inner; readonly LossyPipe pipe; readonly Func<double> clock;
    public event Action<int> PeerConnected; public event Action<int, string> PeerDisconnected; public event PeerDataHandler Received;
    public string PublicAddress => inner.PublicAddress;
    public LossyPipe Pipe => pipe;

    public LossyServer(IServerTransport inner, LinkQuality quality, Func<double> clock, int seed = 1)
    {
        this.inner = inner; this.clock = clock; pipe = new LossyPipe(quality, seed);
        inner.PeerConnected += id => PeerConnected?.Invoke(id);
        inner.PeerDisconnected += (id, why) => { pipe.Forget(id); PeerDisconnected?.Invoke(id, why); };
        inner.Received += (id, data) => Received?.Invoke(id, data);
    }

    public void Poll() { pipe.Deliver(clock(), (peer, data, how) => inner.Send(peer, data, how)); inner.Poll(); }
    public void Send(int peer, ReadOnlySpan<byte> data, Delivery how) => pipe.Put(clock(), peer, data, how);
    public void Disconnect(int peer, string reason) { pipe.Forget(peer); inner.Disconnect(peer, reason); }
    public void Dispose() => inner.Dispose();
}

/// <summary>Makes everything a client sends travel over a bad connection.</summary>
public sealed class LossyClient : IClientTransport
{
    readonly IClientTransport inner; readonly LossyPipe pipe; readonly Func<double> clock;
    public event Action Connected; public event Action<string> Disconnected; public event DataHandler Received;

    public LossyClient(IClientTransport inner, LinkQuality quality, Func<double> clock, int seed = 2)
    {
        this.inner = inner; this.clock = clock; pipe = new LossyPipe(quality, seed);
        inner.Connected += () => Connected?.Invoke();
        inner.Disconnected += why => Disconnected?.Invoke(why);
        inner.Received += data => Received?.Invoke(data);
    }

    public void Poll() { pipe.Deliver(clock(), (_, data, how) => inner.Send(data, how)); inner.Poll(); }
    public void Send(ReadOnlySpan<byte> data, Delivery how) => pipe.Put(clock(), 0, data, how);
    public void Dispose() => inner.Dispose();
}
