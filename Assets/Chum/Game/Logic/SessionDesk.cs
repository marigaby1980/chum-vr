using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Net;
using Chum.Presentation;

namespace Chum.Game
{
    /// <summary>The ways into a world. The game opens real ones; tests open pretend ones.</summary>
    public interface IDoors
    {
        bool OnlineReady { get; }
        IClientSession Solo(PlayerProfile me);
        IClientSession HostLan(PlayerProfile me);
        Task<IClientSession> HostOnline(PlayerProfile me);
        Task<IClientSession> JoinOnline(PlayerProfile me, string code);
        IClientSession JoinLan(PlayerProfile me, string address, int port);
        /// <summary>Searches this network while on. False when the device does not let us.</summary>
        bool Look(bool on, float dt, List<LanGame> into);
    }

    /// <summary>
    /// Which world you are in. You always have your own island; hosting opens it to others, joining leaves it for a while, and whatever goes
    /// wrong brings you back to it with a sentence that says what happened.
    /// </summary>
    public sealed class SessionDesk
    {
        readonly IDoors doors; readonly PlayerSettings settings; readonly SessionView view;
        Task<IClientSession> opening; bool own, reached; float slowSince = -1;

        public IClientSession Session { get; private set; }
        /// <summary>What is being waited for while there is no world to see.</summary>
        public string Waiting => opening != null ? own ? "Asking for a room code" : "Looking for your friends" : Session != null && !own ? "Swimming over" : "";
        /// <summary>Raised when Session is a different one. The old one is already gone.</summary>
        public event Action Changed;

        public SessionDesk(IDoors doors, PlayerSettings settings, SessionView view) { this.doors = doors; this.settings = settings; this.view = view; view.OnlineReady = doors.OnlineReady; }

        PlayerProfile Me => new PlayerProfile { Name = settings.Name, FurColor = settings.Fur };

        public void Start() => Open(doors.Solo(Me), true, null);

        void Open(IClientSession next, bool mine, string notice)
        {
            Close(); Session = next; own = mine; reached = false; slowSince = -1; view.Notice = notice ?? ""; view.Busy = false; Changed?.Invoke();
        }

        void Close() { var old = Session; Session = null; try { old?.Dispose(); } catch (Exception e) { Trouble?.Invoke("Closing the last game: " + e.Message); } }
        /// <summary>For the log only.</summary>
        public event Action<string> Trouble;

        public void Ask(in SessionRequest r)
        {
            if (view.Busy) return;
            switch (r.Ask)
            {
                // A world file belongs to one server at a time, so the quiet game has to be closed, and saved, before the open one starts.
                case SessionAsk.HostLan: Close(); Open(doors.HostLan(Me), true, null); break;
                case SessionAsk.HostOnline: Close(); Wait(doors.HostOnline(Me), true); break;
                case SessionAsk.JoinCode: Close(); if (LooksLikeAddress(r.Text, out string host, out int port)) Open(doors.JoinLan(Me, host, port), false, null); else Wait(doors.JoinOnline(Me, r.Text), false); break;
                case SessionAsk.JoinLan: if (r.Index < 0 || r.Index >= Nearby.Count) break; { var g = Nearby[r.Index]; Close(); Open(doors.JoinLan(Me, g.Address, g.Port), false, null); } break;
                case SessionAsk.Leave: Home(null); break;
                case SessionAsk.WashAshore: Session?.Send(ClientCommand.GiveUp()); break;
                case SessionAsk.Settings: if (Session != null && Session.Status == SessionStatus.InGame) Session.Send(ClientCommand.SetLook(settings.Name, settings.Fur)); break;
            }
        }

        /// <summary>Games found on this network, in the order the board shows them.</summary>
        public readonly List<LanGame> Nearby = new List<LanGame>();

        void Wait(Task<IClientSession> task, bool mine) { opening = task; own = mine; view.Busy = true; view.Notice = ""; Changed?.Invoke(); }

        public void Home(string why) => Open(doors.Solo(Me), true, why);

        public static bool LooksLikeAddress(string text, out string host, out int port)
        {
            host = text ?? ""; port = Tuning.DefaultPort; int colon = host.LastIndexOf(':');
            if (colon > 0 && int.TryParse(host.Substring(colon + 1), out int p) && p > 0 && p < 65536) { port = p; host = host.Substring(0, colon); }
            return host.IndexOf('.') > 0 || colon > 0;
        }

        public void Step(float dt, float time, bool looking = false)
        {
            view.Looking = doors.Look(looking, dt, Nearby); view.Nearby.Clear(); foreach (var g in Nearby) view.Nearby.Add(new SessionView.Game { Name = g.HostName, Players = g.Players, Most = g.MaxPlayers });
            if (opening != null && opening.IsCompleted)
            {
                var done = opening; opening = null;
                if (done.Status == TaskStatus.RanToCompletion && done.Result != null) Open(done.Result, own, null);
                else Home(Sentence(done.Exception?.GetBaseException()));
            }
            Session?.Update(dt);
            if (Session == null) return;
            if (Session.Status == SessionStatus.InGame) { reached = true; slowSince = -1; }
            else if (Session.Status == SessionStatus.Failed || Session.Status == SessionStatus.Closed)
            {
                // Your own island failing to open is the one thing there is no way back from; keep saying why.
                string why = string.IsNullOrEmpty(Session.StatusText) ? reached ? "The game you were in has closed." : "Could not get in." : Session.StatusText;
                if (own && !reached) view.Notice = why; else Home(why);
            }
            else if (slowSince < 0) slowSince = time;
            Fill(time);
        }

        static string Sentence(Exception e) => e == null || string.IsNullOrEmpty(e.Message) ? "That did not work. Try again in a moment." : e.Message;

        void Fill(float time)
        {
            var s = Session; if (s == null) return;
            view.Solo = own && string.IsNullOrEmpty(s.JoinCode) && !(s.IsHost && s.World.Players.Count > 1); view.IsHost = s.IsHost; view.Code = s.JoinCode ?? ""; view.PingMs = s.PingMs;
            if (slowSince >= 0 && time - slowSince > 1.5f) view.Notice = string.IsNullOrEmpty(s.StatusText) ? "Getting there…" : s.StatusText;
        }

        public void Dispose() { doors.Look(false, 0, Nearby); Close(); }
    }
}
