using System;
using System.Collections.Generic;
using System.Numerics;
using Chum.Core;
using Chum.Net;

/// <summary>A server and any number of clients in one thread and in made-up time, so minutes pass in moments and every run is the same.</summary>
sealed class TestGame : IDisposable
{
    public const double Frame = 1 / 90.0;

    public readonly GameServer Server;
    public readonly MemoryTransport Memory = new MemoryTransport();
    public readonly LossyServer Down;
    public readonly List<ClientSession> Clients = new List<ClientSession>();
    public readonly List<string> Log = new List<string>();
    public readonly Truth Truth = new Truth();
    readonly LinkQuality link;
    int seed;
    double tickDue;

    public double Now { get; private set; }
    public ServerWorld World => Server.World;
    public WorldState State => Server.World.State;

    /// <summary>Runs on the server just before each tick, to move things about.</summary>
    public Action<double> BeforeTick;
    /// <summary>Runs for each client before each of its frames.</summary>
    public Action<ClientSession, double> BeforeFrame;
    public Action<ClientSession, double> AfterFrame;

    public TestGame(LinkQuality link = null, WorldConfig config = null, int seed = 1, HostOptions options = null, ServerWorld world = null)
    {
        this.link = link ?? LinkQuality.Perfect; this.seed = seed * 100;
        options ??= new HostOptions(); options.Log ??= Log.Add;
        Server = new GameServer(world ?? new ServerWorld(config ?? new WorldConfig { AllowDebug = true, Quiet = true }), options);
        Server.AddTransport(Down = new LossyServer(Memory, this.link, () => Now, ++this.seed));
    }

    public ClientSession Join(string name, ulong token = 0, uint fur = 0xFF8A5A35)
    {
        var up = new LossyClient(Memory.Connect(), link, () => Now, ++seed);
        var c = new ClientSession(new PlayerProfile { Name = name, FurColor = fur }, up, null, token == 0 ? (ulong)++seed : token);
        Clients.Add(c);
        return c;
    }

    public void Run(double seconds)
    {
        double until = Now + seconds;
        while (Now < until - 1e-9)
        {
            Now += Frame / 2;                       // the server thread looks at the network more often than a client draws
            Server.Poll(Now);
            if (Now >= tickDue)
            {
                tickDue += 1 / 30.0; if (tickDue < Now) tickDue = Now;
                BeforeTick?.Invoke(1 / 30.0);
                Server.Tick(1 / 30f);
                Truth.Record(State);
            }
            if ((halfFrames++ & 1) == 0) continue;
            for (int i = 0; i < Clients.Count; i++)
            {
                BeforeFrame?.Invoke(Clients[i], Frame);
                Clients[i].Update((float)Frame);
                AfterFrame?.Invoke(Clients[i], Frame);
            }
        }
    }
    long halfFrames;

    /// <summary>Runs until something is true; false if that did not happen in time.</summary>
    public bool Until(Func<bool> done, double atMost = 5)
    {
        for (double t = 0; t < atMost && !done(); t += Frame) Run(Frame);
        return done();
    }

    public ClientSession JoinAndWait(string name, ulong token = 0)
    {
        var c = Join(name, token);
        if (!Until(() => c.Status == SessionStatus.InGame || c.Status == SessionStatus.Failed) || c.Status != SessionStatus.InGame)
            throw new Exception($"{name} did not get in: {c.Status}, {c.StatusText}\n" + string.Join("\n", Log));
        return c;
    }

    public void Dispose() { foreach (var c in Clients) c.Dispose(); Server.Dispose(); }

    public static PlayerPose PoseAt(Vector3 head, float yaw = 0) => new PlayerPose
    {
        Head = head, HandL = head + new Vector3(-0.3f, -0.3f, 0.2f), HandR = head + new Vector3(0.3f, -0.3f, 0.2f),
        HeadRot = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw), HandLRot = Quaternion.Identity, HandRRot = Quaternion.Identity,
    };
}
