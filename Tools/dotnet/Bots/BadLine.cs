using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Threading;

/// <summary>A bad line on localhost: every datagram between the bots and the server goes through here to be lost, delayed, overtaken or doubled, and counted.</summary>
sealed class BadLine : IDisposable
{
    const int Header = 28;      // what IP and UDP add to each datagram
    sealed class Guest { public EndPoint From; public Socket Out; }
    readonly Socket door = Open(); readonly List<Guest> guests = new List<Guest>(); readonly EndPoint server; readonly Thread thread; volatile bool stop;
    readonly PriorityQueue<(Socket Via, EndPoint To, byte[] Data), double> air = new PriorityQueue<(Socket, EndPoint, byte[]), double>();
    readonly Random dice = new Random(5); readonly double loss, delay, jitter;
    public long Down, Up, DownPackets, Lost; public int Port => ((IPEndPoint)door.LocalEndPoint).Port;

    public BadLine(int serverPort, double loss, double delay, double jitter)
    {
        server = new IPEndPoint(IPAddress.Loopback, serverPort); this.loss = loss; this.delay = delay; this.jitter = jitter;
        thread = new Thread(Run) { IsBackground = true, Name = "Bad line" }; thread.Start();
    }

    static Socket Open() { var s = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { ReceiveBufferSize = 1 << 21, SendBufferSize = 1 << 21 }; s.Bind(new IPEndPoint(IPAddress.Loopback, 0)); return s; }

    void Fly(Socket via, EndPoint to, byte[] data, int n, double now)
    {
        if (dice.NextDouble() < loss) { Lost++; return; }
        for (int copies = dice.NextDouble() < loss * .1 ? 2 : 1; copies > 0; copies--) air.Enqueue((via, to, data.AsSpan(0, n).ToArray()), now + delay + jitter * dice.NextDouble() * dice.NextDouble() * 2);
    }

    void Run()
    {
        var b = new byte[4096]; var watch = Stopwatch.StartNew();
        while (!stop)
        {
            double now = watch.Elapsed.TotalSeconds;
            try
            {
                while (door.Available > 0)
                {
                    EndPoint from = new IPEndPoint(IPAddress.Any, 0); int n = door.ReceiveFrom(b, ref from); Up += n + Header;
                    var g = guests.Find(x => x.From.Equals(from)); if (g == null) guests.Add(g = new Guest { From = from, Out = Open() });
                    Fly(g.Out, server, b, n, now);
                }
                foreach (var g in guests) while (g.Out.Available > 0) { int n = g.Out.Receive(b); Down += n + Header; DownPackets++; Fly(door, g.From, b, n, now); }
                while (air.TryPeek(out var p, out double due) && due <= now) { air.Dequeue(); p.Via.SendTo(p.Data, p.To); }
            }
            catch (SocketException) { /* somebody hung up */ }
            Thread.Sleep(1);
        }
        door.Dispose(); foreach (var g in guests) g.Out.Dispose();
    }

    public void Dispose() { stop = true; thread.Join(); }
}
