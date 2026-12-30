using System;
using AccelByte.Core;
using AccelByte.Models;
using UnityEngine;

namespace BytePop.AGS.Access.Lobby
{
    public enum LobbyState { Disconnected, Connecting, Connected, Failed }

    /// <summary>Keeps the player's Lobby connection. The puzzle never depends on it.</summary>
    public class LobbyWrapper : MonoBehaviour
    {
        /// <summary>Send a Lobby notification with this topic after a backend change to update open games at once.</summary>
        public const string RefreshTopic = "bytepop-refresh";

        private AccelByte.Api.Lobby lobby;
        // False after Disconnect, so a late SDK event cannot bring back a signed-out player's connection.
        private bool wanted;

        public LobbyState State { get; private set; }
        public event Action Changed;
        public event Action RefreshRequested;

        public virtual void Initialize(AgsClient client)
        {
            if (lobby != null)
                return;
            lobby = client.Api.GetLobby();
            lobby.SetRetryParameters(30000, 1000, 10000); // Total timeout, backoff and max delay in ms.
            lobby.Connected += OnConnected;
            lobby.Disconnected += OnDisconnected;
            lobby.Reconnecting += OnReconnecting;
            lobby.OnNotification += OnNotification;
            lobby.OnRetryAttemptFailed += OnRetryFailed;
        }

        public virtual void Connect()
        {
            if (State == LobbyState.Connected || State == LobbyState.Connecting)
                return;
            wanted = true;
            SetState(LobbyState.Connecting);
            try { lobby.Connect(); }
            catch (Exception) { SetState(LobbyState.Failed); }
        }

        public virtual void Disconnect()
        {
            wanted = false;
            lobby?.Disconnect();
            SetState(LobbyState.Disconnected);
        }

        protected void SetState(LobbyState state)
        {
            State = state;
            Changed?.Invoke();
        }

        private void OnConnected()
        {
            if (wanted)
                SetState(LobbyState.Connected);
            else
                lobby.Disconnect();
        }

        private void OnReconnecting()
        {
            if (wanted)
                SetState(LobbyState.Connecting);
        }

        private void OnDisconnected(WsCloseCode code)
        {
            if (wanted && !lobby.IsConnected)
                SetState(LobbyState.Failed);
        }

        // The message only says that something changed; the game reads the new values from AGS itself.
        private void OnNotification(Result<Notification> result)
        {
            if (wanted && !result.IsError && result.Value?.topic == RefreshTopic)
                RefreshRequested?.Invoke();
        }

        private void OnRetryFailed(object sender, EventArgs args)
        {
            if (wanted)
                SetState(LobbyState.Failed);
        }

        private void OnDestroy()
        {
            if (lobby == null)
                return;
            Disconnect();
            lobby.Connected -= OnConnected;
            lobby.Disconnected -= OnDisconnected;
            lobby.Reconnecting -= OnReconnecting;
            lobby.OnNotification -= OnNotification;
            lobby.OnRetryAttemptFailed -= OnRetryFailed;
        }
    }
}
