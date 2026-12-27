using System;
using System.Threading.Tasks;
using Chum.Core;
using Chum.Net;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

namespace Chum.Relay
{
    /// <summary>Something went wrong with the online service. Message is a full sentence meant for the session board.</summary>
    public sealed class RelayException : Exception
    {
        public RelayException(string message, Exception inner = null) : base(message, inner) { }
    }

    /// <summary>
    /// Playing over the internet with a six-letter room code, through Unity Relay. Call from the main thread and await; on
    /// failure a RelayException carries a sentence to show the player. LAN and solo never touch any of this.
    /// </summary>
    public static class RelaySession
    {
        const string Encrypted = "dtls";
        const string NoInternet = "The online service cannot be reached. Check your internet connection.";
        const string NotSetUp = "Online rooms are not set up in this build of the game. LAN games still work.";

        /// <summary>False until the project is linked to a Unity Cloud project (Edit, Project Settings, Services).</summary>
        public static bool IsAvailable => !string.IsNullOrEmpty(Application.cloudProjectId);

        /// <summary>Hosts over Relay and, unless alsoLan is false, the local network too. JoinCode on the result is the room code.</summary>
        public static async Task<IClientSession> HostAsync(PlayerProfile profile, WorldConfig config, HostOptions options = null, bool alsoLan = true)
        {
            options ??= new HostOptions();
            IServerTransport relay;
            try
            {
                await SignIn();
                // One seat more than there are guests: the first one too many can come in and be told that the room is full, and whoever dropped out
                // of a full room gets back in before the service has noticed that the old line is dead.
                var room = await RelayService.Instance.CreateAllocationAsync(options.MaxPlayers);
                string code = await RelayService.Instance.GetJoinCodeAsync(room.AllocationId);
                relay = new RelayServer(room.ToRelayServerData(Encrypted), code);
            }
            catch (Exception e) when (!(e is RelayException)) { throw Explain(e); }

            return alsoLan ? Sessions.HostLan(profile, config, Tuning.DefaultPort, options, relay) : Sessions.Host(profile, config, options, relay);
        }

        public static async Task<IClientSession> JoinAsync(PlayerProfile profile, string code)
        {
            code = Tidy(code);
            if (code.Length != 6) throw new RelayException("A room code has six letters and numbers.");
            try
            {
                await SignIn();
                var room = await RelayService.Instance.JoinAllocationAsync(code);
                return Sessions.Join(profile, new RelayClient(room.ToRelayServerData(Encrypted)));
            }
            catch (Exception e) when (!(e is RelayException)) { throw Explain(e); }
        }

        static string Tidy(string code)
        {
            var clean = new System.Text.StringBuilder(8);
            foreach (char c in code ?? "") if (char.IsLetterOrDigit(c)) clean.Append(char.ToUpperInvariant(c));
            return clean.ToString();
        }

        static async Task SignIn()
        {
            if (!IsAvailable) throw new RelayException(NotSetUp);
            if (Application.internetReachability == NetworkReachability.NotReachable) throw new RelayException(NoInternet);
            if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        static RelayException Explain(Exception e)
        {
            Debug.LogWarning("Relay: " + e);
            string say = "The online service had a problem. Try again in a moment.";
            if (e is RelayServiceException r)
                switch (r.Reason)
                {
                    case RelayExceptionReason.JoinCodeNotFound: case RelayExceptionReason.AllocationNotFound: case RelayExceptionReason.EntityNotFound: case RelayExceptionReason.Gone:
                    case RelayExceptionReason.InvalidRequest: case RelayExceptionReason.InvalidArgument:
                        say = "There is no room with that code. It may have closed, or a letter is wrong."; break;
                    case RelayExceptionReason.NetworkError: case RelayExceptionReason.RequestTimeOut: case RelayExceptionReason.GatewayTimeout: say = NoInternet; break;
                    case RelayExceptionReason.RateLimited: say = "Too many tries at once. Wait a minute and try again."; break;
                    case RelayExceptionReason.Unauthorized: case RelayExceptionReason.Forbidden: case RelayExceptionReason.InactiveProject: case RelayExceptionReason.PaymentRequired: say = NotSetUp; break;
                }
            else if (e is ServicesInitializationException) say = NotSetUp;
            else if (e is RequestFailedException f)
            {
                if (f.ErrorCode == CommonErrorCodes.TransportError || f.ErrorCode == CommonErrorCodes.Timeout) say = NoInternet;
                else if (f.ErrorCode == CommonErrorCodes.TooManyRequests) say = "Too many tries at once. Wait a minute and try again.";
            }
            return new RelayException(say, e);
        }
    }
}
